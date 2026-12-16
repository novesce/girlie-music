// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Text.Json;
using GirlieMusic;

internal static class RoomTests
{
    internal static async Task Run()
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Listening room check failed."); }
        Check(ListeningRoom.Private(IPAddress.Parse("172.31.0.1")));
        Check(!ListeningRoom.Private(IPAddress.Parse("172.32.0.1")));
        Check(!ListeningRoom.Private(IPAddress.Any));
        Check(!ListeningRoom.Private(IPAddress.Parse("8.8.8.8")));
        var calls = new List<string>();
        using var server = new ListeningRoom(IPAddress.Loopback, (_, cmd, song) =>
        {
            calls.Add(cmd + song);
            return Task.FromResult<string?>(cmd == "next" ? null :
                ListeningRoom.State("a < b", "artist", true, false, 12.3, ["21"], "32"));
        });
        if (RoomInvitation.CanDraw)
        {
            var png = await RoomInvitation.Draw(server.Invite, default);
            Check(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
            Check(!System.Text.Encoding.ASCII.GetString(png).Contains(server.Invite));
        }
        var url = new Uri(server.Invite);
        var key = url.Fragment[1..];
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = url, Timeout = TimeSpan.FromSeconds(4) };
        async Task<HttpStatusCode> Send(string route, string? auth = null, string? song = null, string? origin = null)
        {
            using var q = new HttpRequestMessage(route == "state" ? HttpMethod.Get : HttpMethod.Post, route);
            if (auth != null) q.Headers.Add("X-Girlie-Key", auth);
            if (song != null) q.Headers.Add("X-Girlie-Song", song);
            if (origin != null) q.Headers.Add("Origin", origin);
            using var r = await client.SendAsync(q);
            if (r.IsSuccessStatusCode)
            {
                var state = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
                Check(state.GetProperty("title").GetString() == "a < b" && state.GetProperty("seconds").GetInt32() == 12);
            }
            return r.StatusCode;
        }
        string page = await client.GetStringAsync("/");
        Check(page.Contains("Listening room") && !page.Contains(key) && key.Length == 64);
        Check(await Send("state") == HttpStatusCode.Forbidden);
        Check(await Send("state", new string('0', 64)) == HttpStatusCode.Forbidden);
        Check(await Send("toggle", key, origin: "https://example.org") == HttpStatusCode.Forbidden);
        Check(await Send("unknown", key) == HttpStatusCode.Forbidden);
        Check(await Send("suggest", key, "https://example.org/song/9") == HttpStatusCode.BadRequest);
        Check(await Send("suggest", key, "file:///music") == HttpStatusCode.BadRequest);
        Check(await Send("suggest", key, "https://music.apple.com/us/music-video/123") == HttpStatusCode.BadRequest);
        Check(calls.Count == 0);
        Check(await Send("state", key) == HttpStatusCode.OK);
        Check(await Send("suggest", key, "https://music.apple.com/us/album/foo/20?i=21") == HttpStatusCode.OK);
        Check(await Send("suggest", key, "42") == HttpStatusCode.OK);
        Check(await Send("next", key) == HttpStatusCode.Forbidden);
        Check(calls.SequenceEqual(["state", "suggest21", "suggest42", "next"]));
        var follow = new RoomFollow(server.Invite);
        var clock = await follow.Read(default);
        Check(clock == new RoomFollow.Clock("32", true, 12.3));
        Check(RoomFollow.Decide(clock, "", false, false, 0) == RoomFollow.Step.Start);
        Check(RoomFollow.Decide(clock, "32", true, false, 12) == RoomFollow.Step.Wait);
        Check(RoomFollow.Decide(clock, "32", true, false, 2) == RoomFollow.Step.Seek);
        Check(RoomFollow.Decide(clock, "32", false, false, 12) == RoomFollow.Step.Resume);
        Check(RoomFollow.Decide(clock with { Playing = false }, "32", true, false, 12) == RoomFollow.Step.Pause);
        foreach (var bad in new[] { "http://example.org:4000/#", "http://10.1.1.1:80/#",
                     "http://127.0.0.1:3000/path#", "http://8.8.8.8:4000/#", "http://user@192.168.1.10:8080/#" })
        {
            try { _ = new RoomFollow(bad + key); throw new Exception("Invalid room host accepted"); }
            catch (ArgumentException) { }
        }
        server.Dispose();
        Check(!server.Active);
    }
}
