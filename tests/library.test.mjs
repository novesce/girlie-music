// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';

const source = readFileSync(new URL('../src/Apple/Library.js', import.meta.url), 'utf8');
const origin = 'https://music.apple.com';
const sample = { id: 'i.abc', attributes: { name: 'Track', playParams: { catalogId: '12' } } };

function fixture(music) {
    const kit = { api: { music }, isAuthorized: true, storefrontId: 'th' };
    const page = { URL, MusicKit: { getInstance: () => kit }, location: { origin, pathname: '/us/home' } };
    const load = (offset = 0, ...args) => {
        const reply = runInNewContext(source + '(...' + JSON.stringify([offset, ...args]) + ')', page);
        // Rejected inputs return false. Valid requests resolve to a serializable result.
        return reply === false ? false : reply.then(value => structuredClone(value));
    };
    return { page, kit, load };
}

test('library requests require an authorized MusicKit session on the Apple Music origin', async () => {
    let calls = 0;
    const { page, kit, load } = fixture(() => calls++);
    page.location.origin = origin + '.invalid';
    assert.equal(load(), false);
    page.location.origin = origin;
    kit.isAuthorized = false;
    assert.match((await load()).error, /Sign in/);
    assert.equal(calls, 0);
});

test('library maps catalog IDs and artwork and excludes non-Apple links and private response fields', async () => {
    const row = {
        id: 'i.123',
        attributes: { name: ' Name ', artistName: 'Artist', durationInMillis: 204999,
            artwork: { url: 'https://badmzstatic.com/p.jpg' } },
        relationships: { catalog: { data: [{ id: '345', attributes: {
            albumName: 'Album', url: origin + '/th/album/album/123?i=345&extra=remove',
            artwork: {url: 'https://is1.mzstatic.com/example/{w}x{h}bb.jpg'}
        } }] } }
    };
    let params;
    const { load, page } = fixture(async (...args) => {
        params = JSON.parse(JSON.stringify(args));
        return { data: { data: [sample, row, { id: 'i.upload', attributes: { name: 'Upload' } }],
            next: '/v1/me/library/songs?offset=100' } };
    });
    const { songs, more, nextOffset } = await load(50);
    assert.deepEqual(params, ['/v1/me/library/songs', { limit: 50, offset: 50, include: 'catalog' }]);
    assert.equal(more, true);
    assert.equal(nextOffset, 100);
    assert.equal(Object.hasOwn(page, 'girlieLibrary'), false);
    assert.equal(songs[0].url, origin + '/th/song/12');
    assert.deepEqual(songs[1], { id: '345', libraryId: 'i.123', title: 'Name', artist: 'Artist',
        album: 'Album', albumId: '123', duration: 204, url: origin + '/th/album/album/123?i=345',
        artwork: 'https://is1.mzstatic.com/example/320x320bb.jpg' });
    assert.equal(songs[2].id, '');
    assert.equal(songs[2].url, '');
});

test('superseded requests and sign-out discard old results and errors', async () => {
    const pending = [];
    const { load, kit, page } = fixture(() => new Promise((resolve, reject) => pending.push({ resolve, reject })));
    const old = load();
    const current = load();
    pending[1].resolve({ data: { data: [sample] } });
    assert.equal((await current).songs.length, 1);
    pending[0].reject(new Error('private text'));
    assert.equal(await old, null);
    const signedOut = load();
    kit.isAuthorized = false;
    pending[2].resolve({ data: { data: [sample] } });
    assert.match((await signedOut).error, /Sign in/);
    kit.isAuthorized = true;
    const failed = load();
    pending[3].reject(new Error('private text'));
    assert.doesNotMatch((await failed).error, /private text/);
    assert.equal(Object.hasOwn(page, 'girlieLibrary'), false);
});

test('library requests only run on the top-level music document with a safe offset', () => {
    let calls = 0;
    const { page, load } = fixture(() => ++calls);
    for (const invalid of [-1, '50', 0.5, 1e30]) assert.equal(load(invalid), false);
    assert.equal(load(0, 'true'), false);
    page.window = { top: {} };
    assert.equal(load(0), false);
    assert.equal(calls, 0);
});

const playlists = '/v1/me/library/playlists';
const songs = '/v1/me/library/songs';
const favorites = { id: 'p.abc', type: 'library-playlists', attributes: { name: 'Favorite Songs', canEdit: false } };
const result = (data, next) => ({ data: { data, next } });

test('favorites page through playlists and use the system playlist, including catalog-only songs', async () => {
    const calls = [];
    const { load } = fixture(async (path, params) => {
        calls.push([path, params]);
        if (path === playlists && !params.offset) return result([
            { ...favorites, id: 'p.custom', attributes: { ...favorites.attributes, canEdit: true } },
            { ...favorites, id: 'p.mix', attributes: { name: 'Favorites Mix', canEdit: false, inFavorites: true } },
            { ...favorites, id: '../not-a-playlist' },
        ], playlists + '?limit=100&offset=92');
        if (path === playlists) return result([favorites]);
        if (params.offset) return result([sample]);
        return result([
            { id: 'i.video', type: 'library-music-videos', attributes: { name: 'Video' } },
            { id: '42', type: 'songs', attributes: { name: 'Direct', artistName: 'Performer',
                url: origin + '/us/song/name/42?extra=secret', secret: 'private' } },
            { ...sample, type: 'library-songs' },
        ], playlists + '/p.abc/tracks?offset=21&extra=secret');
    });
    const first = await load(0, true);
    assert.deepEqual(JSON.parse(JSON.stringify(calls)), [
        [playlists, { limit: 100, offset: 0, l: 'en-US' }],
        [playlists, { limit: 100, offset: 92, l: 'en-US' }],
        [playlists + '/p.abc/tracks', { limit: 50, offset: 0, include: 'catalog' }]
    ]);
    assert.deepEqual(first.songs.map(s => s.id), ['42', '12']);
    assert.equal(first.songs[0].libraryId, '');
    assert.equal(first.songs[0].url, origin + '/us/song/name/42');
    assert.doesNotMatch(JSON.stringify(first), /secret|private|p\.abc/);
    assert.equal(first.more, true);
    assert.equal(first.nextOffset, 21);
    const second = await load(first.nextOffset, true);
    assert.equal(calls.at(-1)[1].offset, 21);
    assert.equal(second.more, false);
    assert.equal(second.nextOffset, undefined);
});

test('fallback scans sparse library pages using explicit favorite flags and the returned offset', async () => {
    const calls = [];
    const { load } = fixture(async (path, params) => {
        calls.push([path, params]);
        if (path === playlists) return result([]);
        if (!params.offset) return result([{ attributes: { name: 'Ordinary', inFavorites: false } }],
            songs + '?offset=44');
        return result([
            { ...sample, attributes: { ...sample.attributes, inFavorites: true } },
            { id: 'i.related', attributes: { name: 'Related' },
                relationships: { catalog: { data: [{ id: '13', attributes: { inFavorites: true } }] } } },
            { attributes: { name: 'Ordinary', inFavorites: false } }
        ], songs + '?offset=99');
    });
    const response = await load(0, true);
    assert.deepEqual(response.songs.map(s => s.id), ['12', '13']);
    assert.match(response.warning, /Only favorites in your Apple library/);
    assert.equal(response.nextOffset, 99);
    assert.equal(calls[2][0], songs);
    assert.equal(calls[2][1].extend, 'inFavorites');
    assert.equal(calls[2][1].offset, 44);
});

test('missing favorite flags warn instead of silently reporting an empty library', async () => {
    const { load } = fixture(async path => result(path === playlists ? [] : [sample]));
    const response = await load(0, true);
    assert.match(response.warning, /favorite statuses/);
    assert.equal(response.songs.length, 0);
    assert.equal(response.more, false);
});

test('favorites ignore stale requests and stop immediately on sign-out', async () => {
    const pending = [];
    const { load, kit } = fixture(() => new Promise(resolve => pending.push(resolve)));
    const old = load(0, true);
    const current = load();
    pending[0](result([favorites]));
    pending[1](result([sample]));
    assert.equal(await old, null);
    assert.equal((await current).songs.length, 1);
    assert.equal(pending.length, 2);
    const signedOut = load(0, true);
    kit.isAuthorized = false;
    pending[2](result([favorites]));
    assert.match((await signedOut).error, /Sign in/);
    assert.equal(pending.length, 3);
});

test('invalid or backwards continuations are rejected without following the URL', async () => {
    for (const offset of ['-1', '0', '1.5', '2&offset=3', '1000000000000000000', '']) {
        let calls = 0;
        const { load } = fixture(async () => {
            calls++;
            return result([], playlists + '?offset=' + offset);
        });
        const response = await load(0, true);
        assert.match(response.error, /favorite songs/);
        assert.equal(calls, 1);
    }
});

test('empty favorite searches are bounded and return a continuation for the client', async () => {
    let calls = 0;
    const { load } = fixture(async (path, params) => {
        calls++;
        return result([], path + '?offset=' + (params.offset + params.limit));
    });
    const response = await load(0, true);
    assert.equal(calls, 14);
    assert.equal(response.more, true);
    assert.equal(response.nextOffset, 300);
    assert.match(response.warning, /playlist unavailable/);
});

const collections = [['albums', 'l.abc'], ['artists', 'r.abc'], ['playlists', 'p.abc']];

test('library collections and their favorites page independently and expose only card fields', async () => {
    for (const [category, id] of collections) {
        const calls = [];
        const card = {
            type: 'library-' + category, id,
            attributes: { name: ' Favorite ', inFavorites: true, private: 'secret', artwork: { url: 'https://bad.example/' } },
            relationships: { catalog: { data: [{ attributes: {
                artistName: 'Artist', artwork: { url: 'https://is2.mzstatic.com/art/{w}x{h}.jpg?private=secret' }
            } }] } }
        };
        const { load } = fixture(async (path, params) => {
            calls.push([path, { ...params }]);
            if (!params.offset) return result([
                { ...card, attributes: { name: 'Regular', inFavorites: false } },
                { ...card, id: '../bad' }, { ...card, type: 'library-songs' }
            ], '?offset=22');
            return result([card], '?offset=46');
        });
        const response = await load(0, false, category);
        assert.equal(response.songs[0].title, 'Regular');
        assert.equal(response.songs.length, 1);
        assert.equal(response.nextOffset, 22);
        assert.deepEqual(await load(0, true, category), { songs: [{ id, title: 'Favorite', artist: 'Artist',
            artwork: 'https://is2.mzstatic.com/art/320x320.jpg' }], more: true, nextOffset: 46 });
        assert.deepEqual(calls[2], ['/v1/me/library/' + category,
            { limit: 50, offset: 22, include: 'catalog', extend: 'inFavorites' }]);
    }
});

test('favorite album pages warn about missing flags and accept catalog flags when available', async () => {
    const { load } = fixture(async () => result([
        { id: 'l.missing', attributes: { name: 'Unknown' } },
        { id: 'l.fav', relationships: { catalog: { data: [{ attributes: { name: 'Known', inFavorites: true } }] } } }
    ]));
    const response = await load(0, true, 'albums');
    assert.deepEqual(response.songs.map(s => s.title), ['Known']);
    assert.match(response.warning, /favorite statuses/);
});

test('artist drill-down returns albums with IDs suitable for opening the same library or catalog', async () => {
    for (const catalog of [true, false]) {
        const prefix = catalog ? 'catalog-' : '';
        const artist = catalog ? '314' : 'r.abc';
        const album = catalog ? '162' : 'l.abc';
        const paths = [];
        const { load } = fixture(async path => {
            paths.push(path);
            return path.endsWith('/albums') ? result([
                { id: album, type: catalog ? 'albums' : 'library-albums', attributes: { name: 'Record' } }
            ]) : result([catalog ? { id: '12', type: 'songs', attributes: { name: 'Song' } } : sample]);
        });
        const artistPage = await load(0, false, prefix + 'artists', artist);
        assert.equal(artistPage.songs[0].id, album);
        const response = await load(0, false, prefix + 'albums', artistPage.songs[0].id);
        const root = catalog ? '/v1/catalog/th' : '/v1/me/library';
        assert.deepEqual(paths, [root + '/artists/' + artist + '/albums', root + '/albums/' + album + '/tracks']);
        assert.equal(response.songs[0].url, origin + '/th/song/12');
    }
});

test('playlist tracks skip videos and preserve the catalog song and album IDs', async () => {
    for (const catalog of [true, false]) {
        const playlist = catalog ? 'pl.u-123' : 'p.abc';
        const calls = [];
        const track = { id: '12', type: 'songs', attributes: { name: 'Track',
            url: origin + '/th/album/title/234?i=12' }, relationships: { albums: { data: [{ id: '456' }] } } };
        const { load } = fixture(async (path, params) => {
            calls.push([path, { ...params }]);
            if (!params.offset) return result([{ type: 'music-videos', attributes: { name: 'Video' } }], '?offset=27');
            return result([catalog ? track : { ...sample, relationships: { catalog: { data: [track] } } }]);
        });
        const response = await load(0, false, catalog ? 'catalog-playlists' : 'playlists', playlist);
        const root = catalog ? '/v1/catalog/th' : '/v1/me/library';
        assert.deepEqual(calls[1], [root + '/playlists/' + playlist + '/tracks',
            { limit: 50, offset: 27, ...(catalog ? {} : { include: 'catalog' }) }]);
        assert.equal(response.songs[0].albumId, '456');
        assert.equal(response.songs[0].id, '12');
    }
});

test('collection selectors reject invalid categories, IDs, and unsupported filter combinations', () => {
    let calls = 0;
    const { load } = fixture(() => ++calls);
    for (const [category, id] of [
        ['songs', 'l.abc'], ['playlists', 'p.bad/../other'], ['albums', 'l.foo?offset=5'],
        ['albums', 'p.abc'], ['artists', 'r.a%2fb'], ['catalog-albums', '0'],
        ['catalog-albums', 123], ['catalog-artists', ''], ['catalog-playlists', 'p.abc'],
        ['../library', ''], ['constructor', ''], ['__proto__', ''], [null, '']
    ]) assert.equal(load(0, false, category, id), false);
    assert.equal(load(0, true, 'albums', 'l.abc'), false);
    assert.equal(load(1, false, 'stations'), false);
    assert.equal(load(0, false, 'stations', 'ra.123'), false);
    assert.equal(load(0, true, 'stations'), false);
    assert.equal(calls, 0);
});

test('live stations use the subscription region even when browsing another country’s charts', async () => {
    const calls = [];
    const { load, kit } = fixture(async (path, params) => {
        calls.push([path, { ...params }]);
        if (path === '/v1/me/storefront') return result([{ id: 'th' }]);
        const station = { id: 'ra.123', type: 'stations', attributes: {
            name: ' Station ', stationProviderName: 'Provider', isLive: true,
            url: origin + '/th/station/name/ra.123?private=secret',
            playParams: { stationHash: 'private' }, artwork: { url: 'https://is3.mzstatic.com/art/{w}.jpg' }
        } };
        return result([
            station, { ...station, id: 'ra.bad' }, { ...station, type: 'songs' },
            { ...station, attributes: { name: 'Other', isLive: false } },
            { ...station, id: 'ra.456', attributes: { name: 'Next', url: 'https://bad.example/th/station/ra.456' } }
        ]);
    });
    kit.storefrontId = 'us';
    const response = await load(0, false, 'stations');
    assert.deepEqual(calls, [['/v1/me/storefront', {}],
        ['/v1/catalog/th/stations', { 'filter[featured]': 'apple-music-live-radio' }]]);
    assert.deepEqual(response, { more: false, songs: [
        { id: 'ra.123', title: 'Station', artist: 'Provider', url: origin + '/th/station/name/ra.123',
            artwork: 'https://is3.mzstatic.com/art/320.jpg' },
        { id: 'ra.456', title: 'Next', artist: 'Apple Music Radio', url: origin + '/th/station/ra.456', artwork: '' }
    ] });
});

test('station failures hide API details and cannot overwrite a later library request', async () => {
    const pending = [];
    const { load } = fixture(() => new Promise(resolve => pending.push(resolve)));
    const failed = load(0, false, 'stations');
    pending[0]({ data: { errors: [{ detail: 'private' }], data: [] } });
    const { error } = await failed;
    assert.match(error, /live radio/);
    assert.doesNotMatch(error, /private/);
    const stale = load(0, false, 'stations');
    const current = load();
    pending[2](result([sample]));
    pending[1](result([]));
    assert.equal(await stale, null);
    assert.equal((await current).songs[0].id, '12');
});
