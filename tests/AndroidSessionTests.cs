// SPDX-License-Identifier: GPL-3.0-only
using GirlieMusic;

internal static class AndroidSessionTests
{
    internal static void Run()
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("Android session check failed: " + detail);
        }
        const string owner = "  Media button session is com.apple.android.music/androidx.media3.session.id.com.apple.android.music/1 (userId=0)";
        const string apple = """
                  package=com.apple.android.music
                  active=true
                  state=PlaybackState {state=PLAYING(3), position=2750, buffered position=0, speed=1.0, updated=94750, actions=255}
                  metadata: size=42, description=月の夜, ศิลปิน, Test Album
            """;
        const string assistant = """
                  package=com.google.android.googlequicksearchbox
                  active=true
                  state=PlaybackState {state=NONE(0), position=0, buffered position=0, speed=0.0, updated=5012, actions=0}
            """;
        const string paused = """
                  package=com.apple.android.music
                  active=true
                  state=PlaybackState {state=PAUSED(2), position=4000, buffered position=0, speed=1.0, updated=94750, actions=255}
                  metadata: size=42, description=Pause, Artist, Album
            """;
        static AndroidPlayer.SessionReport Read(params string[] groups) =>
            AndroidPlayer.ParseSession(string.Join("\r\n", groups) + "\r\n100.00 129.07\r\n");
        var sample = Read("package=com.android.system\nactive=false", owner, apple, assistant);
        Check(sample is { Song: { Title: "月の夜", Artist: "ศิลปิน", Playing: true, Position: 8, Duration: 0 },
            CanControl: true, Idle: false }, "boot-relative position, Google idle alongside Apple, Unicode names");
        Check(Read(owner, paused) is { Song: { Position: 4, Playing: false }, Idle: true }, "paused position stays fixed");
        Check(Read(owner, apple.Replace("94750", "100010")).Song?.Position == 2.75, "clock rounding");
        Check(Read(owner, apple.Replace("position=2750", "position=-1")).Song?.Position == 0, "unknown elapsed time");
        Check(Read(owner, apple.Replace("1.0", "0.5")).Song?.Position == 5.375, "fractional playback rate");
        Check(Read(owner, assistant, apple, apple.Replace("active=true", "active=false")).Song != null, "ignore stale records");
        Check(Read(owner, assistant) is { Song: null, Idle: true, CanControl: false }, "no Apple session");
        Check(Read(owner, apple.Replace("PLAYING(3)", "NONE(0)")) is { Song: null, Idle: true }, "empty session");
        Check(Read(owner, apple.Replace("metadata:", "missing:")) is { Song: null, Idle: false }, "missing metadata");
        var timer = new AndroidPlayer.IdleTimer();
        var boot = Guid.NewGuid();
        var quiet = Read(owner, paused, assistant);
        var competing = Read(owner, paused, assistant.Replace("NONE(0)", "PLAYING(3)"));
        var buffering = Read(owner, apple.Replace("PLAYING(3)", "BUFFERING(6)"));
        long now = 0;
        void AlmostIdle()
        {
            for (int i = 0; i < 50; i++, now += 6000)
                Check(!timer.Observe(now, boot, quiet), "require five continuous idle minutes");
        }
        AlmostIdle();
        Check(timer.Observe(now, boot, quiet), "paused hidden session expires at five minutes");
        foreach (var busy in new[] { sample, competing, buffering, default(AndroidPlayer.SessionReport) })
        {
            Check(!timer.Observe(now, boot, busy), "keep playing, buffering, competing or unreadable sessions");
            AlmostIdle();
        }
        Check(!timer.Observe(now, null, quiet), "never expire a visible or unverified device");
        AlmostIdle();
        boot = Guid.NewGuid();
        AlmostIdle();
        now += 60_000;
        AlmostIdle();
        timer.Reset();
        AlmostIdle();
        Check(timer.Observe(now, boot, Read(owner, assistant)), "expire a hidden device with no music session");
        foreach (var report in new[] {
            Read(owner, apple, apple), Read(owner, apple, assistant.Replace("NONE(0)", "PLAYING(3)")),
            Read(owner.Replace("music/", "music.fake/"), apple), Read(owner, owner, apple), Read(apple),
            Read(owner, apple.Replace("position=2750", "position=bad")),
            Read(owner, apple.Replace("2750", "๒๗๕๐")), Read(owner, apple.Replace("PLAYING(3)", "PAUSED(3)")),
            AndroidPlayer.ParseSession(owner + "\n" + apple), AndroidPlayer.ParseSession("")
        })
            Check(report is { Song: null, CanControl: false, Idle: false }, "reject ambiguous or incomplete state");
        var cancelled = new CancellationToken(canceled: true);
        try { AndroidPlayer.SessionAsync(cancelled).GetAwaiter().GetResult(); throw new Exception("Cancellation ignored."); }
        catch (OperationCanceledException) { }
        try { AndroidPlayer.PauseForDesktopAsync(cancelled).GetAwaiter().GetResult(); throw new Exception("Cancellation ignored."); }
        catch (OperationCanceledException) { }
    }
}
