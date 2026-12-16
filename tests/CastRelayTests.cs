// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using GirlieMusic;

internal static class CastRelayTests
{
    internal static async Task Run()
    {
        var local = IPAddress.Loopback;
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        using var test = new CastRelay(local, local, (output, ct) => output.WriteAsync("sample"u8.ToArray(), ct).AsTask());
        if (test.Allowed(IPAddress.Parse("192.168.2.1"), test.Url.Authority, test.Url.AbsolutePath) ||
            test.Allowed(local, "example.org", test.Url.AbsolutePath) ||
            test.Allowed(local, test.Url.Authority, test.Url.AbsolutePath + "?x") ||
            (await client.GetAsync(new Uri(test.Url, "wrong"))).StatusCode != HttpStatusCode.Forbidden)
            throw new Exception("Cast relay exposed a stream to the wrong recipient");
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, test.Url));
        if (!head.IsSuccessStatusCode || test.Connected.IsCompleted || head.Content.Headers.ContentType?.MediaType != "audio/mpeg")
            throw new Exception("Cast relay HEAD");
        if (await client.GetStringAsync(test.Url) != "sample") throw new Exception("Cast did not stream");
        await test.Connected;
        await test.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        using var cancelled = new CastRelay(local, local, (_, _) => Task.CompletedTask);
        if (test.Url.AbsolutePath == cancelled.Url.AbsolutePath) throw new Exception("Reused cast URL");
        cancelled.Dispose();
        await cancelled.Completion.WaitAsync(TimeSpan.FromSeconds(2));
    }
}
