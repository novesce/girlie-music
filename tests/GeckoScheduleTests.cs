// SPDX-License-Identifier: GPL-3.0-only
using GirlieMusic;

internal static class GeckoScheduleTests
{
    internal static void Run()
    {
        static void Check(bool ok, string why)
        {
            if (!ok) throw new Exception("Monthly Gecko schedule: " + why);
        }
        var timer = GeckoSchedule.TimerContents;
        Check(timer.Contains("OnCalendar=*-*-01 00:00:00\n") && timer.Contains("Persistent=true\n") &&
            timer.Contains("WantedBy=timers.target"), "monthly calendar and missed logins");
        foreach (bool local in new[] { true, false })
        {
            string launcher = local ? "%h/.local/bin/girlie-music" : "/usr/bin/girlie-music";
            var service = GeckoSchedule.ServiceContents(local);
            Check(service.Contains($"ExecStart=\"{launcher}\" --scheduled-gecko\n") &&
                service.Contains("Type=oneshot") && service.Contains("Restart=on-failure") &&
                service.Contains("StartLimitBurst=4"), "stable executable and bounded retries");
        }

        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(temp.FullName, "timer");
            Check(GeckoSchedule.IsManaged(path), "first opt-in");
            File.WriteAllText(path, timer);
            Check(GeckoSchedule.IsManaged(path), "idempotent opt-in");
            File.WriteAllText(path, "[Timer]\nOnCalendar=daily\n");
            Check(!GeckoSchedule.IsManaged(path), "respect custom units");
            if (OperatingSystem.IsLinux())
            {
                string link = path + "-link";
                File.CreateSymbolicLink(link, path + "-missing");
                Check(!GeckoSchedule.IsManaged(link), "reject dangling unit links");
            }
        }
        finally { temp.Delete(true); }
    }
}
