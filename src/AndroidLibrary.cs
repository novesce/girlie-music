// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal static partial class AndroidPlayer
{
    internal static async Task<string> ShareAsync(CancellationToken token)
    {
        if (!await Gate.WaitAsync(0, token)) throw new IOException("Another Android action is running.");
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromMinutes(4));
            var serial = await Connect(limit.Token);
            return await AndroidMusicShare.SyncAsync(serial, token);
        }
        finally { Gate.Release(); }
    }

    // The public Android media store doesn't list Apple Music subscription
    // downloads. Follow the visible library controls only on an explicit
    // request. Keep the listing in memory and never read private app files.
    internal static async Task<List<AndroidSong>> ReadDownloadsAsync(AndroidSong? play, CancellationToken token)
    {
        if (!await Gate.WaitAsync(0, token)) throw new IOException("Another Android action is running.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(4));
        try
        {
            token = deadline.Token;
            var serial = await Connect(token);
            const string retry = "Choose Open app, then go to Library in Apple Music and refresh.";
            async Task<bool> IsLibraryActivity()
            {
                if (!await Owns(serial, token)) throw new IOException("The Android profile disconnected.");
                var current = await Query(token, "-s", serial, "shell",
                    "dumpsys activity activities | grep -F topResumedActivity | head -1");
                return current.Contains(" " + Package + "/.common.MainActivity ", StringComparison.Ordinal);
            }
            if (!await IsLibraryActivity())
            {
                await StartMusic(serial, null, token);
                await Task.Delay(1200, token);
            }
            async Task<AndroidSongPage> View()
            {
                for (int i = 0; i < 3; i++)
                {
                    if (!await IsLibraryActivity()) throw new IOException(retry);
                    var raw = await Query(token, "-s", serial, "exec-out", "uiautomator", "dump", "--compressed", "/dev/tty");
                    if (raw.Contains("</hierarchy>", StringComparison.Ordinal))
                    {
                        var screen = AndroidSongPage.Parse(raw);
                        if (screen.Library != null || screen.FullPlayer || screen.LibraryRoot ||
                            screen.Songs != null || screen.SongList) return screen;
                    }
                    await Task.Delay(600, token);
                }
                throw new IOException(retry);
            }
            async Task Act(params string[] action)
            {
                if (!await IsLibraryActivity()) throw new IOException(retry);
                await RunAdb(token, true, ["-s", serial, "shell", "input", ..action]);
                await Task.Delay(450, token);
            }
            Task Tap(AndroidPoint point) => Act("tap", point.X.ToString(), point.Y.ToString());
            var page = await View();
            var result = new List<AndroidSong>();
            async Task<bool> TryPlay()
            {
                if (play == null || !page.SongList) return false;
                var match = page.Tracks.Where(r => r.Song == play).Take(2).ToArray();
                if (match.Length > 1) throw new IOException("Two downloads match. Choose the version in Android.");
                if (match.Length == 0) return false;
                await Tap(match[0].Point);
                return true;
            }
            if (await TryPlay()) return result;
            if (page.FullPlayer)
            {
                await Act("keyevent", "KEYCODE_BACK");
                page = await View();
            }
            if (!page.LibraryRoot && page.Songs == null)
            {
                await Tap(page.Library ?? throw new IOException(retry));
                page = await View();
                if (!page.LibraryRoot && page.Songs == null && page.Library is { } tab)
                {
                    // Reselect the library tab to return from its last open album.
                    await Tap(tab);
                    page = await View();
                }
            }
            if (page.Downloaded is { } downloaded)
            {
                await Tap(downloaded);
                page = await View();
            }
            if (page.Songs == null)
                throw new IOException("Open Library → Downloaded in Apple Music. Check that you’ve downloaded a song there.");
            await Tap(page.Songs.Value);
            page = await View();
            var seen = new HashSet<AndroidSong>();
            for (int i = 0; ; i++)
            {
                if (!page.SongList) throw new IOException(retry);
                if (await TryPlay()) return result;
                var count = result.Count;
                foreach (var row in page.Tracks)
                    if (seen.Add(row.Song)) result.Add(row.Song);
                if (page.Scroll is not { } scroll || result.Count == count) break;
                if (i >= 60) throw new IOException("This collection is too large to scan. Use Downloaded in Apple Music.");
                await Act("swipe", scroll.From.X.ToString(), scroll.From.Y.ToString(),
                    scroll.To.X.ToString(), scroll.To.Y.ToString(), "550");
                page = await View();
            }
            if (play != null) throw new IOException("Song unavailable in Android. Refresh the list and try again.");
            return result;
        }
        finally { Gate.Release(); }
    }
}
