// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace GirlieMusic;

// Android owns sign-in, playback and offline data. Only talk to our named
// local emulator. A USB phone or another AVD must never receive an install.
internal static partial class AndroidPlayer
{
    private const string Package = "com.apple.android.music";
    private const string PlayImage = "system-images/android-35/google_apis_playstore/x86_64";
    private const string BaseImage = "system-images/android-35/default/x86_64";
    // Different system images must never share a writable data partition.
    private static readonly bool UsePlay = File.Exists(Path.Combine(Sdk, PlayImage, "system.img"));
    internal static string Profile => UsePlay ? "GirlieMusic_Play_API35" : "GirlieMusic_API35";
    private static string Image => UsePlay ? PlayImage : BaseImage;
    private static string Root => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "girlie-music", "android-player");
    private static string Sdk => Environment.GetEnvironmentVariable("GIRLIE_ANDROID_SDK") is { } custom &&
        Path.IsPathFullyQualified(custom) ? custom : Path.Combine(Root, "sdk");
    private static string AvdHome => Path.Combine(Root, "avd");
    private static string Emulator => Path.Combine(Sdk, "emulator", "emulator");
    private const string Adb = "/usr/bin/adb";
    internal static bool Available { get; } = File.Exists(Emulator) && File.Exists(Adb) &&
        File.Exists(Path.Combine(Sdk, Image, "system.img"));
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static string SongUrl(string id, string market)
    {
        if (id.Length is < 1 or > 20 || id[0] == '0' || !id.All(char.IsAsciiDigit))
            throw new ArgumentException("Choose a catalog song.");
        var region = market.Length == 2 && market.All(char.IsAsciiLetterLower) ? market + "/" : "";
        return $"https://music.apple.com/{region}song/{id}";
    }

    // ADB sends shell commands to a remote shell. Every argument used with
    // 'shell' below is either fixed or built entirely from validated IDs.
    internal static IEnumerable<string> Emulators(string text) =>
        text.Split('\n').Select(line => line.Trim().Split('\t'))
            .Where(row => row is [_, "device"] && Regex.IsMatch(row[0], @"\Aemulator-[0-9]{4,5}\z"))
            .Select(row => row[0]);

    private static void LocalServer(ProcessStartInfo start)
    {
        foreach (var key in new[] { "ADB_SERVER_SOCKET", "ANDROID_ADB_SERVER_ADDRESS", "ANDROID_ADB_SERVER_PORT" })
            start.Environment.Remove(key);
    }

    private static Task<string> Query(CancellationToken token, params string[] args) =>
        RunAdb(token, false, args);

    private static async Task<string> RunAdb(CancellationToken token, bool requireSuccess, params string[] args)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var start = new ProcessStartInfo(Adb) { UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true };
        LocalServer(start);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var child = Process.Start(start) ?? throw new IOException("Couldn’t start ADB.");
        var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = child.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await child.WaitForExitAsync(timeout.Token);
            await error;
            var result = (await output).Trim();
            if (child.ExitCode == 0) return result;
            if (requireSuccess) throw new IOException("Android couldn’t run the playback control.");
            return "";
        }
        finally { if (!child.HasExited) child.Kill(); }
    }

    internal static bool IsProfile(string name, string path) =>
        name.Replace("\r", "").Trim() == Profile + "\nOK" &&
        path.Replace("\r", "").Trim() == Path.Combine(AvdHome, Profile + ".avd") + "\nOK";

    internal static async Task<bool> Owns(string serial, CancellationToken token) => IsProfile(
        await Query(token, "-s", serial, "emu", "avd", "name"),
        await Query(token, "-s", serial, "emu", "avd", "path"));

    private static async Task<string?> Running(CancellationToken token)
    {
        foreach (var serial in Emulators(await Query(token, "devices")))
            if (await Owns(serial, token)) return serial;
        return null;
    }

    private static void Configure()
    {
        if (!OperatingSystem.IsLinux() || !Available)
            throw new IOException("Set up Android 15, the Android Emulator and ADB first. See the Girlie Music README.");
        var home = Path.Combine(AvdHome, Profile + ".avd");
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(home, mode);
        Directory.CreateDirectory(Path.Combine(Root, "emulator-user"), mode);
        static void Create(string path, string text)
        {
            if (File.Exists(path)) return;
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file);
            writer.WriteLine(text);
        }
        Create(Path.Combine(AvdHome, Profile + ".ini"), $"avd.ini.encoding=UTF-8\npath={home}\ntarget=android-35");
        Create(Path.Combine(home, "config.ini"), $"""
            AvdId={Profile}
            avd.ini.displayname=Girlie Music
            abi.type=x86_64
            hw.cpu.arch=x86_64
            hw.cpu.ncore=2
            hw.ramSize=3072
            hw.keyboard=yes
            hw.audioInput=no
            hw.audioOutput=yes
            hw.camera.back=none
            hw.camera.front=none
            hw.gpu.enabled=yes
            hw.gpu.mode=auto
            hw.lcd.width=900
            hw.lcd.height=1440
            hw.lcd.density=320
            hw.mainKeys=no
            disk.dataPartition.size=16G
            image.sysdir.1={Image}/
            tag.id={(UsePlay ? "google_apis_playstore" : "default")}
            tag.display={(UsePlay ? "Google Play" : "Default")}
            showDeviceFrame=no
            skin.name=900x1440
            skin.path=_no_skin
            PlayStore.enabled={(UsePlay ? "true" : "false")}
            """);
    }

    internal static ProcessStartInfo EmulatorStart(bool hidden = false)
    {
        var start = new ProcessStartInfo(Emulator) { UseShellExecute = false, WorkingDirectory = Root };
        LocalServer(start);
        start.Environment["QT_QPA_PLATFORM"] = "xcb";
        // Android mixes at 48 kHz and delivers 544 frames about every 11.3 ms.
        // Polling at 100 Hz can exhaust the guest queue and insert a short
        // silence pad every few callbacks. Give it 20 ms between mixer runs.
        start.Environment["QEMU_AUDIO_DAC_FIXED_FREQ"] = "48000";
        start.Environment["QEMU_AUDIO_TIMER_PERIOD"] = "50";
        start.Environment["QEMU_PA_SAMPLES"] = "4096";
        start.Environment["PULSE_LATENCY_MSEC"] = "144";
        // Override the SwiftShader setting in existing profiles too. Avoid
        // rewriting an existing AVD or changing the desktop audio service.
        var gpu = Environment.GetEnvironmentVariable("GIRLIE_ANDROID_GPU") switch
        {
            "software" => "software",
            "auto" => "auto",
            _ => "host"
        };
        foreach (var arg in new[] { "-avd", Profile, "-gpu", gpu, "-accel", "on", "-no-metrics", "-no-snapshot", "-no-boot-anim" })
            start.ArgumentList.Add(arg);
        // The headless (-no-window) binary in the Linux SDK lacks PulseAudio.
        // The hidden Qt renderer keeps audio working without mapping a window.
        if (hidden) start.ArgumentList.Add("-qt-hide-window");
        start.Environment["ANDROID_HOME"] = Sdk;
        start.Environment["ANDROID_SDK_ROOT"] = Sdk;
        start.Environment["ANDROID_AVD_HOME"] = AvdHome;
        start.Environment["ANDROID_EMULATOR_HOME"] = Path.Combine(Root, "emulator-user");
        return start;
    }

    private static Process Start(bool hidden) => Process.Start(EmulatorStart(hidden)) ??
        throw new IOException("Couldn’t start the Android emulator.");

    internal sealed class MissingPackage() : IOException("Choose your Apple Music APKM to finish setup.");
    internal sealed class WindowChange() : IOException("Use --stop-android before switching Android window modes.");

    private static string HiddenBoot => Path.Combine(Root, Profile + ".hidden");
    private static async Task<string> BootId(string serial, CancellationToken token)
    {
        var id = await Query(token, "-s", serial, "shell", "cat", "/proc/sys/kernel/random/boot_id");
        if (!Guid.TryParseExact(id, "D", out _)) throw new IOException("Couldn’t identify the running Android session.");
        return id;
    }

    private static async Task ShutDown(string serial, CancellationToken token)
    {
        if (!await Owns(serial, token)) throw new IOException("The Android profile changed.");
        await Query(token, "-s", serial, "emu", "kill");
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(500, token);
            if (!await Owns(serial, token)) { await Task.Delay(1800, token); return; }
        }
        throw new IOException("Android is still closing. Try again.");
    }

    internal static async Task StopAsync(CancellationToken token)
    {
        if (!await Gate.WaitAsync(0, token)) throw new IOException("Another Android action is running.");
        try
        {
            var serial = await Running(token);
            if (serial != null) await ShutDown(serial, token);
        }
        finally { Gate.Release(); }
    }

    // A library refresh or shared-folder sync reuses either mode. On cold
    // start both run invisibly. Only an explicit window request changes mode.
    private static async Task<string> Connect(CancellationToken token, bool? hidden = null, bool restart = false)
    {
        Configure();
        var serial = await Running(token);
        if (serial != null && hidden.HasValue)
        {
            var marker = File.Exists(HiddenBoot) ? await File.ReadAllTextAsync(HiddenBoot, token) : "";
            // The UI can be closed while a guest is still booting. In that
            // case don't mistake an unmarked background process for a window.
            if (marker == "starting" || (marker == await BootId(serial, token)) != hidden.Value)
            {
                if (!restart) throw new WindowChange();
                await ShutDown(serial, token);
                serial = null;
            }
        }
        if (serial == null && hidden != false) await File.WriteAllTextAsync(HiddenBoot, "starting", token);
        using var emulator = serial == null ? Start(hidden ?? true) : null;
        while (true)
        {
            serial ??= await Running(token);
            if (serial != null && await Query(token, "-s", serial, "shell", "getprop", "sys.boot_completed") == "1")
            {
                if (emulator != null)
                {
                    if (hidden == false) File.Delete(HiddenBoot);
                    else
                    {
                        var id = await BootId(serial, token);
                        var temp = HiddenBoot + "." + Guid.NewGuid().ToString("N");
                        await File.WriteAllTextAsync(temp, id, token);
                        File.Move(temp, HiddenBoot, true);
                    }
                }
                return serial;
            }
            if (emulator is { HasExited: true, ExitCode: not 0 })
                throw new IOException("Android didn’t start. Check KVM access and the Android 15 installation.");
            await Task.Delay(1000, token);
        }
    }

    internal static async Task OpenAsync(string? package, string? songId, string market, CancellationToken token,
        bool hidden = false, bool restart = false)
    {
        var link = songId == null ? null : SongUrl(songId, market);
        if (!await Gate.WaitAsync(0, token)) throw new IOException("Android is already starting.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(4));
            token = timeout.Token;
            var serial = await Connect(token, hidden, restart);
            if (package != null)
                await AndroidPackage.InstallAsync(Path.GetFullPath(package), serial,
                    Path.Combine(Sdk, "build-tools", "35.0.1", "apksigner"), token);
            await StartMusic(serial, link, token);
        }
        finally { Gate.Release(); }
    }

    private static async Task StartMusic(string serial, string? link, CancellationToken token)
    {
        if (!await Owns(serial, token))
            throw new IOException("The Girlie Android profile disconnected.");
        if (!(await Query(token, "-s", serial, "shell", "pm", "path", Package)).StartsWith("package:", StringComparison.Ordinal))
            throw new MissingPackage();
        const string activity = Package + "/.common.MainActivity";
        var result = link == null
            ? await Query(token, "-s", serial, "shell", "am", "start", "-W", "-n", activity,
                "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER")
            : await Query(token, "-s", serial, "shell", "am", "start", "-W", "-n", activity,
                "-a", "android.intent.action.VIEW", "-d", link);
        if (!result.Contains("Status: ok", StringComparison.Ordinal) || result.Contains("Error:", StringComparison.Ordinal))
            throw new IOException("Android couldn’t open Apple Music. Check the installed app.");
    }

    internal static bool MusicOnly(string sessions)
    {
        var lines = sessions.Replace("\r", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return lines is ["Sessions:", var row] && row.EndsWith(", package=" + Package, StringComparison.Ordinal);
    }

    internal static async Task ControlAsync(string key, CancellationToken token)
    {
        if (key is not ("play-pause" or "previous" or "next" or "play" or "pause" or "stop"))
            throw new ArgumentException("Invalid playback control.");
        var serial = await Running(token);
        if (serial == null || !MusicOnly(await Query(token, "-s", serial, "shell", "cmd", "media_session", "list-sessions")))
            throw new IOException("Start a song in Apple Music on Android first.");
        await RunAdb(token, true, "-s", serial, "shell", "cmd", "media_session", "dispatch", key);
    }

    internal static (int Value, int Max) ParseVolume(string report)
    {
        var match = Regex.Match(report, @"\bvolume is ([0-9]{1,3}) in range \[0\.\.([0-9]{1,3})\]");
        if (match.Success && int.TryParse(match.Groups[1].Value, out int value) &&
            int.TryParse(match.Groups[2].Value, out int max) && max > 0 && value <= max)
            return (value, max);
        throw new IOException("Couldn’t read Android media volume.");
    }

    internal static async Task<(int Value, int Max)> MediaVolumeAsync(int step, CancellationToken token)
    {
        if (step is < -1 or > 1) throw new ArgumentOutOfRangeException(nameof(step));
        var serial = await Running(token);
        if (serial == null || !MusicOnly(await Query(token, "-s", serial, "shell", "cmd", "media_session", "list-sessions")))
            throw new IOException("Open Apple Music in Android first.");
        // STREAM_MUSIC belongs to the dedicated guest. Never write a saved level
        // at startup or apply a change to Linux or the listening device.
        if (step != 0)
        {
            // This Play image acknowledges media_session --adj without changing
            // the mixer. Only use a volume key when it targets playing media.
            var visible = await Query(token, "-s", serial, "shell",
                "dumpsys activity activities | grep -F topResumedActivity | head -1");
            var active = await Query(token, "-s", serial, "shell",
                "dumpsys audio | grep -F 'state:started' | grep -F 'usage=USAGE_MEDIA' | head -1");
            if (!visible.Contains(" " + Package + "/", StringComparison.Ordinal) ||
                !active.Contains("usage=USAGE_MEDIA", StringComparison.Ordinal) || !await Owns(serial, token))
                throw new IOException("Play a song in Apple Music in Android first.");
            await RunAdb(token, true, "-s", serial, "shell", "input", "keyevent",
                step > 0 ? "KEYCODE_VOLUME_UP" : "KEYCODE_VOLUME_DOWN");
            await Task.Delay(200, token);
        }
        return ParseVolume(await Query(token, "-s", serial, "shell", "cmd", "media_session",
            "volume", "--stream", "3", "--get"));
    }

    internal static async Task<int> Command(string[] args)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        try
        {
            if (args is ["--stop-android"])
            {
                await StopAsync(stop.Token);
                return 0;
            }
            if (args is ["--sync-music"])
            {
                Console.WriteLine(await ShareAsync(stop.Token));
                return 0;
            }
            if (args is ["--android-downloads"])
            {
                var songs = await ReadDownloadsAsync(null, stop.Token);
                Console.WriteLine($"Apple Music downloads found: {songs.Count}");
                return 0;
            }
            if (args is ["--install-android-runtime"] or ["--check-android-runtime"])
            {
                if (args[0] == "--install-android-runtime")
                    await AndroidRuntimeFiles.InstallAsync(new Progress<string>(Console.WriteLine), stop.Token);
                if (!await AndroidRuntimeProbe.CheckAsync(stop.Token))
                    throw new IOException("Android runtime verification or isolated loading failed. Check the files, bubblewrap and GCC.");
                Console.WriteLine("Runtime loaded in isolation. This checks native compatibility only. No sign-in or playback.");
                return 0;
            }
            if (args is ["--install-apkm", _]) await OpenAsync(args[1], null, "", stop.Token);
            else if (args is ["--android-background"])
                await OpenAsync(null, null, "", stop.Token, hidden: true, restart: true);
            else if (args is ["--android"] or ["--android", _]) await OpenAsync(null, args.ElementAtOrDefault(1), "", stop.Token);
            else throw new ArgumentException("Use --install-apkm FILE or --android [SONG_ID].");
            Console.WriteLine("Sent the request to Apple Music in the Girlie Android profile.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex is OperationCanceledException ? "Android operation timed out." : ex.Message);
            return 1;
        }
    }
}
