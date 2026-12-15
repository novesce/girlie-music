// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace GirlieMusic;

internal sealed partial class MainWindow : Window
{
    private readonly Client client;
    private readonly DesktopMedia media;
    private readonly ApplePlayer apple = new();
    private readonly LocalPlayer local;
    private readonly JsonObject prefs = Settings.Read();
    private JsonObject db = new();
    private readonly Border frame = new(), body = new(), rail = new(), top = new(), content = new(), footer = new();
    private readonly LayoutTransformControl canvas = new();
    private readonly Bitmap logo;
    private Button account = null!;
    private TextBox search = null!;
    private string page = "Discover", query = "", libraryFilter = "", chartError = "", searchError = "", cloudError = "";
    private int playlistId, sortMode, offset;
    private bool closing, closed, mini, fetching, libraryMore, gettingCharts, searching, login, authorized;
    private List<JsonObject> charts = [], results = [];
    private readonly List<JsonObject> library = [];
    private readonly DispatcherTimer pulse = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private long sleepAt;
    private double scale => mini ? 1 : Math.Clamp(Num(prefs, "scalePercent", 100) / 100, .85, 1.25);
    private string Market => TextOf(prefs, "market", "th");
    private string Accent => Settings.Accent(TextOf(prefs, "accent"));
    private string KeyFor(string id) => TextOf(prefs["keys"], id, Shortcuts[id].Key);
    private static readonly Dictionary<string, string> Markets = new()
    {
        ["th"] = "Thailand",
        ["jp"] = "Japan",
        ["us"] = "United States",
        ["gb"] = "United Kingdom",
        ["kr"] = "South Korea",
        ["au"] = "Australia",
        ["de"] = "Germany",
        ["fr"] = "France",
        ["ca"] = "Canada",
        ["br"] = "Brazil",
        ["in"] = "India",
        ["tw"] = "Taiwan",
        ["sg"] = "Singapore",
        ["hk"] = "Hong Kong",
        ["id"] = "Indonesia",
        ["my"] = "Malaysia",
        ["ph"] = "Philippines",
        ["vn"] = "Vietnam",
        ["it"] = "Italy",
        ["es"] = "Spain",
        ["mx"] = "Mexico"
    };

    internal MainWindow(string[] args)
    {
        using var image = typeof(MainWindow).Assembly.GetManifestResourceStream("GirlieMusic.assets.girlie-music.png")!;
        logo = new Bitmap(image);
        base.Icon = new WindowIcon(logo);
        Title = "Girlie Music"; Width = 1240; Height = 860;
        Background = Ink("#110f16"); Foreground = Ink("#f8f4fb");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var shell = Line("Auto,*", rail, Rows("Auto,*", top, content));
        shell.ColumnSpacing = 0;
        foreach (var item in shell.Children) item.VerticalAlignment = VerticalAlignment.Stretch;
        body.Child = shell;
        frame.Child = Rows("*,Auto", body, footer);
        canvas.Child = new Grid { Children = { frame, overlay, banner } };
        Content = canvas;
        overlay.PointerPressed += (_, e) => { if (e.Source == overlay) CloseDialog(); };
        banner.PointerPressed += (_, _) => banner.IsVisible = false;
        fade.Tick += (_, _) => { fade.Stop(); banner.IsVisible = false; };
        client = new Client((topic, json, error) => Dispatcher.UIThread.Post(() =>
        {
            if (!closing) Reply(topic, JsonNode.Parse(json) as JsonObject ?? new(), error);
        }));
        local = new LocalPlayer(() => Dispatcher.UIThread.Post(() => { if (isLocal && !closing) Advance(false, true); }),
            message => Dispatcher.UIThread.Post(() => Toast(message)));
        media = new DesktopMedia((action, value) => Dispatcher.UIThread.Post(() => MediaCommand(action, value)));
        apple.Changed += PlayerChanged;
        apple.Issue += Toast;
        apple.LoginRequired += () =>
        {
            if (closing) return;
            Navigate("Apple Music");
            Toast("Sign in to Apple Music to continue this song.");
        };
        apple.Finished += () => { if (!isLocal) Advance(false, true); };
        apple.LibraryResult += result =>
        {
            fetching = false;
            if (!apple.Authorized) return;
            cloudError = TextOf(result, "error");
            if (result["songs"] is JsonArray songs)
            {
                if (offset == 0) library.Clear();
                library.AddRange(songs.OfType<JsonObject>()); offset += 50; libraryMore = Flag(result, "more");
            }
            if (page == "Apple Music") RefreshPage();
        };
        pulse.Tick += (_, _) =>
        {
            if (closing) return;
            long now = Environment.TickCount64;
            if (sleepAt > 0 && now >= sleepAt) { sleepAt = 0; Pause(); Toast("Sleep timer finished"); }
            if (isLocal) UpdatePlayback();
        };
        volume = Flag(prefs, "rememberVolume", true) ? Math.Clamp(Num(prefs, "level", 0.7), 0, 1) : .7;
        if (volume > 0) lastVolume = volume;
        ConfigurePlayer();
        bool offlineStart = args.Contains("--downloads"), signIn = args.Contains("--sign-in");
        page = offlineStart ? "Downloads" : signIn ? "Apple Music" : "Discover";
        if (offlineStart || signIn || args.Contains("--maximized")) WindowState = WindowState.Maximized;
        AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            Repaint();
            Send("library"); RefreshDownloads();
            ReloadSources();
            pulse.Start();
            if (offlineStart) return;
            FetchCharts();
            if (signIn) SignIn();
            else if (Flag(prefs, "restoreApple")) Run(apple.EnsurePlayer());
        };
        Closing += Shutdown;
    }

    private async void Shutdown(object? sender, WindowClosingEventArgs e)
    {
        if (closed) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        pulse.Stop(); fade.Stop(); sourceCts?.Cancel(); Hide();
        Settings.Write(prefs);
        media.Dispose();
        local.Dispose();
        try { await Task.WhenAll(apple.DisposeAsync().AsTask(), client.Close()).WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (Exception) { /* Exit even if an external process has stopped responding. */ }
        closed = true;
        Dispatcher.UIThread.Post(Close);
    }
    private async void Run(Task operation)
    {
        try { await operation; }
        catch (Exception) { if (!closing) Toast("Apple Music couldn’t complete that action. Try again."); }
    }
    private void ConfigurePlayer()
    {
        apple.Market = Market; apple.AllowPreviews = Flag(prefs, "allowPreviews");
        apple.Volume = local.Volume = volume;
    }
    private void SaveSettings()
    {
        if (!Settings.Write(prefs)) Toast("Couldn’t save preferences. Check your configuration folder.");
        ConfigurePlayer(); Report();
    }
    private void ApplySettings() { SaveSettings(); Repaint(); }
    private void ResetSettings()
    {
        var profiles = prefs["profiles"]?.DeepClone();
        var market = Market;
        bool restore = Flag(prefs, "restoreApple");
        var folder = (string?)prefs["folder"]; var manifest = TextOf(prefs, "manifest");
        prefs.Clear();
        foreach (var kv in Settings.Defaults()) prefs[kv.Key] = kv.Value?.DeepClone();
        prefs["profiles"] = profiles ?? new JsonArray(); prefs["market"] = market; prefs["restoreApple"] = restore;
        if (folder != null) prefs["folder"] = folder;
        prefs["manifest"] = manifest;
        volume = .7; shuffle = false; repeat = 0; ApplySettings();
    }
    private void Send(string topic, object? data = null)
    {
        if (!closing) client.Dispatch(topic, data == null ? "{}" : JsonSerializer.Serialize(data));
    }
    private void Reply(string topic, JsonObject data, string error)
    {
        if (PageReply(topic, data, error)) return;
        switch (topic)
        {
            case "charts":
                gettingCharts = false; chartError = error;
                if (error == "") charts = Items(data["tracks"]);
                if (Flag(data, "stale")) Toast("Offline · showing saved charts");
                if (page is "Discover" or "Top 50") RefreshPage();
                return;
            case "search":
                searching = false; searchError = error; results = Items(data["tracks"]);
                if (page == "Search") RefreshPage();
                return;
        }
        if (error != "") { Toast(error); return; }
        if (topic == "library")
        {
            db = data; Sidebar(); UpdateSongButtons();
            if (page is "Playlist" or "History" or "Favorites" or "Queue") RefreshPage();
        }
        if (topic == "playTrack")
        {
            ReleaseLocal(); recorded = ""; hasSession = true;
            Run(apple.PlayTrack(data));
        }
    }
    private void FetchCharts(bool refresh = false)
    {
        chartError = ""; gettingCharts = true;
        Send("charts", new { market = Market, refresh });
        if (page is "Discover" or "Top 50") RefreshPage();
    }
    private void Search(string text)
    {
        var input = text.Trim();
        switch (CatalogLink.Parse(input, out var id))
        {
            case CatalogTarget.Song:
                // A single-track selection leaves the explicit queue intact.
                PlayFrom([CatalogLink.Track(id, KnownSongs())], 0);
                search.Text = page == "Search" ? query : "";
                Focus();
                return;
            case CatalogTarget.InvalidSong:
                Toast("Check the Apple Music song link and try again.");
                return;
            case CatalogTarget.Browse:
                OpenApple(input);
                return;
        }
        query = input;
        if (query.Length == 0) { Navigate("Discover"); return; }
        searchError = ""; results = []; searching = true;
        Navigate("Search"); Send("search", new { market = Market, query });
    }
    private IEnumerable<JsonObject> KnownSongs()
    {
        yield return apple.Track;
        foreach (var song in library.Concat(results).Concat(charts)) yield return song;
        foreach (var key in new[] { "favorites", "queue", "history" })
            if (db[key] is JsonArray songs)
                foreach (var song in songs.OfType<JsonObject>()) yield return song;
        foreach (var playlist in Items(db["playlists"]))
            if (playlist["tracks"] is JsonArray tracks)
                foreach (var song in tracks.OfType<JsonObject>()) yield return song;
    }
    private void FetchLibrary(bool more = false)
    {
        if (fetching || !apple.Authorized) return;
        fetching = true; cloudError = "";
        if (!more) offset = 0;
        if (page == "Apple Music") RefreshPage();
        Run(apple.Library(offset));
    }
    private void SignIn()
    {
        if (apple.Authorized) { Navigate("Apple Music"); return; }
        login = true;
        Run(apple.SignIn());
        AccountUI();
    }
    private void OpenApple(string url)
    {
        if (!MusicSurface.IsMusic(url)) { Toast("Choose an Apple Music link."); return; }
        login = false;
        Stop();
        Run(apple.Browse(url));
    }
    private string accountState = "";
    private bool wasApplePlaying;
    private void PlayerChanged()
    {
        if (closing) return;
        // A new play event in the Apple window should take over from
        // offline playback. Ignore updates while pausing the previous song.
        if (isLocal && apple.Playing && !wasApplePlaying) ReleaseLocal();
        wasApplePlaying = apple.Playing;
        if (authorized != apple.Authorized)
        {
            authorized = apple.Authorized;
            if (authorized)
            {
                if (login) { login = false; Activate(); }
                prefs["restoreApple"] = true; Settings.Write(prefs);
                if (page == "Apple Music" && library.Count == 0) FetchLibrary();
            }
            else
            {
                library.Clear(); offset = 0; libraryMore = fetching = false; cloudError = "";
            }
        }
        if (apple.SessionError != "") login = false;
        AccountUI();
        UpdatePlayback();
    }
    private void AccountUI()
    {
        string state = $"{authorized}/{apple.SigningIn}/{apple.Checking}/{apple.SessionError}/{login}";
        if (accountState == state) return;
        accountState = state;
        if (account != null) UpdateAccount();
        if (page == "Apple Music") RefreshPage();
    }

    private void Navigate(string name)
    {
        if (mini) Mini();
        CloseDialog();
        if (page != name) { sortMode = 0; libraryFilter = ""; }
        page = name;
        if (page is "Top 50" or "Discover" && !gettingCharts && charts.Count == 0) FetchCharts();
        if (page == "Downloads") RefreshDownloads();
        if (page == "Apple Music")
        {
            if (!apple.Authorized) Run(apple.EnsurePlayer());
            else if (library.Count == 0) FetchLibrary();
        }
        if (page == "Radio") OpenApple($"https://music.apple.com/{Market}/radio");
        Sidebar(); RefreshPage(); Focus();
    }
    private void RefreshPage()
    {
        content.Child = page switch
        {
            "Downloads" => DownloadsPage(),
            "Preferences" => PreferencesPage(),
            "Apple Music" => CloudPage(),
            "Radio" => RadioPage(),
            _ => ExplorePage()
        };
    }
    private void Repaint()
    {
        MinWidth = mini ? 530 : Math.Round(980 * scale);
        MinHeight = mini ? 100 : Math.Round(698 * scale);
        canvas.LayoutTransform = new ScaleTransform(scale, scale);
        body.IsVisible = !mini;
        content.Padding = new(28, 0, 26, 10);
        Sidebar(); Toolbar(); RefreshPage(); BuildDeck(); UpdatePlayback();
    }
    private void Toolbar()
    {
        search = Input("Search songs and artists");
        search.Text = page == "Search" ? query : "";
        // Percent-encoded titles can make shared links much longer than a text search.
        search.MaxLength = 4096; search.BorderThickness = new(0); search.Background = Brushes.Transparent;
        search.Padding = new(0, 7);
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Search(search.Text ?? ""); e.Handled = true; } };
        var bar = Card(Line("Auto,*,Auto", Icon("search", 20, "#bdb3cc"), search, Txt(KeyFor("find"), 12, "#a89db6")), "#211d29", 0);
        bar.MaxWidth = 490; bar.Padding = new(13, 0); bar.HorizontalAlignment = HorizontalAlignment.Stretch;
        bar.CornerRadius = new(14); bar.BorderBrush = Ink("#372e41"); bar.BorderThickness = new(1);
        var side = Btn("", () => Command("side"), "list", hint: "Show sidebar");
        side.IsVisible = !rail.IsVisible;
        account = Btn("", () => { if (authorized || (Flag(prefs, "restoreApple") && !login)) Navigate("Apple Music"); else SignIn(); });
        UpdateAccount();
        var panel = Line("Auto,*,Auto,Auto,Auto,Auto", side, bar,
            Btn(Market.ToUpperInvariant(), ChooseMarket, "globe", hint: Markets.GetValueOrDefault(Market, Market)),
            Btn("", Palette, "command", hint: "Command palette"), Btn("", () => Navigate("Preferences"), "settings", hint: "Preferences"), account);
        panel.ColumnSpacing = 6;
        top.Child = panel; top.Padding = new(22, 18, 26, 18);
    }
    private void UpdateAccount()
    {
        var label = authorized ? "Apple Library" : apple.Checking ? "Connecting…" :
            apple.SigningIn ? "Signing in…" : Flag(prefs, "restoreApple") && apple.SessionError == "" ? "Apple Library" : "Sign in";
        account.Content = Row(8, Icon("user", 18), Txt(label, 14, bold: true));
        Avalonia.Automation.AutomationProperties.SetName(account, label);
    }
    private void Sidebar()
    {
        rail.Width = 214; rail.Background = Ink("#191520"); rail.Padding = new(14, 21, 14, 15);
        rail.IsVisible = Flag(prefs, "showSide", true);
        if (!rail.IsVisible) return;
        Button Nav(string name, string icon, string? label = null, int list = -1)
        {
            bool active = name == page && (name != "Playlist" || list == playlistId);
            var b = Btn("", () => { if (list >= 0) playlistId = list; Navigate(name); });
            b.Content = Line("Auto,*", Icon(icon, 19, active ? Accent : "#dad3e3"), Txt(label ?? name, 14, active ? Accent : "#ded8e7", true));
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Padding = new(14, 0); b.Height = 38; b.CornerRadius = new(11);
            if (active) b.Background = Ink("#3d2639");
            Avalonia.Automation.AutomationProperties.SetName(b, label ?? name);
            return b;
        }
        var title = Row(10, new Image { Source = logo, Width = 35, Height = 35 }, Txt("Girlie Music", 21, bold: true));
        title.Margin = new(8, 0, 0, 21);
        var heading = Txt("LIBRARY", 11, "#ab9db8", true); heading.LetterSpacing = 1.8; heading.Margin = new(14, 18, 0, 6);
        var playlists = Txt("PLAYLISTS", 11, "#ab9db8", true); playlists.LetterSpacing = 1.8; playlists.Margin = new(14, 0, 0, 0);
        var listHeader = Line("*,Auto", playlists, Btn("", () => EditPlaylist(false), "plus", hint: "New playlist"));
        listHeader.Margin = new(0, 9, 0, 0);
        var links = Col(2, Nav("Discover", "compass"), Nav("Top 50", "chart"), Nav("Apple Music", "music", "Apple Library"),
            Nav("Radio", "radio"), heading, Nav("Favorites", "heart"), Nav("History", "history"), Nav("Downloads", "download"),
            Nav("Queue", "queue"), listHeader);
        foreach (var list in Items(db["playlists"])) links.Children.Add(Nav("Playlist", "list", TextOf(list, "name"), (int)Num(list, "id")));
        if (Items(db["playlists"]).Count == 0)
        {
            var empty = Txt("No playlists yet", 13, "#a89eb5"); empty.Margin = new(14, 7, 0, 0); links.Children.Add(empty);
        }
        rail.Child = Rows("Auto,*,Auto", title, new ScrollViewer { Content = links }, Nav("Preferences", "settings"));
    }
}
