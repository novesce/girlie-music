// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private readonly CancellationTokenSource androidLifetime = new();
    private bool openingAndroid;

    private Control AndroidSection()
    {
        var info = AndroidPlayer.Available
            ? "Use Open app to sign in or manage downloads. Run hidden uses 2 GiB of guest RAM and closes after five idle minutes."
            : "To test Apple Music for Android, set up the Android 15 emulator and SDK tools as described in the README.";
        var install = Btn("Install APKM", PickAndroidPackage, "open");
        var open = Btn("Open app", () => OpenAndroid(), "music", true);
        var hide = Btn("Run hidden", () => OpenAndroid(hidden: true));
        var stop = Btn("Stop Android", () => ConfirmPreference("Stop Android?",
            "This closes the Android player and stops its music. Your downloads and sign-in stay on the device.", "Stop", StopAndroid));
        install.IsEnabled = open.IsEnabled = hide.IsEnabled = stop.IsEnabled = AndroidPlayer.Available;
        return PreferenceCard("android player · experimental", "music", PageNote(info, size: 13),
            Row(6, open, hide), Row(6, install, stop));
    }

    private Control AndroidDownloads()
    {
        var toggle = Btn("", () => AndroidControl("play-pause"), "play", hint: "Play or pause in Android");
        void Update() => toggle.Content = Icon(androidNow?.Playing == true ? "pause" : "play", 18, "#eee8f4");
        toggle.AttachedToVisualTree += (_, _) => { androidChanged += Update; Update(); };
        toggle.DetachedFromVisualTree += (_, _) => androidChanged -= Update;
        var actions = Row(4,
            Btn("", () => AndroidControl("previous"), "previous", hint: "Previous in Android"),
            toggle,
            Btn("", () => AndroidControl("next"), "next", hint: "Next in Android"),
            Btn("", AndroidVolume, "volume", hint: "Android media volume"));
        return Card(Line("*,Auto,Auto", Col(3, Txt("Apple Music for Android", 16, bold: true),
            PageNote("Play downloads here. Open the app to manage them.", size: 13)),
            actions, Btn("Open app", () => OpenAndroid(), "music", true)), "#0effffff", 14);
    }

    private void AndroidVolume()
    {
        var value = Txt("Checking…", 18, Accent, true);
        var level = new ProgressBar { Height = 6, Foreground = Ink(Accent) };
        Button lower = null!, raise = null!;
        lower = Btn("Quieter", () => Adjust(-1));
        raise = Btn("Louder", () => Adjust(1));
        var body = Col(14, Txt("Android media volume", 20, bold: true),
            PageNote("Play a song with Apple Music open in Android. Changes here leave Linux and headphone volume alone.", size: 14),
            level, Line("*,Auto,Auto", value, lower, raise),
            Line("*,Auto", new Border(), Btn("Done", CloseDialog, primary: true)));
        Dialog(body, 440);
        Adjust(0);

        async void Adjust(int step)
        {
            androidIdle.Reset();
            lower.IsEnabled = raise.IsEnabled = false;
            try
            {
                var (current, max) = await AndroidPlayer.MediaVolumeAsync(step, androidLifetime.Token);
                value.Text = $"{current} / {max}";
                level.Maximum = max;
                level.Value = current;
                lower.IsEnabled = current > 0;
                raise.IsEnabled = current < max;
            }
            catch (Exception)
            {
                value.Text = "Unavailable";
                if (!closing) Toast("Start a song in Apple Music on Android and try again.");
            }
        }
    }

    private void OfferAndroidSetup() => ConfirmPreference("Set up Apple Music",
        "Choose your Apple Music APKM once. Girlie will verify it, install it on its Android device and open Apple Music for sign-in.",
        "Choose APKM", PickAndroidPackage);

    private async void StopAndroid()
    {
        try
        {
            await AndroidPlayer.StopAsync(androidLifetime.Token);
            if (!closing) { SetAndroid(null); Toast("Android stopped."); }
        }
        catch (Exception e) { if (!closing) Toast(e.Message); }
    }

    private async void PickAndroidPackage()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose an Apple Music APKM for Android 15",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Apple Music APKM") { Patterns = ["*.apkm"] }]
            });
            if (files.Count == 0 || closing) return;
            using var file = files[0];
            if (file.TryGetLocalPath() is { } path) OpenAndroid(package: path);
            else Toast("Choose a local Apple Music APKM file.");
        }
        catch (Exception) { if (!closing) Toast("Unable to open the file picker."); }
    }

    private async void OpenAndroid(JsonObject? song = null, string? package = null, bool download = false,
        bool hidden = false, bool restart = false)
    {
        if (openingAndroid) { Toast("Android is already starting."); return; }
        androidIdle.Reset();
        if (song != null && !FavoriteSongs.Eligible(song)) { Toast("Choose a catalog song."); return; }
        openingAndroid = true;
        Toast(package == null ? "Opening Apple Music on Android…" : "Checking the Apple Music package and starting Android…");
        try
        {
            await AndroidPlayer.OpenAsync(package, song == null ? null : TextOf(song, "id"), Market,
                androidLifetime.Token, hidden, restart);
            if (closing) return;
            Toast(hidden ? "Android is running in the background. Choose Downloads → Apple Music." :
                download ? "In Apple Music, add the song to your library and choose Download." :
                "Use the Android window for Apple Music playback.");
        }
        catch (AndroidPlayer.MissingPackage) { if (!closing) OfferAndroidSetup(); }
        catch (AndroidPlayer.WindowChange)
        {
            if (!closing) ConfirmPreference(hidden ? "Hide Android?" : "Show Android?",
                "Changing window mode restarts the Android player and stops its music. Your downloads and sign-in stay on the device.",
                "Restart", () => OpenAndroid(song, package, download, hidden, restart: true));
        }
        catch (Exception ex)
        {
            if (!closing) Toast(ex is OperationCanceledException ? "Android took too long to start." : ex.Message);
        }
        finally { openingAndroid = false; }
    }
}
