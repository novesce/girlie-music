// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../src/ListeningRoom.cs', import.meta.url), 'utf8');
const script = source.split('<script>')[1].split('</script>')[0];
const invite = 'A'.repeat(64);
const setup = (key = invite) => {
    const nodes = {}, requests = [];
    const get = id => nodes[id] ??= {};
    let path = '';
    vm.runInNewContext(script, {
        location: { hash: '#' + key },
        history: { replaceState: (_, __, to) => path = to },
        document: { getElementById: get }, setTimeout() {},
        fetch: async (route, options) => {
            requests.push([route, options]);
            return { ok: true, json: async () => ({
                title: '<img>', artist: 'Music', controls: false, playing: true, seconds: 124, suggestions: ['42']
            }) };
        }
    });
    return { get, requests, path };
};
test('room invitation stays out of request URLs and visible history', async () => {
    const { get, requests, path } = setup();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(path, '/');
    assert.equal(requests[0][0], '/state');
    assert.equal(requests[0][1].headers['X-Girlie-Key'], invite);
    assert.equal(requests[0][1].credentials, 'omit');
    assert.equal(get('controls').hidden, true);
    assert.equal(get('clock').textContent, 'Playing · 2:04');
    assert.equal(get('title').textContent, '<img>');
    assert.equal(get('title').innerHTML, undefined);
    get('song').value = ' https://music.apple.com/th/song/เพลง/42 ';
    await get('send').onclick();
    assert.equal(requests[1][0], '/suggest');
    assert.equal(requests[1][1].method, 'POST');
    assert.equal(requests[1][1].headers['X-Girlie-Song'], encodeURI('https://music.apple.com/th/song/เพลง/42'));
    assert.equal(get('song').value, '');
});
test('no room metadata requested without an invitation', () => {
    const { requests, get } = setup('');
    assert.equal(requests.length, 0);
    assert.match(get('title').textContent, /invitation/);
});
