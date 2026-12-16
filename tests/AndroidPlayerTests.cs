// SPDX-License-Identifier: GPL-3.0-only
using GirlieMusic;

internal static class AndroidPlayerTests
{
    public static void Run()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Android player check failed: " + message);
        }

        Check(AndroidPlayer.SongUrl("123", "th") == "https://music.apple.com/th/song/123", "country and ID");
        Check(AndroidPlayer.SongUrl("345", "th/invalid") == "https://music.apple.com/song/345", "ignore invalid region");
        foreach (var value in new[] { "", "0", "034", "123\n", "ra.123", "x&y", "１２", new string('1', 21) })
        {
            try { AndroidPlayer.SongUrl(value, "us"); throw new Exception("Accepted an invalid catalog ID."); }
            catch (ArgumentException) { }
        }

        var devices = "List of devices attached\nemulator-5554\tdevice\r\nemulator-5556\toffline\n" +
            "emulator-5558\tunauthorized\nphone\tdevice\n192.0.2.1:2222\tdevice\nemulator-5554;id\tdevice\n";
        Check(AndroidPlayer.Emulators(devices).SequenceEqual(["emulator-5554"]), "target online local emulators only");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        string name = AndroidPlayer.Profile + "\r\nOK\r\n";
        string path = Path.Combine(home, "girlie-music", "android-player", "avd", AndroidPlayer.Profile + ".avd") + "\r\nOK\r\n";
        Check(AndroidPlayer.IsProfile(name, path), "dedicated AVD");
        Check(!AndroidPlayer.IsProfile("Other\nOK", path) && !AndroidPlayer.IsProfile(name, "/other\nOK") &&
            !AndroidPlayer.IsProfile(name, path + "KO"), "name and path must both match");
        var desktopLatency = Environment.GetEnvironmentVariable("PULSE_LATENCY_MSEC");
        var emulator = AndroidPlayer.EmulatorStart();
        var background = AndroidPlayer.EmulatorStart(hidden: true);
        Check(!emulator.ArgumentList.Contains("-qt-hide-window") &&
            background.ArgumentList.SequenceEqual(emulator.ArgumentList.Append("-qt-hide-window")) &&
            !background.ArgumentList.Contains("-no-window") &&
            background.Environment["QEMU_AUDIO_DAC_FIXED_FREQ"] == "48000",
            "hide the window without changing the profile or disabling sound");
        Check(emulator.Environment["QEMU_AUDIO_DAC_FIXED_FREQ"] == "48000" &&
            emulator.Environment["QEMU_AUDIO_TIMER_PERIOD"] == "50" &&
            emulator.Environment["QEMU_PA_SAMPLES"] == "4096" &&
            emulator.Environment["PULSE_LATENCY_MSEC"] == "144", "Android mixer timing");
        Check(Environment.GetEnvironmentVariable("PULSE_LATENCY_MSEC") == desktopLatency &&
            emulator.ArgumentList.Contains("-gpu") && emulator.ArgumentList.Contains(AndroidPlayer.Profile) &&
            !emulator.ArgumentList.Contains("-wipe-data"), "preserve desktop and guest data");
        const string session = "Sessions:\n  tag=androidx.media3.session.id.com.apple.android.music, package=com.apple.android.music\n";
        Check(AndroidPlayer.MusicOnly(session), "single Apple Music session");
        Check(AndroidPlayer.ParseVolume("[V] Connecting to AudioService\r\n[V] volume is 5 in range [0..15]\r\n") == (5, 15)
            && AndroidPlayer.ParseVolume("volume is 0 in range [0..15]") == (0, 15)
            && AndroidPlayer.ParseVolume("volume is 15 in range [0..15]") == (15, 15), "guest media volume");
        foreach (var bad in new[] { "", "volume is 8 in range [0..7]", "volume is 0 in range [0..0]", "volume is -2 in range [0..15]" })
        {
            try { AndroidPlayer.ParseVolume(bad); throw new Exception("Invalid Android volume accepted."); }
            catch (IOException) { }
        }
        Check(!AndroidPlayer.MusicOnly(session + "tag=game, package=com.example.game") &&
            !AndroidPlayer.MusicOnly("Sessions:\n") && !AndroidPlayer.MusicOnly(session.Trim() + ".other"),
            "never control another session");
    }
}
