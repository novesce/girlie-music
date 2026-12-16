// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using GirlieMusic;

internal static class AndroidRuntimeFilesTests
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Android runtime file check failed: " + label);
    }

    private sealed class Server : HttpMessageHandler
    {
        public int Requests;
        public Func<int, HttpResponseMessage> Respond = _ => Valid();
        public static HttpResponseMessage Valid() => new(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.RequestUri?.Scheme == "https" && request.Method == HttpMethod.Get, "HTTPS downloads");
            await Task.Yield();
            return Respond(Interlocked.Increment(ref Requests));
        }
    }

    internal static void Run() => Cases().GetAwaiter().GetResult();

    private static async Task Cases()
    {
        if (!OperatingSystem.IsLinux()) return;
        var folder = Directory.CreateTempSubdirectory("girlie-runtime-tests-");
        try
        {
            string Home(string name) => Path.Combine(folder.FullName, name);
            var hash = Convert.ToHexStringLower(SHA256.HashData(new byte[] { 1, 2, 3 }));
            string manifest = Regex.Replace(AndroidRuntimeFiles.Manifest, "(?m)^[a-f0-9]{64} ", hash + " ");
            foreach (var invalid in new[] { manifest.Replace("https://", "http://"),
                manifest.Replace("libandroidappmusic.so", "../escape.so"), manifest.Replace("hybris-linker/q.so", "/q.so"),
                manifest.Replace("libm.so", "libc.so"), manifest.Replace("libz.so", "bad") })
            {
                try { _ = new AndroidRuntimeFiles.Release(Home("bad"), invalid); }
                catch (InvalidDataException) { continue; }
                throw new Exception("Unsafe runtime manifest was accepted.");
            }

            var release = new AndroidRuntimeFiles.Release(Home("data"), manifest);
            var server = new Server { Respond = n => n == 1 ? new(HttpStatusCode.NotFound) : Server.Valid() };
            using var http = new HttpClient(server);
            Check(!await release.VerifyAsync(default) && !Directory.Exists(Home("data")), "no startup writes");
            var installs = await Task.WhenAll(release.InstallAsync(http, null, default), release.InstallAsync(http, null, default));
            Check(installs.All(done => done) && server.Requests == 25, "fallback, concurrent reuse");
            Check(await release.VerifyAsync(default), "verified the published release");
            var libraryFile = Path.Combine(release.Root, "system/lib64/libm.so");
            var host = Path.Combine(release.Root, "hybris-linker/q.so");
            Check(File.Exists(libraryFile) && File.Exists(host) && File.Exists(Path.Combine(release.Root, "libhybris-core.so")),
                "native directory layout");
            var extra = Path.Combine(release.Root, "unlisted.so");
            File.WriteAllText(extra, "keep");
            Check(!await release.VerifyAsync(default), "reject unlisted libraries");
            File.Delete(extra);
            File.Delete(host);
            File.CreateSymbolicLink(host, libraryFile);
            Check(!await release.VerifyAsync(default), "reject linked libraries even with correct digest");
            File.Delete(host);
            File.Copy(libraryFile, host);
            File.WriteAllBytes(libraryFile, [3, 2, 1]);
            Check(!await release.VerifyAsync(default), "detect changed bytes");
            async Task Reject(AndroidRuntimeFiles.Release invalid, CancellationToken token = default)
            {
                try { await invalid.InstallAsync(http, null, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or InvalidDataException) { return; }
                throw new Exception("Unsafe or cancelled installation succeeded.");
            }
            await Reject(release);
            Check(File.ReadAllBytes(libraryFile).SequenceEqual(new byte[] { 3, 2, 1 }) && server.Requests == 25,
                "never overwrite an existing modified installation");
            Directory.CreateDirectory(Home("elsewhere"));
            Directory.CreateSymbolicLink(Home("link"), Home("elsewhere"));
            await Reject(new AndroidRuntimeFiles.Release(Home("link"), manifest));
            Check(!Directory.EnumerateFileSystemEntries(Home("elsewhere")).Any(), "avoid linked parent directories");

            var failed = new AndroidRuntimeFiles.Release(Home("failed"), manifest);
            bool Clean() => !Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(failed.Root)!).Any();
            server.Respond = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 4]) };
            await Reject(failed);
            Check(Clean(), "digest failure cleaned up");
            server.Respond = _ =>
            {
                var response = Server.Valid();
                response.Content.Headers.ContentLength = 1024 * 1024 * 256;
                return response;
            };
            await Reject(failed);
            Check(Clean(), "oversize failure cleaned up");
            using var stop = new CancellationTokenSource();
            server.Respond = _ => { stop.Cancel(); return Server.Valid(); };
            await Reject(failed, stop.Token);
            Check(Clean(), "cancellation cleaned up");
        }
        finally { folder.Delete(true); }
    }
}
