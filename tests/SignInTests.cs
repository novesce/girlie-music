// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal static class SignInTests
{
    public static void Run()
    {
        const string flag = "--disable-features=WebAuth";
        const string widevine = "--widevine-path=/test/libwidevinecdm.so";
        static void Check(string flags, int version, string? mode, string expected)
        {
            var actual = Program.SignInFlags(flags, version, mode);
            if (actual != expected) throw new Exception($"Browser flags: expected '{expected}', got '{actual}'.");
        }

        Check("", 134, null, flag);
        Check("", 140, null, flag);
        Check("", 133, null, "");
        Check("", 141, null, "");
        Check(widevine, 140, "1", widevine);
        Check("", 141, "0", flag);
        Check(flag, 140, null, flag);
        Check("--enable-features=WebAuth", 140, null, "--enable-features=WebAuth");
        Check($"--disable-features=Foo,Bar {widevine}", 140, null, $"{flag},Foo,Bar {widevine}");
        Check("--disable-features=\"Foo,Bar\"", 140, null, "--disable-features=\"WebAuth,Foo,Bar\"");
    }
}
