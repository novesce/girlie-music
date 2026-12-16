using GirlieMusic;
using System.Diagnostics;

internal static class AndroidMusicShareTests
{
    public static void Run()
    {
        if (!OperatingSystem.IsLinux()) return;
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("Music share test failed: " + name);
        }

        var root = Directory.CreateTempSubdirectory("girlie-share-test-");
        try
        {
            var host = Path.Combine(root.FullName, "Girlie Shared");
            var guest = Path.Combine(root.FullName, "device", "Music", "GirlieShared");
            var device = "'" + Path.Combine(root.FullName, "device").Replace("'", "'\\''") + "'";
            // Run the same quoting, hashing, binary pipes and publication scripts
            // against an isolated throwaway directory. No emulator is contacted.
            Task<string> Local(string script, Stream? input, Stream? output, CancellationToken token)
            {
                var start = new ProcessStartInfo("/bin/sh");
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add(script.Replace("/sdcard", device));
                return AndroidMusicShare.RunAsync(start, input, output, token);
            }
            string Sync(CancellationToken token = default) =>
                AndroidMusicShare.SyncAsync(host, Local, token).GetAwaiter().GetResult();
            Check(Sync().Contains("To Android 0"), "empty folders");
            const string upload = "- artist's $(echo x) เพลง.flac";
            const string download = "a' ; $(true) 世界.mp3";
            const string conflict = "collision.wav";
            var bytes = new byte[150001];
            new Random(42).NextBytes(bytes);
            void Write(string dir, string name, byte[] data) => File.WriteAllBytes(Path.Combine(dir, name), data);
            Write(host, upload, bytes);
            Write(guest, download, bytes);
            Write(host, conflict, [1]);
            Write(guest, conflict, [2]);
            Write(host, "not audio.txt", [3]);
            Write(guest, ".hidden.wav", [4]);
            Directory.CreateDirectory(Path.Combine(host, "nested"));
            Write(host, "nested/ignored.aac", [5]);
            File.CreateSymbolicLink(Path.Combine(host, "linked.mp3"), upload);
            File.CreateSymbolicLink(Path.Combine(guest, "linked.wav"), download);
            var first = Sync();
            Check(first.Contains("To Android 1 · To Linux 1") && first.Contains("Skipped 2"), "transfer counts");
            Check(File.ReadAllBytes(Path.Combine(guest, upload)).SequenceEqual(bytes) &&
                  File.ReadAllBytes(Path.Combine(host, download)).SequenceEqual(bytes), "binary data and shell quoting");
            Check(File.ReadAllBytes(Path.Combine(host, conflict))[0] == 1 &&
                  File.ReadAllBytes(Path.Combine(guest, conflict))[0] == 2, "preserve conflicting files");
            Check(!File.Exists(Path.Combine(guest, "linked.mp3")) && !File.Exists(Path.Combine(host, "linked.wav")) &&
                  !File.Exists(Path.Combine(host, ".hidden.wav")) && !Directory.Exists(Path.Combine(guest, "nested")) &&
                  !File.Exists(Path.Combine(guest, "not audio.txt")), "ignore links, hidden and unrelated files");
            Check(AndroidMusicShare.LocalFiles(host).ToHashSet().SetEquals(new[] { upload, download, conflict }
                .Select(name => Path.Combine(host, name))), "visible audio files only");
            Check(Sync().Contains("To Android 0 · To Linux 0 · Unchanged 2"), "idempotent");
            foreach (var bad in new[] { "../outside.flac", "/absolute.mp3", ".secret.wav", "song\n.mp3", "a\\b.wav", "dir/clip.aac" })
                Check(!AndroidMusicShare.AudioName(bad), "unsafe filename");
            var link = Path.Combine(root.FullName, "redirect");
            Directory.CreateSymbolicLink(link, host);
            try { AndroidMusicShare.EnsureFolder(Path.Combine(link, "child")); throw new Exception("Accepted linked parent"); }
            catch (IOException) { }
            try { Sync(new CancellationToken(true)); throw new Exception("Cancellation ignored"); }
            catch (OperationCanceledException) { }
            Write(guest, "new.opus", [1, 2, 3]);
            Task<string> Truncated(string script, Stream? input, Stream? output, CancellationToken ct)
            {
                if (output == null) return Local(script, input, output, ct);
                output.WriteByte(1);
                return Task.FromResult("");
            }
            try { AndroidMusicShare.SyncAsync(host, Truncated, default).GetAwaiter().GetResult(); throw new Exception("Short copy accepted"); }
            catch (IOException) { }
            Check(!File.Exists(Path.Combine(host, "new.opus")), "no truncated files");
            Task<string> Interrupted(string script, Stream? input, Stream? output, CancellationToken ct)
            {
                if (output == null) return Local(script, input, output, ct);
                output.WriteByte(1);
                throw new OperationCanceledException();
            }
            try { AndroidMusicShare.SyncAsync(host, Interrupted, default).GetAwaiter().GetResult(); throw new Exception("Transfer continued"); }
            catch (OperationCanceledException) { }
            Check(!File.Exists(Path.Combine(host, "new.opus")) &&
                  !Directory.EnumerateFiles(host, "*.part").Any(), "remove interrupted staging files");
        }
        finally { root.Delete(true); }
    }
}
