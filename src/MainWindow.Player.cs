// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private JsonObject localInfo = new();
    private LosslessTrack? lossless;
    private bool openingSource;
    private bool isLocal => localInfo.Count != 0;
    private bool isVideo => !isAndroid && !isLocal && apple.IsVideo;
    private bool isStation => !isAndroid && !isLocal && apple.IsStation;
    private bool loading => !isAndroid && (isLocal ? openingSource || local.Loading : apple.Loading);
    private bool offline => TextOf(localInfo, "kind") == "download";
    private bool direct => TextOf(localInfo, "kind") == "direct";
    private bool playing => isAndroid ? androidNow!.Playing : isLocal ? local.Playing : apple.Playing;
    private double position => isAndroid ? AndroidPosition : isLocal ? local.Position : apple.Position;
    private double duration => isAndroid ? androidNow!.Duration : isLocal ? local.Duration : apple.Duration;
    private JsonObject current => isAndroid ? androidTrack : isLocal ? localInfo : apple.Track;
    private JsonObject nowPlaying => isStation ? apple.RadioSong ?? current : current;
    private bool shuffle, hasSession, seeking, volumeUpdating, discordActive, radioDeck;
    private int repeat;
    private double volume, lastVolume = .7;
    private string recorded = "", deckId = "";
    private Button play = null!, mute = null!;
    private TextBlock elapsed = null!, remaining = null!;
    private Slider seek = null!, volumeBar = null!;
    private Border now = null!;
    private WindowState normalState;
    private Size normalSize;
    private CancellationTokenSource? switching;
    private readonly SemaphoreSlim transition = new(1, 1);
    private async void SwitchOutput(Func<CancellationToken, Task> start)
    {
        try { await ChangePlayer(start, desktop: true); }
        catch (OperationCanceledException) { }
        catch (IOException ex) { if (!closing) Toast(ex.Message); }
        catch (Exception) { if (!closing) Toast("Couldn’t switch playback. Choose a song and try again."); }
    }

    private async Task ChangePlayer(Func<CancellationToken, Task> start, bool desktop,
        CancellationToken lifetime = default)
    {
        if (closing) return;
        if (!desktop) androidIdle.Reset();
        ++switchVersion;
        switching?.Cancel();
        using var next = CancellationTokenSource.CreateLinkedTokenSource(androidLifetime.Token, lifetime);
        switching = next;
        try
        {
            await transition.WaitAsync(next.Token);
            try
            {
                next.Token.ThrowIfCancellationRequested();
                if (desktop && AndroidPlayer.Available)
                {
                    if (!await AndroidPlayer.PauseForDesktopAsync(next.Token))
                    {
                        if (isAndroid && apple.Playing) await apple.Pause();
                        throw new IOException("Couldn’t confirm that Android paused. Pause it before starting another song.");
                    }
                    next.Token.ThrowIfCancellationRequested();
                    if (isAndroid) SetAndroid(null);
                }
                await start(next.Token);
            }
            finally { transition.Release(); }
        }
        finally { if (switching == next) switching = null; }
    }

    private string? PlaybackSource(JsonObject song)
    {
        var saved = savedTracks.GetValueOrDefault(TextOf(song, "id"));
        return saved != null ? TextOf(saved, "url") : SourceFor(song);
    }

    private void LocalFailure(string message)
    {
        if (closing || !isLocal || !local.Faulted) return;
        ReleaseLocal(); UpdatePlayback(); Toast(message);
    }

    private void SelectTrack(JsonObject song) => SwitchOutput(async token =>
    {
        ReleaseLocal(); recorded = ""; hasSession = true;
        bool preferCopy = Flag(song, "playCopy", Flag(prefs, "preferLossless"));
        song.Remove("playCopy");
        if (preferCopy && TextOf(song, "kind") != "music-video" && PlaybackSource(song) is { Length: > 0 } source)
        {
            if (await PlaySource(source, song, token)) return;
            token.ThrowIfCancellationRequested();
            Toast("Lossless copy unavailable. Using Apple Music.");
        }
        await apple.PlayTrack(song);
    });

    private void StreamLink(string link) => SwitchOutput(async token =>
    {
        ReleaseLocal(); hasSession = false; recorded = ""; Send("reset");
        var info = new JsonObject { ["kind"] = "direct", ["title"] = "Audio stream", ["artist"] = "Direct link" };
        if (!await PlaySource(link, info, token))
            Toast("Use a direct link to unprotected FLAC, ALAC or PCM WAV audio.");
    });

    private async Task<bool> PlaySource(string source, JsonObject song, CancellationToken token)
    {
        await apple.Stop();
        token.ThrowIfCancellationRequested();
        localInfo = song.DeepClone().AsObject();
        openingSource = true;
        UpdatePlayback();
        try
        {
            lossless = await LosslessTrack.Open(source, token);
            token.ThrowIfCancellationRequested();
            if (direct && lossless.Name.Length > 0 && !lossless.Name.Contains("://"))
                localInfo["title"] = lossless.Name;
            lossless.Play(local);
            return true;
        }
        catch (InvalidDataException) { ReleaseLocal(); return false; }
        catch (OperationCanceledException) { ReleaseLocal(); throw; }
        finally { openingSource = false; UpdatePlayback(); }
    }

    private void PlayLocal(JsonObject info) => SwitchOutput(async token =>
    {
        await apple.Stop();
        token.ThrowIfCancellationRequested();
        ReleaseLocal(); hasSession = false; Send("reset");
        localInfo = info;
        local.Play(TextOf(info, "url"));
        UpdatePlayback();
    });
    private void ReleaseLocal()
    {
        if (!isLocal) return;
        local.Stop();
        lossless?.Dispose();
        lossless = null;
        localInfo = new();
    }
    private void PlayCopy(JsonObject song, bool useCopy)
    {
        var selection = song.DeepClone().AsObject();
        selection["playCopy"] = useCopy;
        PlayFrom([selection], 0);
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
        if (isAndroid) { AndroidControl(playing ? "pause" : "play"); return; }
        if (openingSource || isLocal && local.Loading) Stop();
        else if (isLocal) local.Toggle();
        else if (apple.IsStation || apple.Loading || apple.Duration > 0 || TextOf(current, "id") != "") Run(apple.Toggle());
        else if (page == "Downloads")
        {
            if (downloadTab == DownloadTab.Android) AndroidControl("play-pause");
            else if (downloadTab == DownloadTab.Shared) Toast("Choose a song from the shared folder.");
            else if (downloads.Count > 0) PlayDownload(0);
            else Toast("Save a song first to play it offline.");
        }
        else if (page == "Queue" && Songs().Count > 0) PlayQueued(0);
        else if (Playable() is { Count: > 0 } songs) PlayFrom(songs, 0);
        else Toast("Choose a song first.");
        UpdatePlayback();
    }
    private void Pause()
    {
        if (isAndroid) { AndroidControl("pause"); return; }
        if (openingSource || isLocal && local.Loading) { Stop(); return; }
        if (isLocal) local.Pause();
        else Run(apple.Pause());
        UpdatePlayback();
    }
    private void Stop()
    {
        if (isAndroid) { AndroidControl("stop"); return; }
        SwitchOutput(async _ =>
        {
            ReleaseLocal(); Send("reset"); hasSession = false; recorded = "";
            await apple.Stop();
            UpdatePlayback();
        });
    }
    private void Seek(double value)
    {
        if (isAndroid) return;
        value = Math.Clamp(value, 0, Math.Max(duration, 0));
        if (isLocal) local.Seek(value);
        else Run(apple.Seek(value));
    }
    private void Advance(bool back = false, bool ended = false)
    {
        if (isAndroid)
        {
            if (!ended) AndroidControl(back ? "previous" : "next");
            return;
        }
        if (ended && !Flag(prefs, "autoplay", true) && repeat != 2) return;
        if (isStation) { Toast("Choose a station in Radio to change channels."); return; }
        if (back && position > 4) { Seek(0); return; }
        if (lossless != null && ended && repeat == 2) { lossless.Play(local); return; }
        if (direct)
        {
            if (back) Seek(0);
            return;
        }
        if (offline && ended && repeat == 2)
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
        if (isAndroid && action is "play" or "pause" or "previous" or "next" or "stop")
        {
            AndroidControl(action);
            return;
        }
        if (isAndroid && action is "seek" or "setShuffle" or "setRepeat" or "volume") return;
        switch (action)
        {
            case "raise": if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); break;
            case "quit": Close(); break;
            case "seek": Seek(value); break;
            case "volume": SetVolume(value); break;
            case "setShuffle": shuffle = value != 0; BuildDeck(); UpdatePlayback(); break;
            case "setRepeat": repeat = (int)value; BuildDeck(); UpdatePlayback(); break;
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
        var track = nowPlaying.DeepClone();
        if (isStation)
        {
            // Desktop controllers still control the station, with no seeking or skipping.
            track["stationId"] = TextOf(current, "stationId");
            track["url"] = TextOf(current, "url");
        }
        var state = new JsonObject
        {
            ["track"] = track,
            ["playing"] = playing,
            ["position"] = position,
            ["duration"] = duration,
            ["shuffle"] = !isAndroid && shuffle,
            ["repeat"] = isAndroid ? 0 : repeat,
            ["volume"] = volume
        };
        media.Update(state);
        if (Flag(prefs, "discordEnabled"))
        {
            discordActive = true;
            state["enabled"] = true; state["id"] = TextOf(prefs, "discordId");
            state["local"] = isLocal || isAndroid; state["shareLocal"] = Flag(prefs, "discordLocal");
            state["art"] = Flag(prefs, "discordArt", true); Send("discord", state);
        }
        else if (discordActive) { discordActive = false; Send("discord", new { enabled = false }); }
    }
    private void UpdatePlayback()
    {
        if (closing || play == null) return;
        if (radioDeck != isStation || androidDeck != isAndroid) BuildDeck();
        var song = nowPlaying;
        var id = TextOf(song, "id"); var title = TextOf(song, "title");
        if (playing && !offline && !direct && !isVideo && !isStation && id.Length > 0 && id != recorded)
        {
            recorded = id;
            if (Flag(prefs, "historyEnabled", true)) Send("recent", new { track = song });
        }
        var label = isAndroid ? "Apple Music · Android" : isLocal ? (loading ? "Buffering…" : SourceLabel()) :
            isVideo ? (loading ? "Loading video…" : "Apple Music video") :
            apple.Loading ? "Loading Apple Music…" : apple.Preview ? "Apple Music preview" :
            isStation ? "Live  ·  " + (apple.RadioSong == null ? "Apple Music Radio" : TextOf(current, "title")) :
            apple.ProtectedAudio ? "Apple Music" : "";
        var key = $"{id}/{title}/{TextOf(song, "artist")}/{TextOf(song, "artwork")}/{label}/{playing}/{TextOf(current, "stationId")}";
        if (deckId != key)
        {
            deckId = key; Title = title.Length > 0 ? title + " · Girlie Music" : "Girlie Music";
            var name = Txt(title.Length > 0 ? title : "nothing playing", mini ? 16 : 18);
            name.LetterSpacing = -.4;
            var details = Col(2, name,
                Txt(TextOf(song, "artist", isLocal ? "Downloads" : "Girlie Music"), 13, "#bcb9c3"));
            if (label != "")
            {
                var source = Txt(label.ToUpperInvariant(), 10, Accent, true);
                source.LetterSpacing = 1.2;
                details.Children.Add(source);
            }
            if (title.Length > 0)
            {
                ToolTip.SetTip(details, isStation && apple.RadioSong != null ?
                    $"{title} · {TextOf(song, "artist")} · {TextOf(current, "title")}" : title + " · Audio details");
                details.Cursor = Hand;
                details.PointerPressed += (_, e) => { if (e.GetCurrentPoint(details).Properties.IsLeftButtonPressed) AudioDetails(); };
            }
            var art = Cover(TextOf(song, "artwork"), mini ? 48 : 60);
            if (art is Border cover)
            {
                cover.CornerRadius = new(1);
                if (TextOf(song, "artwork") == "")
                {
                    cover.Background = Ink("#12ffffff");
                    cover.Child = Icon("music", mini ? 22 : 27, Accent);
                }
            }
            art.Cursor = Hand;
            art.PointerPressed += (_, _) =>
            {
                if (isAndroid) { downloadTab = DownloadTab.Android; Navigate("Downloads"); }
                else if (isVideo) Run(apple.Show());
                else Navigate(offline || direct ? "Downloads" : isStation ? "Radio" : "Apple Music");
            };
            now.Child = direct && lossless != null && !mini ?
                Line("Auto,*,Auto", art, details, Btn("", SaveStream, "download", hint: "Save stream as FLAC")) :
                id.Length > 0 && !isVideo ? Line("Auto,*,Auto", art, details, mini || isStation ? Heart(song) : Row(0, Heart(song), DownloadButton(song))) :
                Line("Auto,*", art, details);
            bool showPause = playing || loading;
            play.Content = Icon(showPause ? "pause" : "play", 21, Accent);
            ToolTip.SetTip(play, showPause ? "Pause" : "Play");
            AutomationProperties.SetName(play, showPause ? "Pause" : "Play");
            UpdateSongButtons();
        }
        if (!seeking) { seek.Maximum = Math.Max(1, duration); seek.Value = position; }
        seek.IsEnabled = duration > 0 && !isStation && !isAndroid;
        elapsed.Text = TimeText(position); remaining.Text = isStation ? "LIVE" : TimeText(duration);
        UpdatePagePlayback(); Report();
    }
    private void Mini()
    {
        if (!mini)
        {
            normalState = WindowState; normalSize = Bounds.Size; mini = true; Topmost = true;
            WindowState = WindowState.Normal; Repaint(); Width = 620; Height = 106;
        }
        else
        {
            mini = false; Topmost = false; Repaint(); Width = normalSize.Width; Height = normalSize.Height;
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
    private Button TransportButton(string glyph, Action click, string hint, bool main = false)
    {
        var button = Btn("", click, hint: hint);
        var size = main ? 46 : 34;
        button.Width = button.Height = size;
        button.MinWidth = button.MinHeight = 0;
        button.Padding = new(0);
        button.CornerRadius = new(size / 2);
        button.BorderBrush = Ink(main ? Accent : "#c2bec9");
        button.BorderThickness = new(main ? 2 : 1.5);
        button.Content = Icon(glyph, main ? 21 : 16, main ? Accent : "#faf8fc");
        button.Resources["ButtonBackgroundPointerOver"] = Ink("#20ffffff");
        button.Resources["ButtonBackgroundPressed"] = Ink("#35ffffff");
        button.Resources["ButtonBorderBrushPointerOver"] = Ink(Accent);
        button.Resources["ButtonBorderBrushPressed"] = Brushes.White;
        return button;
    }
    private Slider DeckSlider(string label, double value = 0)
    {
        var slider = new Slider
        {
            // Keep the Fluent thumb's full hit target, including at touch scale.
            Minimum = 0, Maximum = 1, Value = value, Height = 40, Margin = new(0, -7),
            Foreground = Ink(Accent), Cursor = Hand
        };
        AutomationProperties.SetName(slider, label);
        slider.Resources["SliderHorizontalThumbWidth"] = 10d;
        slider.Resources["SliderHorizontalThumbHeight"] = 10d;
        slider.Resources["SliderTrackThemeHeight"] = 2d;
        slider.Resources["SliderTrackValueFillPointerOver"] = Ink(Accent);
        slider.Resources["SliderTrackValueFillPressed"] = Ink(Accent);
        slider.Resources["SliderThumbBackground"] = Ink(Accent);
        slider.Resources["SliderThumbBackgroundPointerOver"] = Brushes.White;
        slider.Resources["SliderThumbBackgroundPressed"] = Ink(Accent);
        slider.Resources["SliderTrackFill"] = Ink("#56515e");
        slider.Resources["SliderTrackFillDisabled"] = Ink("#48444e");
        slider.Resources["SliderThumbBackgroundDisabled"] = Brushes.Transparent;
        return slider;
    }
    private void BuildDeck()
    {
        deckId = "";
        radioDeck = isStation;
        androidDeck = isAndroid;
        seeking = false;
        now = new Border();
        play = TransportButton("play", Toggle, "Play", true);
        var controls = Row(mini ? 9 : 13);
        controls.ZIndex = 1;
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        if (!radioDeck && !androidDeck && !mini) controls.Children.Add(Mode("shuffle", "Shuffle", shuffle));
        if (!radioDeck) controls.Children.Add(TransportButton("previous", () => Advance(true), "Previous"));
        controls.Children.Add(play);
        if (!radioDeck) controls.Children.Add(TransportButton("next", () => Advance(), "Next"));
        if (!radioDeck && !androidDeck && !mini) controls.Children.Add(Mode("repeat", new[] { "Repeat off", "Repeat list", "Repeat song" }[repeat], repeat > 0));
        Button Mode(string name, string hint, bool enabled)
        {
            var btn = Btn("", () => Command(name), name, hint: hint);
            btn.Content = Icon(name, 18, enabled ? Accent : "#c5c1ca");
            if (enabled) btn.Background = Ink("#11ffffff");
            return btn;
        }
        elapsed = Txt("0:00", 12, "#dedbe3"); remaining = Txt("0:00", 12, "#bab6c3");
        seek = DeckSlider("Playback position");
        seek.AddHandler(PointerPressedEvent, (_, _) => seeking = true, RoutingStrategies.Tunnel);
        seek.AddHandler(PointerReleasedEvent, (_, _) => { if (seeking) Seek(seek.Value); seeking = false; }, RoutingStrategies.Tunnel, true);
        seek.PointerCaptureLost += (_, _) => { if (seeking) Seek(seek.Value); seeking = false; };
        seek.KeyUp += (_, _) => Seek(seek.Value);
        var transport = Col(2, controls);
        if (androidDeck)
        {
            elapsed.HorizontalAlignment = HorizontalAlignment.Center;
            transport.Children.Add(elapsed);
        }
        else if (!radioDeck) transport.Children.Add(Line("Auto,*,Auto", elapsed, seek, remaining));
        transport.MaxWidth = 580;
        mute = Btn("", () => Command("mute"), volume > 0 ? "volume" : "muted", hint: "Mute");
        volumeBar = DeckSlider("Volume", volume);
        volumeBar.Width = 88;
        volumeBar.SmallChange = .05;
        volumeBar.LargeChange = .10;
        volumeBar.ValueChanged += (_, _) => { if (!volumeUpdating) SetVolume(volumeBar.Value); };
        var tools = Row(3);
        if (!mini)
        {
            tools.Children.Add(Btn("", TimerMenu, "timer", hint: "Sleep timer"));
            tools.Children.Add(Btn("", () => Navigate("Queue"), "queue", hint: "Open queue"));
        }
        if (androidDeck) tools.Children.Add(Btn("", AndroidVolume, "volume", hint: "Android media volume"));
        else
        {
            tools.Children.Add(mute);
            if (mini) volumeBar.Width = 64;
            tools.Children.Add(volumeBar);
        }
        tools.Children.Add(Btn("", Mini, "mini", hint: mini ? "Full player" : "Mini player"));
        tools.HorizontalAlignment = HorizontalAlignment.Right;
        var rose = Color.Parse(Accent);
        footer.Background = new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, .5, RelativeUnit.Relative),
            GradientStops = [
                new GradientStop(Color.FromArgb(242, (byte)(16 + rose.R / 20), (byte)(15 + rose.G / 20), (byte)(19 + rose.B / 20)), 0),
                new GradientStop(Color.Parse("#ec121116"), .48),
                new GradientStop(Color.Parse("#f015141a"), 1)
            ]
        };
        footer.Padding = new(mini ? 14 : 32, 8);
        footer.BorderBrush = Ink("#24ffffff"); footer.BorderThickness = new(0, 1, 0, 0);
        var columns = radioDeck ? (mini ? "*,Auto,Auto" : "36*,28*,36*") : (mini ? "1*,1.25*,Auto" : "30*,40*,30*");
        footer.Child = Line(columns, now, transport, tools);
    }
}
