// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GirlieMusic;

internal static class AppleCredentialsTests
{
    public static void Run()
    {
        // No desktop keyring, external processes or network requests.
        foreach (var action in new[] { "lookup", "store", "clear" })
        {
            var cmd = AppleCredentials.Command(action);
            if (cmd.FileName != "/usr/bin/secret-tool" || cmd.UseShellExecute || !cmd.RedirectStandardInput ||
                !cmd.RedirectStandardOutput || !cmd.RedirectStandardError || cmd.ArgumentList[0] != action ||
                !cmd.ArgumentList.TakeLast(4).SequenceEqual(["application", "girlie-music", "service", "apple-music-api"]) ||
                cmd.ArgumentList.Count != (action == "store" ? 6 : 5))
                throw new Exception("Unexpected Secret Service invocation.");
        }
        if (AppleCredentials.Parse("""["sample",""]""").Personal ||
            !AppleCredentials.Parse("""["sample","personal+/=="]""").Personal)
            throw new Exception("Keyring credentials lost their scope.");
        foreach (string bad in new[] { "[]", "[null,null]", """["","personal"]""", """["one","two","three"]""" })
        {
            try { AppleCredentials.Parse(bad); throw new Exception("Accepted incomplete credentials."); }
            catch (InvalidDataException) { }
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportPkcs8PrivateKeyPem();
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var parts = AppleCredentials.Sign("ABC1234567", "12345ABCDE", pem, now).Split('.');
        static byte[] Decode(string value) => Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/')
            .PadRight((value.Length + 3) / 4 * 4, '='));
        if (parts.Length != 3 || parts.Any(p => p.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))) ||
            Decode(parts[2]).Length != 64 ||
            !key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Decode(parts[2]),
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new Exception("Invalid ES256 signature or encoding.");
        using var head = JsonDocument.Parse(Decode(parts[0]));
        using var body = JsonDocument.Parse(Decode(parts[1]));
        if (head.RootElement.GetProperty("alg").GetString() != "ES256" ||
            head.RootElement.GetProperty("kid").GetString() != "12345ABCDE" ||
            body.RootElement.GetProperty("iss").GetString() != "ABC1234567" ||
            body.RootElement.GetProperty("iat").GetInt64() != now.ToUnixTimeSeconds() ||
            body.RootElement.GetProperty("exp").GetInt64() != now.AddDays(30).ToUnixTimeSeconds())
            throw new Exception("Incorrect Apple developer token claims.");
        try { AppleCredentials.Sign("ABC123456!", "12345ABCDE", pem, now); throw new Exception("Accepted invalid ID."); }
        catch (ArgumentException) { }
        using var wrong = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        try
        {
            AppleCredentials.Sign("ABC1234567", "12345ABCDE", wrong.ExportPkcs8PrivateKeyPem(), now);
            throw new Exception("Accepted another signing curve.");
        }
        catch (CryptographicException) { }
    }
}
