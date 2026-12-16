// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal static class LastFmTests
{
    private static readonly LastFmTrack Song = new("100", "A & B", "歌 + 1", "Ⅲ", 120);
    private const long Start = 1_700_000_000;

    internal static void Run()
    {
        CheckSources();
        CheckListen();
        CheckApi().GetAwaiter().GetResult();
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    private static void CheckSources()
    {
        JsonObject song = new()
        {
            ["id"] = Song.Id, ["artist"] = Song.Artist, ["album"] = Song.Album, ["title"] = Song.Title
        };
        LastFmTrack? Source(double length = 120, bool local = false, bool preview = false) =>
            LastFmTrack.Catalog(song, length, local, preview);
        Check(Source() == Song, "Dropped catalog metadata.");
        Check(Source(local: true) == null && Source(preview: true) == null &&
              Source(30) == null && Source(double.NaN) == null, "Ineligible source.");
        foreach (var key in new[] { "stationId", "pendingMetadata", "kind" })
        {
            song[key] = "music-video";
            Check(Source() == null, "Ineligible media.");
            song.Remove(key);
        }
        song["id"] = "local-file";
        Check(Source() == null, "Local ID leaked.");
        song["id"] = "100";
        song["artist"] = " ";
        Check(Source() == null, "Blank artist.");
    }

    private static void CheckListen()
    {
        var clock = new LastFmListen();
        var events = new List<LastFmEvent>();
        void Tick(int t, double pos, bool play = true, bool history = true, bool live = true, LastFmTrack? song = null)
        {
            if (clock.Observe(song ?? Song, play, pos, 1, 1000L * t, Start + t, history, live) is { } item)
                events.Add(item);
        }
        Tick(0, 0);
        Tick(1, 0);
        Check(events.Count == 0, "Stall announced.");
        for (int i = 2; i <= 21; i++) Tick(i, i - 1);
        Tick(22, 20, false);
        Tick(180, 20);
        Tick(181, 78);
        for (int i = 182; i <= 220; i++) Tick(i, i - 103);
        Check(events is [{ StartedAt: null }], "Pause or seek credited.");
        Tick(221, 118);
        Tick(222, 119);
        Check(events is [{ StartedAt: null }, { StartedAt: Start }], "Missing or duplicate scrobble.");
        for (int i = 0; i <= 119; i++) Tick(223 + i, i);
        Check(events.Count == 4 && events[^1].StartedAt == Start + 223, "Replay was lost.");

        clock.Suspend();
        Tick(350, 40);
        for (int i = 1; i < 69; i++) Tick(350 + i, 40 + i);
        Check(events.Count == 4, "Consent toggle repeated a submission.");

        events.Clear();
        var other = Song with { Duration = 900, Id = "200" };
        for (int i = 0; i < 240; i++) Tick(500 + i, i, live: false, song: other);
        Check(events.Count == 0, "Early scrobble or Now Playing enabled without consent.");
        Tick(740, 240, live: false, song: other);
        Check(events is [{ StartedAt: Start + 500 }], "Missing four-minute scrobble.");

        events.Clear();
        for (int i = 0; i <= 100; i++) Tick(800 + i, i, history: false, live: false);
        Check(events.Count == 0, "Sharing without consent.");
        Tick(901, 101, history: false);
        Tick(902, 102);
        Check(events is [{ StartedAt: null }], "Retroactive scrobble.");
    }

    private sealed class Fixture : HttpMessageHandler
    {
        internal readonly Queue<(string Method, string Signature, string Response)> Requests = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var (method, signature, reply) = Requests.Dequeue();
            var uri = request.RequestUri!;
            bool read = method.StartsWith("auth.", StringComparison.Ordinal);
            Check(uri.GetLeftPart(UriPartial.Path) == "https://ws.audioscrobbler.com/2.0/" &&
                (read ? request.Method == HttpMethod.Get : request.Method == HttpMethod.Post && uri.Query == ""),
                "Wrong method or endpoint.");
            string body = read ? uri.Query : await request.Content!.ReadAsStringAsync(token);
            var parameters = System.Web.HttpUtility.ParseQueryString(body);
            Check(parameters["method"] == method && parameters["api_sig"] == signature &&
                !body.Contains(new string('b', 32)), "Wrong UTF-8 signature or leaked shared secret.");
            if (!read)
                Check(parameters["artist"] == Song.Artist && parameters["track"] == Song.Title &&
                    parameters["album"] == Song.Album && parameters["sk"] == new string('d', 32) &&
                    parameters["timestamp"] == (method == "track.scrobble" ? "1700000000" : null),
                    "Wrong song or timestamp.");
            return new HttpResponseMessage(reply.Contains("<error") ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                { Content = new StringContent(reply) };
        }
    }

    private static async Task CheckApi()
    {
        // The fixture intercepts every request. No real keyring or network access.
        var handler = new Fixture();
        using var http = new HttpClient(handler);
        var key = new string('a', 32);
        var secret = new string('b', 32);
        var request = new string('c', 32);
        var session = new string('d', 32);
        var api = new LastFmApi(http, key, secret);
        handler.Requests.Enqueue(("auth.getToken", "516d3f44dbfc22e69ab4d473a32e56ea",
            $"<lfm status='ok'><token>{request}</token></lfm>"));
        var uri = await api.Authorize(default);
        Check(uri.AbsoluteUri == $"https://www.last.fm/api/auth/?api_key={key}&token={request}", "Invalid approval link.");
        handler.Requests.Enqueue(("auth.getSession", "b33bd3b34c3425aa73ac992c9ac15ea7",
            $"<lfm status='failed'><error code='14'>{secret}</error></lfm>"));
        try { await api.Finish(uri, default); throw new Exception("Pending authorization accepted."); }
        catch (LastFmError e) when (e.Code == 14 && !e.Message.Contains(secret)) { }
        handler.Requests.Enqueue(("auth.getSession", "b33bd3b34c3425aa73ac992c9ac15ea7",
            $"<lfm status='ok'><session><name>test</name><key>{session}</key></session></lfm>"));
        var account = await api.Finish(uri, default);
        Check(account.Session == session && !account.Scrobble && !account.NowPlaying &&
            !account.ToString().Contains(secret) && LastFmAccount.Parse(JsonSerializer.Serialize(account)) == account,
            "Session or consent defaults lost.");
        var cmd = LastFmAccount.Store.Command("store");
        Check(cmd.RedirectStandardInput && cmd.ArgumentList.TakeLast(4).SequenceEqual(
            ["application", "girlie-music", "service", "lastfm"]), "Keyring scopes mixed.");
        handler.Requests.Enqueue(("track.updateNowPlaying", "851195a32a0405e4cbf05f094444041f",
            "<lfm status='ok'><nowplaying><ignoredMessage code='0'/></nowplaying></lfm>"));
        await api.Submit(session, new(Song, null), default);
        handler.Requests.Enqueue(("track.scrobble", "55afdebc2af526e337702c1a040a4035",
            "<lfm status='ok'><scrobbles accepted='1' ignored='0'/></lfm>"));
        await api.Submit(session, new(Song, Start), default);
        handler.Requests.Enqueue(("track.scrobble", "55afdebc2af526e337702c1a040a4035",
            "<lfm status='ok'><scrobbles accepted='0' ignored='1'/></lfm>"));
        try { await api.Submit(session, new(Song, Start), default); throw new Exception("Ignored scrobble accepted."); }
        catch (LastFmError) { }
        Check(handler.Requests.Count == 0, "Missing request.");
    }
}
