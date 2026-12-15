// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GirlieMusic;

// The portable file has a fixed shape. Accounts, local paths, shortcuts,
// accessibility preferences and playback settings stay on this device.
internal sealed record ThemePreset(int Version, string Accent, int ScalePercent,
    int SidebarOpacity, bool ShowSide, bool ShowHero, bool Compact)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 2,
        WriteIndented = true
    };

    private ThemePreset Validate()
    {
        if (Version != 1 || Accent is not { Length: 7 } || Accent[0] != '#' ||
            !Accent.Skip(1).All(char.IsAsciiHexDigit) ||
            ScalePercent is < 85 or > 125 || ScalePercent % 5 != 0 || SidebarOpacity is < 0 or > 100)
            throw new InvalidDataException();
        return this;
    }

    public static byte[] Export(JsonObject prefs)
    {
        int Number(string key, int fallback) =>
            int.TryParse(prefs[key]?.ToString(), out int value) ? value : fallback;
        var theme = new ThemePreset(1, (string?)prefs["accent"] ?? "#ffadd3",
            Number("scalePercent", 100), Number("sidebarOpacity", 50),
            (bool?)prefs["showSide"] ?? true, (bool?)prefs["showHero"] ?? true,
            (bool?)prefs["compact"] ?? false);
        return JsonSerializer.SerializeToUtf8Bytes(theme.Validate(), Options);
    }

    public static async Task<ThemePreset> Read(Stream input)
    {
        const int limit = 16 * 1024;
        var buffer = new byte[limit + 1];
        int length = await input.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false);
        if (length > limit) throw new InvalidDataException();
        try
        {
            var theme = JsonSerializer.Deserialize<ThemePreset>(buffer.AsSpan(0, length), Options);
            return theme?.Validate() ?? throw new InvalidDataException();
        }
        catch (JsonException) { throw new InvalidDataException(); }
    }

    public void Apply(JsonObject prefs)
    {
        Validate();
        prefs["accent"] = Accent;
        prefs["scalePercent"] = ScalePercent;
        prefs["sidebarOpacity"] = SidebarOpacity;
        prefs["showSide"] = ShowSide;
        prefs["showHero"] = ShowHero;
        prefs["compact"] = Compact;
    }
}
