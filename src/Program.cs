// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace GirlieMusic;

internal static partial class Program
{
    [LibraryImport("girlieqt", StringMarshalling = StringMarshalling.Utf8)]
    private static unsafe partial int gm_run(delegate* unmanaged<byte*, byte*, void> callback, string flags, int startPage);
    [LibraryImport("girlieqt")]
    private static partial int gm_chromium_major();
    [LibraryImport("girlieqt", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void gm_post(string topic, string data, string error);
    private static Client? client;

    [UnmanagedCallersOnly]
    private static unsafe void Request(byte* topic, byte* json)
    {
        try
        {
            client!.Dispatch(Marshal.PtrToStringUTF8((nint)topic)!, Marshal.PtrToStringUTF8((nint)json)!);
        }
        catch (Exception e) { gm_post("error", "{}", e.Message); }
    }

    // QTBUG-149575. These Qt WebEngine builds advertise WebAuthn but their
    // capability checks can hang forever. Use Apple's password flow on those
    // builds only. Never override an explicit WebAuth choice or drop other flags.
    internal static string SignInFlags(string flags, int chromium, string? webAuthn)
    {
        if (webAuthn == "1" || (webAuthn != "0" && chromium is < 134 or > 140)) return flags;
        int insert = -1;
        foreach (Match match in Regex.Matches(flags, @"(?<!\S)--(enable|disable)-features=(\S*)"))
        {
            var features = match.Groups[2].Value.Trim('"', '\'');
            if (features.Split(',').Any(f => f.Split('<', ':')[0] == "WebAuth")) return flags;
            if (match.Groups[1].Value == "disable")
            {
                var group = match.Groups[2];
                insert = group.Index + (group.Value.StartsWith('"') || group.Value.StartsWith('\'') ? 1 : 0);
            }
        }
        return insert < 0 ? $"{flags} --disable-features=WebAuth".Trim()
                          : flags.Insert(insert, "WebAuth,");
    }

    private static string BrowserFlags()
    {
        var flags = SignInFlags(Environment.GetEnvironmentVariable("QTWEBENGINE_CHROMIUM_FLAGS") ?? "",
            gm_chromium_major(), Environment.GetEnvironmentVariable("GIRLIE_WEBAUTHN"));
        if (flags.Contains("--widevine-path")) return flags;
        string? cdm = Environment.GetEnvironmentVariable("GIRLIE_WIDEVINE");
        if (cdm == null && RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            var config = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            const string module = "_platform_specific/linux_x64/libwidevinecdm.so";
            foreach (var root in new[] { "/usr/lib/chromium/WidevineCdm", "/opt/google/chrome/WidevineCdm",
                         Path.Combine(config, "chromium/WidevineCdm"), Path.Combine(config, "vivaldi/WidevineCdm") })
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    cdm = Directory.EnumerateDirectories(root)
                        .Where(d => Version.TryParse(Path.GetFileName(d), out _))
                        .OrderByDescending(d => Version.Parse(Path.GetFileName(d)))
                        .Append(root).Select(d => Path.Combine(d, module)).FirstOrDefault(File.Exists);
                    if (cdm != null) break;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return cdm != null && Path.IsPathFullyQualified(cdm) && File.Exists(cdm)
            && !cdm.Any(c => c is '"' or '\'' || char.IsWhiteSpace(c))
            ? $"{flags} --widevine-path={cdm}".Trim() : flags;
    }

    private static unsafe int Main(string[] args)
    {
        try
        {
            client = new Client();
            int startPage = args.Contains("--downloads") ? 2 : args.Contains("--sign-in") ? 1 : 0;
            try { return gm_run(&Request, BrowserFlags(), startPage); }
            finally { client.Close().GetAwaiter().GetResult(); }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Girlie Music could not start. {e.Message}");
            return 1;
        }
    }
}

internal sealed class Client
{
    private readonly Catalog catalog = new();
    // Load Qt for the first time on the main thread. Workers may only post
    // callbacks after the native window has requested a feature.
    private readonly Lazy<DiscordPresence> discord = new(() => new DiscordPresence(status =>
        Program.gm_post("discordStatus", new JsonObject { ["status"] = status }.ToJsonString(), "")));
    private readonly Nap nap = new();
    private readonly Library library;
    private readonly Playback playback = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<(string topic, string args)> commands =
        Channel.CreateUnbounded<(string, string)>(new() { SingleReader = true, SingleWriter = true });
    private readonly Task worker;
    private readonly Dictionary<string, (CancellationTokenSource cts, Task task)> active = [];

    public Client()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        library = new Library(Path.Combine(home, "girlie-music", "library.json"));
        worker = Task.Run(Process);
    }

    public void Dispatch(string topic, string json)
    {
        // UI thread. The serialized lane preserves the order of playlist and
        // transport actions. Network and NAP operations run independently.
        if (topic == "discord")
        {
            var options = JsonNode.Parse(json)!.AsObject();
            if (discord.IsValueCreated || (bool?)options["enabled"] == true)
                discord.Value.Update(options);
            return;
        }
        var key = topic switch
        {
            "napStatus" or "napSwitch" => "nap",
            "cancelRender" or "render" => "render",
            "cancelDownload" or "download" => "download",
            _ => topic
        };
        if (key is not ("search" or "charts" or "render" or "nap" or "openNap" or "download" or "downloads"))
        {
            commands.Writer.TryWrite((topic, json));
            return;
        }
        if (active.TryGetValue(key, out var last))
        {
            if (topic is "napStatus" or "download" && !last.task.IsCompleted) return;
            last.cts.Cancel();
            if (topic is "cancelRender" or "cancelDownload") return;
            last.cts.Dispose();
        }
        if (topic is "cancelRender" or "cancelDownload") return;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = cts.Token;
        var task = Task.Run(async () =>
        {
            try
            {
                var args = JsonNode.Parse(json)!.AsObject();
                string payload = topic switch
                {
                    "charts" or "search" => await catalog.Fetch(args, token),
                    "downloads" => new Downloads((string)args["music"]!).List(),
                    "download" => await new Downloads((string)args["music"]!).Save(
                        (string)args["source"]!, (stage, fraction) => Program.gm_post("downloadProgress",
                            new JsonObject { ["stage"] = stage, ["fraction"] = fraction }.ToJsonString(), ""), token),
                    _ => await nap.Command(topic, args, token)
                };
                // A download that won the race with cancellation is already on disk.
                if (topic == "download" || !token.IsCancellationRequested) Program.gm_post(topic, payload, "");
            }
            catch (Exception e)
            {
                if (topic == "download" && token.IsCancellationRequested)
                    Program.gm_post("downloadCancelled", "{}", "");
                else if (!token.IsCancellationRequested)
                {
                    // Keep local paths, signed links and decoder diagnostics out of the UI.
                    string message = topic switch
                    {
                        "downloads" => "Couldn’t open the Girlie Music folder. Check your Music folder permissions.",
                        "download" when e is not InvalidDataException => "Couldn’t save FLAC. Check the file, free space and folder permissions.",
                        _ => e.Message
                    };
                    Program.gm_post(topic, "{}", message);
                }
            }
            finally
            {
                if (topic == "render" && token.IsCancellationRequested)
                    Program.gm_post("cancelled", "{}", "");
            }
        });
        active[key] = (cts, task);
    }

    private async Task Process()
    {
        await foreach (var (topic, json) in commands.Reader.ReadAllAsync())
        {
            try
            {
                var args = JsonNode.Parse(json)!.AsObject();
                switch (topic)
                {
                    case "clearRender": nap.Clear(); break;
                    case "reset": playback.Reset(); break;
                    case "select": Program.gm_post("playTrack", playback.Select(args).ToJsonString(), ""); break;
                    case "advance":
                        JsonObject? Pop()
                        {
                            if (args["queued"]?.GetValue<bool>() != true) return null;
                            var data = library.Command("nextInQueue", new());
                            Program.gm_post("library", data, "");
                            return JsonNode.Parse(data)?["next"]?.AsObject();
                        }
                        var song = playback.Advance(args, Pop);
                        if (song != null) Program.gm_post("playTrack", song.ToJsonString(), "");
                        break;
                    default:
                        Program.gm_post("library", library.Command(topic, args), "");
                        break;
                }
            }
            catch (Exception e) { Program.gm_post(topic, "{}", e.Message); }
        }
    }

    public async Task Close()
    {
        lifetime.Cancel();
        if (discord.IsValueCreated) await discord.Value.DisposeAsync();
        commands.Writer.Complete();
        await worker;
        await Task.WhenAll(active.Values.Select(a => a.task));
        foreach (var op in active.Values) op.cts.Dispose();
        nap.Dispose();
        lifetime.Dispose();
    }
}
