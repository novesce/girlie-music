// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    // Only the selected player owns the transport. A suspended Android session
    // may outlive the desktop app and must not reclaim it on the next poll.
    private AndroidSession? androidNow;
    private JsonObject androidTrack = new();
    private bool isAndroid => androidNow != null;
    private bool androidDeck, checkingAndroid;
    private long sampledAt, pollAfter, switchVersion;
    private int absentReports;
    private readonly AndroidPlayer.IdleTimer androidIdle = new();
    private event Action? androidChanged;
    private bool DesktopBusy => isLocal || apple.Playing || apple.Loading || apple.Track.Count != 0;
    private double AndroidPosition => androidNow is { } s
        ? s.Position + (s.Playing ? Math.Clamp(Environment.TickCount64 - sampledAt, 0, 3000) / 1000d : 0)
        : 0;

    private void SetAndroid(AndroidSession? song)
    {
        sampledAt = Environment.TickCount64;
        absentReports = 0;
        var previous = androidNow;
        androidNow = song;
        if (song == previous) return;
        if (song?.Title != previous?.Title || song?.Artist != previous?.Artist || isAndroid != (previous != null))
            androidTrack = song == null ? new() : new JsonObject
            {
                ["kind"] = "android", ["title"] = song.Title, ["artist"] = song.Artist
            };
        if (previous?.Title != song?.Title || previous?.Artist != song?.Artist || previous?.Playing != song?.Playing)
            androidChanged?.Invoke();
        UpdatePlayback();
    }

    private async void PollAndroid(long now)
    {
        if (!AndroidPlayer.Available || now < pollAfter || checkingAndroid || switching != null || closing) return;
        var version = switchVersion;
        checkingAndroid = true;
        try
        {
            bool busy = openingAndroid || folderTask != null;
            if (busy) androidIdle.Reset();
            var song = await AndroidPlayer.SessionAsync(androidLifetime.Token, busy ? null : androidIdle);
            if (closing || version != switchVersion || switching != null) return;
            pollAfter = Environment.TickCount64 + (song != null || isAndroid ? 1500 : 6000);
            if (song == null)
            {
                if (isAndroid && ++absentReports >= 2) SetAndroid(null);
                return;
            }
            if (isAndroid || !DesktopBusy) SetAndroid(song);
            else if (song.Playing)
            {
                // A song started from the Android window while Girlie was playing.
                await ChangePlayer(async token =>
                {
                    if (await AndroidPlayer.SessionAsync(token) is { Playing: true } live)
                    {
                        await LeaveDesktop(token);
                        SetAndroid(live);
                    }
                }, desktop: false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { pollAfter = Environment.TickCount64 + 6000; }
        finally { checkingAndroid = false; }
    }

    private async Task LeaveDesktop(CancellationToken token)
    {
        if (isAndroid) return;
        if (isLocal) ReleaseLocal();
        if (apple.Playing || apple.Loading || apple.Track.Count > 0) await apple.Stop();
        token.ThrowIfCancellationRequested();
        hasSession = false;
        recorded = "";
    }

    private async Task PlayAndroidDownload(AndroidSong song, CancellationToken lifetime)
    {
        await ChangePlayer(async token =>
        {
            await LeaveDesktop(token);
            await AndroidPlayer.ReadDownloadsAsync(song, token);
            token.ThrowIfCancellationRequested();
            // A tap requests playback. Wait for the session before claiming
            // that audio is playing, since the app may first need a licence.
            SetAndroid(new AndroidSession(song.Title, song.Artist, false, 0, 0));
            pollAfter = Environment.TickCount64 + 350;
        }, desktop: false, lifetime);
    }

    private async void AndroidControl(string key)
    {
        try
        {
            await ChangePlayer(async token =>
            {
                if (key is not ("pause" or "stop") && !isAndroid)
                {
                    if (await AndroidPlayer.SessionAsync(token) == null)
                        throw new IOException("Choose a song in Downloads → Apple Music first.");
                    await LeaveDesktop(token);
                }
                await AndroidPlayer.ControlAsync(key, token);
                await Task.Delay(150, token);
                var state = await AndroidPlayer.SessionAsync(token);
                token.ThrowIfCancellationRequested();
                if (key == "stop" || state != null) SetAndroid(state);
                pollAfter = Environment.TickCount64 + 400;
            }, desktop: false);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!closing) Toast("Couldn’t control Android. Choose a song in Downloads → Apple Music."); }
    }
}
