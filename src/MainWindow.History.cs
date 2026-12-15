// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private sealed record Visit(string Name, AppleView? View = null, int LocalList = 0, string SearchFor = "");
    private readonly List<Visit> past = [], future = [];
    private Visit CurrentVisit => new(page, IsCloudPage ? appleView : null, page == "Playlist" ? playlistId : 0,
        page == "Search" ? query : "");

    private void Travel(bool backwards)
    {
        var from = backwards ? past : future;
        if (from.Count == 0) return;
        var visit = from[^1];
        from.RemoveAt(from.Count - 1);
        (backwards ? future : past).Add(CurrentVisit);
        Navigate(visit.Name, visit.View, visit.LocalList, visit.SearchFor, replay: true);
    }

    private void Navigate(string name, AppleView? view = null, int localList = 0, string searchFor = "", bool replay = false)
    {
        if (mini) Mini();
        CloseDialog();
        var previous = CurrentVisit;
        page = name;
        playlistId = localList;
        appleView = view ?? new();
        if (page == "Search") query = searchFor;
        if (previous != CurrentVisit)
        {
            sortMode = 0;
            libraryFilter = "";
            if (!replay)
            {
                if (past.Count >= 50) past.RemoveAt(0);
                past.Add(previous);
                future.Clear();
            }
        }
        if (page is "Top 50" or "Discover" && !gettingCharts && charts.Count == 0) FetchCharts();
        if (page == "Downloads") RefreshDownloads();
        if (page == "Search")
        {
            search.Text = query;
            searchError = ""; results = []; searching = true;
            Send("search", new { market = Market, query });
        }
        else if (previous.Name == "Search") search.Clear();
        if (IsCloudPage || page == "Radio")
        {
            if (!apple.Authorized) Run(apple.EnsurePlayer());
            else if (page == "Radio") { if (!stations.Loaded) FetchStations(); }
            else if (!Collection.Loaded || (!replay && FavoritesOnly)) FetchLibrary(repaint: false);
        }
        Sidebar(); UpdatePivots(); RefreshPage(); Focus();
    }
}
