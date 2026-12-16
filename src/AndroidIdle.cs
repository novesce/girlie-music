// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal static partial class AndroidPlayer
{
    // The desktop poller owns this timer. Neither CLI commands nor playback
    // controls start a second timer, and polling never boots an emulator.
    internal sealed class IdleTimer
    {
        private long since, last;
        private Guid? boot;
        internal void Reset() => boot = null;

        internal bool Observe(long now, Guid? hidden, SessionReport state)
        {
            if (!state.CanSleep || hidden == null) { Reset(); return false; }
            // Polls normally arrive 1.5–6 seconds apart. A suspended or
            // stalled desktop cannot vouch for playback during a long gap.
            if (hidden != boot || now - last > 20_000) since = now;
            boot = hidden;
            last = now;
            return now - since >= 300_000;
        }
    }

    private static Guid? HiddenMarker()
    {
        try
        {
            var file = new FileInfo(HiddenBoot);
            if (file.Exists && file.Length == 36 && file.LinkTarget == null &&
                Guid.TryParseExact(File.ReadAllText(file.FullName), "D", out var id)) return id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private static async Task<bool> TrySleepAsync(string serial, IdleTimer timer, CancellationToken token)
    {
        if (!await Gate.WaitAsync(0, token)) { timer.Reset(); return false; }
        try
        {
            // The emulator can have restarted or the port could have been
            // reused. Prove ownership, window mode and idleness again.
            if (!await Owns(serial, token) || HiddenMarker() is not Guid hidden ||
                Guid.Parse(await BootId(serial, token)) != hidden) return false;
            var report = await ReadSessionAsync(serial, token);
            if (HiddenMarker() != hidden || !timer.Observe(Environment.TickCount64, hidden, report))
                return false;
            await ShutDown(serial, token);
            return true;
        }
        finally { timer.Reset(); Gate.Release(); }
    }
}
