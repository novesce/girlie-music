// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';
import { setImmediate } from 'node:timers/promises';

const setup = readFileSync(new URL('../src/Apple/MusicKit.js', import.meta.url), 'utf8');
function fixture(origin = 'https://music.apple.com') {
    const calls = [];
    const kit = {
        isAuthorized: false,
        isPlaying: false,
        storefrontId: 'us',
        api: { async music(path) {
            assert.equal(path, '/v1/me/storefront');
            return { data: { data: [{id: 'us'}] } };
        } },
        async setQueue({ song }) { calls.push('queue ' + song); },
        async play() { calls.push('play'); this.isPlaying = true; },
        async pause() { calls.push('pause'); this.isPlaying = false; }
    };
    const page = { location: { origin }, MusicKit: { getInstance: () => kit } };
    runInNewContext(setup, page);
    return { api: page.girlieKit, kit, calls };
}

test('only Apple Music can host the queue, never a sign-in page', () => {
    assert.equal(fixture('https://idmsa.apple.com').api, undefined);
    assert.equal(fixture('https://music.apple.com.example.com').api, undefined);
});

test('wait for authorization, then play by ID on the same instance exactly once', async () => {
    const { api, kit, calls } = fixture();
    assert.equal(api.read(1, '12', false).phase, 'guest');
    assert.deepEqual(calls, []);
    kit.isAuthorized = true;
    api.read(2, '12', false);
    await setImmediate();
    const status = api.read(2, '12', false);
    assert.equal(status.phase, 'started');
    assert.equal(status.authorized, true);
    assert.deepEqual(calls, ['queue 12', 'play']);
    api.read(3, '34', false);
    await setImmediate();
    assert.deepEqual(calls, ['queue 12', 'play', 'pause', 'queue 34', 'play']);
});

test('guest playback needs explicit preview permission', async () => {
    const { api, calls } = fixture();
    api.read(1, '12', true);
    await setImmediate();
    assert.deepEqual(calls, ['queue 12', 'play']);
});

test('a superseded selection, pause or lost authorization prevents a stale start', async () => {
    for (const action of ['skip', 'pause', 'logout']) {
        const { api, kit, calls } = fixture();
        kit.isAuthorized = true;
        const first = Promise.withResolvers();
        kit.setQueue = ({song}) => {
            calls.push('queue ' + song);
            if (song === '1') return first.promise;
        };
        api.read(1, '1', false);
        await setImmediate();
        if (action === 'skip') {
            api.read(2, '2', false);
            api.read(3, '3', false);
        } else if (action === 'pause') api.cancel();
        else kit.isAuthorized = false;
        first.resolve();
        await setImmediate();
        assert.deepEqual(calls, action === 'skip' ? ['queue 1', 'queue 3', 'play'] : ['queue 1']);
    }
});

test('failure never falls back to a preview or returns a raw player error', async () => {
    const { api, kit, calls } = fixture();
    kit.isAuthorized = true;
    kit.setQueue = async () => { throw new Error('private'); };
    api.read(1, '1', false);
    await setImmediate();
    const state = api.read(1, '1', false);
    assert.equal(state.phase, 'failed');
    assert(!JSON.stringify(state).includes('private'));
    assert.deepEqual(calls, []);
});

test('a subscribed listener in a different chart region gets a store change before any playback', async () => {
    const { api, kit, calls } = fixture();
    kit.storefrontId = 'th';
    kit.isAuthorized = true;
    api.read(1, '12', false);
    await setImmediate();
    const status = api.read(1, '12', false);
    assert.equal(status.phase, 'storefront');
    assert.equal(status.storefront, 'us');
    assert.deepEqual(calls, []);
    // A new page creates a new MusicKit instance and replays the pending selection.
    const home = fixture();
    home.kit.isAuthorized = true;
    home.api.read(1, '12', false);
    await setImmediate();
    assert.deepEqual(home.calls, ['queue 12', 'play']);
});

test('storefront checks are cached until sign-out and never navigate to an invalid response', async () => {
    const { api, kit, calls } = fixture();
    let lookups = 0;
    kit.isAuthorized = true;
    kit.api.music = async () => ({ data: { data: [{ id: ++lookups === 1 ? 'us' : 'bad/path' }] } });
    for (const i of [1,2]) {
        api.read(i, String(i), false);
        await setImmediate();
    }
    assert.equal(lookups, 1);
    kit.isAuthorized = false;
    assert.equal(api.read(2, '', false).storefront, '');
    kit.isAuthorized = true;
    api.read(3, '3', false);
    await setImmediate();
    assert.equal(lookups, 2);
    assert.equal(api.read(3, '3', false).phase, 'storeError');
    assert(!calls.includes('queue 3'));
});

test('reattaching to the same document does not restart an active queue', async () => {
    const kit = {
        isAuthorized: true, storefrontId: 'us',
        api: { music: async () => ({ data: { data: [{ id: 'us' }] } }) },
        setQueue: async () => {}, play: async () => {}
    };
    const page = { location: { origin: 'https://music.apple.com' }, MusicKit: { getInstance: () => kit } };
    assert.equal(runInNewContext(setup, page), true);
    page.girlieKit.read(5, '123', false);
    await setImmediate();
    assert.equal(runInNewContext(setup, page), true);
    assert.equal(page.girlieKit.read(5, '123', false).phase, 'started');
    const frame = { location: page.location, window: { top: {} } };
    assert.equal(runInNewContext(setup, frame), false);
    assert.equal(frame.girlieKit, undefined);
});

test('only the public catalog ID crosses back when titles differ by region', () => {
    const { api, kit } = fixture();
    kit.nowPlayingItem = { id: 'i.library-item', attributes: { playParams: { catalogId: '6816859318' } } };
    assert.equal(api.read(1, '', false).catalogId, '6816859318');
    kit.nowPlayingItem = { id: '123' };
    assert.equal(api.read(1, '', false).catalogId, '123');
    kit.nowPlayingItem = { id: 'i.library-item' };
    assert.equal(api.read(1, '', false).catalogId, '');
});
