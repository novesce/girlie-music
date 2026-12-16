// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal sealed class MusicSurface : IMusicSurface
{
    private readonly SemaphoreSlim navigation = new(1);
    private FirefoxConnection? connection;
    private string? tab;
    private bool musicPage, disposed;
    public bool Interactive { get; private set; }
    private int document;
    public event Action? DocumentChanged;
    public bool IsOpen => connection?.Running == true && tab != null;

    internal static bool IsMusic(string url) => Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && parsed.Scheme == "https" && parsed.Host == "music.apple.com" && parsed.IsDefaultPort
        && parsed.UserInfo.Length == 0 && url.StartsWith("https://music.apple.com/", StringComparison.OrdinalIgnoreCase);

    private static string Firefox()
    {
        var path = Environment.GetEnvironmentVariable("GIRLIE_FIREFOX");
        if (string.IsNullOrEmpty(path)) path = "/usr/bin/firefox";
        return Path.IsPathFullyQualified(path) && File.Exists(path) ? path
            : throw new FileNotFoundException("Install Firefox or check GIRLIE_FIREFOX.");
    }

    private static string Profile()
    {
        var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "girlie-music", "firefox");
        if (OperatingSystem.IsLinux()) Directory.CreateDirectory(profile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        InitializeProfile(profile);
        return profile;
    }

    internal static void InitializeProfile(string profile)
    {
        // Upgrade only Girlie's exact defaults. Preserve custom preferences.
        var file = new FileInfo(Path.Combine(profile, "user.js"));
        if (file.LinkTarget != null) throw new IOException();
        const string original = """
                user_pref("browser.shell.checkDefaultBrowser", false);
                user_pref("browser.startup.page", 0);
                user_pref("browser.aboutwelcome.enabled", false);
                user_pref("browser.startup.homepage_override.mstone", "ignore");
                user_pref("browser.newtabpage.enabled", false);
                user_pref("browser.tabs.warnOnClose", false);
                user_pref("media.hardwaremediakeys.enabled", false);
                user_pref("media.eme.enabled", true);
                """;
        if (file.Exists && file.Length != 0 &&
            (file.Length > original.Length + 8 || File.ReadAllText(file.FullName).TrimEnd() != original)) return;
        // A dedicated, single-tab player doesn't need spare content processes
        // or a set of rendered history pages. Leave its HTTP disk cache intact.
        const string lean = """
                user_pref("dom.ipc.processPrelaunch.enabled", false);
                user_pref("browser.sessionhistory.max_total_viewers", 0);
                user_pref("browser.cache.memory.capacity", 8192);
                """;
        var temporary = Path.Combine(profile, ".user-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(temporary, original + "\n" + lean + "\n");
            File.Move(temporary, file.FullName, true);
        }
        finally { File.Delete(temporary); }
    }

    private async Task Start(bool interactive)
    {
        if (IsOpen && Interactive == interactive) return;
        // Finish closing the previous mode before reusing its profile.
        await Close();
        ObjectDisposedException.ThrowIf(disposed, this);
        Interactive = interactive;
        var ui = SynchronizationContext.Current;
        var c = new FirefoxConnection(Firefox(), Profile(), interactive);
        connection = c;
        void Handle(string method, JsonObject args)
        {
            if (disposed || c != connection) return;
            if (method == "Disconnected") tab = null;
            else if (tab == null || (string?)args["context"] != tab) return;
            else if (method == "browsingContext.contextDestroyed") tab = null;
            else if (method != "browsingContext.navigationCommitted") return;
            musicPage = tab != null && IsMusic((string?)args["url"] ?? "");
            document++;
            DocumentChanged?.Invoke();
            if (tab == null) _ = CloseDisconnected(c);
        }
        c.Message += (method, args) =>
        {
            if (ui != null) ui.Post(_ => Handle(method, args), null);
            else Handle(method, args);
        };
        await c.Connect();
        var tree = await c.Call("browsingContext.getTree", new { maxDepth = 0 });
        // Never select a popup, account page, existing tab or sign-in frame.
        var blank = tree["contexts"]!.AsArray().OfType<JsonObject>().FirstOrDefault(t =>
            (string?)t["url"] == "about:blank" && t["originalOpener"] == null && t["parent"] == null);
        tab = (string?)blank?["context"] ?? throw new IOException("Couldn’t open the Firefox player tab.");
        await c.Call("session.subscribe", new
        {
            events = new[] { "browsingContext.navigationCommitted", "browsingContext.contextDestroyed" },
            contexts = new[] { tab }
        });
    }

    public async Task Navigate(string url, bool interactive)
    {
        if (!IsMusic(url)) throw new ArgumentException("Choose an Apple Music link.");
        await navigation.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            await Start(interactive);
            await connection!.Call("browsingContext.navigate", new { context = tab, url, wait = "interactive" });
        }
        catch { await Close(); throw; }
        finally { navigation.Release(); }
    }

    public async Task<JsonNode?> Evaluate(string script, bool isolated = false)
    {
        if (!IsOpen || !musicPage || disposed) return null;
        int before = document;
        var target = new JsonObject { ["context"] = tab };
        if (isolated) target["sandbox"] = "Girlie.Transport";
        var response = await connection!.Call("script.evaluate", new
        {
            target, awaitPromise = true, userActivation = true,
            expression = "(location.origin === 'https://music.apple.com' && window === window.top) ? Promise.resolve((\n" +
                         script + "\n)).then(value => JSON.stringify(value)) : null"
        });
        if (before != document || !musicPage || disposed || (string?)response["type"] != "success" ||
            (string?)response["result"]?["type"] != "string") return null;
        return JsonNode.Parse((string)response["result"]!["value"]!);
    }

    public async Task Show()
    {
        if (disposed || !IsOpen || !Interactive) return;
        await connection!.Call("browsingContext.activate", new { context = tab });
    }

    private async Task Close()
    {
        var old = connection;
        connection = null;
        tab = null;
        musicPage = false;
        document++;
        if (old != null) await old.DisposeAsync();
    }

    private async Task CloseDisconnected(FirefoxConnection source)
    {
        // A popup can outlive the player tab. Never leave a hidden player
        // behind, or tear down a replacement launched during recovery.
        await Task.Yield();
        await navigation.WaitAsync();
        try { if (source == connection) await Close(); }
        finally { navigation.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await navigation.WaitAsync();
        try { await Close(); }
        finally { navigation.Release(); }
    }
}
