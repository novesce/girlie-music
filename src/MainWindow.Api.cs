// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private AppleApi? api;
    private bool ApiPersonal => api?.Personal == true;
    private bool ApiConnected => api != null;
    private bool CanBrowse => ApiPersonal || (appleView.Catalog && ApiConnected);
    private CancellationTokenSource apiLifetime = new();
    private CancellationTokenSource? collectionRequest;

    private async Task RestoreApi()
    {
        var token = apiLifetime.Token;
        try
        {
            var saved = await AppleCredentials.LoadAsync(token);
            if (!token.IsCancellationRequested && saved != null) ApplyApi(saved);
        }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) Toast("Open Apple Music API in Preferences to load your saved connection.");
        }
    }

    private void ApplyApi(AppleApi? next)
    {
        apiLifetime.Cancel();
        apiLifetime.Dispose();
        apiLifetime = new();
        ClearCollections();
        api = next;
        if (api != null) api.CatalogMarket = Market;
        client.SetApi(api);
        gettingCharts = false;
        if (ShowsCharts) FetchCharts(repaint: false);
        else if (page is "Search" or "Videos" && query.Length != 0)
        {
            searching = true;
            Send("search", new { market = Market, query, videos = page == "Videos" });
        }
        else if (IsCloudPage && CanBrowse) FetchLibrary(repaint: false);
        else if (page == "Radio" && ApiConnected) FetchStations(repaint: false);
        if (page == "Discover" && ApiPersonal) PreloadLibrary();
        Repaint();
    }

    private async Task LoadCollection(AppleApi current, AppleCollection list, bool favorites, string category, string id)
    {
        collectionRequest?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(apiLifetime.Token);
        collectionRequest = request;
        try
        {
            var result = await current.Library(list.RequestOffset, favorites, category, id, request.Token);
            if (!request.IsCancellationRequested && loadingCollection == list) ReceiveCollection(result);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (collectionRequest == request) collectionRequest = null; }
    }

    private async Task<Dictionary<string, bool>> FavoriteFlags(string[] ids, bool? desired = null)
    {
        if (api == null) return [];
        var token = apiLifetime.Token;
        try { return await api.FavoriteFlags(ids, desired, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return []; }
    }
}
