// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using GirlieMusic;

internal static class PlayerOutputTests
{
    public static void Run()
    {
        const string prefix = "WebDriver BiDi listening on ws://";
        if (FirefoxConnection.Endpoint(prefix + "127.0.0.1:38983")?.AbsoluteUri != "ws://127.0.0.1:38983/session" ||
            FirefoxConnection.Endpoint(prefix + "[::1]:59192")?.Port != 59192)
            throw new Exception("Missing Firefox loopback endpoint.");
        foreach (var host in new[] { "localhost:123", "0.0.0.0:123", "127.0.0.1:0", "127.0.0.1:65536",
            "127.0.0.1:123@elsewhere", "127.0.0.1:123/path", "127.0.0.1:123?extra", "[::1]:-1" })
            if (FirefoxConnection.Endpoint(prefix + host) != null) throw new Exception("Unexpected player endpoint.");

        var start = new ProcessStartInfo();
        start.Environment["PULSE_PROP"] = "example=hello";
        SpatialOutput.TagPlayer(start);
        if (!start.Environment["PULSE_PROP"]!.StartsWith("example=hello girlie.session="))
            throw new Exception("Player stream tag missing.");
        const string inputs = """
            [{"index":7,"properties":{"application.name":"Firefox"}},
             {"index":8,"properties":{"girlie.session":"other"}},
             {"index":9,"properties":{"girlie.session":"mine"}},
             {"index":10,"properties":{"girlie.session":"mine"}},{"index":11}]
            """;
        if (!SpatialOutput.Inputs(inputs, "mine").SequenceEqual(new uint[] { 9, 10 }))
            throw new Exception("Routing must only select this player's streams.");
        if (SpatialOutput.NewInput("Event 'new' on sink-input #17") != 17 ||
            SpatialOutput.NewInput("Event 'change' on sink-input #17") != null ||
            SpatialOutput.NewInput("Event 'new' on source-output #17") != null)
            throw new Exception("Only respond to newly created playback streams.");
        foreach (string name in new[] { "/tmp/f.wav", "hidden/../file.wav", "invalid\n.wav", ".hidden.wav", "a.mp3" })
        {
            try { ImpulseLibrary.Resolve(name); }
            catch (InvalidDataException) { continue; }
            throw new Exception("Unexpected impulse path.");
        }
        string graph = SpatialOutput.Graph("example", "/private/quote\".wav", 0.375);
        if (graph.Contains("quote\"") || !graph.Contains("channel = 0 gain = 0.375") ||
            !graph.Contains("channel = 1 gain = 0.375")) throw new Exception("Invalid stereo graph.");
    }
}
