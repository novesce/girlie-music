// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GirlieMusic;

// Ephemeral remote. No filesystem server, cookies, proxying, or audio transfer.
// The invite is a fragment. Only the page's same-origin API requests carry it.
internal sealed class ListeningRoom : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly Func<ListeningRoom, string, string, Task<string?>> action;
    private readonly SemaphoreSlim requests = new(8);
    private readonly string origin;
    private readonly long expires;
    public string Invite => origin + "/#" + key;
    public bool Active => listener.IsListening && Environment.TickCount64 < expires;

    internal static bool Private(IPAddress ip) => ip.GetAddressBytes() is
        [127, 0, 0, 1] or [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];

    public static IEnumerable<IPAddress> Addresses()
    {
        yield return IPAddress.Loopback;
        foreach (var ip in NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(Private).Distinct())
            yield return ip;
    }

    internal ListeningRoom(IPAddress address, Func<ListeningRoom, string, string, Task<string?>> action)
    {
        if (!Private(address)) throw new ArgumentException("Choose a private network.");
        this.action = action;
        using var probe = new TcpListener(address, 0);
        probe.Start();
        origin = $"http://{address}:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();
        expires = Environment.TickCount64 + 2 * 60 * 60 * 1000;
        listener.Prefixes.Add(origin + "/");
        try { listener.Start(); }
        catch { listener.Close(); throw; }
        _ = Task.Run(Serve);
    }

    private async Task Serve()
    {
        try
        {
            while (Active)
            {
                var context = await listener.GetContextAsync();
                if (!requests.Wait(0)) { context.Response.Abort(); continue; }
                _ = Respond(context);
            }
        }
        catch (Exception) { listener.Close(); }
    }

    private async Task Respond(HttpListenerContext context)
    {
        var q = context.Request;
        var r = context.Response;
        try
        {
            r.KeepAlive = false;
            r.StatusCode = 403;
            r.Headers["Cache-Control"] = "no-store";
            r.Headers["Referrer-Policy"] = "no-referrer";
            r.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; connect-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'";
            if (!Active || !Private(q.RemoteEndPoint.Address) ||
                "http://" + q.Headers["Host"] != origin || (q.Headers["Origin"] is { } source && source != origin) ||
                q.Headers["Sec-Fetch-Site"] == "cross-site" && q.RawUrl != "/") return;
            bool page = q.HttpMethod == "GET" && q.RawUrl == "/";
            string? text;
            if (page) text = Page;
            else
            {
                var secret = q.Headers["X-Girlie-Key"];
                if (secret?.Length != key.Length || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(secret))) return;
                string command = (q.RawUrl ?? "").TrimStart('/');
                if (command == "state" ? q.HttpMethod != "GET" :
                    q.HttpMethod != "POST" || command is not ("suggest" or "toggle" or "next" or "previous")) return;
                string id = "";
                if (command == "suggest")
                {
                    string input = q.Headers["X-Girlie-Song"] ?? "";
                    if (input.Length is > 0 and <= 20 && input[0] != '0' && input.All(char.IsAsciiDigit)) id = input;
                    else if (input.Length > 1024 || CatalogLink.Parse(input, out id) != CatalogTarget.Song)
                    { r.StatusCode = 400; return; }
                }
                text = await action(this, command, id);
                if (text == null) return;
            }
            var data = Encoding.UTF8.GetBytes(text);
            r.StatusCode = 200;
            r.ContentType = (page ? "text/html" : "application/json") + "; charset=utf-8";
            r.ContentLength64 = data.Length;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            await r.OutputStream.WriteAsync(data, timeout.Token);
        }
        catch (Exception) { r.Abort(); }
        finally { requests.Release(); try { r.Close(); } catch (Exception) { } }
    }

    internal static string State(string title, string artist, bool playing, bool controls, double seconds,
        IEnumerable<string> suggestions, string song = "") => JsonSerializer.Serialize(new
        { title, artist, playing, controls, song, position = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0,
          seconds = double.IsFinite(seconds) ? (int)Math.Max(0, seconds) : 0, suggestions });

    public void Dispose() => listener.Close();

    private const string Page = """
        <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Girlie Music · Listening room</title>
        <style>
        *{box-sizing:border-box}body{background:#101014;color:#f5f3fa;font:1rem system-ui;margin:clamp(20px,7vw,90px) auto;max-width:35rem;padding:1rem}
        header{letter-spacing:.14em;text-transform:uppercase;font-size:.78rem;color:#ffadd3}h1{font-weight:500;font-size:2.6rem;letter-spacing:-.04em;margin-bottom:.4rem;overflow-wrap:anywhere}
        p{color:#dad5e5;overflow-wrap:anywhere}section{background:#201d27;padding:1rem;margin-top:2rem;border-radius:10px}
        button,input{padding:.8rem;border:0;border-radius:5px;font:inherit;margin:.35rem 0}input{width:100%;background:#14131a;color:white}
        button{background:#393341;color:white;cursor:pointer}button.primary{color:#241220;background:#ffadd3}output{display:block;margin:1rem 0;color:#ffadd3}
        </style><header>Girlie Music · Listening room</header><h1 id="title">Connecting…</h1><p id="artist"></p><p id="clock"></p>
        <div id="controls" hidden><button id="previous">Previous</button> <button class="primary" id="toggle">Play</button> <button id="next">Next</button></div>
        <section><label for="song">Request a song</label><input id="song" placeholder="Apple Music song link or catalog ID" autocomplete="off" maxlength="1024">
        <button class="primary" id="send">Send to host</button><p id="pending"></p></section>
        <output id="notice"></output><p>Sound plays at the host. The host approves requests.</p>
        <script>
        const key=location.hash.slice(1), el=id=>document.getElementById(id);
        history.replaceState(null,'','/');
        let stopped=false;
        async function call(cmd){
          if(stopped)return;
          try{
            const headers={'X-Girlie-Key':key};
            if(cmd==='suggest')headers['X-Girlie-Song']=encodeURI(el('song').value.trim());
            const r=await fetch('/'+cmd,{method:cmd==='state'?'GET':'POST',headers,credentials:'omit',redirect:'error'});
            if(!r.ok){el('notice').textContent=r.status===400?'Paste a valid song link or ID.':'Room closed, action unavailable or link expired.';return}
            const s=await r.json();
            el('title').textContent=s.title||'Nothing playing';el('artist').textContent=s.artist;
            el('clock').textContent=(s.playing?'Playing':'Paused')+' · '+Math.floor(s.seconds/60)+':'+String(s.seconds%60).padStart(2,'0');
            el('controls').hidden=!s.controls;el('toggle').textContent=s.playing?'Pause':'Play';
            el('pending').textContent=s.suggestions.length?'Waiting for approval · '+s.suggestions.join(', '):'No pending requests';
            if(cmd==='suggest'){el('song').value='';el('notice').textContent='Request sent.'}
          }catch{stopped=true;el('notice').textContent='Disconnected. Open a fresh invitation to reconnect.'}
        }
        for(const cmd of ['previous','toggle','next'])el(cmd).onclick=()=>call(cmd);
        el('send').onclick=()=>call('suggest');
        async function refresh(){await call('state');if(!stopped)setTimeout(refresh,2500)}
        if(/^[0-9A-F]{64}$/.test(key))refresh();else el('title').textContent='Use your room invitation';
        </script></html>
        """;
}
