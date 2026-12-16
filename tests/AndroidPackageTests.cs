// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using GirlieMusic;

internal static class AndroidPackageTests
{
    private const string Report = """
        Number of signers: 1
        Signer (minSdkVersion=33, maxSdkVersion=2147483647) certificate SHA-256 digest: 771d8674d3d9837c9edf11b11873443998f19105abcecab425ed9b8e6fefff9b
        Signer (minSdkVersion=24, maxSdkVersion=32) certificate SHA-256 digest: 88ba590ec2e1ea33c4458daf59489faee2cef297a9b4071e18cf82ef531100aa
        Source Stamp Signer certificate SHA-256 digest: unrelated
        """;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Android package check failed: " + message);
    }

    public static void Run()
    {
        var root = Directory.CreateTempSubdirectory("girlie-apkm-tests-");
        try
        {
            string archive = Path.Combine(root.FullName, "Apple Music.apkm");
            string signer = Path.Combine(root.FullName, "apksigner");
            string aapt = Path.Combine(root.FullName, "aapt2");
            File.WriteAllText(signer, "");
            File.WriteAllText(aapt, "");
            string[] files = ["base.apk", "split_config.x86_64.apk", "split_config.xhdpi.apk"];
            string[] splits = ["", "config.x86_64", "config.xhdpi"];
            string stage = "";
            int installs = 0, verified = 0, inspected = 0;
            string mode = "";
            void Pack(params string[] names)
            {
                File.Delete(archive);
                using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
                foreach (string name in names)
                {
                    using var output = zip.CreateEntry(name).Open();
                    output.WriteByte(42);
                }
            }
            Task<string> Fake(string tool, string[] args, CancellationToken token)
            {
                stage = Path.GetDirectoryName(args[^1])!;
                if (tool == "/usr/bin/adb")
                {
                    Check(verified == 3 && inspected == 3, "all APKs checked before installation");
                    Check(args.Take(4).SequenceEqual(["-s", "emulator-5554", "install-multiple", "-r"]) &&
                        args.Skip(4).Select(Path.GetFileName).SequenceEqual(files), "one emulator-only update");
                    Check(Directory.GetFiles(stage).Length == 3, "ignore unrelated contents");
                    installs++;
                    return Task.FromResult("Success");
                }
                int i = Array.IndexOf(files, Path.GetFileName(args[^1]));
                Check(i >= 0 && File.ReadAllBytes(args[^1]).SequenceEqual(new byte[] { 42 }), "fixed paths");
                if (tool == signer)
                {
                    Check(args[0] == "verify" && args.Contains("--print-certs"), "verify certificates");
                    verified++;
                    return Task.FromResult(mode switch
                    {
                        "wrong key" when i == 2 => Report.Replace("771d8674", "ffffffff"),
                        "wrong history" when i == 1 => Report.Replace("88ba590e", "00000000"),
                        "extra signer" => Report.Replace("signers: 1", "signers: 2"),
                        _ => Report
                    });
                }
                Check(tool == aapt && args.Take(2).SequenceEqual(["dump", "badging"]), "inspect signed manifest");
                inspected++;
                string id = mode == "other app" ? "com.apple.android.music.fake" : "com.apple.android.music";
                string version = mode == "mixed" && i == 1 ? "1628" : "1629";
                string split = i == 0 ? "" : $" split='{(mode == "wrong ABI" ? "config.arm64_v8a" : splits[i])}'";
                return Task.FromResult($"package: name='{id}' versionCode='{version}' versionName=''{split}\n");
            }
            void Install(string serial = "emulator-5554", CancellationToken token = default) =>
                AndroidPackage.InstallAsync(archive, serial, signer, token, Fake).GetAwaiter().GetResult();
            void Reject(string serial = "emulator-5554")
            {
                try { Install(serial); throw new Exception("Unexpected install for " + mode); }
                catch (InvalidDataException) { }
                Check(installs == 1 && !Directory.Exists(stage), "rejected before ADB and staging removed");
            }
            Pack([..files, "split_config.arm64_v8a.apk", "info.json", "extra/unselected.apk"]);
            Install();
            Check(installs == 1 && !Directory.Exists(stage), "success removes staging");
            foreach (string invalid in new[] { "phone", "192.0.2.10:5555", "emulator-5554\n", "emulator-0", "emulator-99999" })
                Reject(invalid);
            foreach (var failure in new[] { "wrong key", "wrong history", "extra signer", "other app", "mixed", "wrong ABI" })
            {
                mode = failure;
                Reject();
            }
            mode = "";
            Pack([..files, "base.apk"]);
            Reject();
            Pack("other/base.apk", files[1], files[2]);
            Reject();
            Pack(files[0], files[1]);
            Reject();
            try { Install(token: new CancellationToken(true)); throw new Exception("Cancellation ignored"); }
            catch (OperationCanceledException) { }
        }
        finally { root.Delete(true); }
    }
}
