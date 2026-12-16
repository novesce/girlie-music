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
            ? "Apple Music opens in a separate Android window. Sign in there and choose Audio Quality in Settings. Some emulators can’t complete sign-in. Girlie’s usual player stays available."
            : "To test Apple Music for Android, set up the Android 15 emulator and SDK tools as described in the README.";
        var install = Btn("Install APKM", PickAndroidPackage, "open");
        var open = Btn("Open app", () => OpenAndroid(), "music", true);
        install.IsEnabled = open.IsEnabled = AndroidPlayer.Available;
        return PreferenceCard("android player · experimental", "music", PageNote(info, size: 13), Row(6, open, install));
    }

    private Control AndroidDownloads()
    {
        var actions = Row(4,
            Btn("", () => AndroidControl("previous"), "previous", hint: "Previous in Android"),
            Btn("", () => AndroidControl("play-pause"), "play", hint: "Play or pause in Android"),
            Btn("", () => AndroidControl("next"), "next", hint: "Next in Android"),
            Btn("", AndroidVolume, "volume", hint: "Android media volume"));
        return Card(Line("*,Auto,Auto", Col(3, Txt("Apple Music for Android", 16, bold: true),
            PageNote("Offline songs are in Android’s Library → Downloaded.", size: 13)),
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

    private async void OpenAndroid(JsonObject? song = null, string? package = null, bool download = false)
    {
        if (openingAndroid) { Toast("Android is already starting."); return; }
        if (song != null && !FavoriteSongs.Eligible(song)) { Toast("Choose a catalog song."); return; }
        openingAndroid = true;
        Toast(package == null ? "Opening Apple Music on Android…" : "Checking the Apple Music package and starting Android…");
        try
        {
            await AndroidPlayer.OpenAsync(package, song == null ? null : TextOf(song, "id"), Market, androidLifetime.Token);
            if (closing) return;
            Toast(download ? "In Apple Music, add the song to your library and choose Download." :
                "Use the Android window for Apple Music playback.");
        }
        catch (Exception ex)
        {
            if (!closing) Toast(ex is OperationCanceledException ? "Android took too long to start." : ex.Message);
        }
        finally { openingAndroid = false; }
    }

    private async void AndroidControl(string key)
    {
        try { await AndroidPlayer.ControlAsync(key, androidLifetime.Token); }
        catch (Exception) { if (!closing) Toast("Open Apple Music in Android and start a song first."); }
    }
}
