// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace GirlieMusic;

// A receiver pulls live audio over the LAN. No file server, account headers,
// source URLs, microphone, or desktop monitor. Only one stream is active.
internal sealed class CastRelay : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly IPAddress receiver;
    private readonly Func<Stream, CancellationToken, Task> stream;
    private readonly CancellationTokenSource stop = new();
    private readonly TaskCompletionSource connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Connected => connected.Task;
    internal Task Completion { get; }
    internal Uri Url { get; }

    internal static IPAddress LocalFor(IPAddress receiver)
    {
        if (!ListeningRoom.Private(receiver) || IPAddress.IsLoopback(receiver)) throw new ArgumentException();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Connect(receiver, 8009);
        var ip = ((IPEndPoint)socket.LocalEndPoint!).Address;
        if (!ListeningRoom.Private(ip) || IPAddress.IsLoopback(ip) || ip.Equals(receiver)) throw new IOException();
        return ip;
    }

    internal CastRelay(IPAddress local, IPAddress receiver, Func<Stream, CancellationToken, Task> stream)
    {
        if (!ListeningRoom.Private(local) || !ListeningRoom.Private(receiver)) throw new ArgumentException();
        this.receiver = receiver;
        this.stream = stream;
        using var probe = new TcpListener(local, 0);
        probe.Start();
        var origin = $"http://{local}:{((IPEndPoint)probe.LocalEndpoint).Port}/";
        probe.Stop();
        Url = new Uri(origin + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)) + ".mp3");
        listener.Prefixes.Add(origin);
        try { listener.Start(); }
        catch { listener.Close(); throw; }
        Completion = Task.Run(() => Serve(stop.Token));
    }

    internal bool Allowed(IPAddress sender, string? host, string? path) =>
        sender.Equals(receiver) && host == Url.Authority && path == Url.AbsolutePath;

    private async Task Serve(CancellationToken token)
    {
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                var request = context.Request;
                using var response = context.Response;
                response.KeepAlive = false;
                response.Headers["Cache-Control"] = "no-store";
                if (!Allowed(request.RemoteEndPoint.Address, request.Headers["Host"], request.RawUrl) ||
                    request.HttpMethod is not ("GET" or "HEAD" or "OPTIONS"))
                { response.StatusCode = 403; continue; }
                response.Headers["Access-Control-Allow-Origin"] = "*";
                response.Headers["Access-Control-Allow-Headers"] = "Range, Content-Type";
                response.Headers["Access-Control-Allow-Methods"] = "GET, HEAD, OPTIONS";
                response.Headers["Accept-Ranges"] = "none";
                response.ContentType = "audio/mpeg";
                if (request.HttpMethod != "GET") continue;
                response.SendChunked = true;
                connected.TrySetResult();
                await stream(response.OutputStream, token);
                return;
            }
        }
        catch (Exception) { /* The receiver closed the stream or a process exited. */ }
        finally { connected.TrySetCanceled(); listener.Close(); }
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Close();
        connected.TrySetCanceled();
    }
}

internal sealed class CastAudio : IDisposable
{
    private readonly string name = "girliecast-" + Guid.NewGuid().ToString("N");
    private Process? sink;
    internal SpatialOutput.Destination? Output { get; private set; }

    // Start children on the UI thread so parent-death cleanup follows Girlie,
    // rather than a short-lived worker thread.
    private static Process Start(bool input, params string[] args)
    {
        var info = new ProcessStartInfo("setpriv")
        {
            UseShellExecute = false, RedirectStandardInput = input,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "--pdeathsig", "TERM" }.Concat(args)) info.ArgumentList.Add(arg);
        var p = Process.Start(info) ?? throw new IOException();
        _ = p.StandardError.BaseStream.CopyToAsync(Stream.Null);
        return p;
    }

    private static void Kill(Process? p)
    {
        try { if (p is { HasExited: false }) p.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    internal async Task<SpatialOutput.Destination> Create(CancellationToken token)
    {
        sink = Start(false, "pw-cli", "-m", "create-node", "adapter",
            "{ factory.name = support.null-audio-sink node.name = " + name + " node.description = \"Girlie Music Cast\" " +
            "media.class = Audio/Sink audio.position = [ FL FR ] node.virtual = true priority.session = 0 object.linger = false }");
        _ = sink.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        for (int i = 0; i < 25; i++)
        {
            token.ThrowIfCancellationRequested();
            if (sink == null || sink.HasExited) break;
            if ((await SpatialOutput.ListOutputs()).Find(d => d.Name == name) is { } device)
                return Output = device;
            await Task.Delay(80, token);
        }
        throw new IOException("Cannot create the temporary Cast output.");
    }

    internal async Task StreamTo(Stream target, CancellationToken token)
    {
        if (Output == null || sink is not { HasExited: false }) throw new IOException();
        // Only target the monitor of this instance's disposable sink. End
        // capture on removal instead of letting the session manager retarget.
        using var source = Start(false, "pw-record", "--target=" + name,
            "--properties={ stream.capture.sink = true node.dont-reconnect = true node.dont-fallback = true }",
            "--channels=2", "--rate=48000", "--format=s16", "--raw", "-");
        try
        {
            using var encoder = Start(true, "ffmpeg", "-nostdin", "-loglevel", "error", "-f", "s16le",
                "-ar", "48000", "-ac", "2", "-i", "pipe:0", "-codec:a", "libmp3lame", "-b:a", "320k",
                "-write_xing", "0", "-flush_packets", "1", "-f", "mp3", "pipe:1");
            using var cancel = token.Register(() => { Kill(encoder); Kill(source); });
            var feed = source.StandardOutput.BaseStream.CopyToAsync(encoder.StandardInput.BaseStream, 8192, token);
            var relay = encoder.StandardOutput.BaseStream.CopyToAsync(target, 8192, token);
            try { await Task.WhenAny(feed, relay); }
            finally
            {
                Kill(source);
                Kill(encoder);
                await Task.WhenAll(feed, relay);
            }
        }
        finally { Kill(source); }
    }

    public void Dispose()
    {
        Kill(sink);
        sink?.Dispose();
        sink = null;
    }
}
