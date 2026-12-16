// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private AppleView appleView = new();
    private readonly AppleCollection library = new(), appleFavorites = new(), stations = new();
    private readonly Dictionary<(string Category, string Id, bool Favorites), AppleCollection> collections = [];
    private AppleCollection? loadingCollection;
    private bool IsCloudPage => page is "Apple Music" or "Girlie favorites";
    private bool FavoritesOnly => page == "Girlie favorites" && appleView.Root;
    private bool ShowRelated => FavoritesOnly && appleView.Kind is "albums" or "artists";
    private AppleCollection Collection
    {
        get
        {
            if (appleView.Category == "songs") return FavoritesOnly ? appleFavorites : library;
            var key = (appleView.Category, appleView.Id, FavoritesOnly);
            if (collections.TryGetValue(key, out var cached)) return cached;
            if (collections.Count >= 24) collections.Remove(collections.Keys.First());
            return collections[key] = new();
        }
    }
    private void ClearCollections()
    {
        loadingCollection = null;
        ClearFavoriteFlags();
        library.Clear(); appleFavorites.Clear(); stations.Clear();
        collections.Clear();
        past.RemoveAll(v => v.View is { Root: false });
        future.RemoveAll(v => v.View is { Root: false });
        if (!appleView.Root && !appleView.Catalog) appleView = new();
        libraryFilter = "";
    }
    private void ReceiveCollection(JsonObject result)
    {
        var list = loadingCollection;
        loadingCollection = null;
        if (!apple.Authorized || list == null || closing) return;
        list.Receive(result);
        if (list == appleFavorites && list.Error == "")
        {
            if (list.RequestOffset == 0)
            {
                // Dropping off the first page does not prove a song was
                // removed. Recheck visible rows using their catalog IDs.
                favoriteFlags.Clear();
                requestedFlags.Clear();
            }
            foreach (var track in list.Songs)
                if (FavoriteSongs.Eligible(track)) favoriteFlags[TextOf(track, "id")] = true;
            UpdateSongButtons();
        }
        if (page == "Radio" && list == stations) RefreshPage();
        if (!IsCloudPage) return;
        if (ShowRelated && list == Collection && !appleFavorites.Loaded && appleFavorites.Error == "")
            RequestCollection(appleFavorites, false, true, "songs", "");
        if (list == Collection || (ShowRelated && list == appleFavorites)) RefreshPage();
    }
    private void RequestCollection(AppleCollection list, bool more, bool favorites, string category, string id)
    {
        if (!apple.Authorized || loadingCollection == list || (more && !list.NextOffset.HasValue)) return;
        // MusicKit discards superseded requests. Keep the destination paired
        // with the latest one, even if the user changes pages mid-request.
        loadingCollection = list;
        list.Begin(more);
        Run(apple.Library(list.RequestOffset, favorites, category, id));
    }
    private void FetchLibrary(bool more = false, bool repaint = true)
    {
        if (!IsCloudPage) return;
        RequestCollection(Collection, more, FavoritesOnly, appleView.Category, appleView.Id);
        if (repaint) RefreshPage();
    }
    private void FetchStations(bool more = false)
    {
        if (!apple.Authorized) { Run(apple.EnsurePlayer()); return; }
        RequestCollection(stations, more, false, "stations", "");
        if (page == "Radio") RefreshPage();
    }
    private void PlayStation(JsonObject station)
    {
        if (TextOf(apple.Track, "stationId") == TextOf(station, "id") && isStation) { Toggle(); return; }
        SwitchOutput(async _ =>
        {
            ReleaseLocal(); hasSession = false; recorded = "";
            Send("reset");
            await apple.PlayStation(station);
        });
    }
}
