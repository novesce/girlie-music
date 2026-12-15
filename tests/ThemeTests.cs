// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Json.Nodes;
using GirlieMusic;

internal static class ThemeTests
{
    internal static void Run()
    {
        var source = Settings.Defaults();
        source["accent"] = "#fe119B";
        source["scalePercent"] = 95;
        source["sidebarOpacity"] = 0;
        source["compact"] = true;
        source["showSide"] = false;
        source["showHero"] = false;
        source["manifest"] = "private";
        source["discordEnabled"] = true;
        source["minimizeToTray"] = true;
        var json = Encoding.UTF8.GetString(ThemePreset.Export(source));
        var shape = JsonNode.Parse(json)!.AsObject();
        if (shape.Count != 7 || json.Contains("private"))
            throw new Exception("Themes must contain only the seven portable fields.");

        var target = Settings.Defaults();
        target["reduceMotion"] = true;
        target["restoreApple"] = true;
        target["folder"] = "unchanged";
        void Load(string text)
        {
            using var file = new MemoryStream(Encoding.UTF8.GetBytes(text));
            ThemePreset.Read(file).GetAwaiter().GetResult().Apply(target);
        }
        Load(json);
        if (!ThemePreset.Export(target).SequenceEqual(ThemePreset.Export(source)) ||
            (bool)target["minimizeToTray"]! || (bool)target["discordEnabled"]! ||
            !(bool)target["reduceMotion"]! || !(bool)target["restoreApple"]! ||
            (string?)target["folder"] != "unchanged")
            throw new Exception("Theme import changed unrelated preferences or lost appearance settings.");

        string original = target.ToJsonString();
        void Reject(string text)
        {
            try { Load(text); }
            catch (InvalidDataException)
            {
                if (target.ToJsonString() != original) throw new Exception("Partially applied invalid theme.");
                return;
            }
            throw new Exception("Invalid theme was accepted.");
        }
        Reject("{}");
        Reject("null");
        Reject("invalid json");
        Reject(json + new string(' ', 16 * 1024));
        Reject(json.Insert(1, "\"version\": 1,"));
        Reject(json.Insert(1, "\"minimizeToTray\": true,"));
        void RejectField(string key, JsonNode? value)
        {
            var invalid = shape.DeepClone().AsObject();
            invalid[key] = value;
            Reject(invalid.ToJsonString());
        }
        RejectField("version", 2);
        RejectField("scalePercent", 87);
        RejectField("scalePercent", 130);
        RejectField("sidebarOpacity", -1);
        RejectField("sidebarOpacity", 101);
        RejectField("accent", "#ffeezz");
        RejectField("accent", null);
        RejectField("compact", "true");
    }
}
