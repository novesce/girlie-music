// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GirlieMusic;

// Only the child we launched, over inherited pipes. No open port or access to
// the user's browsing profile. We never attach to popups or sign-in frames.
internal sealed class MusicSurface : IMusicSurface
{
    private readonly SemaphoreSlim navigation = new(1);
    private Connection? connection;
    private string? session, frame;
    private int? world;
    private int window;
    private bool musicPage, disposed, visible;
    private int document;
    public event Action? DocumentChanged;
    public bool IsOpen => connection?.Running == true && session != null;

    internal static bool IsMusic(string url) => Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && parsed.Scheme == "https" && parsed.Host == "music.apple.com" && parsed.IsDefaultPort
        && parsed.UserInfo.Length == 0 && url.StartsWith("https://music.apple.com/", StringComparison.OrdinalIgnoreCase);

    internal static string Chrome()
    {
        string? custom = Environment.GetEnvironmentVariable("GIRLIE_CHROME");
        if (!string.IsNullOrEmpty(custom))
            return Path.IsPathFullyQualified(custom) && File.Exists(custom) ? custom
                : throw new FileNotFoundException("Check the absolute browser path in GIRLIE_CHROME.");
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "opt", "girlie-chrome", "chrome");
        return new[] { "/opt/google/chrome/chrome", "/usr/bin/google-chrome-stable", "/usr/bin/google-chrome",
            local, "/usr/bin/chromium" }.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Install Google Chrome for Apple Music or set GIRLIE_CHROME.");
    }

    private async Task<bool> Start(string url)
    {
        if (IsOpen) return false;
        if (connection != null) await connection.DisposeAsync();
        var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "girlie-music", "player");
        if (OperatingSystem.IsLinux()) Directory.CreateDirectory(profile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var context = SynchronizationContext.Current;
        // Chrome may translate --app=about:blank to its regular new-tab page.
        // Only the public home page goes on the command line. Song links and
        // their query strings are sent through the private pipe.
        var path = new Uri(url).AbsolutePath;
        var home = path.Length == 8 && path.EndsWith("/home", StringComparison.Ordinal) &&
            char.IsAsciiLetterLower(path[1]) && char.IsAsciiLetterLower(path[2])
            ? "https://music.apple.com" + path : "https://music.apple.com/";
        var c = new Connection(Chrome(), profile, home);
        connection = c;
        session = frame = null;
        musicPage = false;
        world = null;
        void Handle(string method, JsonObject parameters, string? source)
        {
            if (disposed || c != connection) return;
            if (method == "Disconnected" || (method == "Target.detachedFromTarget" && (string?)parameters["sessionId"] == session))
            {
                session = null;
                frame = null;
                musicPage = false;
                world = null;
                document++;
                DocumentChanged?.Invoke();
            }
            else if (method == "Page.frameNavigated" && source == session && parameters["frame"] is JsonObject f && f["parentId"] == null)
            {
                frame = (string?)f["id"];
                world = null;
                musicPage = IsMusic((string?)f["url"] ?? "");
                document++;
                DocumentChanged?.Invoke();
            }
        }
        c.Message += (method, data, source) =>
        {
            if (context != null) context.Post(_ => Handle(method, data, source), null);
            else Handle(method, data, source);
        };
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 12)
        {
            var targets = (await c.Call("Target.getTargets"))["targetInfos"]!.AsArray();
            var target = targets.OfType<JsonObject>().FirstOrDefault(t => (string?)t["type"] == "page" &&
                t["openerId"] == null && IsMusic((string?)t["url"] ?? ""));
            if (target != null)
            {
                var targetId = (string)target["targetId"]!;
                session = (string)(await c.Call("Target.attachToTarget", new { targetId, flatten = true }))["sessionId"]!;
                await c.Call("Page.enable", null, session);
                window = (int)(await c.Call("Browser.getWindowForTarget", new { targetId }))["windowId"]!;
                await Visibility(visible);
                // The home document may have committed before Page.enable.
                if (frame == null)
                {
                    var tree = await c.Call("Page.getFrameTree", null, session);
                    if (frame == null && tree["frameTree"] is JsonObject root)
                        Handle("Page.frameNavigated", root, session);
                }
                return musicPage && url == home;
            }
            await Task.Delay(100);
        }
        throw new IOException("Close any other Girlie Music player windows and try again.");
    }

    public async Task Navigate(string url)
    {
        if (!IsMusic(url)) throw new ArgumentException("Choose an Apple Music link.");
        await navigation.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (await Start(url)) return;
            var c = connection!;
            int before = document;
            var result = await c.Call("Page.navigate", new { url }, session);
            if (result["errorText"] != null) throw new IOException("Could not load Apple Music.");
            // Same-document navigation has no new loader or execution context.
            if (result["loaderId"] == null && musicPage) return;
            var watch = Stopwatch.StartNew();
            while (IsOpen && !disposed && watch.Elapsed.TotalSeconds < 22)
            {
                if (document != before && musicPage) return;
                await Task.Delay(75);
            }
            throw new IOException("Apple Music did not respond. Check your connection and retry.");
        }
        finally { navigation.Release(); }
    }

    public async Task<JsonNode?> Evaluate(string script, bool isolated = false)
    {
        if (!IsOpen || !musicPage || frame == null || disposed) return null;
        int before = document;
        var c = connection!;
        var args = new JsonObject
        {
            ["expression"] = "if (location.origin === 'https://music.apple.com' && window === window.top) {\n" + script + "\n}",
            ["returnByValue"] = true,
            ["silent"] = true,
            ["userGesture"] = true,
            ["timeout"] = 5000
        };
        if (isolated)
        {
            if (world == null)
            {
                var result = await c.Call("Page.createIsolatedWorld", new { frameId = frame, worldName = "Girlie.Transport" }, session);
                if (before != document) return null;
                world = (int?)result["executionContextId"];
            }
            if (world == null) return null;
            args["contextId"] = world;
        }
        var reply = await c.Call("Runtime.evaluate", args, session);
        if (before != document || !musicPage || reply["exceptionDetails"] != null) return null;
        return reply["result"]?["value"];
    }

    private async Task Visibility(bool show)
    {
        visible = show;
        if (disposed || !IsOpen) return;
        var c = connection!;
        try
        {
            await c.Call("Browser.setWindowBounds", new { windowId = window, bounds = new { windowState = show ? "normal" : "minimized" } });
            if (show) await c.Call("Page.bringToFront", null, session);
        }
        catch (IOException) when (IsOpen)
        {
            if (show) await c.Call("Page.bringToFront", null, session);
        }
    }
    public Task Show() => Visibility(true);
    public Task Hide() => Visibility(false);
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        if (connection != null) await connection.DisposeAsync();
    }

    private sealed class Connection : IAsyncDisposable
    {
        private readonly Process child;
        private readonly SemaphoreSlim writer = new(1);
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonObject>> pending = new();
        private int sequence;
        private volatile bool closed;
        public bool Running => !closed && !child.HasExited;
        public event Action<string, JsonObject, string?>? Message;

        public Connection(string executable, string profile, string home)
        {
            // Chrome uses file descriptors 3 and 4. This fixed shell command
            // only duplicates pipes. All paths and options are positional args.
            var start = new ProcessStartInfo("/bin/sh")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = "/"
            };
            foreach (string arg in new[] {
                "-c", "exec 3<&0 4>&1 </dev/null >/dev/null; exec \"$@\"", "girlie-player", executable,
                "--user-data-dir=" + profile, "--remote-debugging-pipe", "--app=" + home, "--disable-extensions",
                "--no-first-run", "--no-default-browser-check", "--disable-background-mode", "--disable-sync",
                "--disable-features=HardwareMediaKeyHandling", "--start-minimized", "--window-size=1100,760",
                "--class=GirliePlayer", "--gtk-version=3", "--ozone-platform=x11"
            }) start.ArgumentList.Add(arg);
            child = Process.Start(start) ?? throw new IOException("Could not start the Apple Music player.");
            _ = child.StandardError.BaseStream.CopyToAsync(Stream.Null);
            _ = Task.Run(Read);
        }

        public async Task<JsonObject> Call(string method, object? args = null, string? session = null)
        {
            if (!Running) throw new IOException("Apple Music player closed.");
            var id = Interlocked.Increment(ref sequence);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = args ?? new { }, sessionId = session },
                WireOptions);
            var reply = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending[id] = reply;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try
            {
                await writer.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    var stream = child.StandardInput.BaseStream;
                    await stream.WriteAsync(payload, timeout.Token).ConfigureAwait(false);
                    await stream.WriteAsync(Terminator, timeout.Token).ConfigureAwait(false);
                    await stream.FlushAsync(timeout.Token).ConfigureAwait(false);
                }
                finally { writer.Release(); }
                return await reply.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
            }
            finally { pending.TryRemove(id, out _); }
        }
        private static readonly JsonSerializerOptions WireOptions = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        private static readonly byte[] Terminator = [0];

        private async Task Read()
        {
            try
            {
                using var message = new MemoryStream();
                byte[] buffer = new byte[32768];
                while (true)
                {
                    int length = await child.StandardOutput.BaseStream.ReadAsync(buffer);
                    if (length == 0) return;
                    for (int start = 0; start < length;)
                    {
                        int end = Array.IndexOf(buffer, (byte)0, start, length - start);
                        message.Write(buffer, start, (end < 0 ? length : end) - start);
                        if (message.Length > 8 * 1024 * 1024) throw new InvalidDataException();
                        if (end < 0) break;
                        Dispatch(message.GetBuffer().AsSpan(0, (int)message.Length));
                        message.SetLength(0);
                        start = end + 1;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or JsonException or InvalidDataException) { }
            finally
            {
                closed = true;
                foreach (var call in pending.Values) call.TrySetException(new IOException("Apple Music player closed."));
                Message?.Invoke("Disconnected", new(), null);
            }
        }
        private void Dispatch(ReadOnlySpan<byte> bytes)
        {
            if (JsonNode.Parse(bytes) is not JsonObject json) return;
            if (json["id"] is JsonValue id && pending.TryRemove((int)id, out var pendingCall))
            {
                if (json["error"] != null) pendingCall.TrySetException(new IOException("The Apple Music window could not complete the operation."));
                else pendingCall.TrySetResult(json["result"]?.AsObject() ?? new());
            }
            else if ((string?)json["method"] is "Page.frameNavigated" or "Target.detachedFromTarget")
                Message?.Invoke((string)json["method"]!, json["params"]!.AsObject(), (string?)json["sessionId"]);
        }
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (Running) await Call("Browser.close").WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or IOException or InvalidOperationException) { }
            child.StandardInput.Close();
            if (!child.HasExited && !child.WaitForExit(1000))
            {
                try { child.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            }
            child.Dispose();
        }
    }
}
