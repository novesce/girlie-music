// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private JsonObject localInfo = new();
    private bool isLocal => TextOf(localInfo, "url") != "";
    private bool offline => TextOf(localInfo, "kind") == "download";
    private bool playing => isLocal ? local.Playing : apple.Playing;
    private double position => isLocal ? local.Position : apple.Position;
    private double duration => isLocal ? local.Duration : apple.Duration;
    private JsonObject current => isLocal ? localInfo : apple.Track;
    private bool shuffle, hasSession, seeking, volumeUpdating, discordActive;
    private int repeat;
    private double volume, lastVolume = .7;
    private string recorded = "", deckId = "";
    private Button play = null!, mute = null!;
    private TextBlock elapsed = null!, remaining = null!;
    private Slider seek = null!, volumeBar = null!;
    private Border now = null!;
    private WindowState normalState;
    private Size normalSize;
    private void PlayLocal(JsonObject info)
    {
        Run(apple.Pause());
        ReleaseLocal(); hasSession = false; Send("reset");
        localInfo = info;
        local.Play(TextOf(info, "url"));
        UpdatePlayback();
    }
    private void ReleaseLocal()
    {
        if (!isLocal) return;
        local.Stop();
        localInfo = new();
    }
    private void PlayFrom(List<JsonObject> list, int index)
    {
        if (index < 0 || index >= list.Count) return;
        if (TextOf(list[index], "id") == "") { Toast("This song has no catalog match."); return; }
        int start = Math.Clamp(index, 0, Math.Max(0, list.Count - 1000));
        Send("select", new { tracks = list.Skip(start).Take(1000), index = index - start });
    }
    private void PlayQueued(int index)
    {
        if (index > 0) Send("moveQueued", new { position = index, to = 0 });
        Send("advance", new { queued = true, @explicit = true });
    }
    private void Toggle()
    {
        if (isLocal) local.Toggle();
        else if (apple.Loading || apple.Duration > 0 || TextOf(current, "id") != "") Run(apple.Toggle());
        else if (page == "Downloads")
        {
            if (downloads.Count > 0) PlayDownload(0);
            else Toast("Save a song first to play it offline.");
        }
        else if (page == "Queue" && Songs().Count > 0) PlayQueued(0);
        else if (Playable() is { Count: > 0 } songs) PlayFrom(songs, 0);
        else Toast("Choose a song first.");
        UpdatePlayback();
    }
    private void Pause() { if (isLocal) local.Pause(); else Run(apple.Pause()); UpdatePlayback(); }
    private void Stop()
    {
        ReleaseLocal(); Run(apple.Stop()); Send("reset"); hasSession = false; recorded = "";
        UpdatePlayback();
    }
    private void Seek(double value)
    {
        value = Math.Clamp(value, 0, Math.Max(duration, 0));
        if (isLocal) local.Seek(value); else Run(apple.Seek(value));
    }
    private void Advance(bool back = false, bool ended = false)
    {
        if (ended && !Flag(prefs, "autoplay", true) && repeat != 2) return;
        if (back && position > 4) { Seek(0); return; }
        if (isLocal && (ended && repeat == 2 || !offline && back))
        {
            local.Play(TextOf(localInfo, "url")); return;
        }
        if (offline)
        {
            int index = downloads.FindIndex(t => TextOf(t, "url") == TextOf(localInfo, "url")), n = downloads.Count;
            if (index < 0 || ended && repeat == 0 && index == n - 1) return;
            int next = (index + (back ? -1 : shuffle && n > 1 ? Random.Shared.Next(1, n) : 1) + n) % n;
            if (next == index) local.Play(TextOf(localInfo, "url")); else PlayDownload(next);
            return;
        }
        var queued = db["queue"] is JsonArray { Count: > 0 };
        if (hasSession || queued) Send("advance", new { back, ended, queued, repeat, shuffle });
        else if (!isLocal && !ended) Run(back ? apple.Previous() : apple.Next());
    }
    private void MediaCommand(string action, double value)
    {
        if (closing) return;
        switch (action)
        {
            case "raise": if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); break;
            case "quit": Close(); break;
            case "seek": Seek(value); break;
            case "volume": SetVolume(value); break;
            case "pause": Pause(); break;
            case "stop": Stop(); break;
            case "play": if (!playing) Toggle(); break;
            default: Command(action); break;
        }
    }
    private void SetVolume(double value)
    {
        volume = Math.Clamp(value, 0, 1);
        if (volume > 0) lastVolume = volume;
        if (Flag(prefs, "rememberVolume", true)) prefs["level"] = volume;
        local.Volume = apple.Volume = volume;
        if (volumeBar != null)
        {
            volumeUpdating = true;
            volumeBar.Value = volume; mute.Content = Icon(volume > 0 ? "volume" : "muted");
            volumeUpdating = false;
        }
        Report();
    }
    private void Report()
    {
        if (closing) return;
        var state = new JsonObject
        {
            ["track"] = current.DeepClone(),
            ["playing"] = playing,
            ["position"] = position,
            ["duration"] = duration,
            ["volume"] = volume
        };
        media.Update(state);
        if (Flag(prefs, "discordEnabled"))
        {
            discordActive = true;
            state["enabled"] = true; state["id"] = TextOf(prefs, "discordId");
            state["local"] = isLocal; state["shareLocal"] = Flag(prefs, "discordLocal");
            state["art"] = Flag(prefs, "discordArt", true); Send("discord", state);
        }
        else if (discordActive) { discordActive = false; Send("discord", new { enabled = false }); }
    }
    private void UpdatePlayback()
    {
        if (closing || play == null) return;
        var song = current;
        var id = TextOf(song, "id"); var title = TextOf(song, "title");
        if (playing && !isLocal && id.Length > 0 && id != recorded)
        {
            recorded = id;
            if (Flag(prefs, "historyEnabled", true)) Send("recent", new { track = song });
        }
        var label = offline ? "FLAC  ·  Offline" :
            apple.Loading ? "Loading Apple Music…" : apple.Preview ? "Apple Music preview" :
            apple.ProtectedAudio ? "Apple Music" : "";
        var key = $"{id}/{title}/{TextOf(song, "artist")}/{label}/{playing}";
        if (deckId != key)
        {
            deckId = key; Title = title.Length > 0 ? title + " · Girlie Music" : "Girlie Music";
            var details = Col(2, Txt(title.Length > 0 ? title : "Nothing playing", 14, bold: true),
                Txt(TextOf(song, "artist", isLocal ? "Downloads" : "Girlie Music"), 13, "#b9aec5"));
            if (label != "") details.Children.Add(Txt(label, 11, Accent, true));
            var art = Cover(TextOf(song, "artwork"), mini ? 43 : 58);
            art.Cursor = Hand;
            art.PointerPressed += (_, _) => Navigate(offline ? "Downloads" : "Apple Music");
            now.Child = !mini && id.Length > 0 ? Line("Auto,*,Auto", art, details, Row(0, Heart(song), DownloadButton(song))) :
                Line("Auto,*", art, details);
            play.Content = Icon(playing || apple.Loading && !isLocal ? "pause" : "play", 20, "#30162d");
            ToolTip.SetTip(play, playing ? "Pause" : "Play");
            UpdateSongButtons();
        }
        if (!seeking) { seek.Maximum = Math.Max(1, duration); seek.Value = position; }
        seek.IsEnabled = duration > 0;
        elapsed.Text = TimeText(position); remaining.Text = TimeText(duration);
        UpdatePagePlayback(); Report();
    }
    private void Mini()
    {
        if (!mini)
        {
            normalState = WindowState; normalSize = Bounds.Size; mini = true;
            WindowState = WindowState.Normal; Repaint(); Width = 620; Height = 106;
        }
        else
        {
            mini = false; Repaint(); Width = normalSize.Width; Height = normalSize.Height;
            WindowState = normalState;
        }
    }
    private void TimerMenu()
    {
        var list = Col(7, Line("*,Auto", Txt("Sleep timer", 21, bold: true), Btn("", CloseDialog, "close")));
        if (sleepAt > 0) list.Children.Add(Txt($"Pausing in {Math.Ceiling((sleepAt - Environment.TickCount64) / 60000d)} min", 14, Accent));
        foreach (int mins in new[] { 15, 30, 45, 60, 90, 0 })
            list.Children.Add(Btn(mins == 0 ? "Turn off" : $"{mins} minutes", () =>
            {
                sleepAt = mins == 0 ? 0 : Environment.TickCount64 + mins * 60000;
                CloseDialog(); Toast(mins == 0 ? "Sleep timer off" : $"Pausing in {mins} minutes");
            }, "timer"));
        Dialog(list, 340);
    }
    private void BuildDeck()
    {
        deckId = "";
        now = new Border();
        play = Btn("", Toggle, "play", true, "Play or pause"); play.Height = play.Width = 46; play.CornerRadius = new(23);
        var controls = Row(mini ? 2 : 8);
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        if (!mini) controls.Children.Add(Mode("shuffle", "Shuffle", shuffle));
        controls.Children.Add(Btn("", () => Advance(true), "previous", hint: "Previous"));
        controls.Children.Add(play);
        controls.Children.Add(Btn("", () => Advance(), "next", hint: "Next"));
        if (!mini) controls.Children.Add(Mode("repeat", new[] { "Repeat off", "Repeat list", "Repeat song" }[repeat], repeat > 0));
        Button Mode(string name, string hint, bool enabled)
        {
            var btn = Btn("", () => Command(name), name, hint: hint);
            if (enabled) { btn.Content = Icon(name, 18, Accent); btn.Background = Ink("#46293d"); }
            return btn;
        }
        elapsed = Txt("0:00", 12, "#c0b8cb"); remaining = Txt("0:00", 12, "#c0b8cb");
        seek = new Slider { Minimum = 0, Maximum = 1, Height = 44, Foreground = Ink(Accent) };
        seek.AddHandler(PointerPressedEvent, (_, _) => seeking = true, RoutingStrategies.Tunnel);
        seek.AddHandler(PointerReleasedEvent, (_, _) => { if (seeking) Seek(seek.Value); seeking = false; }, RoutingStrategies.Tunnel, true);
        seek.PointerCaptureLost += (_, _) => { if (seeking) Seek(seek.Value); seeking = false; };
        seek.KeyUp += (_, _) => Seek(seek.Value);
        var transport = Col(3, controls, Line("Auto,*,Auto", elapsed, seek, remaining));
        mute = Btn("", () => Command("mute"), volume > 0 ? "volume" : "muted", hint: "Mute");
        volumeBar = new Slider
        {
            Minimum = 0,
            Maximum = 1,
            Value = volume,
            Width = 76,
            Height = 44,
            Foreground = Ink(Accent),
            SmallChange = .05,
            LargeChange = .10
        };
        volumeBar.ValueChanged += (_, _) => { if (!volumeUpdating) SetVolume(volumeBar.Value); };
        var tools = Row(1);
        if (!mini)
        {
            tools.Children.Add(Btn("", TimerMenu, "timer", hint: "Sleep timer"));
            tools.Children.Add(Btn("", () => Navigate("Queue"), "queue", hint: "Open queue"));
        }
        tools.Children.Add(mute);
        if (!mini) tools.Children.Add(volumeBar);
        tools.Children.Add(Btn("", Mini, "mini", hint: mini ? "Full player" : "Mini player"));
        tools.HorizontalAlignment = HorizontalAlignment.Right;
        footer.Background = Ink("#1f1a26"); footer.Padding = new(mini ? 13 : 22, 5);
        footer.BorderBrush = Ink("#38303f"); footer.BorderThickness = new(0, 1, 0, 0);
        footer.Child = Line(mini ? "1*,1.25*,Auto" : "30*,40*,30*", now, transport, tools);
    }
}
