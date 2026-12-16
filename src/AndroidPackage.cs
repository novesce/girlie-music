// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GirlieMusic;

// The APKM container and its info.json are untrusted. Install only the three
// Apple Music APKs for the x86_64, 320 dpi, Android 35 emulator.
internal static class AndroidPackage
{
    private const string Adb = "/usr/bin/adb";
    // Apple's original signing certificate is published in
    // https://music.apple.com/.well-known/assetlinks.json . The Android 13+
    // Play signing certificate is linked by the verified v3.1 key rotation.
    private const string Original = "88ba590ec2e1ea33c4458daf59489faee2cef297a9b4071e18cf82ef531100aa";
    private const string Rotated = "771d8674d3d9837c9edf11b11873443998f19105abcecab425ed9b8e6fefff9b";
    private static readonly (string File, string Split)[] Parts =
    [
        ("base.apk", ""), ("split_config.x86_64.apk", "config.x86_64"), ("split_config.xhdpi.apk", "config.xhdpi")
    ];

    internal static Task InstallAsync(string path, string serial, string apksigner, CancellationToken token) =>
        Task.Run(() => InstallAsync(path, serial, apksigner, token, async (tool, args, ct) =>
        {
            // ADB can reuse an emulator port while the SDK checks all three signatures.
            if (tool == Adb && !await AndroidPlayer.Owns(serial, ct))
                throw new IOException("The Girlie Android profile disconnected before installation.");
            return await Run(tool, args, ct);
        }), token);

    // Tests replace process execution so they can never install to a device.
    internal static async Task InstallAsync(string path, string serial, string apksigner, CancellationToken token,
        Func<string, string[], CancellationToken, Task<string>> run)
    {
        token.ThrowIfCancellationRequested();
        if (!Regex.IsMatch(serial, @"\Aemulator-[1-9][0-9]{0,4}\z") || !ushort.TryParse(serial[9..], out _))
            throw new InvalidDataException("Choose a local Android emulator.");
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path) || new FileInfo(path) is { LinkTarget: not null } or { Length: <= 0 or > 512 * 1024 * 1024 })
            throw new InvalidDataException("Choose an Apple Music APKM file up to 512 MiB.");
        if (!Path.IsPathFullyQualified(apksigner) || Path.GetFileName(apksigner) != "apksigner")
            throw new InvalidDataException("Choose apksigner from Android SDK Build Tools 35.0.1.");
        var aapt = Path.Combine(Path.GetDirectoryName(apksigner)!, "aapt2");
        if (!File.Exists(apksigner) || !File.Exists(aapt))
            throw new FileNotFoundException("Install Android SDK Build Tools 35.0.1 with apksigner and aapt2.");

        var dir = Directory.CreateTempSubdirectory("girlie-apkm-");
        try
        {
            // No -d, uninstall, or signature override. Android's package manager
            // must accept the entire update with the existing app data intact.
            List<string> args = ["-s", serial, "install-multiple", "-r"];
            string? version = null;
            using var archive = ZipFile.OpenRead(path);
            foreach (var (name, split) in Parts)
            {
                token.ThrowIfCancellationRequested();
                var file = Path.Combine(dir.FullName, name);
                await ExtractAsync(archive, name, file, token);
                var report = await run(apksigner, ["verify", "--verbose", "--print-certs",
                    "--min-sdk-version", "32", "--max-sdk-version", "35", file], token);
                CheckSigning(report);
                string manifest = await run(aapt, ["dump", "badging", file], token);
                string code = CheckPackage(manifest, split);
                version ??= code;
                if (version != code) throw new InvalidDataException("Apple Music APK versions differ.");
                args.Add(file);
            }
            token.ThrowIfCancellationRequested();
            await run(Adb, args.ToArray(), token);
        }
        finally { dir.Delete(true); }
    }

    private static async Task ExtractAsync(ZipArchive archive, string name, string target, CancellationToken token)
    {
        // No archive path is used for a filesystem operation.
        var entries = archive.Entries.Where(e => e.FullName == name).Take(2).ToArray();
        if (entries.Length != 1 || entries[0].Length is <= 0 or > 192 * 1024 * 1024)
            throw new InvalidDataException($"Expected exactly one valid {name} in Apple Music APKM.");
        using var input = entries[0].Open();
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        var chunk = new byte[65536];
        long remaining = entries[0].Length;
        while (await input.ReadAsync(chunk, token) is > 0 and var count)
        {
            remaining -= count;
            if (remaining < 0) throw new InvalidDataException("Apple Music APK exceeded its declared size.");
            await output.WriteAsync(chunk.AsMemory(0, count), token);
        }
        if (remaining != 0) throw new InvalidDataException("Apple Music APK is incomplete.");
    }

    private static void CheckSigning(string report)
    {
        var lines = report.Split('\n', StringSplitOptions.TrimEntries);
        var certs = lines.Where(s => s.StartsWith("Signer ", StringComparison.Ordinal) &&
            s.Contains(" certificate SHA-256 digest: ", StringComparison.Ordinal)).ToArray();
        if (!lines.Contains("Number of signers: 1") || certs.Length != 2 ||
            !certs.Contains("Signer (minSdkVersion=24, maxSdkVersion=32) certificate SHA-256 digest: " + Original) ||
            !certs.Contains("Signer (minSdkVersion=33, maxSdkVersion=2147483647) certificate SHA-256 digest: " + Rotated))
            throw new InvalidDataException("The APK does not match the trusted Apple Music signing certificates.");
    }

    private static string CheckPackage(string report, string expected)
    {
        string line = new StringReader(report).ReadLine() ?? "";
        var package = Regex.Match(line, @"^package: name='com\.apple\.android\.music' versionCode='([1-9][0-9]{0,9})'");
        var split = Regex.Match(line, @" split='([^']+)'");
        if (!package.Success || split.Groups[1].Value != expected)
            throw new InvalidDataException("The APKM contains a different app or incompatible split.");
        return package.Groups[1].Value;
    }

    private static async Task<string> Run(string tool, string[] args, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var info = new ProcessStartInfo(tool)
        {
            WorkingDirectory = "/", UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        foreach (var key in new[] { "ADB_SERVER_SOCKET", "ANDROID_ADB_SERVER_ADDRESS", "ANDROID_ADB_SERVER_PORT",
            "JAVA_TOOL_OPTIONS", "_JAVA_OPTIONS", "JDK_JAVA_OPTIONS" }) info.Environment.Remove(key);
        info.Environment["PATH"] = "/usr/bin:/bin";
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new IOException("Could not start Android SDK tools.");
        process.StandardInput.Close();
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        try
        {
            var report = new StringBuilder();
            var chunk = new char[4096];
            while (await process.StandardOutput.ReadAsync(chunk, deadline.Token) is > 0 and var n)
            {
                if (report.Length + n > 65536) throw new InvalidDataException("Unexpected Android SDK output.");
                report.Append(chunk, 0, n);
            }
            await process.WaitForExitAsync(deadline.Token);
            if (process.ExitCode != 0)
                throw new InvalidDataException(tool == Adb
                    ? "Android declined the Apple Music installation. Check the emulator and installed version."
                    : "Cannot verify this Apple Music APK. Check your APKM, Android Build Tools and Java.");
            return report.ToString();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Android SDK tools took too long to respond.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                await process.WaitForExitAsync();
            }
            await errors;
        }
    }
}
