// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Controls;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private string SourceLabel()
    {
        var rate = local.Format.SampleRate;
        var type = TextOf(current, "url").EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "WAV" : "FLAC";
        return rate > 0 ? $"{type}  ·  {rate / 1000d:0.###} kHz" : type + "  ·  Offline";
    }

    private void AudioDetails()
    {
        if (TextOf(current, "title") == "") { Toast("Choose a track or station first."); return; }
        var rows = Col(12, Line("*,Auto", DisplayText("audio details", 28), Btn("", CloseDialog, "close", hint: "Close")),
            Line("Auto,*", Cover(TextOf(current, "artwork"), 60), Col(4, Txt(TextOf(current, "title"), 16, bold: true),
                Txt(TextOf(current, "artist"), 14, "#c1bbc9"))));
        void Detail(string label, string value)
        {
            if (value.Length != 0) rows.Children.Add(Line("120,*", Txt(label, 14, "#bcb8c2"), Txt(value, 14, Accent)));
        }
        Detail("Source", isLocal ? "Local file" : apple.IsStation ? "Apple Music Radio" :
            apple.Preview ? "Apple Music preview" : "Apple Music");
        Detail("Album", TextOf(current, "album"));
        if (duration > 0) Detail("Duration", TimeText(duration));
        if (isLocal)
        {
            Detail("Format", SourceLabel());
            int channels = local.Format.Channels;
            if (channels > 0) Detail("Channels", channels switch { 1 => "Mono", 2 => "Stereo", _ => channels.ToString() });
        }
        else
        {
            if (apple.IsStation) Detail("Stream", "Live");
            rows.Children.Add(PageNote("Apple’s player manages the stream. It doesn’t report the source bit depth or sample rate to Girlie."));
        }
        Dialog(rows, 460);
    }
}
