// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace GirlieMusic;

// The main process never loads downloaded libraries. This optional check
// exercises the Android loader ABI only, with no account, network or media.
internal static class AndroidRuntimeProbe
{
    private static readonly string[] Shims = ["libandroid.so", "libOpenSLES.so", "libdl.so"];

    private static IEnumerable<(string Path, string Hash)> RuntimeFiles()
    {
        // VerifyAsync has already checked the format and exact file set.
        foreach (var line in AndroidRuntimeFiles.Manifest.Split('\n'))
        {
            var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[0].Length != 64) continue;
            var name = parts[1];
            yield return (name is "libhybris-core.so" or "hybris-linker/q.so" ? name : "system/lib64/" + name, parts[0]);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint Open([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);

    [DllImport("libc", EntryPoint = "prctl")]
    private static extern int Prctl(int option, nuint value, nuint a, nuint b, nuint c);

    internal static int Worker()
    {
        if (!OperatingSystem.IsLinux() || Environment.ProcessId > 2 || AppContext.BaseDirectory != "/app/" ||
            Environment.ProcessPath != "/dotnet/dotnet" || Environment.GetEnvironmentVariable("ANDROID_ROOT") != "/runtime/system")
            return 1;
        try
        {
            // PR_SET_DUMPABLE also covers systems piping crash dumps to a service.
            if (Prctl(4, 0, 0, 0, 0) != 0) return 1;
            foreach (var (path, hash) in RuntimeFiles())
            {
                using var input = File.OpenRead("/runtime/" + path);
                if (Convert.ToHexStringLower(SHA256.HashData(input)) != hash) return 1;
            }
            var handle = NativeLibrary.Load("/runtime/libhybris-core.so");
            var open = Marshal.GetDelegateForFunctionPointer<Open>(NativeLibrary.GetExport(handle, "android_dlopen"));
            const int now = 2, global = 256;
            return open("libCoreFP.so", now) != 0 && open("libstoreservicescore.so", now | global) != 0 &&
                open("libandroidappmusic.so", now) != 0 ? 0 : 1;
        }
        catch (Exception) { return 1; }
    }

    internal static async Task<bool> CheckAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(25));
        var ct = limit.Token;
        try
        {
            if (!await AndroidRuntimeFiles.VerifyAsync(ct).ConfigureAwait(false)) return false;
            var scratch = Directory.CreateTempSubdirectory("girlie-abi-");
            try
            {
                var dir = scratch.FullName;
                File.WriteAllText(Path.Combine(dir, "stub.c"), "char stub;\n");
                File.WriteAllText(Path.Combine(dir, "libdl.map"), "LIBC { };\n");
                foreach (var name in Shims)
                {
                    List<string> flags = ["-shared", "-fPIC", "-nostdlib", "-O2", "-Wl,--hash-style=both,-soname," + name,
                        "-x", "c", "-o", name, "stub.c"];
                    if (name == "libdl.so") flags.Add("-Wl,--version-script=libdl.map");
                    if (!await Run(dir, "/usr/bin/gcc", flags, ct).ConfigureAwait(false)) return false;
                }
                var dotnet = Path.GetFullPath("../../..", RuntimeEnvironment.GetRuntimeDirectory());
                var app = Path.GetFileName(typeof(AndroidRuntimeProbe).Assembly.Location);
                List<string> args = [
                    "--core=0:0", "--", "/usr/bin/bwrap", "--unshare-all", "--die-with-parent", "--new-session",
                    "--unshare-user", "--disable-userns", "--cap-drop", "ALL", "--clearenv",
                    "--ro-bind", "/usr", "/usr", "--ro-bind", "/lib", "/lib", "--ro-bind", "/lib64", "/lib64",
                    "--proc", "/proc", "--dev", "/dev", "--tmpfs", "/tmp", "--chdir", "/tmp",
                    "--ro-bind", AppContext.BaseDirectory, "/app",
                    "--setenv", "DOTNET_ROOT", "/dotnet", "--setenv", "COMPlus_EnableDiagnostics", "0",
                    "--setenv", "HOME", "/tmp", "--setenv", "HYBRIS_LINKER_DIR", "/runtime/hybris-linker",
                    "--setenv", "ANDROID_ROOT", "/runtime/system", "--setenv", "ANDROID_DATA", "/tmp",
                    "--setenv", "HYBRIS_LD_LIBRARY_PATH", "/runtime/system/lib64",
                    "--setenv", "HYBRIS_ANDROID_LIB64", "/runtime/system/lib64"
                ];
                foreach (var path in new[] { "dotnet", "host", "shared/Microsoft.NETCore.App" })
                    args.AddRange(["--ro-bind", Path.Combine(dotnet, path), "/dotnet/" + path]);
                foreach (var (path, _) in RuntimeFiles())
                    args.AddRange(["--ro-bind", Path.Combine(AndroidRuntimeFiles.DirectoryPath, path), "/runtime/" + path]);
                foreach (var name in Shims)
                    args.AddRange(["--ro-bind", Path.Combine(dir, name), "/runtime/system/lib64/" + name]);
                args.AddRange(["--", "/dotnet/dotnet", "/app/" + app, "--android-probe-worker"]);
                return await Run(dir, "/usr/bin/prlimit", args, ct).ConfigureAwait(false);
            }
            finally { scratch.Delete(true); }
        }
        catch (Exception) { token.ThrowIfCancellationRequested(); return false; }
    }

    private static async Task<bool> Run(string dir, string exe, List<string> args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = dir, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment.Clear();
        info.Environment["PATH"] = "/usr/bin";
        info.Environment["TMPDIR"] = dir;
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        try
        {
            process.StandardInput.Close();
            await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, token),
                process.StandardError.BaseStream.CopyToAsync(Stream.Null, token),
                process.WaitForExitAsync(token)).WaitAsync(token).ConfigureAwait(false);
            return process.ExitCode == 0;
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
