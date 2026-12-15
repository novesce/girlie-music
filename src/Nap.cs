// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace GirlieMusic;

internal sealed class Nap : IDisposable
{
    private readonly string[] roots;
    private readonly string pactl;
    private readonly object gate = new();
    private CancellationTokenSource? rendering;
    private DirectoryInfo? ready;
    private bool disposed;

    public Nap() : this([
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"),
        "/usr/local/bin", "/usr/bin"
    ], "/usr/bin/pactl") { }

    // Tests run against an isolated directory of fake NAP commands.
    internal Nap(string[] roots, string pactl)
    {
        this.roots = roots;
        this.pactl = pactl;
    }

    private static bool Executable(string path)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists(path)) return false;
        try
        {
            const UnixFileMode x = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (File.GetUnixFileMode(path) & x) != 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // Do not search the working directory, the shell or a web-supplied PATH.
    private string? Find(params string[] tools) => roots.FirstOrDefault(dir =>
        Path.IsPathFullyQualified(dir) && tools.All(name => Executable(Path.Combine(dir, name))));

    private static ProcessStartInfo StartInfo(string path, params string[] args)
    {
        var info = new ProcessStartInfo(path) { WorkingDirectory = "/", UseShellExecute = false };
        info.Environment["PATH"] = "/usr/local/bin:/usr/bin:/bin";
        info.Environment["LC_ALL"] = "C";
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    private static async Task<(int Exit, string Text, string Error)> Run(
        ProcessStartInfo info, int seconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var process = Process.Start(info) ?? throw new IOException();
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(limit.Token);
        var stderr = process.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return (process.ExitCode, (await stdout.ConfigureAwait(false)).TrimEnd(),
                    (await stderr.ConfigureAwait(false)).TrimEnd());
        }
        catch (OperationCanceledException)
        {
            // A render may still have FFmpeg writing a temporary track.
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // The process has already exited.
            await process.WaitForExitAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
    }

    // Do not leak private sink IDs or arbitrary file paths from NAP's diagnostics.
    private static async Task<string?> Capture(string path, CancellationToken token, params string[] args)
    {
        try
        {
            var result = await Run(StartInfo(path, args), 2, token).ConfigureAwait(false);
            return result.Exit == 0 ? result.Text : null;
        }
        catch (Exception e) when (e is IOException or TimeoutException or Win32Exception) { return null; }
    }

    private static JsonNode? Parse(string? json)
    {
        try { return json is null ? null : JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static string Field(JsonNode? obj, string key) =>
        obj is JsonObject o && o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static bool Flag(JsonObject? obj, string key) =>
        obj?[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    private static JsonObject? Output(JsonObject? routes, string group, string id) =>
        id.Length > 0 && routes?[group] is JsonArray list ?
            list.OfType<JsonObject>().FirstOrDefault(o => Field(o, "id") == id) : null;

    private static bool SafeId(string id) => id.Length > 0 && id[0] is not ('.' or '-') &&
        !id.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private readonly record struct Live(string Preset, string Backend, int Rate, bool Switching);

    private static Live ParseLive(string? line)
    {
        // The final preset field can contain a private path on older versions.
        const string marker = " preset=";
        if (line is null || !line.StartsWith("ok ", StringComparison.Ordinal))
            return new("", "", 0, false);
        int pos = line.IndexOf(marker, StringComparison.Ordinal);
        if (pos < 0) return new("", "", 0, false);
        string preset = line[(pos + marker.Length)..];
        if (preset.Length == 0) return new("", "", 0, false);
        var words = line[..pos].Split(' ');
        int rate = 0;
        foreach (var word in words)
        {
            if (word.StartsWith("rate=", StringComparison.Ordinal) &&
                int.TryParse(word.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int value) &&
                value is > 0 and <= 384000)
                rate = value;
        }
        return new(SafeId(preset) ? preset : "", words.Contains("backend=zluda") ? "ZLUDA" : "CUDA",
                   rate, words.Contains("switching=1"));
    }

    private async Task<string> Codec(string id, JsonObject? device, CancellationToken token)
    {
        if (!id.StartsWith("bluez_output.", StringComparison.Ordinal)) return Field(device, "codec");
        var raw = await Capture(pactl, token, "-f", "json", "list", "sinks").ConfigureAwait(false);
        if (Parse(raw) is not JsonArray sinks) return "";
        foreach (var sink in sinks.OfType<JsonObject>())
        {
            var name = Field(sink, "name");
            if (!name.StartsWith(id, StringComparison.Ordinal)) continue;
            var suffix = name[id.Length..];
            if (suffix == "" || (suffix.Length > 1 && suffix[0] == '.' && suffix[1..].All(char.IsAsciiDigit)))
                return Field(sink["properties"], "api.bluez5.codec").ToUpperInvariant();
        }
        return "";
    }

    private static async Task<Live> Status(string dir, CancellationToken token) =>
        ParseLive(await Capture(Path.Combine(dir, "pw-nap"), token, "--status").ConfigureAwait(false));

    private async Task<JsonObject> Snapshot(string? dir, CancellationToken token)
    {
        var raw = dir is null ? null :
            await Capture(Path.Combine(dir, "nap-headphones"), token, "--list-outputs").ConfigureAwait(false);
        var routes = Parse(raw) as JsonObject;
        var id = Field(routes, "active");
        var pin = Field(routes, "selected");
        var device = Output(routes, "outputs", id);
        var blocked = Output(routes, "unavailable", pin);
        bool call = device is null && Field(blocked, "reason") == "call-mode";
        var live = device is not null && dir is not null
            ? await Status(dir, token).ConfigureAwait(false) : new Live("", "", 0, false);
        bool routed = live.Rate != 0 && Flag(routes, "is_default");
        var (state, message) = true switch
        {
            _ when dir is null => ("missing", "Install NAP to use desktop audio processing"),
            _ when call => ("call-mode", "Bluetooth call mode. NAP waits for stereo audio."),
            _ when live.Rate == 0 => ("offline", "No active NAP stereo route"),
            _ when !routed => ("not-default", "NAP is not the default output"),
            _ when live.Switching => ("switching", "Switching presets…"),
            _ when live.Preset == "bypass" => ("bypass", "NAP effects bypassed"),
            _ => ("active", "NAP is processing stereo")
        };

        if (call) device = blocked;
        string kind = call ? "Bluetooth" : Field(device, "kind");
        string profile = Field(device, "profile") switch
        {
            "laptop" => "Laptop speakers", "earbuds" => "Earbuds",
            "headphones" => "Headphones", "speakers" => "Speakers", _ => kind
        };
        string name = Field(device, "name");
        if (name.StartsWith("bluez_output.", StringComparison.Ordinal) ||
            name.StartsWith("alsa_output.", StringComparison.Ordinal)) name = profile;
        var saved = Field(routes?["overrides"], id.Length == 0 ? pin : id);
        if (saved.Length == 0) saved = Field(routes, "preset");
        var key = live.Rate == 0 ? "" : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
        var codec = await Codec(id, device, token).ConfigureAwait(false);
        return new JsonObject
        {
            ["available"] = dir is not null, ["routed"] = routed, ["processing"] = state == "active",
            ["switching"] = live.Switching, ["state"] = state, ["message"] = message,
            ["routeKey"] = key, ["preset"] = live.Preset, ["assigned"] = SafeId(saved) ? saved : "",
            ["output"] = name, ["kind"] = kind, ["profile"] = profile, ["codec"] = codec,
            ["backend"] = live.Backend, ["rate"] = live.Rate
        };
    }

    private static bool Matches(JsonObject view, string key) =>
        Flag(view, "routed") && !Flag(view, "switching") && Field(view, "routeKey") == key;

    private async Task<string> Switch(string dir, JsonObject args, CancellationToken token)
    {
        var id = Field(args, "preset");
        var key = Field(args, "routeKey");
        if (id is not ("apex-clarity-deep" or "apex-horizon" or "apex-reference" or "apex-movie" or "bypass") ||
            key.Length == 0)
            throw new InvalidOperationException("Choose a supported preset on an active stereo output.");
        if (!Matches(await Snapshot(dir, token).ConfigureAwait(false), key))
            throw new InvalidOperationException("Check the current NAP output before switching.");
        var ack = await Capture(Path.Combine(dir, "pw-nap"), token, "--switch", id).ConfigureAwait(false);
        if (ack is null)
            throw new InvalidOperationException("NAP did not accept the preset. Check the current output.");
        // Acceptance only queues the crossfade. Confirm it on the same output.
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(2))
        {
            var live = await Status(dir, token).ConfigureAwait(false);
            if (live.Rate == 0) break;
            if (!live.Switching && live.Preset == id)
            {
                var after = await Snapshot(dir, token).ConfigureAwait(false);
                if (Matches(after, key) && Field(after, "preset") == id) return after.ToJsonString();
                break;
            }
            await Task.Delay(55, token).ConfigureAwait(false);
        }
        throw new InvalidOperationException("Could not confirm this preset on the current NAP output.");
    }

    private static string Open(string dir)
    {
        try
        {
            var info = new ProcessStartInfo(Path.Combine(dir, "nap-gui")) { WorkingDirectory = "/", UseShellExecute = false };
            using var gui = Process.Start(info) ?? throw new IOException();
            return """{"opened":true}""";
        }
        catch (Exception e) when (e is IOException or Win32Exception)
        {
            throw new InvalidOperationException("Could not open the NAP desktop app.");
        }
    }

    public async Task<string> Command(string action, JsonObject args, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        token.ThrowIfCancellationRequested();
        if (action == "render") return await Render(Field(args, "url"), Field(args, "backend"), token).ConfigureAwait(false);
        if (action is not ("napStatus" or "napSwitch" or "openNap"))
            throw new InvalidOperationException("Unknown NAP action.");
        var dir = action == "openNap" ? Find("nap-gui") : Find("pw-nap", "nap-headphones");
        if (action == "napStatus") return (await Snapshot(dir, token).ConfigureAwait(false)).ToJsonString();
        if (dir is null) throw new InvalidOperationException("Install NAP to use this control.");
        return action == "openNap" ? Open(dir) : await Switch(dir, args, token).ConfigureAwait(false);
    }

    private static string RenderError(string reason)
    {
        if (reason.Contains("zluda", StringComparison.OrdinalIgnoreCase)) return "Check the ZLUDA and HIP installation or choose CPU in Preferences.";
        if (reason.Contains("cuda", StringComparison.OrdinalIgnoreCase)) return "CUDA rendering failed. Check the driver or select Auto in Preferences.";
        if (reason.Contains("ffprobe", StringComparison.Ordinal) || reason.Contains("ffmpeg", StringComparison.Ordinal))
            return "Install FFmpeg and ffprobe to open MP4 or Matroska files.";
        if (reason.Contains("30 minutes", StringComparison.Ordinal) || reason.Contains("MiB", StringComparison.Ordinal)
            || reason.Contains("GiB", StringComparison.Ordinal))
            return "Use a track up to 30 minutes, under 512 MiB, in a file up to 16 GiB.";
        return "Choose a local, unencrypted 48 kHz TrueHD Atmos or E-AC-3 JOC track.";
    }

    private async Task<string> Render(string url, string backend, CancellationToken token)
    {
        if (!url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsFile || uri.Host != "" ||
            uri.Query != "" || uri.Fragment != "" || !File.Exists(uri.LocalPath))
            throw new InvalidOperationException("Choose an existing local audio file.");
        var dir = Find("nap-atmos") ??
            throw new InvalidOperationException("Install NAP with nap-atmos to render local object audio.");
        using var job = CancellationTokenSource.CreateLinkedTokenSource(token);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (rendering is not null) throw new InvalidOperationException("A render is already running.");
            rendering = job;
        }
        DirectoryInfo? stage = null;
        try
        {
            stage = Directory.CreateTempSubdirectory("girlie-music-");
            var output = Path.Combine(stage.FullName, "headphones.wav");
            var info = StartInfo(Path.Combine(dir, "nap-atmos"), uri.LocalPath, output);
            if (backend is "auto" or "cpu" or "cuda" or "zluda") info.Environment["NAP_ATMOS_BACKEND"] = backend;
            var result = await Run(info, 600, job.Token).ConfigureAwait(false);
            if (result.Exit != 0) throw new InvalidOperationException(RenderError(result.Error));
            if (Parse(result.Text) is not JsonObject meta || !File.Exists(output) ||
                Field(meta, "format") is not ("TrueHD Atmos" or "E-AC-3 JOC") ||
                meta["rate"] is not JsonValue rate || !rate.TryGetValue<int>(out var hz) || hz != 48000 ||
                meta["frames"] is not JsonValue frames || !frames.TryGetValue<int>(out var n) || n <= 0)
                throw new InvalidOperationException("NAP did not produce a playable headphone render.");
            meta["url"] = new Uri(output).AbsoluteUri;
            meta["title"] = Path.GetFileNameWithoutExtension(uri.LocalPath);
            lock (gate)
            {
                job.Token.ThrowIfCancellationRequested();
                (ready, stage) = (stage, ready);
            }
            return meta.ToJsonString();
        }
        catch (TimeoutException) { throw new InvalidOperationException("Rendering timed out. Try a shorter track."); }
        catch (Exception e) when (e is IOException or Win32Exception or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Could not run nap-atmos or write the temporary WAV.");
        }
        finally
        {
            lock (gate) rendering = null;
            Remove(stage);
        }
    }

    private static void Remove(DirectoryInfo? dir)
    {
        try { dir?.Delete(recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Clear()
    {
        DirectoryInfo? previous;
        lock (gate)
        {
            previous = ready;
            ready = null;
        }
        Remove(previous);
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            rendering?.Cancel();
        }
        Clear();
    }
}
