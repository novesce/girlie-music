// SPDX-License-Identifier: GPL-3.0-only
// MusicKit stays on Apple's page. Only public song fields cross into QML.
function source(offset) {
    const start = Number.isSafeInteger(offset) && offset >= 0 ? offset : 0
    return `(() => {
        if (location.origin !== 'https://music.apple.com') return false;
        const request = {};
        globalThis.girlieLibraryRequest = request;
        globalThis.girlieLibrary = null;
        const publish = result => {
            if (globalThis.girlieLibraryRequest === request) globalThis.girlieLibrary = result;
        };
        const signIn = { error: 'Sign in to Apple Music to load your library.' };
        const text = s => typeof s === 'string' ? s.trim().slice(0, 512) : '';
        const catalogId = id => /^[1-9][0-9]{0,19}$/.test(String(id)) ? String(id) : '';
        function link(value, artwork, id) {
            if (typeof value !== 'string' || value.length > 2048) return '';
            try {
                const url = new URL(value.replaceAll('{w}', '320').replaceAll('{h}', '320'));
                if (url.protocol !== 'https:' || url.username || url.password || url.port) return '';
                if (artwork) return /^([a-z0-9-]+[.])+mzstatic[.]com$/.test(url.hostname) ? url.origin + url.pathname : '';
                if (url.origin !== location.origin || !id) return '';
                if (url.pathname.includes('/album/') && url.searchParams.get('i') === id)
                    return url.origin + url.pathname + '?i=' + id;
                if (url.pathname.includes('/song/') && url.pathname.endsWith('/' + id))
                    return url.origin + url.pathname;
            } catch {}
            return '';
        }
        (async () => {
            try {
                const kit = globalThis.MusicKit?.getInstance();
                if (!kit?.isAuthorized) return publish(signIn);
                const response = await kit.api.music('/v1/me/library/songs',
                    { limit: 50, offset: ${start}, include: 'catalog' });
                if (!kit.isAuthorized || kit !== globalThis.MusicKit.getInstance()) return publish(signIn);
                const page = response?.data;
                if (!Array.isArray(page?.data)) throw new Error();
                const country = [kit.storefrontId, location.pathname.split('/')[1], 'us']
                    .find(v => /^[a-z]{2}$/.test(v));
                const songs = [];
                for (const item of page.data.slice(0, 50)) {
                    const a = item?.attributes;
                    const c = item?.relationships?.catalog?.data?.[0];
                    const info = c?.attributes;
                    const id = catalogId(a?.playParams?.catalogId) || catalogId(c?.id);
                    const title = text(a?.name) || text(info?.name);
                    if (!title) continue;
                    const ms = a?.durationInMillis ?? info?.durationInMillis;
                    songs.push({
                        id, libraryId: text(item.id), title,
                        artist: text(a?.artistName) || text(info?.artistName),
                        album: text(a?.albumName) || text(info?.albumName),
                        artwork: link(a?.artwork?.url, true) || link(info?.artwork?.url, true),
                        duration: Number.isFinite(ms) && ms > 0 && ms <= 604800000 ? Math.floor(ms / 1000) : 0,
                        url: link(info?.url, false, id) || (id ? location.origin + '/' + country + '/song/' + id : '')
                    });
                }
                publish({ songs, more: !!page.next && songs.length > 0 });
            } catch {
                publish({ error: 'Apple Music could not load the library. Try again.' });
            }
        })();
        return true;
    })()`
}
