// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace GirlieMusic;

internal sealed class Client
{
    private readonly Catalog catalog = new();
    internal delegate void Reply(string topic, string json, string error, CancellationToken token = default);
    private readonly Reply post;
    private readonly Lazy<DiscordPresence> discord;
    private readonly Library library;
    private readonly Playback playback = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<(string topic, string args)> commands =
        Channel.CreateUnbounded<(string, string)>(new() { SingleReader = true, SingleWriter = true });
    private readonly Task worker;
    private readonly Dictionary<string, (CancellationTokenSource cts, Task task)> active = [];

    public Client(Reply post)
    {
        this.post = post;
        discord = new(() => new DiscordPresence(status =>
            post("discordStatus", new JsonObject { ["status"] = status }.ToJsonString(), "")));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        library = new Library(Path.Combine(home, "girlie-music", "library.json"));
        worker = Task.Run(Process);
    }

    public void Dispatch(string topic, string json, LosslessTrack? reuse = null)
    {
        // UI thread. The serialized lane preserves the order of playlist and
        // transport actions. Network and audio file operations run independently.
        if (topic == "discord")
        {
            var options = JsonNode.Parse(json)!.AsObject();
            if (discord.IsValueCreated || (bool?)options["enabled"] == true)
                discord.Value.Update(options);
            return;
        }
        string key = topic == "cancelDownload" ? "download" : topic;
        if (key is not ("search" or "charts" or "download" or "downloads"))
        {
            commands.Writer.TryWrite((topic, json));
            return;
        }
        if (active.TryGetValue(key, out var last))
        {
            if (topic == "download" && !last.task.IsCompleted) return;
            last.cts.Cancel();
            if (topic == "cancelDownload") return;
            last.cts.Dispose();
        }
        if (topic == "cancelDownload") return;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = cts.Token;
        var retained = topic == "download" ? reuse?.Retain() : null;
        var task = Task.Run(async () =>
        {
            using var stream = retained;
            try
            {
                var args = JsonNode.Parse(json)!.AsObject();
                if (stream != null)
                {
                    post("downloadProgress", """{"stage":"Buffering audio","fraction":-1}""", "");
                    args["source"] = await stream.FileForSave(token);
                }
                string payload = topic switch
                {
                    "charts" or "search" => await catalog.Fetch(args, token),
                    "downloads" => new Downloads((string)args["music"]!).List(),
                    "download" => await new Downloads((string)args["music"]!).Save(
                        (string)args["source"]!, (stage, fraction) => post("downloadProgress",
                            new JsonObject { ["stage"] = stage, ["fraction"] = fraction }.ToJsonString(), ""),
                        token, (string?)args["trackId"], (string?)args["trackName"], buffered: stream?.Buffer != null),
                    _ => throw new InvalidOperationException("Unknown request.")
                };
                // A download that won the race with cancellation is already on disk.
                // A newer query can arrive while a result is queued on the UI thread.
                post(topic, payload, "", topic == "download" ? default : token);
            }
            catch (Exception e)
            {
                if (topic == "download" && token.IsCancellationRequested)
                    post("downloadCancelled", "{}", "");
                else if (!token.IsCancellationRequested)
                {
                    // Keep local paths, signed links and decoder diagnostics out of the UI.
                    string message = topic switch
                    {
                        "downloads" => "Couldn’t open the Girlie Music folder. Check your Music folder permissions.",
                        "download" when e is not InvalidDataException => "Couldn’t save FLAC. Check the file, free space and folder permissions.",
                        _ => e.Message
                    };
                    post(topic, "{}", message, topic == "download" ? default : token);
                }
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
                    case "reset": playback.Reset(); break;
                    case "select": post("playTrack", playback.Select(args).ToJsonString(), ""); break;
                    case "advance":
                        JsonObject? Pop()
                        {
                            if (args["queued"]?.GetValue<bool>() != true) return null;
                            var data = library.Command("nextInQueue", new());
                            post("library", data, "");
                            return JsonNode.Parse(data)?["next"]?.AsObject();
                        }
                        var song = playback.Advance(args, Pop);
                        if (song != null) post("playTrack", song.ToJsonString(), "");
                        break;
                    default:
                        post("library", library.Command(topic, args), "");
                        break;
                }
            }
            catch (Exception e) { post(topic, "{}", e.Message); }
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
        lifetime.Dispose();
    }
}
