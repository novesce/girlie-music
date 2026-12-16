// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tmds.DBus;

namespace GirlieMusic;

[DBusInterface("org.freedesktop.Secret.Service")]
internal interface IAppleSecretService : IDBusObject
{
    Task<(ObjectPath[] Unlocked, ObjectPath[] Locked)> SearchItemsAsync(IDictionary<string, string> attributes);
}

internal static class AppleCredentials
{
    private const string Tool = "/usr/bin/secret-tool";
    private const string Service = "apple-music-api";
    private const string App = "girlie-music";
    private static string Marker => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
        Environment.SpecialFolderOption.DoNotVerify), App, "api-keyring");
    internal static bool Saved => File.Exists(Marker);
    internal static bool Available => File.Exists(Tool);
    internal const int MaxLength = 16384;

    // A single Secret Service item keeps both halves of a connection together.
    // Never pass a token in a command line, label, attribute or environment variable.
    internal static ProcessStartInfo Command(string action)
    {
        if (action is not ("store" or "lookup" or "clear")) throw new ArgumentException(nameof(action));
        var start = new ProcessStartInfo(Tool)
        {
            UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(action);
        if (action == "store") start.ArgumentList.Add("--label=Girlie Music · Apple Music API");
        foreach (var part in new[] { "application", App, "service", Service }) start.ArgumentList.Add(part);
        return start;
    }

    private static async Task<string> Keyring(string action, CancellationToken token, string? input = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(25));
        var ct = limit.Token;
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(Command(action)) ?? throw new IOException();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var error = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            if (input != null) await process.StandardInput.WriteAsync(input.AsMemory(), ct).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            await error.ConfigureAwait(false);
            var result = await output.ConfigureAwait(false);
            if (process.ExitCode != 0) throw new IOException();
            return result;
        }
        finally { if (!process.HasExited) process.Kill(); }
    }

    private static async Task<(ObjectPath[] Unlocked, ObjectPath[] Locked)> Find(CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        using var bus = new Connection(Address.Session ?? throw new IOException());
        await bus.ConnectAsync().WaitAsync(limit.Token).ConfigureAwait(false);
        var service = bus.CreateProxy<IAppleSecretService>("org.freedesktop.secrets", "/org/freedesktop/secrets");
        return await service.SearchItemsAsync(new Dictionary<string, string>
        {
            ["application"] = App, ["service"] = Service
        }).WaitAsync(limit.Token).ConfigureAwait(false);
    }

    // Missing tokens should never cause a startup prompt. A saved but locked
    // item can be opened explicitly in the connection dialog.
    internal static async Task<AppleApi?> LoadAsync(CancellationToken token)
    {
        if (!Saved || !Available) return null;
        try
        {
            if ((await Find(token).ConfigureAwait(false)).Unlocked.Length == 0) return null;
            return await UnlockAsync(token).ConfigureAwait(false);
        }
        catch (Exception) when (!token.IsCancellationRequested) { return null; }
    }

    internal static AppleApi Parse(string value)
    {
        if (value.Length <= 12 * MaxLength + 16 &&
            JsonSerializer.Deserialize<string[]>(value) is [string developer, string user] &&
            developer.Length is > 0 and <= MaxLength && user.Length <= MaxLength)
            return new AppleApi(developer, user);
        throw new InvalidDataException();
    }

    internal static async Task<AppleApi> UnlockAsync(CancellationToken token) =>
        Parse(await Keyring("lookup", token).ConfigureAwait(false));

    internal static async Task SaveAsync(string developer, string user, CancellationToken token)
    {
        var marker = Marker;
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        // Ensure we can create the empty opt-in flag before storing anything.
        var temp = marker + "." + Guid.NewGuid().ToString("N");
        using (File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            await Keyring("store", token, JsonSerializer.Serialize(new[] { developer, user })).ConfigureAwait(false);
            File.Move(temp, marker, true);
        }
        finally { File.Delete(temp); }
    }

    internal static async Task ForgetAsync(CancellationToken token)
    {
        if (!Saved) return;
        var (unlocked, locked) = await Find(token).ConfigureAwait(false);
        if (locked.Length > 0) _ = await Keyring("lookup", token).ConfigureAwait(false);
        if (unlocked.Length + locked.Length > 0)
        {
            await Keyring("clear", token).ConfigureAwait(false);
            // secret-tool clear only removes unlocked matching entries.
            var remaining = await Find(token).ConfigureAwait(false);
            if (remaining.Unlocked.Length + remaining.Locked.Length > 0) throw new IOException();
        }
        File.Delete(Marker);
    }

    private static string Encode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string Sign(string team, string keyId, ReadOnlySpan<char> pem, DateTimeOffset now)
    {
        static bool Id(string s) => s.Length == 10 && s.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));
        if (!Id(team) || !Id(keyId)) throw new ArgumentException("Check the Team ID and Key ID.");
        using var key = ECDsa.Create();
        key.ImportFromPem(pem);
        if (key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            throw new CryptographicException();
        long iat = now.ToUnixTimeSeconds();
        var header = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = keyId }));
        var payload = Encode(JsonSerializer.SerializeToUtf8Bytes(new { iss = team, iat, exp = iat + 30 * 86400 }));
        string data = header + "." + payload;
        var signature = key.SignData(Encoding.ASCII.GetBytes(data), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return data + "." + Encode(signature);
    }

    internal static async Task<string> SignAsync(string team, string keyId, string path, CancellationToken token)
    {
        using var input = File.OpenRead(path);
        if (input.Length is < 1 or > 8192) throw new InvalidDataException();
        var buffer = new byte[input.Length];
        var pem = new char[buffer.Length];
        try
        {
            await input.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
            Encoding.ASCII.GetChars(buffer, pem);
            return Sign(team, keyId, pem, DateTimeOffset.UtcNow);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(pem.AsSpan()));
        }
    }
}
