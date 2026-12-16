// SPDX-License-Identifier: GPL-3.0-only
// Return only display and playback fields from an authorized request.
((offset, favorites = false, category = 'songs', id = '') => {
    if (location.origin !== 'https://music.apple.com' || (typeof window !== 'undefined' && window.top !== window)) return false;
    if (!Number.isSafeInteger(offset) || offset < 0 || typeof favorites !== 'boolean' || typeof id !== 'string') return false;
    const numericId = /^[1-9][0-9]{0,19}$/;
    const formats = {
        playlists: /^p\.[a-zA-Z0-9_-]{1,126}$/,
        albums: /^l\.[a-zA-Z0-9_-]{1,126}$/,
        artists: /^r\.[a-zA-Z0-9_-]{1,126}$/,
        'catalog-playlists': /^pl\.[a-zA-Z0-9_-]{1,125}$/,
        'catalog-albums': numericId,
        'catalog-artists': numericId
    };
    const stations = category === 'stations';
    if (stations && (offset || favorites || id)) return false;
    if (typeof category !== 'string' || (!stations && category !== 'songs' && !Object.hasOwn(formats, category))) return false;
    const catalog = category.startsWith('catalog-');
    if (id ? (favorites || category === 'songs' || !formats[category].test(id)) : catalog) return false;
    const artistAlbums = id && (category === 'artists' || category === 'catalog-artists');
    const rows = !id ? category : artistAlbums ? 'albums' : 'songs';
    const request = {};
    globalThis.girlieLibraryRequest = request;
    // Resolve just this caller's BiDi evaluation. Never leave a previous
    // account's tracks in a page-global result for the next request to read.
    const returnResult = result => globalThis.girlieLibraryRequest === request ? result : null;
    const signIn = { error: 'Sign in to Apple Music to load your library.' };
    const text = s => typeof s === 'string' ? s.trim().slice(0, 512) : '';
    const catalogId = id => numericId.test(String(id)) ? String(id) : '';
    function link(value, artwork, id) {
        if (typeof value !== 'string' || value.length > 2048) return '';
        try {
            const url = new URL(value.replaceAll('{w}', '320').replaceAll('{h}', '320'));
            if (url.protocol !== 'https:' || url.username || url.password || url.port) return '';
            if (artwork) return /^([a-z0-9-]+[.])+mzstatic[.]com$/.test(url.hostname) ? url.origin + url.pathname : '';
            if (url.origin !== location.origin || !id) return '';
            if (id.startsWith('ra.')) return /^\/[a-z]{2}\/station\//.test(url.pathname) && url.pathname.endsWith('/' + id) ?
                url.origin + url.pathname : '';
            if (url.pathname.includes('/album/') && url.searchParams.get('i') === id)
                return url.origin + url.pathname + '?i=' + id;
            if (url.pathname.includes('/song/') && url.pathname.endsWith('/' + id))
                return url.origin + url.pathname;
        } catch {}
        return '';
    }
    // Apple returns its entire regional live lineup in one non-paginated response.
    async function liveRadio(read) {
        // Match the account used for playback, even while browsing foreign charts.
        const country = (await read('/v1/me/storefront', {})).data[0]?.id;
        if (typeof country !== 'string' || !/^[a-z]{2}$/.test(country)) throw new Error();
        const page = await read('/v1/catalog/' + country + '/stations', { 'filter[featured]': 'apple-music-live-radio' });
        const songs = [];
        for (const station of page.data) {
            if (station?.type !== 'stations' || typeof station.id !== 'string' || !/^ra\.[1-9][0-9]{0,19}$/.test(station.id)) continue;
            const a = station.attributes;
            const title = text(a?.name);
            if (!title || a.isLive === false) continue;
            songs.push({
                id: station.id, title,
                artist: text(a.stationProviderName) || text(a.editorialNotes?.tagline) || 'Apple Music Radio',
                artwork: link(a.artwork?.url, true),
                url: link(a.url, false, station.id) || location.origin + '/' + country + '/station/' + station.id
            });
        }
        return { songs, more: false };
    }
    // Treat the next link as data. Only a forward offset goes into our next
    // call, never a server-supplied URL or any other query parameters.
    function continuation(value, start) {
        if (!value) return null;
        if (typeof value !== 'string' || value.length > 4096) throw new Error();
        const offsets = new URL(value, location.origin).searchParams.getAll('offset');
        const next = Number(offsets[0]);
        if (offsets.length !== 1 || !/^[0-9]+$/.test(offsets[0]) ||
            !Number.isSafeInteger(next) || next <= start) throw new Error();
        return next;
    }
    // A favorite can be absent from Library Songs. Prefer Apple's automatic
    // playlist. A user's own editable playlist may have the same name.
    async function favoritePlaylist(read) {
        const names = new Set(['favorite songs', 'favourite songs', 'เพลงโปรด', 'เพลงที่ชื่นชอบ', 'お気に入りの曲']);
        let start = 0;
        for (let i = 0; i < 8; i++) {
            const page = await read('/v1/me/library/playlists', { limit: 100, offset: start, l: 'en-US' });
            for (const entry of page.data) {
                const a = entry?.attributes;
                if (a?.canEdit !== false || !names.has(text(a.name).toLowerCase())) continue;
                if (entry.type && entry.type !== 'library-playlists') continue;
                if (typeof entry.id === 'string' && formats.playlists.test(entry.id))
                    return entry.id;
            }
            start = continuation(page.next, start);
            if (start === null) break;
        }
        return '';
    }
    return (async () => {
        try {
            const kit = globalThis.MusicKit?.getInstance();
            if (!kit?.isAuthorized) return returnResult(signIn);
            function checkSession() {
                if (globalThis.girlieLibraryRequest !== request || !kit.isAuthorized ||
                    kit !== globalThis.MusicKit?.getInstance()) throw signIn;
            }
            async function read(path, params) {
                checkSession();
                const result = await kit.api.music(path, params);
                checkSession();
                const page = result?.data;
                if (page?.errors?.length || !Array.isArray(page?.data) || page.data.length > (params.limit ?? 100)) throw new Error();
                return page;
            }
            if (stations) {
                const result = await liveRadio(read);
                checkSession();
                return returnResult(result);
            }
            const playlistId = favorites && category === 'songs' ? await favoritePlaylist(read) : '';
            const filterFavorites = favorites && !playlistId;
            const country = [kit.storefrontId, location.pathname.split('/')[1], 'us']
                .find(v => /^[a-z]{2}$/.test(v));
            let path = catalog ? '/v1/catalog/' + country + '/' + category.slice(8) : '/v1/me/library/' + category;
            if (playlistId) path = '/v1/me/library/playlists/' + playlistId + '/tracks';
            else if (id) path += '/' + id + (artistAlbums ? '/albums' : '/tracks');
            const songs = [];
            let partial = false;
            function add(item) {
                if (!item || (item.type && item.type !== (catalog ? rows : 'library-' + rows) &&
                    !(rows === 'songs' && item.type === 'songs'))) return;
                const a = item.attributes;
                const c = item.type === 'songs' ? item : item.relationships?.catalog?.data?.[0];
                const info = c?.attributes;
                if (filterFavorites) {
                    const favorite = a?.inFavorites ?? info?.inFavorites;
                    if (typeof favorite !== 'boolean') partial = true;
                    if (favorite !== true) return;
                }
                const title = text(a?.name) || text(info?.name);
                if (!title) return;
                const artwork = link(a?.artwork?.url, true) || link(info?.artwork?.url, true);
                const artist = text(a?.artistName) || text(info?.artistName);
                if (rows !== 'songs') {
                    const format = catalog ? numericId : formats[rows];
                    if (typeof item.id !== 'string' || !format.test(item.id)) return;
                    songs.push({ id: item.id, title, artwork, artist: artist || text(a?.curatorName) || text(info?.curatorName) });
                    return;
                }
                const id = catalogId(a?.playParams?.catalogId) || catalogId(c?.id);
                const ms = a?.durationInMillis ?? info?.durationInMillis;
                const url = link(info?.url, false, id) || (id ? location.origin + '/' + country + '/song/' + id : '');
                const albumId = catalogId(c?.relationships?.albums?.data?.[0]?.id) ||
                    (url.includes('/album/') ? catalogId(new URL(url).pathname.split('/').pop()) : '');
                songs.push({
                    id, libraryId: item.type === 'songs' ? '' : text(item.id), title, artist, artwork,
                    album: text(a?.albumName) || text(info?.albumName),
                    duration: Number.isFinite(ms) && ms > 0 && ms <= 604800000 ? Math.floor(ms / 1000) : 0,
                    url, ...(albumId ? { albumId } : {})
                });
            }
            // Some pages contain only videos, or no favorites. Scan a bounded
            // number, then let the desktop request the next page explicitly.
            let nextOffset = offset;
            for (let i = 0; i < 6; i++) {
                const params = { limit: 50, offset: nextOffset };
                if (!catalog) params.include = 'catalog';
                if (filterFavorites) params.extend = 'inFavorites';
                const page = await read(path, params);
                page.data.forEach(add);
                nextOffset = continuation(page.next, nextOffset);
                if (songs.length || nextOffset === null) break;
            }
            checkSession();
            const result = { songs, more: nextOffset !== null };
            if (result.more) result.nextOffset = nextOffset;
            if (partial) result.warning = 'Apple did not return all favorite statuses. Some favorites may be missing.';
            else if (filterFavorites && category === 'songs')
                result.warning = 'Favorite Songs playlist unavailable. Only favorites in your Apple library are shown.';
            return returnResult(result);
        } catch (error) {
            const target = favorites ? 'favorite ' + rows : stations ? 'live radio' : id ? 'the ' + rows : 'the library';
            return returnResult(error === signIn ? signIn : { error: 'Apple Music could not load ' + target + '. Try again.' });
        }
    })();
})
