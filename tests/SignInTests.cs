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
        ProfileDefaults();
        Check(MusicSurface.IsMusic("https://music.apple.com/us/home"), "secure music origin");
        foreach (var url in new[] {
            "http://music.apple.com/us/home", "https://music.apple.com.example.org/",
            "https://music.apple.com@example.org/", "https://other@music.apple.com/",
            "https://music.apple.com:444/", "https://account.apple.com/", "file:///music.apple.com" })
            Check(!MusicSurface.IsMusic(url), "reject non-player origin");

        var assembly = typeof(ApplePlayer).Assembly;
        foreach (var name in new[] { "Library", "MusicKit", "Transport", "Favorites" })
        {
            using var stream = assembly.GetManifestResourceStream($"GirlieMusic.src.Apple.{name}.js");
            Check(stream is { Length: > 0 }, "embedded " + name);
        }
        PlayerFlow().GetAwaiter().GetResult();
        LibraryFlow().GetAwaiter().GetResult();
        VideoFlow().GetAwaiter().GetResult();
    }

    private static void ProfileDefaults()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "user.js");
            MusicSurface.InitializeProfile(folder.FullName);
            string defaults = File.ReadAllText(path);
            int start = defaults.IndexOf("user_pref(\"dom.ipc.processPrelaunch.enabled\"", StringComparison.Ordinal);
            Check(start > 0 && defaults.Contains("media.eme.enabled"), "lean defaults preserve protected media");
            File.WriteAllText(path, defaults[..start].TrimEnd());
            MusicSurface.InitializeProfile(folder.FullName);
            Check(File.ReadAllText(path) == defaults, "update only an unmodified legacy player profile");
            File.WriteAllText(path, "// custom");
            MusicSurface.InitializeProfile(folder.FullName);
            Check(File.ReadAllText(path) == "// custom", "preserve a custom Firefox configuration");
        }
        finally { folder.Delete(true); }
    }

    // Test only the managed orchestration here. The Node tests run the actual
    // scripts against simulated page controls, media elements and MusicKit.
    private sealed class Page : IMusicSurface
    {
        public bool IsOpen { get; private set; }
        public bool Interactive { get; private set; }
        public readonly List<bool> Modes = [];
        public bool Authorized, Dialog, Playing, Visible;
        public int StationStops;
        public JsonObject? RadioSong;
        public bool VideoLoaded, VideoPlaying;
        public double VideoPosition, VideoLevel;
        public int Starts, SignIns;
        public string LastLibrary = "";
        public Task<JsonNode?>? NextLibrary;
        public readonly List<string> Pages = [];
        public event Action? DocumentChanged;

        public void Disconnect()
        {
            Playing = VideoPlaying = VideoLoaded = IsOpen = Visible = false;
            DocumentChanged?.Invoke();
        }

        public Task Navigate(string url, bool interactive)
        {
            Pages.Add(url);
            Modes.Add(interactive);
            Interactive = interactive;
            Visible = Dialog = false;
            Playing = VideoLoaded = VideoPlaying = false;
            IsOpen = true;
            DocumentChanged?.Invoke();
            return Task.CompletedTask;
        }

        public Task<JsonNode?> Evaluate(string script, bool isolated)
        {
            if (script.StartsWith("// SPDX"))
            {
                if (script.Contains("girlieLibraryRequest"))
                {
                    Check(!isolated, "library uses the MusicKit context");
                    LastLibrary = script;
                    var reply = NextLibrary;
                    NextLibrary = null;
                    return reply ?? Value(new JsonObject { ["songs"] = new JsonArray(), ["more"] = false });
                }
                return Value(true);
            }
            if (isolated && script.StartsWith("globalThis.girlie?.read("))
            {
                if (script.EndsWith(",true)")) { SignIns++; Dialog = true; }
                return Value(new JsonObject
                {
                    ["status"] = Authorized ? "account" : Dialog ? "dialog" : "guest",
                    ["playing"] = Playing,
                    ["title"] = Playing ? "Demo" : "",
                    ["duration"] = Playing ? 211d : 0d,
                    ["position"] = Playing ? 102d : 0d,
                    ["protectedAudio"] = Playing && Authorized
                });
            }
            if (!isolated && script.StartsWith("globalThis.girlieKit?.read("))
            {
                var args = JsonNode.Parse("[" + script.Split('(')[1][..^1] + "]")!.AsArray();
                var phase = "idle";
                if (args.Count == 6)
                {
                    Check((string?)args[1] == "" && (bool?)args[2] == false && (string?)args[3] == "",
                        "video requests exclude song, previews and station");
                    VideoLevel = (double)args[5]!;
                    if ((string?)args[4] == "456")
                    {
                        if (!Authorized) phase = "guest";
                        else if (!Pages.Last().EndsWith("/us/home")) phase = "storefront";
                        else
                        {
                            phase = "started";
                            VideoLoaded = VideoPlaying = Playing = true;
                        }
                    }
                }
                if (args.Count == 4 && (string?)args[3] is "ra.123" or "ra.456")
                {
                    phase = "started";
                    Playing = true;
                }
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
                    ["catalogId"] = VideoLoaded ? "456" : Playing ? "123" : "",
                    ["radioSong"] = Playing ? RadioSong?.DeepClone() : null,
                    ["video"] = VideoLoaded ? new JsonObject
                    {
                        ["playing"] = VideoPlaying, ["protectedAudio"] = Authorized,
                        ["title"] = "Film", ["duration"] = 273d, ["position"] = VideoPosition,
                        ["videoWidth"] = 1280, ["videoHeight"] = 720
                    } : null,
                    ["storefront"] = "us"
                });
            }
            if (!isolated && VideoLoaded && script.StartsWith("globalThis.girlieKit?.videoControl("))
            {
                var args = JsonNode.Parse("[" + script.Split('(')[1][..^1].Replace('\'', '"') + "]")!.AsArray();
                switch ((string?)args[0])
                {
                    case "pause": VideoPlaying = false; break;
                    case "toggle": VideoPlaying = !VideoPlaying; break;
                    case "seek": VideoPosition = (double)args[1]!; break;
                    default: return Value(false);
                }
                return Value(true);
            }
            if (!isolated && script == "globalThis.girlieKit?.stopStation()")
            {
                StationStops++;
                Playing = false;
                return Value(true);
            }
            if (isolated && script.StartsWith("globalThis.girlie?.control('pause'"))
            {
                Playing = false;
                return Value(true);
            }
            return Value(null);
        }
        private static Task<JsonNode?> Value(JsonNode? result) => Task.FromResult(result);
        public Task Show() { Check(Interactive, "only bring explicit windows forward"); Visible = true; return Task.CompletedTask; }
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
        await player.PlayTrack(CatalogLink.Track("123", []));
        await login.Task.WaitAsync(timeout);
        Check(page.Starts == 0 && !page.Visible && !player.Playing, "guest cannot fall back to a preview");
        await player.SignIn();
        await dialog.Task.WaitAsync(timeout);
        Check(page.SignIns == 1 && page.Visible && page.Modes.SequenceEqual([false, true]),
            "request sign-in once from the player");
        page.Authorized = true;
        await started.Task.WaitAsync(timeout);
        Check(player.Authorized && player.ProtectedAudio && player.Duration == 211 && page.Starts == 1 &&
              page.Modes.SequenceEqual([false, true, false, false]) &&
              page.Pages.Last() == "https://music.apple.com/us/home" && player.Market == "th",
            "resume the original song on the subscription storefront and preserve chart region");
        Check((string?)player.Track["title"] == "Demo" && (string?)player.Track["id"] == "123" &&
              (string?)player.Track["url"] == "https://music.apple.com/song/123", "metadata after playing a song link");
        await player.Pause();
        Check(!player.Playing && !page.Visible && !page.Playing, "pause and hide");
        await player.Library(0);
        var result = await songs.Task.WaitAsync(timeout);
        Check(result["songs"] is JsonArray && issues.Count == 0, "authorized library request");

        Check(page.LastLibrary.EndsWith("(0,false,\"songs\",\"\")"), "default library scope");
        songs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await player.Library(50, true, "albums");
        await songs.Task.WaitAsync(timeout);
        Check(page.LastLibrary.EndsWith("(50,true,\"albums\",\"\")"), "paged favorite albums");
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
        Check(!page.Interactive && !page.Visible, "reconnect without raising a window");
        await player.Browse("https://music.apple.com/th/radio");
        Check(page.Interactive && page.Visible, "explicit radio window");
        await player.PlayTrack(new() { ["id"] = "123" });
        Check(!page.Interactive && !page.Visible, "return to background for a catalog song");
        await player.Pause();
        var live = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.Changed += () => { if (player.Playing && player.IsStation) live.TrySetResult(); };
        page.RadioSong = new() { ["id"] = "321", ["title"] = "Opening", ["artist"] = "First artist" };
        await player.PlayStation(new() { ["id"] = "ra.123", ["title"] = "Station" });
        await live.Task.WaitAsync(timeout);
        Check(!page.Interactive && player.Duration == 0 && player.Track["id"] == null &&
            (string?)player.Track["title"] == "Station", "radio remains live across a song update");
        var first = player.RadioSong!;
        Check(FavoriteSongs.Eligible(first) && !FavoriteSongs.Eligible(player.Track),
            "the song alone can be saved to favorites");
        live = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RadioSong = new() { ["title"] = "Interlude", ["artist"] = "Radio host" };
        await live.Task.WaitAsync(timeout);
        Check((string?)player.RadioSong?["title"] == "Interlude" && !FavoriteSongs.Eligible(player.RadioSong!) &&
            (string?)first["id"] == "321", "an unidentified segment cannot reuse the previous heart");
        live = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RadioSong = new() { ["id"] = "654", ["title"] = "Next", ["artist"] = "Second artist" };
        await live.Task.WaitAsync(timeout);
        Check((string?)player.RadioSong?["id"] == "654" && player.Duration == 0 && player.Position == 0,
            "a new song updates without changing the live timeline");
        await player.Pause();
        Check(!player.Playing && player.IsStation && !page.Playing && page.StationStops == 1 && player.RadioSong == null,
            "radio pause stops the live stream and keeps the station selected");
        live = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await player.Toggle();
        await live.Task.WaitAsync(timeout);
        Check((string?)player.Track["stationId"] == "ra.123" && player.Duration == 0,
            "resuming retunes the same station");
        live = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RadioSong = null;
        await player.PlayStation(new() { ["id"] = "ra.456", ["title"] = "Another station" });
        await live.Task.WaitAsync(timeout);
        Check((string?)player.Track["stationId"] == "ra.456" && !page.Interactive && player.RadioSong == null,
            "switch live stations without opening a window");
        await player.Stop();
        Check(!player.IsStation && !page.Playing && page.StationStops == 2, "radio stop");
    }

    private static async Task LibraryFlow()
    {
        var timeout = TimeSpan.FromSeconds(5);
        var page = new Page { Authorized = true };
        await using var player = new ApplePlayer(page) { Market = "us" };
        var signedIn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var playing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.Changed += () =>
        {
            if (player.Authorized) signedIn.TrySetResult();
            if (player.Playing) playing.TrySetResult();
        };
        var replies = new List<JsonObject>();
        player.LibraryResult += replies.Add;
        await player.EnsurePlayer();
        await signedIn.Task.WaitAsync(timeout);

        var delayed = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.NextLibrary = delayed.Task;
        var old = player.Library(0);
        await player.PlayTrack(new() { ["id"] = "123" });
        await playing.Task.WaitAsync(timeout);
        Check(!old.IsCompleted && replies.Count == 0, "playback starts during a pending library request");
        await player.Library(50, true, "albums").WaitAsync(timeout);
        delayed.SetResult(new JsonObject { ["error"] = "stale" });
        await old.WaitAsync(timeout);
        Check(replies.Count == 1 && replies[0]["songs"] is JsonArray, "only the latest collection is published");

        page.NextLibrary = Task.FromException<JsonNode?>(new TimeoutException("private transport detail"));
        await player.Library(0);
        Check(replies.Count == 2 && (string?)replies[1]["error"] is { Length: > 0 } error &&
            !error.Contains("private"), "transport timeout returns a safe error");
        await player.Library(0);
        Check(replies.Count == 3 && replies[2]["songs"] is JsonArray, "retry after timeout");

        var cancelled = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.LibraryResult += result => cancelled.TrySetResult(result);
        delayed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.NextLibrary = delayed.Task;
        var pending = player.Library(0);
        page.Authorized = false;
        await player.Pause();
        var response = await cancelled.Task.WaitAsync(timeout);
        Check(!player.Authorized && response["error"] != null, "sign-out invalidates a pending library request");
        delayed.SetResult(new JsonObject { ["songs"] = new JsonArray() });
        await pending.WaitAsync(timeout);
        Check(replies.Count == 4, "late data from a signed-out session is discarded");
    }

    private static async Task VideoFlow()
    {
        var page = new Page();
        await using var player = new ApplePlayer(page) { Market = "th", AllowPreviews = true, Volume = 0 };
        var login = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.LoginRequired += () => login.TrySetResult();
        var timeout = TimeSpan.FromSeconds(7);
        async Task Until(Func<bool> ready)
        {
            using var cts = new CancellationTokenSource(timeout);
            while (!ready()) await Task.Delay(20, cts.Token);
        }
        await player.PlayTrack(CatalogLink.Video("456", "th", []));
        await login.Task.WaitAsync(timeout);
        Check(page.Visible && !page.VideoLoaded && !player.Preview, "no guest video previews");
        await player.SignIn();
        await Until(() => page.Dialog);
        page.Authorized = true;
        await Until(() => player.Playing);
        Check(player.IsVideo && player.ProtectedAudio && player.Duration == 273 && page.VideoLevel == 0 &&
            page.Visible && page.Modes.SequenceEqual([true, true]) && page.Pages.Last().EndsWith("/us/home"),
            "video remains visible across sign-in and storefront switch");
        Check(player.VideoWidth == 1280 && player.VideoHeight == 720 && (string?)player.Track["title"] == "Film" &&
            (string?)player.Track["id"] == "456" && (string?)player.Track["url"] == "https://music.apple.com/th/music-video/456",
            "video link metadata, dimensions and identity survive decoy audio");
        await player.Pause();
        Check(!page.VideoPlaying && page.Playing, "pause affects video only");
        player.Volume = 0.25;
        await player.Seek(88);
        await Until(() => player.Position == 88 && page.VideoLevel == 0.25);
        await player.Toggle();
        await Until(() => player.Playing);
        Check(page.VideoPlaying, "toggle resumes video");
        page.Disconnect();
        await Until(() => player.SessionError.Length != 0);
        Check(player.IsVideo && !player.Playing && player.Duration == 0 && player.VideoWidth == 0,
            "closing the video window preserves the selection only");
        await player.Toggle();
        await Until(() => player.Playing);
        Check(page.Visible && page.VideoPlaying && player.IsVideo && player.Duration == 273 &&
            (string?)player.Track["id"] == "456", "Play reopens the same video after closing the window");
        await player.PlayTrack(CatalogLink.Track("123", []));
        await Until(() => player.Playing);
        Check(!player.IsVideo && !page.Visible && !page.Interactive && player.Duration == 211 &&
            player.VideoWidth == 0 && player.VideoHeight == 0, "a song returns to the windowless player");
        player.Market = "us";
        await player.PlayTrack(CatalogLink.Video("456", "us", []));
        await Until(() => player.Playing);
        await player.Stop();
        Check(!player.IsVideo && !page.Visible && !page.Interactive && !player.Playing &&
            player.Track.Count == 0, "stopping to use a separate player closes the video window");
        await player.PlayTrack(CatalogLink.Video("456", "us", []));
        await Until(() => player.Playing);
        int navigations = page.Modes.Count;
        await player.Browse("https://music.apple.com/us/radio");
        Check(page.Visible && page.Interactive && !player.IsVideo && page.Modes.Count == navigations + 1,
            "explicit browsing reuses the video window without a background restart");
    }
}
