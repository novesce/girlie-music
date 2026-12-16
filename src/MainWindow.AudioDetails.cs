// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Controls;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private string SourceLabel()
    {
        var rate = local.Format.SampleRate;
        if (lossless is { } track)
        {
            if (rate <= 0) rate = track.Rate;
            var bits = track.Bits > 0 ? $" · {track.Bits}-bit" : "";
            return track.Codec + bits + (rate > 0 ? $" · {rate / 1000d:0.###} kHz" : "");
        }
        return rate > 0 ? $"FLAC  ·  {rate / 1000d:0.###} kHz" : "FLAC  ·  Offline";
    }

    private void AudioDetails()
    {
        var song = nowPlaying;
        if (TextOf(song, "title") == "") { Toast("Choose a track or station first."); return; }
        var rows = Col(12, Line("*,Auto", DisplayText("audio details", 28), Btn("", CloseDialog, "close", hint: "Close")),
            Line("Auto,*", Cover(TextOf(song, "artwork"), 60), Col(4, Txt(TextOf(song, "title"), 16, bold: true),
                Txt(TextOf(song, "artist"), 14, "#c1bbc9"))));
        void Detail(string label, string value)
        {
            if (value.Length != 0) rows.Children.Add(Line("120,*", Txt(label, 14, "#bcb8c2"), Txt(value, 14, Accent)));
        }
        Detail("Source", isAndroid ? "Apple Music for Android" : lossless?.Buffer != null ? "HTTPS stream" : isLocal ? "Local file" : isVideo ? "Apple Music video" : isStation ? "Apple Music Radio" :
            apple.Preview ? "Apple Music preview" : "Apple Music");
        if (isStation && apple.RadioSong != null) Detail("Station", TextOf(current, "title"));
        Detail("Album", TextOf(song, "album"));
        if (!isAndroid && spatial.Selected != "") Detail("Stereo effect", Path.GetFileNameWithoutExtension(spatial.Selected));
        if (duration > 0) Detail("Duration", TimeText(duration));
        if (isAndroid)
        {
            rows.Children.Add(PageNote("Android reports the track and elapsed time. Check the Apple Music app for audio quality and download settings."));
            rows.Children.Add(Btn("Android volume", () => { CloseDialog(); AndroidVolume(); }, "volume"));
        }
        else if (isLocal)
        {
            Detail("Format", SourceLabel());
            int channels = local.Format.Channels;
            if (channels > 0) Detail("Channels", channels switch { 1 => "Mono", 2 => "Stereo", _ => channels.ToString() });
            if (lossless?.Buffer != null) Detail("Buffer", lossless.Complete ? "Complete" : "Streaming");
            rows.Children.Add(PageNote("This is the source format. Bluetooth or your output device may change the signal."));
        }
        else if (isVideo)
        {
            if (apple.VideoWidth > 0) Detail("Resolution", $"{apple.VideoWidth} × {apple.VideoHeight}");
            rows.Children.Add(Btn("Show video", () => { CloseDialog(); Run(apple.Show()); }, "video"));
        }
        else
        {
            if (apple.IsStation) Detail("Stream", "Live");
            rows.Children.Add(PageNote("Apple’s player manages the stream. It doesn’t report the source bit depth or sample rate to Girlie."));
        }
        Dialog(rows, 460);
    }
}
