// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GirlieMusic;

// Installation is explicit. Neither locating nor verifying a release opens a
// network connection. No downloaded code is loaded by the installer.
internal static class AndroidRuntimeFiles
{
    private static readonly Lazy<Release> Current = new(() => new Release(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), Manifest));

    internal static string Manifest
    {
        get
        {
            using var input = typeof(AndroidRuntimeFiles).Assembly.GetManifestResourceStream("GirlieMusic.fairplay-libs.lock")
                ?? throw new InvalidDataException("Missing Android runtime manifest.");
            using var reader = new StreamReader(input);
            return reader.ReadToEnd();
        }
    }
    internal static string DirectoryPath => Current.Value.Root;
    internal static Task<bool> VerifyAsync(CancellationToken token) => Current.Value.VerifyAsync(token);

    internal static async Task<bool> InstallAsync(IProgress<string>? progress, CancellationToken token)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        return await Current.Value.InstallAsync(client, progress, token).ConfigureAwait(false);
    }

    internal sealed class Release
    {
        private const int MaxFile = 64 * 1024 * 1024, MaxTotal = 128 * 1024 * 1024;
        private const UnixFileMode FileModeBits = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        private const UnixFileMode DirMode = FileModeBits | UnixFileMode.UserExecute;
        private readonly SemaphoreSlim gate = new(1, 1);
        private readonly List<Entry> entries = [];
        private readonly string parent;
        internal string Root { get; }
        private sealed record Entry(string Relative, string Hash, string[] Sources);

        internal Release(string dataHome, string manifest)
        {
            if (!Path.IsPathFullyQualified(dataHome)) throw new InvalidDataException("Invalid data directory.");
            parent = Path.Combine(Path.GetFullPath(dataHome), "girlie-music", "android-runtime");
            var digest = SHA256.HashData(Encoding.UTF8.GetBytes(manifest));
            Root = Path.Combine(parent, Convert.ToHexStringLower(digest)[..16]);
            var sources = new List<string>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            bool host = false;
            foreach (string raw in manifest.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2) throw InvalidManifest();
                var kind = parts[0];
                var value = parts[1];
                if (kind == "source" && entries.Count == 0 && sources.Count < 2 &&
                    Regex.IsMatch(value, @"^https://raw[.]githubusercontent[.]com/(WorldObservationLog|Kapy2003)/wrapper/[a-f0-9]{40}/rootfs/system/lib64$"))
                {
                    sources.Add(value);
                    continue;
                }
                if (kind == "host" && !host && entries.Count == 22 &&
                    Regex.IsMatch(value, @"^https://media[.]githubusercontent[.]com/media/Kapy2003/Kapple_Music/[a-f0-9]{40}/drm$"))
                {
                    host = true;
                    sources = [value];
                    continue;
                }
                if (!Regex.IsMatch(kind, "^[a-f0-9]{64}$") || !names.Add(value) ||
                    (host ? value is not ("libhybris-core.so" or "hybris-linker/q.so")
                          : sources.Count != 2 || !Regex.IsMatch(value, "^lib[A-Za-z0-9_+]+[.]so$")))
                    throw InvalidManifest();
                entries.Add(new(host ? value : "system/lib64/" + value, kind,
                    sources.Select(s => s + "/" + value).ToArray()));
            }
            if (!host || entries.Count != 24) throw InvalidManifest();
        }

        private static InvalidDataException InvalidManifest() => new("Invalid Android runtime manifest.");

        private static bool Linked(string path)
        {
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                if (dir.LinkTarget != null) return true;
            return false;
        }

        internal Task<bool> VerifyAsync(CancellationToken token) => VerifyTree(Root, token);

        private async Task<bool> VerifyTree(string root, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsLinux()) return false;
            try
            {
                if (Linked(root)) return false;
                // Reject additional files, including unpinned shared objects.
                foreach (var (directory, count) in new[] { ("", 3), ("hybris-linker", 1), ("system", 1), ("system/lib64", 22) })
                {
                    var dir = new DirectoryInfo(Path.Combine(root, directory));
                    if (dir.LinkTarget != null || dir.UnixFileMode != DirMode ||
                        dir.EnumerateFileSystemInfos().Take(count + 1).Count() != count) return false;
                }
                long remaining = MaxTotal;
                foreach (var entry in entries)
                {
                    var file = new FileInfo(Path.Combine(root, entry.Relative));
                    if (!file.Exists || file.LinkTarget != null || file.UnixFileMode != FileModeBits ||
                        file.Length is <= 0 or > MaxFile || (remaining -= file.Length) < 0) return false;
                    await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                        FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    var hash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
                    if (Convert.ToHexStringLower(hash) != entry.Hash) return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        internal async Task<bool> InstallAsync(HttpClient client, IProgress<string>? progress, CancellationToken token)
        {
            if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
            await gate.WaitAsync(token).ConfigureAwait(false);
            string? stage = null;
            try
            {
                if (await VerifyAsync(token).ConfigureAwait(false)) return true;
                if (Linked(Root) || Path.Exists(Root)) throw new IOException(
                    "An existing runtime is unsafe or incomplete. Move it aside before reinstalling.");
                Directory.CreateDirectory(parent, DirMode);
                if (File.GetUnixFileMode(parent) != DirMode) throw new IOException("The runtime directory must be private.");
                stage = Path.Combine(parent, ".install-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage, DirMode);
                Directory.CreateDirectory(Path.Combine(stage, "system"), DirMode);
                Directory.CreateDirectory(Path.Combine(stage, "system/lib64"), DirMode);
                Directory.CreateDirectory(Path.Combine(stage, "hybris-linker"), DirMode);
                long remaining = MaxTotal;
                for (int i = 0; i < entries.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = entries[i];
                    progress?.Report($"Downloading {i + 1} of {entries.Count} · {Path.GetFileName(entry.Relative)}");
                    remaining -= await Download(client, entry, stage, Math.Min(remaining, MaxFile), token).ConfigureAwait(false);
                }
                progress?.Report("Verifying Android runtime…");
                if (!await VerifyTree(stage, token).ConfigureAwait(false))
                    throw new InvalidDataException("Android runtime verification failed.");
                token.ThrowIfCancellationRequested();
                try
                {
                    Directory.Move(stage, Root);
                    stage = null;
                    return true;
                }
                catch (IOException) when (Directory.Exists(Root))
                {
                    // Another process may have finished the same release first.
                    if (await VerifyAsync(token).ConfigureAwait(false)) return true;
                    throw;
                }
            }
            finally
            {
                try { if (stage != null && !Linked(stage)) Directory.Delete(stage, true); }
                finally { gate.Release(); }
            }
        }

        private static async Task<long> Download(HttpClient client, Entry entry, string stage, long limit, CancellationToken token)
        {
            var path = Path.Combine(stage, entry.Relative);
            foreach (var url in entry.Sources)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                try
                {
                    using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                        .ConfigureAwait(false);
                    if (response.StatusCode != HttpStatusCode.OK) continue;
                    long? expected = response.Content.Headers.ContentLength;
                    if (expected is <= 0 || expected > limit) throw new InvalidDataException("Invalid runtime file length.");
                    await using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write,
                        Share = FileShare.None, Options = FileOptions.Asynchronous };
                    if (OperatingSystem.IsLinux()) options.UnixCreateMode = FileModeBits;
                    await using var output = new FileStream(path, options);
                    byte[] chunk = new byte[65536];
                    long written = 0;
                    while (true)
                    {
                        int size = await body.ReadAsync(chunk, timeout.Token).ConfigureAwait(false);
                        if (size == 0) break;
                        if ((written += size) > limit) throw new InvalidDataException("Runtime file is too large.");
                        await output.WriteAsync(chunk.AsMemory(0, size), timeout.Token).ConfigureAwait(false);
                    }
                    if (written == 0 || expected.HasValue && written != expected)
                        throw new InvalidDataException("Incomplete runtime download.");
                    return written;
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
                {
                    File.Delete(path);
                }
            }
            token.ThrowIfCancellationRequested();
            throw new IOException($"Could not download {Path.GetFileName(path)}.");
        }
    }
}
