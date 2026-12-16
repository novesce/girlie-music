// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';

const script = readFileSync(new URL('../src/Apple/Favorites.js', import.meta.url), 'utf8');
function fixture() {
    const calls = [], writes = [];
    const state = new Map([['12', true], ['34', false]]);
    const kit = { isAuthorized:true, storefrontId:'th', api:{async music(path, params, options) {
        calls.push(path);
        if (path === '/v1/me/favorites') {
            const id = params['ids[songs]'];
            writes.push([id,options.method]);
            state.set(id,options.method==='POST');
            return {status:202};
        }
        assert.equal(path,'/v1/catalog/th/songs');
        assert.equal(params.extend,'inFavorites');
        return {data:{data:[...state].map(([id,inFavorites])=>({id,type:'songs',attributes:{inFavorites}}))}};
    }}};
    const window = {};
    window.top = window;
    const context = { window, location:{origin:'https://music.apple.com'}, MusicKit:{getInstance:()=>kit},
        setTimeout:cb=>queueMicrotask(cb) };
    return {invoke:runInNewContext(script,context), context, kit, state, calls, writes};
}

test('read only requested song flags without interpreting missing results as false',async()=>{
    const {invoke,writes}=fixture();
    assert.deepEqual({...await invoke(['12','34','999'])},{12:true,34:false});
    assert.deepEqual({...await invoke(['12'])},{12:true});
    assert.equal(await invoke(['99'],true),null);
    assert.equal(writes.length,0);
});

test('add and remove one song with read-back and no blind toggling',async()=>{
    const {invoke,writes}=fixture();
    assert.equal((await invoke(['34'],true))['34'],true);
    assert.equal((await invoke(['34'],true))['34'],true);
    assert.equal((await invoke(['34'],false))['34'],false);
    assert.deepEqual(writes,[['34','POST'],['34','DELETE']]);
});

test('never submit a write for a guest, sign-in frame, foreign origin or invalid ID',async()=>{
    const {invoke,kit,context,calls}=fixture();
    for (const ids of [[],['34','12'],['-2'],['0'],['012'],['i.1'],['ra.1'],['34&ids=12'],[12]])
        assert.equal(await invoke(ids,true),null);
    assert.equal(await invoke(['34'],'true'),null);
    kit.isAuthorized=false;
    assert.equal(await invoke(['34'],true),null);
    kit.isAuthorized=true;
    context.location.origin='https://idmsa.apple.com';
    assert.equal(await invoke(['34'],true),null);
    context.location.origin='https://music.apple.com';
    context.window.top={};
    assert.equal(await invoke(['34'],true),null);
    assert.equal(calls.length,0);
});

test('an accepted but unconfirmed request never retries the write or reports success',async()=>{
    const {kit,invoke}=fixture();
    let count=0;
    const original=kit.api.music;
    kit.api.music=(p,...args)=>p==='/v1/me/favorites'?(count++,{status:202}):original(p,...args);
    assert.equal(await invoke(['34'],true),null);
    assert.equal(count,1);
    kit.api.music=()=>{throw Error('network error')};
    assert.equal(await invoke(['34'],true),null);
});

test('a sign-out during the lookup cancels the pending write',async()=>{
    const {kit,invoke,writes}=fixture();
    const change=invoke(['34'],true);
    kit.isAuthorized=false;
    assert.equal(await change,null);
    assert.equal(writes.length,0);
});
