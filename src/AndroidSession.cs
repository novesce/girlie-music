// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace GirlieMusic;

internal sealed record AndroidSession(string Title, string Artist, bool Playing, double Position, double Duration);

internal static partial class AndroidPlayer
{
    // Keep other apps' metadata and the rest of dumpsys on the guest. Both
    // PlaybackState.updated and /proc/uptime use Android's time since boot.
    private const string SessionQuery = """
        dumpsys media_session | sed -n '/^  Media button session is /p; /^ *package=/p; /^ *active=/p; /^ *state=PlaybackState /p; /^ *package=com\.apple\.android\.music$/,/^ *metadata:/ { /^ *metadata:/p; }'; cat /proc/uptime
        """;

    // An unreadable report is not proof that playback has stopped.
    internal readonly record struct SessionReport(AndroidSession? Song, bool CanControl, bool Idle, bool CanSleep);

    [GeneratedRegex(@"^state=PlaybackState \{state=([A-Z_]+\([0-9]+\)), position=(-?[0-9]{1,15}), buffered position=-?[0-9]+, speed=([0-9]{1,2}(?:\.[0-9]{1,8})?), updated=([0-9]{1,15})[,}]")]
    private static partial Regex PlaybackLine();

    private static AndroidSession? SongInfo(string metadata, Match state, double uptime, bool playing)
    {
        const string marker = ", description=";
        int start = metadata.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0 || metadata.Length > 4096 || metadata.Any(char.IsControl)) return null;
        var fields = metadata[(start + marker.Length)..].Split(", ", 3, StringSplitOptions.TrimEntries);
        if (fields.Length < 2 || fields[0] is "" or "null") return null;
        var pos = long.Parse(state.Groups[2].Value, CultureInfo.InvariantCulture) / 1000d;
        var updated = long.Parse(state.Groups[4].Value, CultureInfo.InvariantCulture) / 1000d;
        var speed = double.Parse(state.Groups[3].Value, CultureInfo.InvariantCulture);
        if (playing && updated > 0 && pos >= 0 && speed is > 0 and <= 4)
            pos += Math.Max(0, uptime - updated) * speed;
        // Android 15 does not include duration in its session description.
        return new(fields[0], fields[1] == "null" ? "" : fields[1], playing, Math.Max(0, pos), 0);
    }

    internal static SessionReport ParseSession(string report)
    {
        if (report.Length is 0 or > 131072) return default;
        var lines = report.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || !double.TryParse(lines[^1].Split(' ')[0], NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var uptime) || !double.IsFinite(uptime)) return default;
        const string owner = "Media button session is ";
        var owners = lines.Where(line => line.StartsWith(owner, StringComparison.Ordinal)).ToArray();
        if (owners.Length != 1) return default;
        bool target = owners[0].StartsWith(owner + Package + "/", StringComparison.Ordinal);
        bool found = false, idle = true, otherActive = false;
        AndroidSession? song = null;
        for (int i = 0; i < lines.Length;)
        {
            string package = lines[i++];
            if (!package.StartsWith("package=", StringComparison.Ordinal)) continue;
            var begin = i;
            while (i < lines.Length && !lines[i].StartsWith("package=", StringComparison.Ordinal)) i++;
            var block = lines[begin..i];
            if (block.Count(line => line.StartsWith("active=", StringComparison.Ordinal)) != 1) return default;
            if (block.Contains("active=false")) continue;
            if (!block.Contains("active=true")) return default;
            var states = block.Where(line => line.StartsWith("state=", StringComparison.Ordinal)).ToArray();
            if (states.Length != 1 || PlaybackLine().Match(states[0]) is not { Success: true } state) return default;
            var status = state.Groups[1].Value;
            if (package != "package=" + Package)
            {
                // On the Play image, Google Search can keep an active but
                // empty NONE session alongside the media-button owner.
                if (status != "NONE(0)") { target = false; otherActive = true; }
                continue;
            }
            if (found) return default;
            found = true;
            idle = status is "PAUSED(2)" or "STOPPED(1)" or "NONE(0)" or "ERROR(7)";
            if (!idle && status is not ("PLAYING(3)" or "FAST_FORWARDING(4)" or "REWINDING(5)" or
                "BUFFERING(6)" or "CONNECTING(8)" or "SKIPPING_TO_PREVIOUS(9)" or "SKIPPING_TO_NEXT(10)" or
                "SKIPPING_TO_QUEUE_ITEM(11)")) return default;
            if (!idle || status == "PAUSED(2)")
            {
                var metadata = block.Where(line => line.StartsWith("metadata: size=", StringComparison.Ordinal)).ToArray();
                if (metadata.Length == 1) song = SongInfo(metadata[0], state, uptime, !idle);
            }
        }
        return new(target ? song : null, target && found, idle, idle && !otherActive);
    }

    private static async Task<SessionReport> ReadSessionAsync(string serial, CancellationToken token) =>
        ParseSession(await Query(token, "-s", serial, "shell", SessionQuery));

    internal static async Task<bool> CanControlAsync(string serial, CancellationToken token) =>
        (await ReadSessionAsync(serial, token)).CanControl;

    internal static async Task<AndroidSession?> SessionAsync(CancellationToken token, IdleTimer? timer = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Available) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var serial = await Running(limit.Token);
            if (serial == null) { timer?.Reset(); return null; }
            var state = await ReadSessionAsync(serial, limit.Token);
            if (timer != null && timer.Observe(Environment.TickCount64, HiddenMarker(), state))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(30));
                if (await TrySleepAsync(serial, timer, limit.Token)) return null;
            }
            return state.Song;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { timer?.Reset(); return null; }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { timer?.Reset(); return null; }
    }

    internal static async Task<bool> PauseForDesktopAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Available) return true;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var ct = limit.Token;
            var serial = await Running(ct);
            if (serial == null) return true;
            var state = await ReadSessionAsync(serial, ct);
            if (state.Idle) return true;
            if (!state.CanControl || !await Owns(serial, ct)) return false;
            // Always send an explicit pause. A toggle could resume a song
            // the listener just paused while the desktop was changing tracks.
            await RunAdb(ct, true, "-s", serial, "shell", "cmd", "media_session", "dispatch", "pause");
            limit.CancelAfter(TimeSpan.FromSeconds(1));
            while (true)
            {
                await Task.Delay(75, ct);
                if (!await Owns(serial, ct)) return false;
                if ((await ReadSessionAsync(serial, ct)).Idle) return true;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { return false; }
    }
}
