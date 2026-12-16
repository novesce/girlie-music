// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text.Json;

namespace GirlieMusic;

// The filter lives in a client process. Closing it removes both nodes from
// PipeWire. We never set the desktop default or edit the user's audio graph.
internal sealed class SpatialOutput(Action<string> localDevice, Action failed) : IDisposable
{
    private static readonly string Session = Guid.NewGuid().ToString("N");
    internal static void TagPlayer(ProcessStartInfo start)
    {
        start.Environment.TryGetValue("PULSE_PROP", out var existing);
        start.Environment["PULSE_PROP"] = $"{existing} girlie.session={Session}".TrimStart();
    }

    private Process? filter, events;
    private readonly SemaphoreSlim gate = new(1);
    private bool disposed;
    private string sink = "";
    public string Selected { get; private set; } = "";

    internal static string Graph(string name, string path, double gain)
    {
        string file = JsonSerializer.Serialize(path);
        string level = JsonSerializer.Serialize(gain);
        return $$"""
            { node.description = "Girlie Music spatial" filter.graph = {
              nodes = [
                { type = builtin name = left label = convolver config = { filename = {{file}} channel = 0 gain = {{level}} } }
                { type = builtin name = right label = convolver config = { filename = {{file}} channel = 1 gain = {{level}} } }
              ]
              inputs = [ "left:In" "right:In" ] outputs = [ "left:Out" "right:Out" ] }
              audio.channels = 2 audio.position = [ FL FR ]
              capture.props = { node.name = "{{name}}" media.class = Audio/Sink node.virtual = true priority.session = 0 }
              playback.props = { node.name = "{{name}}-out" node.passive = true } }
            """.ReplaceLineEndings(" ");
    }

    // Launch persistent children from the UI thread. A crash of Girlie must
    // not leave a virtual sink or subscription running after the app is gone.
    private static Process Start(bool persistent, params string[] args)
    {
        var start = new ProcessStartInfo(persistent ? "setpriv" : "pactl")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["LC_ALL"] = "C";
        if (persistent) { start.ArgumentList.Add("--pdeathsig"); start.ArgumentList.Add("TERM"); }
        foreach (string arg in args) start.ArgumentList.Add(arg);
        var child = Process.Start(start) ?? throw new IOException();
        _ = child.StandardError.BaseStream.CopyToAsync(Stream.Null);
        return child;
    }

    private static void Stop(Process? process)
    {
        if (process == null) return;
        try { if (!process.HasExited) process.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process.Dispose();
    }

    private static async Task<string?> Pulse(params string[] args)
    {
        var p = Start(false, args);
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var output = await p.StandardOutput.ReadToEndAsync(limit.Token);
            await p.WaitForExitAsync(limit.Token);
            return p.ExitCode == 0 ? output : null;
        }
        finally { Stop(p); }
    }

    internal static IEnumerable<uint> Inputs(string json, string session)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var input in document.RootElement.EnumerateArray())
            if (input.TryGetProperty("properties", out var props) &&
                props.TryGetProperty("girlie.session", out var tag) && tag.ValueKind == JsonValueKind.String &&
                tag.GetString() == session && input.TryGetProperty("index", out var id) && id.TryGetUInt32(out uint n))
                yield return n;
    }

    internal static uint? NewInput(string line)
    {
        const string prefix = "Event 'new' on sink-input #";
        return line.StartsWith(prefix, StringComparison.Ordinal) &&
               uint.TryParse(line.AsSpan(prefix.Length), out uint id) ? id : null;
    }

    private static async Task Route(string target, uint? created = null)
    {
        var json = await Pulse("-f", "json", "list", "sink-inputs") ?? throw new IOException();
        foreach (uint id in Inputs(json, Session))
        {
            if (created.HasValue && id != created.Value) continue;
            if (await Pulse("move-sink-input", id.ToString(), target) != null) continue;
            // An audio element can disappear between listing and moving.
            var current = await Pulse("-f", "json", "list", "sink-inputs") ?? throw new IOException();
            if (Inputs(current, Session).Contains(id)) throw new IOException();
        }
    }

    public async Task Select(string filename)
    {
        await gate.WaitAsync();
        Process? next = null;
        try
        {
            if (disposed || filename == Selected) return;
            if (filename == "")
            {
                try { await Route("@DEFAULT_SINK@"); }
                finally { Reset(); }
                return;
            }
            string path = ImpulseLibrary.Resolve(filename);
            var ir = await Task.Run(() => ImpulseResponse.Read(path));
            if (disposed) return;
            var name = "girlie-" + Guid.NewGuid().ToString("N");
            next = Start(true, "pw-cli", "-m", "load-module", "libpipewire-module-filter-chain", Graph(name, path, ir.Gain));
            _ = next.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            for (int i = 0; await Pulse("get-sink-volume", name) == null; i++)
            {
                if (disposed) return;
                if (i >= 15 || next.HasExited) throw new IOException();
                await Task.Delay(70);
            }
            if (disposed) return;
            if (events == null)
            {
                events = Start(true, "pactl", "subscribe");
                _ = Watch(events);
            }
            await Route(name);
            if (disposed) return;
            if (next.HasExited || events.HasExited) throw new IOException();
            localDevice(name);
            var old = filter;
            filter = next;
            next = null;
            Selected = filename;
            sink = name;
            Stop(old);
            _ = CheckFilter(filter);
        }
        catch
        {
            if (!disposed && next != null) Reset();
            throw;
        }
        finally { Stop(next); gate.Release(); }
    }

    // Firefox creates fresh streams for songs, video and radio. Only inspect
    // the routing table on creation, never on a playback timer.
    private async Task Watch(Process source)
    {
        try
        {
            while (await source.StandardOutput.ReadLineAsync() is { } line)
            {
                if (NewInput(line) is not { } id) continue;
                await gate.WaitAsync();
                try { if (events == source && sink != "") await Route(sink, id); }
                finally { gate.Release(); }
            }
        }
        catch (Exception) { /* A stopped subscription closes its pipe. */ }
        await Lost(source);
    }

    private async Task CheckFilter(Process source)
    {
        try { await source.WaitForExitAsync(); }
        catch (InvalidOperationException) { }
        await Lost(source);
    }

    private async Task Lost(Process source)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed || (source != events && source != filter)) return;
            Reset();
            failed();
        }
        finally { gate.Release(); }
    }

    private void Reset()
    {
        var old = filter;
        var watch = events;
        filter = events = null;
        sink = Selected = "";
        localDevice("");
        Stop(watch);
        Stop(old);
    }

    public void Dispose() { disposed = true; Reset(); }
}
