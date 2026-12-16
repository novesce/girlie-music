// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Json.Nodes;
using GirlieMusic;

internal static class CiderRuntimeTests
{
    internal static async Task Run()
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Cider host contract"); }
        var bwrap = CiderWorker.StartInfo(":7", null);
        var args = bwrap.ArgumentList;
        Check(bwrap.FileName == "/usr/bin/bwrap" && bwrap.Environment.Count == 0 &&
            args.Contains("--unshare-all") && args.Contains("--die-with-parent") && args.Contains("--clearenv") &&
            !args.Contains("--share-net") && !args.Contains("/") && args[^1] == "--cider-worker");
        try { CiderWorker.StartInfo("host.example:0", null); throw new Exception("Remote display accepted."); }
        catch (InvalidOperationException) { }
        Check(CiderProtocol.Action("seek", JsonNode.Parse("0")));
        Check(CiderProtocol.Action("repeat", "all"));
        Check(!CiderProtocol.Action("seek", JsonNode.Parse("-1")));
        Check(!CiderProtocol.Action("volume", JsonNode.Parse("1.01")));
        Check(!CiderProtocol.Action("song", "file:///tmp/file"));
        Check(!CiderProtocol.Action("speed", JsonNode.Parse("7.5")));
        Check(!CiderProtocol.Action("copy", "first\nsecond"));
        Check(!CiderProtocol.Action("shell", null) && !CiderProtocol.Action("favorites", "123"));
        Check(!CiderProtocol.Action("next", "value"));
        Check(CiderProtocol.Commands(JsonNode.Parse("""[{"label":"Pause"}]""")).Single() == "Pause");
        foreach (var bad in new[] { """[{"label":true}]""", """[{"label":" "}]""", """[null]""" })
        {
            try { CiderProtocol.Commands(JsonNode.Parse(bad)); throw new Exception("Invalid command"); }
            catch (InvalidDataException) { }
        }
        var page = CiderWorker.Page("const value = '</script>';");
        Check(page.Contains("sandbox=\"allow-scripts\"") && !page.Contains("allow-same-origin") &&
            page.Contains("connect-src 'none'") && !page.Contains("value = '</script>'"));
        var source = """
            import { addMainMenuEntry, AppleMusic } from '@ciderapp/pluginkit';
            export default { identifier:'test.girlie',setup(){
                addMainMenuEntry({label:'Pause', onClick:()=>AppleMusic.pause()});
                addMainMenuEntry({label:'Copy', onClick:()=>navigator.clipboard.writeText(AppleMusic.nowPlayingItem.attributes.name)});
            }};
            """;
        var package = new CiderPackage("test.girlie", "Example", "1", "Test", "", "plugin.js",
            new Dictionary<string, byte[]> { ["plugin.js"] = Encoding.UTF8.GetBytes(source), ["test.wav"] = [21, 22] });
        var init = CiderSession.Bootstrap(package, new(), new(){ ["title"] = "Initial", ["id"] = "123" });
        Check(init.Contains("data:text/javascript;base64,") && !init.Contains("data:audio"));
        if (Environment.GetEnvironmentVariable("GIRLIE_TEST_CIDER") != "1") return;

        using var session = new CiderSession();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = session.Listen(init, message =>
        {
            switch ((string?)message["type"])
            {
                case "ready":
                    Check(CiderProtocol.Commands(message["commands"]).SequenceEqual(["Pause", "Copy"]));
                    session.Send(new { type = "run", index = 0 });
                    break;
                case "action" when (string?)message["action"] == "pause":
                    session.Send(new { type = "state", state = new { title = "New track", id = "124" } });
                    session.Send(new { type = "run", index = 1 });
                    break;
                case "action" when (string?)message["action"] == "copy":
                    Check((string?)message["value"] == "New track");
                    finished.TrySetResult();
                    break;
                case "error": throw new Exception("Sandboxed PluginKit setup failed");
            }
            return Task.CompletedTask;
        });
        await await Task.WhenAny(finished.Task, task).WaitAsync(TimeSpan.FromSeconds(18));
        Check(finished.Task.IsCompletedSuccessfully);
        session.Dispose();
        try { await task.WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException) { }
        Console.WriteLine("Isolated WebKitGTK Cider plugin checks passed.");
    }
}
