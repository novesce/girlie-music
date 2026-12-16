// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal interface IMusicSurface : IAsyncDisposable
{
    bool IsOpen { get; }
    bool Interactive { get; }
    event Action? DocumentChanged;
    Task Navigate(string url, bool interactive);
    Task<JsonNode?> Evaluate(string script, bool isolated = false);
    Task Show();
}

// All state below belongs to the desktop UI thread. The guest player's sign-in
// form, session and protected audio stay inside Apple's page in MusicSurface.
internal sealed class ApplePlayer : IAsyncDisposable
{
    private static readonly string Kit = Script("MusicKit");
    private static readonly string Transport = Script("Transport");
    private static readonly string LibraryScript = Script("Library");
    private static readonly string FavoriteScript = Script("Favorites");
    private static string Script(string name)
    {
        var type = typeof(ApplePlayer);
        using var input = type.Assembly.GetManifestResourceStream($"{type.Namespace}.src.Apple.{name}.js")
            ?? throw new InvalidOperationException("Missing Apple Music player resource.");
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    private readonly IMusicSurface surface;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly SemaphoreSlim navigation = new(1);
    private SynchronizationContext? ui;
    private Task? poller;
    private bool active, navigating, attached, checkedSession, requestedLogin, loginWindow;
    private bool pending, resumeAfterLogin, changedStore, fetching, startingLibrary;
    private int document, serial, librarySerial;
    private long checkBy, loginBy, playBy, fetchBy, grace, lastRead;
    private double volume = 0.7;
    private static long Now => Environment.TickCount64;

    public string Market { get; set; } = "th";
    public bool AllowPreviews { get; set; }
    public bool Authorized { get; private set; }
    public bool SigningIn => !Authorized && (requestedLogin || AccountStatus == "dialog");
    public bool Checking => active && (!checkedSession || Now < grace) && !Authorized;
    public bool Loading => pending;
    public bool Playing { get; private set; }
    public bool Preview { get; private set; }
    public bool ProtectedAudio { get; private set; }
    public double Position { get; private set; }
    public double Duration { get; private set; }
    public string AccountStatus { get; private set; } = "unknown";
    public string SessionError { get; private set; } = "";
    public JsonObject Track { get; private set; } = new();
    // Track remains the live station for transport and queue operations.
    // Replace the song as a unit so an in-flight favorite keeps its target.
    public JsonObject? RadioSong { get; private set; }
    public bool IsStation => Track["stationId"] != null;
    public bool IsVideo => Text(Track["kind"]) == "music-video";
    public int VideoWidth { get; private set; }
    public int VideoHeight { get; private set; }
    public double Volume
    {
        get => volume;
        set
        {
            double next = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            if (volume == next) return;
            volume = next;
            Wake();
        }
    }

    public event Action? Changed, Finished, LoginRequired;
    public event Action<string>? Issue;
    public event Action<JsonObject>? LibraryResult;

    public ApplePlayer() : this(new MusicSurface()) { }
    internal ApplePlayer(IMusicSurface surface)
    {
        this.surface = surface;
        surface.DocumentChanged += DocumentChanged;
    }
    private static bool Country(string value) => value.Length == 2 && value.All(char.IsAsciiLetterLower);
    private string Home => $"https://music.apple.com/{(Country(Market) ? Market : "us")}/home";
    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    private static string Number(double d) => d.ToString("R", CultureInfo.InvariantCulture);
    private static string Bool(bool b) => b ? "true" : "false";

    // Polling the browser must not re-render the deck, publish presence or
    // notify desktop media controls when the user has paused the player.
    private readonly record struct Snapshot(JsonObject Track, JsonObject? RadioSong, double Position, double Duration, bool Playing,
        bool Preview, bool Protected, bool Loading, bool Checking, bool Authorized, bool SigningIn,
        string AccountStatus, string SessionError, int VideoWidth, int VideoHeight);
    private Snapshot previous;
    private void Publish()
    {
        if (!Playing || !IsStation || !Authorized) RadioSong = null;
        var next = new Snapshot(Track, RadioSong, Position, Duration, Playing, Preview, ProtectedAudio, Loading,
            Checking, Authorized, SigningIn, AccountStatus, SessionError, VideoWidth, VideoHeight);
        if (next == previous || lifetime.IsCancellationRequested) return;
        previous = next;
        Changed?.Invoke();
    }

    private void Wake()
    {
        if (active && wake.CurrentCount == 0) wake.Release();
    }

    private void DocumentChanged()
    {
        if (ui != null && ui != SynchronizationContext.Current)
            ui.Post(_ => ResetDocument(), null);
        else ResetDocument();
    }

    private void ResetDocument()
    {
        if (!active || lifetime.IsCancellationRequested) return;
        document++;
        attached = checkedSession = Playing = Preview = ProtectedAudio = false;
        RadioSong = null;
        VideoWidth = VideoHeight = 0;
        AccountStatus = "unknown";
        lastRead = Now;
        checkBy = lastRead + 30000;
        grace = 0;
        CancelLibrary();
        Wake();
    }

    private async Task Open(string url, bool ensure = false, bool? interactive = null)
    {
        ui ??= SynchronizationContext.Current;
        await navigation.WaitAsync();
        try
        {
            if (lifetime.IsCancellationRequested) return;
            if (ensure && active && surface.IsOpen &&
                (interactive == null || interactive == surface.Interactive)) return;
            navigating = active = true;
            Authorized = false;
            Duration = Position = 0;
            SessionError = "";
            ResetDocument();
            Publish();
            try
            {
                await surface.Navigate(url, interactive == true).WaitAsync(TimeSpan.FromSeconds(35), lifetime.Token);
                poller ??= Poll();
            }
            catch (Exception)
            {
                if (!lifetime.IsCancellationRequested)
                    Fail("Apple Music couldn’t open. Check your connection and Firefox installation, then retry.");
            }
        }
        finally
        {
            navigating = false;
            navigation.Release();
            Wake();
        }
    }

    public Task EnsurePlayer() => Open(Home, ensure: true);
    public async Task Browse(string url)
    {
        if (!MusicSurface.IsMusic(url))
        {
            Issue?.Invoke("Choose a secure music.apple.com link.");
            return;
        }
        await Stop(closeVideo: false);
        loginWindow = requestedLogin = false;
        await Open(url, interactive: true);
        if (active) await FocusWindow();
    }

    public async Task SignIn()
    {
        if (Authorized) return;
        loginWindow = true;
        await Open(Home, ensure: true, interactive: true);
        if (!active || !loginWindow || !surface.Interactive) return;
        requestedLogin = true;
        loginBy = Now + 30000;
        Publish();
        await FocusWindow();
        Wake();
    }

    public async Task Show()
    {
        if (!surface.Interactive) await Stop();
        await Open(Home, ensure: true, interactive: true);
        if (active) await FocusWindow();
    }
    private async Task FocusWindow()
    {
        try { await surface.Show(); }
        catch (Exception) { Fail("Couldn’t show the Apple Music window. Try again."); }
    }

    private static bool CatalogNumber(string id) =>
        id.Length is >= 1 and <= 20 && id[0] != '0' && id.All(char.IsAsciiDigit);

    public Task PlayTrack(JsonObject song)
    {
        if (!CatalogNumber(song["id"]?.ToString() ?? "") || song["stationId"] != null)
        {
            Issue?.Invoke("Choose a song from Apple Music with a catalog ID.");
            return Task.CompletedTask;
        }
        return Play(song);
    }

    public Task PlayStation(JsonObject station)
    {
        var id = Text(station["id"]);
        if (!id.StartsWith("ra.", StringComparison.Ordinal) || !CatalogNumber(id[3..]))
        {
            Issue?.Invoke("Choose a live station from Apple Music Radio.");
            return Task.CompletedTask;
        }
        // Keep the station distinct from the catalog songs airing on it.
        return Play(new()
        {
            ["stationId"] = id,
            ["title"] = Text(station["title"]),
            ["artist"] = Text(station["artist"]),
            ["artwork"] = Text(station["artwork"]),
            ["url"] = Text(station["url"])
        });
    }

    private async Task Play(JsonObject selection)
    {
        serial++;
        loginWindow = requestedLogin = false;
        changedStore = resumeAfterLogin = Playing = Preview = ProtectedAudio = false;
        Position = Duration = 0;
        VideoWidth = VideoHeight = 0;
        Track = selection;
        pending = true;
        playBy = Now + 30000;
        Publish();
        await Open(Home, ensure: true, interactive: IsVideo);
        if (active && IsVideo && surface.Interactive) await FocusWindow();
        Wake();
    }

    public async Task<Dictionary<string, bool>> FavoriteFlags(string[] ids, bool? desired = null)
    {
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (!Authorized || !attached || ids.Length is 0 or > 50 || !ids.All(CatalogNumber) ||
            (desired.HasValue && ids.Length != 1)) return flags;
        var before = document;
        try
        {
            var response = await surface.Evaluate(FavoriteScript + "(" + JsonSerializer.Serialize(ids) +
                "," + JsonSerializer.Serialize(desired) + ")");
            if (response is not JsonObject result || before != document || !Authorized || lifetime.IsCancellationRequested)
                return flags;
            foreach (var id in ids)
                if (result[id] is JsonValue value && value.TryGetValue<bool>(out var state) &&
                    (!desired.HasValue || state == desired)) flags[id] = state;
        }
        catch (Exception) { /* Never infer a negative favorite from a failed read. */ }
        return flags;
    }

    public async Task Library(int offset, bool favorites = false, string category = "songs", string id = "")
    {
        if (!Authorized || !attached || offset < 0)
        {
            LibraryResult?.Invoke(new() { ["error"] = "Sign in to load your Apple Music songs." });
            return;
        }
        int request = ++librarySerial;
        startingLibrary = true;
        fetching = false;
        try
        {
            var ok = await surface.Evaluate(LibraryScript + "(" + offset.ToString(CultureInfo.InvariantCulture) +
                "," + Bool(favorites) + "," + JsonSerializer.Serialize(category) + "," + JsonSerializer.Serialize(id) + ")");
            if (request != librarySerial) return;
            if ((bool?)ok == true && Authorized && attached)
            {
                startingLibrary = false;
                fetching = true;
                fetchBy = Now + 18000;
                Wake();
                return;
            }
        }
        catch (Exception) { }
        if (request == librarySerial) CancelLibrary();
    }
    private void CancelLibrary()
    {
        librarySerial++;
        if (!fetching && !startingLibrary) return;
        fetching = startingLibrary = false;
        LibraryResult?.Invoke(new() { ["error"] = "Couldn’t load Apple Music songs. Try again." });
    }

    private async Task Control(string command, double value = 0)
    {
        if (!attached || lifetime.IsCancellationRequested) return;
        try
        {
            var ok = IsVideo
                ? await surface.Evaluate($"globalThis.girlieKit?.videoControl('{command}',{Number(value)})")
                : await surface.Evaluate($"globalThis.girlie?.control('{command}',{Number(value)},{Number(Duration)})", true);
            if ((bool?)ok != true && command != "pause") Issue?.Invoke("Apple Music is not ready. Choose a song first.");
        }
        catch (Exception) { if (command != "pause") Issue?.Invoke("Apple Music is unavailable. Try again."); }
        Wake();
    }

    public Task Pause() => Pause(++serial);

    private async Task Pause(int selection)
    {
        bool cancel = pending;
        pending = resumeAfterLogin = false;
        if (cancel && attached)
        {
            try { await surface.Evaluate("globalThis.girlieKit?.cancel()"); }
            catch (Exception) { }
        }
        bool stopped = false;
        if (selection == serial && IsStation && attached)
        {
            try { stopped = (bool?)await surface.Evaluate("globalThis.girlieKit?.stopStation()") == true; }
            catch (Exception) { /* Fall back to the media element. */ }
        }
        if (!stopped && selection == serial) await Control("pause");
        if (selection != serial) return;
        Playing = false;
        Publish();
    }
    public Task Stop() => Stop(closeVideo: true);

    private async Task Stop(bool closeVideo)
    {
        bool hide = closeVideo && IsVideo && (navigating || (surface.Interactive && surface.IsOpen));
        int stopping = ++serial;
        await Pause(stopping);
        if (pending || stopping != serial) return;
        Track = new();
        Duration = Position = 0;
        VideoWidth = VideoHeight = 0;
        Preview = ProtectedAudio = false;
        Publish();
        // A switch to a local or external player should not leave a video
        // window behind. Explicit browsing reuses the visible window instead.
        if (hide && stopping == serial)
        {
            loginWindow = requestedLogin = false;
            await Open(Home, ensure: true, interactive: false);
        }
    }
    public Task Toggle() => pending || (Playing && surface.IsOpen) ? Pause() :
        IsStation ? Play(Track) :
        attached && surface.IsOpen && Duration > 0 && (!Preview || (AllowPreviews && !IsVideo))
            ? Control("toggle") : PlayTrack(Track);
    public Task Next() => IsStation || IsVideo ? Task.CompletedTask : Control("next");
    public Task Previous() => IsStation || IsVideo ? Task.CompletedTask : Control("previous");
    public Task Seek(double seconds) => !IsStation && double.IsFinite(seconds) ? Control("seek", Math.Max(0, seconds)) : Task.CompletedTask;

    private void Fail(string message)
    {
        if (lifetime.IsCancellationRequested) return;
        serial++;
        document++;
        active = attached = loginWindow = requestedLogin = pending = resumeAfterLogin = Playing = Authorized = false;
        Position = Duration = 0;
        VideoWidth = VideoHeight = 0;
        ProtectedAudio = Preview = false;
        AccountStatus = "unknown";
        SessionError = message;
        CancelLibrary();
        Publish();
        Issue?.Invoke(message);
    }

    private async Task Poll()
    {
        var token = lifetime.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (active && !navigating)
                {
                    if (!surface.IsOpen) Fail(IsVideo ? "The video window closed. Press Play to reopen it."
                        : "The Apple Music player closed. Open Apple Library to reconnect.");
                    else if ((!checkedSession && Now >= checkBy) || Now - lastRead > 30000)
                        Fail("Apple Music took too long to respond. Check the connection and retry.");
                    else
                    {
                        if (requestedLogin && Now >= loginBy)
                        {
                            requestedLogin = false;
                            Issue?.Invoke("Use Sign In on Apple’s page or retry sign-in.");
                        }
                        if (pending && Now >= playBy)
                        {
                            await Pause();
                            Issue?.Invoke("Apple Music didn’t start. Check your connection or sign in again.");
                        }
                        if (fetching && Now >= fetchBy) CancelLibrary();
                        try { await ReadPlayer(); }
                        // Navigating or refreshing a player replaces the document and
                        // both script contexts. Wait for the next document to settle.
                        catch (Exception) { attached = false; }
                    }
                }
                // React promptly at a song boundary. Keep idle and normal
                // playback inexpensive, including long network stalls.
                var delay = !active ? Timeout.Infinite :
                    pending && Authorized && Now < playBy - 28500 ? 60 :
                    Playing && !IsStation && Duration > 0 && Duration - Position is >= 0 and < 1.2 ? 80 :
                    Checking || pending || requestedLogin || fetching ? 300 : Playing || SigningIn ? 500 : 1500;
                await wake.WaitAsync(delay, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task ReadPlayer()
    {
        int doc = document, selection = serial;
        bool Stale() => doc != document || selection != serial || lifetime.IsCancellationRequested;
        if (!attached)
        {
            if ((bool?)await surface.Evaluate(Kit) != true || Stale()) return;
            if ((bool?)await surface.Evaluate(Transport, true) != true || Stale()) return;
            attached = true;
        }

        bool click = requestedLogin && !Authorized && !Checking;
        var info = await surface.Evaluate($"globalThis.girlie?.read({Number(volume)},{Bool(click)})", true);
        if (Stale()) return;
        if (info is not JsonObject media) { attached = false; return; }
        AccountStatus = Text(media["status"]);
        if (AccountStatus == "dialog") requestedLogin = false;
        bool previews = AllowPreviews && !IsStation && !IsVideo;
        bool ready = Authorized || previews || (!Checking && AccountStatus == "guest");
        bool queue = pending && !SigningIn && ready;
        var id = queue ? Track["id"]?.ToString() ?? "" : "";
        var args = IsVideo
            ? $"\"\",false,\"\",{JsonSerializer.Serialize(id)},{Number(volume)}"
            : $"{JsonSerializer.Serialize(id)},{Bool(previews)}" +
                (queue && IsStation ? "," + JsonSerializer.Serialize(Text(Track["stationId"])) : "");
        var kit = await surface.Evaluate($"globalThis.girlieKit?.read({selection},{args})");
        if (Stale() || kit is not JsonObject status) return;
        lastRead = Now;
        Authorized = (bool?)status["authorized"] == true;
        // A restored player can briefly report guest status. Avoid opening
        // a second sign-in sheet or trying a sample during that interval.
        if (!checkedSession && !Authorized) grace = Now + 1800;
        checkedSession = true;
        if (Authorized)
        {
            requestedLogin = false;
            grace = 0;
            // An explicit video request keeps the visible player after sign-in.
            // Library access and audio-only playback return to the background.
            if (loginWindow && surface.Interactive)
            {
                loginWindow = false;
                if (!IsVideo || !resumeAfterLogin)
                {
                    await Open(Home, interactive: false);
                    return;
                }
            }
            if (resumeAfterLogin)
            {
                resumeAfterLogin = false;
                pending = true;
                serial++;
                playBy = Now + 30000;
                Wake();
            }
        }
        if (fetching)
        {
            if (!Authorized) CancelLibrary();
            else
            {
                var request = librarySerial;
                var response = await surface.Evaluate("globalThis.girlieLibrary");
                if (Stale()) return;
                if (request == librarySerial && response is JsonObject result)
                {
                    fetching = false;
                    LibraryResult?.Invoke(result);
                }
            }
        }

        // Ignore unrelated audio and animation elements on the Apple page.
        if (IsVideo) media = status["video"] as JsonObject ?? new();
        else if (!IsStation && Authorized && (bool?)media["protectedAudio"] == true &&
                 (double?)media["duration"] == 0 && (double?)status["songDuration"] is > 0 and var length)
            media["duration"] = length;
        if (pending)
        {
            Publish();
            if (Stale()) return;
            var phase = (int?)status["serial"] == selection ? Text(status["phase"]) : "";
            if (!Authorized && (phase == "guest" || SigningIn))
            {
                pending = false;
                resumeAfterLogin = true;
                Publish();
                LoginRequired?.Invoke();
                return;
            }
            if (phase == "storefront")
            {
                var store = Text(status["storefront"]);
                if (changedStore || !Country(store))
                {
                    pending = false;
                    Publish();
                    Issue?.Invoke("Couldn’t open your subscription’s storefront. Try again.");
                    return;
                }
                changedStore = true;
                playBy = Now + 30000;
                await Open($"https://music.apple.com/{store}/home", interactive: IsVideo);
                if (active && IsVideo && surface.Interactive) await FocusWindow();
                return;
            }
            if (phase is "failed" or "storeError")
            {
                pending = false;
                Publish();
                Issue?.Invoke(phase == "storeError" ? "Couldn’t check your Apple Music storefront. Try again."
                    : IsStation ? "Apple Music couldn’t start this station. Try another station or check your region."
                    : IsVideo ? "Apple Music couldn’t start this video. Check your subscription and storefront."
                    : "Apple Music couldn’t start this song. Check your subscription and storefront.");
                return;
            }
            if (phase != "started" || (bool?)media["playing"] != true) return;
            pending = false;
            media["ended"] = false;
        }
        if (resumeAfterLogin) { Publish(); return; }
        var song = IsStation && (int?)status["serial"] == selection ? status["radioSong"] as JsonObject : null;
        await ApplyMedia(media, Text(status["catalogId"]), song);
    }

    private async Task ApplyMedia(JsonObject media, string catalogId, JsonObject? radioSong)
    {
        if (Track.Count == 0 && !Playing && (bool?)media["playing"] != true)
        {
            Publish();
            return;
        }
        ProtectedAudio = (bool?)media["protectedAudio"] == true;
        Playing = (bool?)media["playing"] == true;
        // Live audio may expose a sequence of finite media elements. Their
        // durations, titles and end events never advance the desktop queue.
        if (IsStation)
        {
            if (!JsonNode.DeepEquals(RadioSong, radioSong)) RadioSong = radioSong;
            Publish();
            if ((bool?)media["blocked"] == true) Issue?.Invoke("Press Play again to continue.");
            return;
        }
        Preview = !ProtectedAudio && (bool?)media["preview"] == true;
        Position = (double?)media["position"] ?? 0;
        Duration = (double?)media["duration"] ?? 0;
        VideoWidth = IsVideo ? (int?)media["videoWidth"] ?? 0 : 0;
        VideoHeight = IsVideo ? (int?)media["videoHeight"] ?? 0 : 0;
        if (Playing && Preview && (IsVideo || !AllowPreviews) && Track["id"] != null)
        {
            await Pause();
            Issue?.Invoke("Apple Music is offering a preview. Check your subscription or choose another track.");
            return;
        }
        var title = Text(media["title"]);
        bool selected = IsVideo || (catalogId.Length > 0 && catalogId == Track["id"]?.ToString());
        bool fill = (bool?)Track["pendingMetadata"] == true && (selected || catalogId.Length == 0);
        if (title.Length > 0 && (fill || (!selected && title != Text(Track["title"]))))
        {
            var art = Text(media["artwork"]);
            if (!Uri.TryCreate(art, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                !uri.Host.EndsWith(".mzstatic.com", StringComparison.OrdinalIgnoreCase)) art = "";
            bool video = IsVideo;
            Track = new()
            {
                ["id"] = fill ? Text(Track["id"]) : "",
                ["title"] = title,
                ["artist"] = Text(media["artist"]),
                ["album"] = Text(media["album"]),
                ["artwork"] = art,
                ["url"] = fill ? Text(Track["url"]) : Home,
                ["duration"] = Duration
            };
            if (video) Track["kind"] = "music-video";
        }
        Publish();
        if ((bool?)media["blocked"] == true) Issue?.Invoke("Press Play again to continue.");
        if ((bool?)media["ended"] == true && !SigningIn) Finished?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        surface.DocumentChanged -= DocumentChanged;
        lifetime.Cancel();
        await surface.DisposeAsync();
        if (poller != null) await poller;
        lifetime.Dispose();
    }
}
