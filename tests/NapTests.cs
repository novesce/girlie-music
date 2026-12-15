// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace GirlieMusic;

internal static class NapTests
{
    private static void Check(bool value, string test)
    {
        if (!value) throw new Exception("NAP check failed: " + test);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Unexpectedly accepted invalid NAP operation.");
    }

    public static void Run()
    {
        if (!OperatingSystem.IsLinux()) return;
        var tools = Directory.CreateTempSubdirectory("girlie-nap-test-");
        string PathOf(string name) => Path.Combine(tools.FullName, name);
        void Write(string name, string text) => File.WriteAllText(PathOf(name), text);
        void Install(string name, string body)
        {
            Write(name, "#!/bin/sh\nset -eu\ndir=${0%/*}\n" + body + "\n");
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(PathOf(name), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            using var nap = new Nap([tools.FullName], PathOf("pactl"));
            JsonNode Call(string name, JsonObject? args = null) =>
                JsonNode.Parse(nap.Command(name, args ?? [], default).GetAwaiter().GetResult())!;
            JsonNode Status() => Call("napStatus");
            JsonNode Switch(string key, string preset) =>
                Call("napSwitch", new() { ["routeKey"] = key, ["preset"] = preset });

            Check((string?)Status()["state"] == "missing", "absent NAP");
            Reject(() => Call("openNap"));
            Install("nap-gui", "exit 0");
            Check((bool)Call("openNap")["opened"]!, "open GUI");
            Install("nap-headphones", """
                test "$1" = "--list-outputs"
                cat "$dir/routes"
                """);
            Install("pw-nap", """
                case "$1" in
                  --status) cat "$dir/live" ;;
                  --switch)
                    echo "$2" > "$dir/switched"
                    echo "ok rate=48000 preset=$2" > "$dir/live"
                    if [ -e "$dir/disconnect" ]; then echo '{}' > "$dir/routes"; fi ;;
                  *) exit 1 ;;
                esac
                """);
            Install("pactl", """
                test "$*" = "-f json list sinks"
                echo '[{"name":"bluez_output.AA_BB.99A","properties":{"api.bluez5.codec":"sbc"}},{"name":"bluez_output.AA_BB.2","properties":{"api.bluez5.codec":"aac"}}]'
                """);
            Write("routes", "{}");
            Check((string?)Status()["state"] == "offline", "offline");
            Write("routes", """
                {"selected":"hidden","unavailable":[{"id":"hidden","reason":"call-mode","codec":"mSBC"}]}
                """);
            Check((string?)Status()["state"] == "call-mode", "call mode");
            const string routes = """
                {"active":"bluez_output.AA_BB","outputs":[{"id":"bluez_output.AA_BB","kind":"Bluetooth","profile":"headphones","name":"bluez_output.AA_BB"}],"overrides":{"bluez_output.AA_BB":"apex-reference"},"is_default":true}
                """;
            Write("routes", routes);
            Write("live", "ok rate=48000 backend=zluda preset=/private/secret track.json");
            var view = Status();
            Check((string?)view["backend"] == "ZLUDA" && (string?)view["codec"] == "AAC" &&
                  (string?)view["assigned"] == "apex-reference" && (bool)view["processing"]!, "live status");
            Check(!view.ToJsonString().Contains("AA_BB") && !view.ToJsonString().Contains("private"), "privacy");
            string key = (string)view["routeKey"]!;
            Check(key.Length == 64, "route token");
            Reject(() => Switch("stale", "bypass"));
            Reject(() => Switch(key, "/tmp/music.json"));
            Write("live", "ok rate=48000 switching=1 preset=bypass");
            Reject(() => Switch(key, "apex-movie"));
            Write("live", "ok rate=48000 preset=bypass");
            Write("routes", routes.Replace("true", "false"));
            Reject(() => Switch(key, "apex-horizon"));
            Check(!File.Exists(PathOf("switched")), "never switched invalid route");
            Write("routes", routes);
            Check((string?)Switch(key, "apex-clarity-deep")["preset"] == "apex-clarity-deep", "confirmed preset");
            Check((string?)Switch(key, "bypass")["state"] == "bypass", "bypass");
            Write("disconnect", "yes");
            Reject(() => Switch(key, "apex-reference"));

            Install("nap-atmos", """
                test "$#" = 2 && test -f "$1" && test ! -e "$2"
                echo "$2" > "$dir/output"
                case "$1" in
                  *invalid*) touch "$2"; exit 1 ;;
                  *cancel*)
                    sleep 30 &
                    echo "$!" > "$dir/child"
                    wait ;;
                  *) echo 'test-only' > "$2"
                     echo '{"format":"TrueHD Atmos","objects":11,"frames":4800,"rate":48000}' ;;
                esac
                """);
            JsonObject Input(string name)
            {
                Write(name, "test");
                return new() { ["url"] = new Uri(PathOf(name)).AbsoluteUri };
            }
            Reject(() => Call("render", new() { ["url"] = "https://example.com/music.thd" }));
            Reject(() => Call("render", new() { ["url"] = "file://remote/music.thd" }));
            var render = Call("render", Input("A #1 & B.thd"));
            var path = new Uri((string)render["url"]!).LocalPath;
            Check((string?)render["title"] == "A #1 & B" && File.Exists(path), "render metadata");
            var privateDir = Path.GetDirectoryName(path)!;
            Check((File.GetUnixFileMode(privateDir) & (UnixFileMode)63) == 0, "private directory");
            Reject(() => Call("render", Input("invalid.ec3")));
            string LastDir() => Path.GetDirectoryName(File.ReadAllText(PathOf("output")).Trim())!;
            Check(!Directory.Exists(LastDir()) && File.Exists(path), "failure cleanup");
            nap.Clear();
            Check(!Directory.Exists(privateDir), "clear");
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var pending = nap.Command("render", Input("cancel.ec3"), stop.Token);
            Check(SpinWait.SpinUntil(() => File.Exists(PathOf("child")) && new FileInfo(PathOf("child")).Length > 0,
                                     TimeSpan.FromSeconds(3)), "render started");
            stop.Cancel();
            try { pending.GetAwaiter().GetResult(); throw new Exception("Render should have been canceled."); }
            catch (OperationCanceledException) { }
            Check(!Directory.Exists(LastDir()), "cancellation cleanup");
            var child = File.ReadAllText(PathOf("child")).Trim();
            bool Gone()
            {
                try { return File.ReadAllText($"/proc/{child}/status").Contains("State:\tZ"); }
                catch (IOException) { return true; }
            }
            Check(SpinWait.SpinUntil(Gone, TimeSpan.FromSeconds(1)), "renderer child stopped");
            Call("render", Input("final.ec3"));
            nap.Dispose();
            Check(!Directory.Exists(LastDir()), "dispose");
        }
        finally { tools.Delete(recursive: true); }
    }
}
