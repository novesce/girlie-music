// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private enum DownloadTab { Linux, Android, Shared }
    private DownloadTab downloadTab;
    private List<AndroidSong> androidSongs = [];
    private string[] sharedFiles = [];
    private string androidNote = "Refresh to read Library → Downloaded → Songs in Apple Music.";
    private string shareNote = "Add music to either folder, then sync. Existing files stay in place.";
    private CancellationTokenSource? folderTask;
    private event Action? offlineChanged;

    private Control DownloadsPage()
    {
        if (!AndroidPlayer.Available) return LinuxDownloads();
        var view = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 14 };
        void Choose(DownloadTab tab)
        {
            downloadTab = tab;
            RefreshPage();
            if (tab == DownloadTab.Android && androidSongs.Count == 0 && folderTask == null) ReadOffline();
        }
        Button Tab(DownloadTab tab, string label) => Btn(label, () => Choose(tab), primary: tab == downloadTab);
        var header = Line("*,Auto", DisplayText("downloads", 40),
            Row(5, Tab(DownloadTab.Linux, "Linux files"), Tab(DownloadTab.Android, "Apple Music"),
                Tab(DownloadTab.Shared, "Shared folder")));
        view.Children.Add(header);
        Control list = downloadTab == DownloadTab.Linux ? LinuxDownloads() : DeviceList(downloadTab);
        Grid.SetRow(list, 1);
        view.Children.Add(list);
        return view;
    }

    private void RefreshShared()
    {
        try { sharedFiles = AndroidMusicShare.LocalFiles(); }
        catch (IOException e) { sharedFiles = []; shareNote = e.Message; }
        catch (Exception) { sharedFiles = []; shareNote = "Unable to read the shared music folder."; }
    }

    private async void ShowShared()
    {
        try
        {
            var folder = new Uri(AndroidMusicShare.EnsureFolder());
            if (await StorageProvider.TryGetFolderFromPathAsync(folder) is { } item)
            {
                using (item)
                    if (await Launcher.LaunchFileAsync(item)) return;
            }
        }
        catch (Exception) { }
        Toast("Couldn’t open the shared music folder.");
    }

    private async void ReadOffline(AndroidSong? song = null, bool sync = false)
    {
        if (folderTask != null) { Toast("A download list or folder sync is in progress."); return; }
        androidIdle.Reset();
        using var task = CancellationTokenSource.CreateLinkedTokenSource(androidLifetime.Token);
        folderTask = task;
        void Status(string message)
        {
            if (sync) shareNote = message; else androidNote = message;
        }
        Status(sync ? "Syncing the two music folders…" : song != null ? "Opening the download in Apple Music…" :
            "Reading downloads from Apple Music. Leave Android on Apple Music if its window is open…");
        offlineChanged?.Invoke();
        try
        {
            if (sync)
            {
                Status(await AndroidPlayer.ShareAsync(task.Token));
                RefreshShared();
                ReloadSources();
            }
            else if (song == null)
            {
                androidSongs = await AndroidPlayer.ReadDownloadsAsync(null, task.Token);
                Status(androidSongs.Count == 0 ? "No songs marked as downloaded. Check Library → Downloaded in Android." :
                    "Select a song to play it in Android. Refresh after adding or removing downloads.");
            }
            else
            {
                await PlayAndroidDownload(song, task.Token);
                Status("Sent to Apple Music. Use the main player controls below.");
            }
        }
        catch (OperationCanceledException) { Status(task.IsCancellationRequested ? "Cancelled." : "Android took too long. Try again."); }
        catch (AndroidPlayer.MissingPackage e)
        {
            Status(e.Message);
            if (!closing) OfferAndroidSetup();
        }
        catch (IOException e) { Status(e.Message); }
        catch (InvalidDataException) { Status("Choose Open app, go to Library in Apple Music and refresh."); }
        catch (Exception) { Status("Open Apple Music in Android and try again."); }
        finally
        {
            folderTask = null;
            if (!closing) offlineChanged?.Invoke();
        }
    }

    private sealed record DeviceTrack(string Title, string Detail, AndroidSong? Song, string? Path, bool Matched = false);

    private string? SharedUri(string path)
    {
        RefreshShared();
        if (sharedFiles.Contains(path)) return new Uri(path).AbsoluteUri;
        Toast("File missing. Refresh the shared folder.");
        return null;
    }

    private Control DeviceTrackRow(DeviceTrack row)
    {
        var button = Btn("", () =>
        {
            if (row.Song != null)
            {
                if (androidNow is { } live && live.Title == row.Title && live.Artist == row.Detail) Toggle();
                else ReadOffline(row.Song);
                return;
            }
            if (row.Path == null || SharedUri(row.Path) is not { } url) return;
            if (isLocal && TextOf(localInfo, "url") == url) { Toggle(); return; }
            PlayLocal(new JsonObject { ["title"] = row.Title, ["artist"] = "Girlie Shared", ["url"] = url, ["kind"] = "shared" });
        }, hint: "Play " + row.Title);
        button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(12, 5);
        button.Height = 62;
        void Display()
        {
            var active = row.Song != null && androidNow?.Title == row.Title && androidNow?.Artist == row.Detail;
            var pause = active && playing;
            button.Content = Line("Auto,*,Auto", Icon(pause ? "pause" : "play", 19, Accent),
                Col(3, Txt(row.Title, 16, active ? Accent : "#f8f4fb", true), Txt(row.Detail, 13, "#bcb8c2")),
                Txt(row.Song == null ? "Linux" : "Android", 12, Accent));
            var hint = (pause ? "Pause " : "Play ") + row.Title;
            ToolTip.SetTip(button, hint);
            Avalonia.Automation.AutomationProperties.SetName(button, hint);
        }
        Display();
        if (row.Song != null)
        {
            button.AttachedToVisualTree += (_, _) => { androidChanged += Display; Display(); };
            button.DetachedFromVisualTree += (_, _) => androidChanged -= Display;
        }
        if (row.Path == null && !row.Matched) return button;
        var save = Btn(row.Matched ? "Local copy → FLAC" : "Save as FLAC", () =>
        {
            if (downloading) { Toast("A file is already being saved. Check Linux files for progress."); return; }
            var url = row.Song != null ? sources?.Resolve(row.Song) : SharedUri(row.Path!);
            if (url == null) { Toast("File unavailable. Refresh your music sources."); return; }
            StartDownload(url);
            Toast("Saving a FLAC copy in Linux files…");
        }, "download", hint: $"Save your local file for {row.Title} as FLAC in Linux files");
        return Line("*,Auto", button, save);
    }

    private Control DeviceList(DownloadTab tab)
    {
        bool shared = tab == DownloadTab.Shared;
        if (shared) RefreshShared();
        var info = shared ? Card(Col(8, Txt("Girlie Shared", 18, bold: true),
            PageNote("Linux   " + AndroidMusicShare.Folder, size: 13),
            PageNote("Android   " + AndroidMusicShare.Remote, size: 13),
            PageNote("Sync copies regular audio files both ways. Apple subscription downloads stay in Apple Music.", size: 13)),
            "#0effffff", 14) : AndroidDownloads();
        var filter = Input("Filter by song or artist");
        filter.Width = 200;
        var count = Txt("", 15, Accent);
        var note = PageNote("", size: 13);
        var open = Btn("Open folder", ShowShared, "open");
        open.IsVisible = shared;
        var refresh = Btn("", () =>
        {
            if (!shared) ReadOffline();
            else { RefreshShared(); offlineChanged?.Invoke(); }
        }, "reload", hint: shared ? "Refresh Linux files" : "Read Downloaded Songs from Android");
        var sync = Btn("Sync now", () => ReadOffline(sync: true), "reload", true);
        var cancel = Btn("Cancel", () => folderTask?.Cancel());
        var section = Line("Auto,*,Auto", DisplayText(shared ? "shared music" : "downloaded songs", 25), count,
            Row(4, filter, open, refresh, sync, cancel));
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        panel.Children.Add(Col(12, info, section, note, new Border { Height = 1, Background = Ink("#19ffffff") }));
        var rows = new ListBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<DeviceTrack>((row, _) => row == null ? new Border() : DeviceTrackRow(row)),
            Styles = { new Style(x => x.OfType<ListBoxItem>()) { Setters = {
                new Setter(PaddingProperty, new Thickness(0)),
                new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) } } }
        };
        Grid.SetRow(rows, 1);
        panel.Children.Add(rows);
        void Update()
        {
            string query = filter.Text?.Trim() ?? "";
            var source = shared ? sharedFiles.Select(f => new DeviceTrack(Path.GetFileNameWithoutExtension(f),
                Path.GetExtension(f).TrimStart('.').ToUpperInvariant(), null, f)) :
                androidSongs.Select(s => new DeviceTrack(s.Title, s.Artist, s, null, sources?.HasMatch(s) == true));
            var visible = source.Where(s => s.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.Detail.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (rows.ItemsSource is not List<DeviceTrack> old || !old.SequenceEqual(visible)) rows.ItemsSource = visible;
            note.Text = shared ? shareNote : androidNote;
            count.Text = visible.Count.ToString();
            bool busy = folderTask != null;
            filter.IsVisible = !busy && (query != "" || (shared ? sharedFiles.Length : androidSongs.Count) > 0);
            refresh.IsVisible = !busy;
            cancel.IsVisible = busy;
            sync.IsVisible = shared && !busy;
            rows.IsEnabled = !busy;
        }
        filter.TextChanged += (_, _) => Update();
        panel.AttachedToVisualTree += (_, _) => { offlineChanged += Update; sourcesChanged += Update; Update(); };
        panel.DetachedFromVisualTree += (_, _) => { offlineChanged -= Update; sourcesChanged -= Update; };
        return panel;
    }
}
