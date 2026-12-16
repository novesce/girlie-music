// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace GirlieMusic;

// Read just the controls Apple presents in its Android library. This view
// never contains media URLs, account information or paths to private files.
internal readonly record struct AndroidPoint(int X, int Y);
internal sealed record AndroidSong(string Title, string Artist);
internal sealed record AndroidTrackRow(AndroidSong Song, AndroidPoint Point);

internal sealed class AndroidSongPage
{
    internal AndroidPoint? Library { get; private init; }
    internal AndroidPoint? Downloaded { get; private init; }
    internal AndroidPoint? Songs { get; private init; }
    internal bool FullPlayer { get; private init; }
    internal bool LibraryRoot { get; private init; }
    internal bool SongList { get; private init; }
    internal (AndroidPoint From, AndroidPoint To)? Scroll { get; private set; }
    internal List<AndroidTrackRow> Tracks { get; } = [];

    private const string App = "com.apple.android.music";
    private static string Attr(XElement n, string key) => (string?)n.Attribute(key) ?? "";
    private static string Id(XElement n)
    {
        var id = Attr(n, "resource-id");
        return id.StartsWith(App + ":id/", StringComparison.Ordinal) ? id[(App.Length + 4)..] : id;
    }
    private static string Text(XElement n) => Attr(n, "text").Trim();
    private static (int Left, int Top, int Right, int Bottom)? Bounds(XElement? n)
    {
        if (n == null || Attr(n, "enabled") != "true") return null;
        var b = Regex.Match(Attr(n, "bounds"), @"\A\[([0-9]{1,5}),([0-9]{1,5})\]\[([0-9]{1,5}),([0-9]{1,5})\]\z");
        if (!b.Success) return null;
        int left = int.Parse(b.Groups[1].Value), top = int.Parse(b.Groups[2].Value);
        int right = int.Parse(b.Groups[3].Value), bottom = int.Parse(b.Groups[4].Value);
        return left < right && top < bottom ? (left, top, right, bottom) : null;
    }

    private static InvalidDataException Unknown() => new("Open Library in Apple Music for Android, then try again.");

    internal static AndroidSongPage Parse(string raw)
    {
        const string endTag = "</hierarchy>";
        int end = raw.IndexOf(endTag, StringComparison.Ordinal);
        if (end < 0 || end > 2_000_000) throw Unknown();
        XElement root;
        try
        {
            using var reader = XmlReader.Create(new StringReader(raw[..(end + endTag.Length)]),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = XElement.Load(reader);
        }
        catch (XmlException) { throw Unknown(); }

        var nodes = root.Descendants("node").ToArray();
        if (root.Name != "hierarchy" || nodes.Length == 0 || nodes.Any(n => Attr(n, "package") != App ||
            Attr(n, "password") == "true" || Attr(n, "class").EndsWith("WebView", StringComparison.Ordinal) ||
            Attr(n, "class").EndsWith("EditText", StringComparison.Ordinal))) throw Unknown();

        XElement? One(string id)
        {
            var found = nodes.Where(n => Id(n) == id).Take(2).ToArray();
            return found.Length == 1 ? found[0] : null;
        }
        static AndroidPoint? Center(XElement? n) => Bounds(n) is { } b
            ? new AndroidPoint((b.Left + b.Right) / 2, (b.Top + b.Bottom) / 2) : null;

        var library = One("top_level_library_page");
        var libraryRoot = One("library_header") != null;
        var downloaded = !libraryRoot && nodes.Any(n => Attr(n, "class") == "android.widget.TextView" &&
            Text(n) == "Downloaded" && Id(n) == "");
        var list = One("library_details_list");
        int limit = Bounds(One("mini_player_content"))?.Top ?? Bounds(library)?.Top ?? int.MaxValue;
        AndroidPoint? Category(string id) => Center(One(id)) is { } point && point.Y < limit ? point : null;
        var page = new AndroidSongPage
        {
            Library = Center(library),
            LibraryRoot = libraryRoot,
            FullPlayer = One("player_controls") != null && One("seek_bar_controls") != null,
            Downloaded = libraryRoot ? Category("library_categories-Downloaded") : null,
            Songs = downloaded ? Category("library_categories-Songs") : null,
            SongList = list != null && One("toolbar_title") is { } title && Text(title) == "Songs"
        };
        if (list == null) return page;
        foreach (var row in list.Descendants("node").Where(n => Id(n) == "small_list_d_item" && Attr(n, "clickable") == "true"))
        {
            var children = row.Descendants("node").ToArray();
            if (!children.Any(n => Id(n) == "action_button" && Attr(n, "content-desc") == "Downloaded Song")) continue;
            var name = children.FirstOrDefault(n => Id(n) == "title");
            var artist = children.FirstOrDefault(n => Id(n) == "" && Attr(n, "class") == "android.widget.TextView" && Text(n) != "");
            if (name == null || Text(name) == "" || artist == null || Center(name) is not { } hit || hit.Y >= limit) continue;
            page.Tracks.Add(new AndroidTrackRow(new AndroidSong(Text(name), Text(artist)), hit));
        }
        if (Bounds(list) is { } area && Attr(list, "scrollable") == "true")
        {
            int bottom = Math.Min(limit, area.Bottom), h = bottom - area.Top, x = (area.Left + area.Right) / 2;
            if (h > 160) page.Scroll = (new(x, bottom - h / 6), new(x, area.Top + h / 4));
        }
        return page;
    }
}
