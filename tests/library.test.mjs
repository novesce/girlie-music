// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';
import { setImmediate } from 'node:timers/promises';

const source = readFileSync(new URL('../src/Apple/Library.js', import.meta.url), 'utf8');
const origin = 'https://music.apple.com';
const sample = { id: 'i.abc', attributes: { name: 'Track', playParams: { catalogId: '12' } } };

function fixture(music) {
    const kit = { api: { music }, isAuthorized: true, storefrontId: 'th' };
    const page = { URL, MusicKit: { getInstance: () => kit }, location: { origin, pathname: '/us/home' } };
    return { page, kit, load: (offset = 0) => runInNewContext(source + '(' + JSON.stringify(offset) + ')', page) };
}

test('library requests require an authorized MusicKit session on the Apple Music origin', () => {
    let calls = 0;
    const { page, kit, load } = fixture(() => calls++);
    page.location.origin = origin + '.invalid';
    assert.equal(load(), false);
    page.location.origin = origin;
    kit.isAuthorized = false;
    page.girlieLibrary = { songs: [sample] };
    assert.equal(load(), true);
    assert.match(page.girlieLibrary.error, /Sign in/);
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
    assert.equal(load(50), true);
    await setImmediate();
    assert.deepEqual(params, ['/v1/me/library/songs', { limit: 50, offset: 50, include: 'catalog' }]);
    const { songs, more } = JSON.parse(JSON.stringify(page.girlieLibrary));
    assert.equal(more, true);
    assert.equal(songs[0].url, origin + '/th/song/12');
    assert.deepEqual(songs[1], { id: '345', libraryId: 'i.123', title: 'Name', artist: 'Artist',
        album: 'Album', duration: 204, url: origin + '/th/album/album/123?i=345',
        artwork: 'https://is1.mzstatic.com/example/320x320bb.jpg' });
    assert.equal(songs[2].id, '');
    assert.equal(songs[2].url, '');
});

test('superseded requests and sign-out discard old results and errors', async () => {
    const pending = [];
    const { load, page, kit } = fixture(() => new Promise((resolve, reject) => pending.push({ resolve, reject })));
    load();
    load();
    pending[1].resolve({ data: { data: [sample] } });
    await setImmediate();
    pending[0].reject(new Error('private text'));
    await setImmediate();
    assert.equal(page.girlieLibrary.songs.length, 1);
    load();
    assert.equal(page.girlieLibrary, null);
    kit.isAuthorized = false;
    pending[2].resolve({ data: { data: [sample] } });
    await setImmediate();
    assert.match(page.girlieLibrary.error, /Sign in/);
    kit.isAuthorized = true;
    load();
    pending[3].reject(new Error('private text'));
    await setImmediate();
    assert.doesNotMatch(page.girlieLibrary.error, /private text/);
});

test('library requests only run on the top-level music document with a safe offset', () => {
    let calls = 0;
    const { page, load } = fixture(() => ++calls);
    for (const invalid of [-1, '50', 0.5, 1e30]) assert.equal(load(invalid), false);
    page.window = { top: {} };
    assert.equal(load(0), false);
    assert.equal(calls, 0);
});
