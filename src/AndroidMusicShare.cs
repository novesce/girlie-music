// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GirlieMusic;

// A user-initiated, additive copy between two dedicated public music folders.
// No traversal of Android app data, music libraries or nested directories.
internal static class AndroidMusicShare
{
    internal const string Remote = "/sdcard/Music/GirlieShared";
    private const string Setup = "set -e; test ! -L /sdcard/Music; test ! -L " + Remote +
        "; mkdir -p " + Remote + "; cd " + Remote + "; ";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    internal static string Folder
    {
        get
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic,
                Environment.SpecialFolderOption.DoNotVerify);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Path.IsPathFullyQualified(music) || Path.GetFullPath(music).TrimEnd('/') is "" ||
                Path.GetFullPath(music).TrimEnd('/') == home.TrimEnd('/'))
                music = Path.Combine(home, "Music");
            return Path.Combine(Path.GetFullPath(music), "Girlie Shared");
        }
    }

    // statx has a fixed Linux layout. Refuse FIFOs, device files, linked
    // files and files owned by another user before any file is opened.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Stat
    {
        [FieldOffset(16)] public uint Links;
        [FieldOffset(20)] public uint Owner;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(40)] public ulong Size;
    }
    [DllImport("libc")] private static extern uint geteuid();
    [DllImport("libc")] private static extern int statx(int fd, string path, int flags, uint mask, out Stat stat);
    private static bool OwnedFile(string path) =>
        statx(-100, path, 0x100, 0x7ff, out var info) == 0 && (info.Mode & 0xf000) == 0x8000 &&
        info.Owner == geteuid() && info.Links == 1 && info.Size is > 0 and <= Downloads.MaxInput;

    internal static string EnsureFolder() => EnsureFolder(Folder);
    internal static string EnsureFolder(string path)
    {
        if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(path))
            throw new IOException("Choose an absolute Linux music folder.");
        var folder = new DirectoryInfo(path);
        for (var dir = folder; dir != null; dir = dir.Parent)
        {
            if (dir.LinkTarget != null || dir.Exists &&
                (dir.UnixFileMode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0 &&
                !dir.UnixFileMode.HasFlag(UnixFileMode.StickyBit))
                throw new IOException("Use a music folder without links or shared write access.");
        }
        Directory.CreateDirectory(folder.FullName, Private);
        if (statx(-100, folder.FullName, 0x100, 0x7ff, out var info) != 0 ||
            (info.Mode & 0xf000) != 0x4000 || info.Owner != geteuid())
            throw new IOException("Use a music folder owned by your Linux account.");
        return folder.FullName;
    }

    internal static string[] LocalFiles() => LocalFiles(Folder);

    internal static string[] LocalFiles(string directory) =>
        Directory.EnumerateFiles(EnsureFolder(directory))
            .Where(path => AudioName(Path.GetFileName(path)) && OwnedFile(path))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static bool AudioName(string name) =>
        name.Length > 0 && !name.StartsWith('.') && !name.Any(char.IsControl) &&
        name.IndexOfAny(['/', '\\', '\uFFFD']) < 0 && Encoding.UTF8.GetByteCount(name) <= 255 &&
        Path.GetExtension(name).ToLowerInvariant() is ".flac" or ".wav" or ".aif" or ".aiff" or ".m4a" or
            ".alac" or ".mp3" or ".aac" or ".opus" or ".ogg" or ".oga";

    // Only a validated single component is allowed. Prefix even dash-leading
    // names with ./ and quote for Android's shell, not the host shell.
    private static string Quote(string name) => "'./" + name.Replace("'", "'\\''") + "'";

    internal delegate Task<string> Command(string script, Stream? input, Stream? output, CancellationToken token);

    internal static Task<string> SyncAsync(string serial, CancellationToken token) =>
        Task.Run(() => SyncAsync(EnsureFolder(), async (script, input, output, ct) =>
        {
            if (!AndroidPlayer.Emulators(serial + "\tdevice").SequenceEqual([serial]) ||
                !await AndroidPlayer.Owns(serial, ct))
                throw new IOException("The Girlie Android profile disconnected.");
            var start = new ProcessStartInfo("/usr/bin/adb");
            foreach (string key in new[] { "ADB_SERVER_SOCKET", "ANDROID_ADB_SERVER_ADDRESS", "ANDROID_ADB_SERVER_PORT" })
                start.Environment.Remove(key);
            foreach (string arg in new[] { "-s", serial, "shell", "-T", script }) start.ArgumentList.Add(arg);
            return await RunAsync(start, input, output, ct);
        }, token), token);

    private static async Task<string> Hash(Stream input, CancellationToken token) =>
        Convert.ToHexStringLower(await SHA256.HashDataAsync(input, token));

    internal static async Task<string> SyncAsync(string folder, Command command, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        folder = EnsureFolder(folder);
        int sent = 0, received = 0, same = 0, skipped = 0;
        string report = await command(Setup + "find . -maxdepth 1 -type f -print0", null, null, token);
        var remote = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in report.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            if (item.StartsWith("./", StringComparison.Ordinal) && AudioName(item[2..])) remote.Add(item[2..]);

        foreach (var path in Directory.EnumerateFileSystemEntries(folder))
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            if (!AudioName(name)) continue;
            bool exists = remote.Remove(name);
            if (!OwnedFile(path)) { skipped++; continue; }
            await using var source = File.OpenRead(path);
            var hash = await Hash(source, token);
            var target = Quote(name);
            if (exists)
            {
                var check = await command(Setup + $"test -f {target}; test ! -L {target}; sha256sum < {target}",
                    null, null, token);
                if (check.StartsWith(hash + " ", StringComparison.Ordinal)) same++;
                else skipped++;
                continue;
            }
            source.Position = 0;
            var temp = "./.girlie-" + Guid.NewGuid().ToString("N") + ".part";
            // No partial file may become visible on interrupted stdin or a
            // conflicting write. Only the randomly named staging file is cleaned up.
            var script = Setup + $"set -C; exec 3>{temp}; trap 'rm -f {temp}' EXIT; cat >&3; exec 3>&-; " +
                $"digest=$(sha256sum < {temp}); test \"${{digest%% *}}\" = {hash}; " +
                $"if test ! -e {target} && test ! -L {target}; then mv -nT {temp} {target}; fi; " +
                $"if test ! -e {temp}; then echo copied; fi";
            if ((await command(script, source, null, token)).Trim() == "copied") sent++;
            else skipped++;
        }

        foreach (var name in remote)
        {
            token.ThrowIfCancellationRequested();
            var target = Path.Combine(folder, name);
            var from = Quote(name);
            var guard = Setup + $"test -f {from}; test ! -L {from}; ";
            var size = await command(guard + $"stat -c %s {from}", null, null, token);
            if (!long.TryParse(size.Trim(), out long length) || length is <= 0 or > Downloads.MaxInput)
            {
                skipped++;
                continue;
            }
            var stage = Path.Combine(folder, $".girlie-{Guid.NewGuid():N}.part");
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite };
            if (OperatingSystem.IsLinux()) options.UnixCreateMode = Private & ~UnixFileMode.UserExecute;
            await using var temp = new FileStream(stage, options);
            try
            {
                await command(guard + $"cat < {from}", null, temp, token);
                if (temp.Length != length)
                    throw new IOException("The Android song changed or the copy was interrupted. Try sync again.");
                await temp.FlushAsync(token);
                token.ThrowIfCancellationRequested();
                File.Move(stage, target, overwrite: false);
                received++;
            }
            catch (IOException) when (Path.Exists(target)) { skipped++; }
            finally { File.Delete(stage); }
        }
        return $"To Android {sent} · To Linux {received} · Unchanged {same} · Skipped {skipped}";
    }

    internal static async Task<string> RunAsync(ProcessStartInfo start, Stream? input, Stream? output, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var ct = timeout.Token;
        start.UseShellExecute = false;
        start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        using var child = Process.Start(start) ?? throw new IOException("Couldn’t start music sharing.");
        using var cancel = ct.Register(() => { try { child.Kill(); } catch (InvalidOperationException) { } });
        using var text = new MemoryStream();
        var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        try
        {
            if (input != null) await input.CopyToAsync(child.StandardInput.BaseStream, ct);
            child.StandardInput.Close();
            var buffer = new byte[65536];
            long limit = output == null ? 4 * 1024 * 1024 : Downloads.MaxInput;
            while (await child.StandardOutput.BaseStream.ReadAsync(buffer, ct) is > 0 and var count)
            {
                limit -= count;
                if (limit < 0) throw new IOException("The Android listing or audio file is too large.");
                await (output ?? text).WriteAsync(buffer.AsMemory(0, count), ct);
            }
            await child.WaitForExitAsync(ct);
            await errors;
            if (child.ExitCode != 0) throw new IOException("Music sync stopped. Check Android storage and try again.");
            return Encoding.UTF8.GetString(text.ToArray());
        }
        finally { if (!child.HasExited) child.Kill(); }
    }
}
