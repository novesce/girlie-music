// SPDX-License-Identifier: GPL-3.0-only
using GirlieMusic;

internal static class AndroidSongPageTests
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception($"Android downloads check failed: {detail}");
    }

    private static string Screen(string body) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><hierarchy rotation=\"0\">" +
        body.Replace("<node ", "<node package=\"com.apple.android.music\" enabled=\"true\" ") +
        "</hierarchy>\r\nUI hierchary dumped to: /dev/tty\n";

    public static void Run()
    {
        const string tab = """
            <node resource-id="com.apple.android.music:id/top_level_library_page" class="android.widget.FrameLayout" content-desc="Library" bounds="[528,1268][682,1392]" clickable="true"/>
            """;
        const string categories = """
            <node class="android.widget.TextView" resource-id="library_categories-Songs" text="Songs" bounds="[130,337][860,411]"/>
            <node class="android.widget.TextView" resource-id="library_categories-Downloaded" text="Downloaded" bounds="[130,499][860,573]"/>
            """;
        var library = AndroidSongPage.Parse(Screen(tab +
            """<node class="android.widget.TextView" resource-id="library_header" text="Library" bounds="[40,80][668,161]"/>""" + categories));
        Check(library.Library is { X: 605, Y: 1330 }, "library tab center");
        Check(library.Downloaded != null && library.Songs == null, "avoid the full library Songs category");
        var downloaded = AndroidSongPage.Parse(Screen(tab + """
            <node class="android.widget.TextView" text="Downloaded" bounds="[349,92][552,132]"/>
            <node class="android.widget.TextView" resource-id="library_categories-Songs" text="Songs" bounds="[130,338][860,418]"/>
            """));
        Check(downloaded.Songs != null && downloaded.Downloaded == null, "downloaded songs category");
        const string mini = """<node resource-id="mini_player_content" bounds="[20,350][880,630]"/>""";
        Check(AndroidSongPage.Parse(Screen(tab + mini + categories + """<node resource-id="library_header"/>""")).Downloaded == null &&
            AndroidSongPage.Parse(Screen(tab + mini + categories + """<node class="android.widget.TextView" text="Downloaded"/>""")).Songs == null,
            "never tap a category behind the mini player");

        const string row = """
            <node class="android.widget.FrameLayout" resource-id="com.apple.android.music:id/small_list_d_item" clickable="true" bounds="[0,629][900,757]">
              <node class="android.widget.TextView" resource-id="com.apple.android.music:id/title" text="月 &amp; Sun" bounds="[168,656][344,699]"/>
              <node class="android.widget.TextView" text="ศิลปิน" bounds="[168,699][345,729]"/>
              <node class="android.widget.ImageView" resource-id="com.apple.android.music:id/action_button" content-desc="Downloaded Song" bounds="[760,665][824,721]"/>
            </node>
            """;
        string raw = Screen(tab + """
            <node class="android.widget.TextView" resource-id="com.apple.android.music:id/toolbar_title" text="Songs" bounds="[72,192][828,262]"/>
            <node class="androidx.recyclerview.widget.RecyclerView" resource-id="com.apple.android.music:id/library_details_list" bounds="[0,402][900,1440]">
            """ + row + "</node>");
        var song = AndroidSongPage.Parse(raw).Tracks.Single().Song;
        Check(song.Title == "月 & Sun" && song.Artist == "ศิลปิน", "preserve Unicode and XML escapes");
        Check(!AndroidSongPage.Parse(raw.Replace("Downloaded Song", "Download Song")).Tracks.Any(), "exclude online songs");

        foreach (var unsafeScreen in new[]
        {
            raw.Replace("package=\"com.apple.android.music\" enabled=\"true\" class=\"android.widget.ImageView\"",
                "package=\"other.app\" enabled=\"true\" class=\"android.widget.ImageView\""),
            Screen(tab + """<node class="android.widget.EditText" password="true" bounds="[0,10][400,50]"/>"""),
            raw.Replace("<hierarchy ", "<!DOCTYPE hierarchy><hierarchy ")
        })
        {
            try { AndroidSongPage.Parse(unsafeScreen); }
            catch (InvalidDataException) { continue; }
            throw new Exception("Unsafe Android view accepted.");
        }
    }
}
