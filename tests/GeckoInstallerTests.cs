// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal static class GeckoInstallerTests
{
    private static void Check(bool value, string detail)
    {
        if (!value) throw new Exception("Private runtime check failed: " + detail);
    }

    internal static void Run()
    {
        const string archive = "firefox-172.0a1.en-US.linux-x86_64.tar.xz";
        const string link = "href=\"/pub/firefox/nightly/latest-mozilla-central/" + archive + "\"";
        Check(GeckoInstaller.ArchiveName("<a " + link + ">Nightly</a>") == archive, "select Linux x64");
        foreach (string invalid in new[] { link.Replace("linux-x86_64", "linux-aarch64"),
            link.Replace("172.0a1", "../172.0a1"), link.Replace("tar.xz", "tar.xz.asc"),
            link.Replace("/pub", "https://example.org/pub"), link.Replace("172.0a1", "172.0") })
        {
            try { GeckoInstaller.ArchiveName(invalid); throw new Exception("Unexpected archive accepted."); }
            catch (IOException) { }
        }

        const string primary = "14F26682D0916CDD81E37B6D61B7B526D98F0353";
        const string sub = "827E658608679618CD349F93678E455D76767AA3";
        const string status = "[GNUPG:] NEWSIG\n[GNUPG:] KEYEXPIRED 1684354261\n[GNUPG:] GOODSIG 678E455D76767AA3 Test\n" +
            "[GNUPG:] VALIDSIG " + sub + " 2026-12-16 1797419323 0 4 0 1 10 00 " + primary + "\n";
        Check(GeckoInstaller.ValidSignature(status), "Mozilla release and current signer");
        foreach (string invalid in new[] { "", status.Replace(primary, sub), status.Replace(sub, primary),
            status.Replace(" 10 00 ", " 2 00 "), status.Replace("VALIDSIG", "GOODSIG"), status + status,
            status + "[GNUPG:] REVKEYSIG bad", status + "[GNUPG:] EXPSIG bad", status + "[GNUPG:] EXPKEYSIG bad" })
            Check(!GeckoInstaller.ValidSignature(invalid), "untrusted or expired signature status");

        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string ini = Path.Combine(temp.FullName, "application.ini");
            const string nightly = "RemotingName=firefox-nightly\nBuildID=20261201000000\n";
            File.WriteAllText(ini, nightly);
            Check(GeckoInstaller.ReadBuild(temp.FullName) == null, "incomplete installation");
            File.WriteAllText(Path.Combine(temp.FullName, "firefox"), "");
            Check(GeckoInstaller.ReadBuild(temp.FullName) == "20261201000000", "installed build");
            File.WriteAllText(ini, nightly.Replace("202612", "202699"));
            Check(GeckoInstaller.ReadBuild(temp.FullName) == null, "invalid timestamp");
            File.WriteAllText(ini, nightly.Replace("-nightly", ""));
            Check(GeckoInstaller.ReadBuild(temp.FullName) == null, "wrong channel");
        }
        finally { temp.Delete(true); }
    }
}
