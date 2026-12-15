// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using GirlieMusic;

internal static class SignInTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Apple Music check failed: " + message);
    }

    public static void Run()
    {
        Check(MusicSurface.IsMusic("https://music.apple.com/us/home"), "secure music origin");
        foreach (var url in new[] {
            "http://music.apple.com/us/home", "https://music.apple.com.example.org/",
            "https://music.apple.com@example.org/", "https://other@music.apple.com/",
            "https://music.apple.com:444/", "https://account.apple.com/", "file:///music.apple.com" })
            Check(!MusicSurface.IsMusic(url), "reject non-player origin");

        var assembly = typeof(ApplePlayer).Assembly;
        foreach (var name in new[] { "Library", "MusicKit", "Transport" })
        {
            using var stream = assembly.GetManifestResourceStream($"GirlieMusic.src.Apple.{name}.js");
            Check(stream is { Length: > 0 }, "embedded " + name);
        }
        PlayerFlow().GetAwaiter().GetResult();
    }

    // Test only the managed orchestration here. The Node tests run the actual
    // scripts against simulated page controls, media elements and MusicKit.
    private sealed class Page : IMusicSurface
    {
        public bool IsOpen { get; private set; }
        public bool Authorized, Dialog, Playing, Visible;
        public int Starts, SignIns;
        public readonly List<string> Pages = [];
        public event Action? DocumentChanged;

        public void Disconnect()
        {
            Playing = IsOpen = false;
            DocumentChanged?.Invoke();
        }

        public Task Navigate(string url)
        {
            Pages.Add(url);
            IsOpen = true;
            DocumentChanged?.Invoke();
            return Task.CompletedTask;
        }

        public Task<JsonNode?> Evaluate(string script, bool isolated)
        {
            if (script.StartsWith("// SPDX")) return Value(true);
            if (isolated && script.StartsWith("globalThis.girlie?.read("))
            {
                if (script.EndsWith(",true)")) { SignIns++; Dialog = true; }
                return Value(new JsonObject
                {
                    ["status"] = Authorized ? "account" : Dialog ? "dialog" : "guest",
                    ["playing"] = Playing,
                    ["duration"] = Playing ? 211d : 0d,
                    ["position"] = Playing ? 102d : 0d,
                    ["protectedAudio"] = Playing && Authorized
                });
            }
            if (!isolated && script.StartsWith("globalThis.girlieKit?.read("))
            {
                var args = JsonNode.Parse("[" + script.Split('(')[1][..^1] + "]")!.AsArray();
                var phase = "idle";
                if ((string?)args[1] == "123")
                {
                    if (!Authorized && (bool?)args[2] != true) phase = "guest";
                    else if (!Pages.Last().EndsWith("/us/home")) phase = "storefront";
                    else { phase = "started"; if (!Playing) Starts++; Playing = true; }
                }
                return Value(new JsonObject
                {
                    ["phase"] = phase,
                    ["serial"] = (int)args[0]!,
                    ["authorized"] = Authorized,
                    ["storefront"] = "us"
                });
            }
            if (isolated && script.StartsWith("globalThis.girlie?.control('pause'"))
            {
                Playing = false;
                return Value(true);
            }
            if (!isolated && script == "globalThis.girlieLibrary")
                return Value(new JsonObject { ["songs"] = new JsonArray(), ["more"] = false });
            return Value(null);
        }
        private static Task<JsonNode?> Value(JsonNode? result) => Task.FromResult(result);
        public Task Show() { Visible = true; return Task.CompletedTask; }
        public Task Hide() { Visible = false; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => default;
    }

    private static async Task PlayerFlow()
    {
        var page = new Page();
        await using var player = new ApplePlayer(page) { Market = "th" };
        var issues = new List<string>();
        player.Issue += issues.Add;
        await player.Browse("https://account.apple.com/");
        await player.PlayTrack(new() { ["id"] = "123;invalid" });
        Check(!page.IsOpen && issues.Count == 2, "invalid input rejected before launching the player");
        issues.Clear();

        var login = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var songs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.LoginRequired += () => login.TrySetResult();
        player.LibraryResult += result => songs.TrySetResult(result);
        player.Changed += () =>
        {
            if (player.AccountStatus == "dialog") dialog.TrySetResult();
            if (player.Playing) started.TrySetResult();
        };
        var timeout = TimeSpan.FromSeconds(6);
        await player.PlayTrack(new() { ["id"] = "123", ["title"] = "Demo" });
        await login.Task.WaitAsync(timeout);
        Check(page.Starts == 0 && !page.Visible && !player.Playing, "guest cannot fall back to a preview");
        await player.SignIn();
        await dialog.Task.WaitAsync(timeout);
        Check(page.SignIns == 1 && page.Visible && page.Pages.SequenceEqual(["https://music.apple.com/th/home"]),
            "request sign-in once from the player");
        page.Authorized = true;
        await started.Task.WaitAsync(timeout);
        Check(player.Authorized && player.ProtectedAudio && player.Duration == 211 && page.Starts == 1 &&
              page.Pages.Count == 2 && page.Pages[1] == "https://music.apple.com/us/home" && player.Market == "th",
            "resume the original song on the subscription storefront and preserve chart region");
        await player.Hide();
        await player.Pause();
        Check(!player.Playing && !page.Visible && !page.Playing, "pause and hide");
        await player.Library(0);
        var result = await songs.Task.WaitAsync(timeout);
        Check(result["songs"] is JsonArray && issues.Count == 0, "authorized library request");

        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.Issue += _ => disconnected.TrySetResult();
        player.Changed += () => { if (player.Playing && page.Starts == 2) restarted.TrySetResult(); };
        page.Disconnect();
        await disconnected.Task.WaitAsync(timeout);
        Check(!player.Authorized && player.Duration == 0 && !player.ProtectedAudio, "discard lost player state");
        await player.Toggle();
        await restarted.Task.WaitAsync(timeout);
        Check(player.Authorized && player.Duration == 211, "reopen the player on the same song");
    }
}
