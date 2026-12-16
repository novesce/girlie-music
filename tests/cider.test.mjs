// SPDX-License-Identifier: GPL-3.0-only
import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import vm from 'node:vm';

// Only synthetic, in-memory fixtures run here. This VM is a DOM test double,
// never a sandbox for user plugins. Real plugins run in the isolated worker.
const source = readFileSync(new URL('../src/Cider/host.js', import.meta.url), 'utf8');
const fixture = source.replace('await import(entry)', 'fixtureModule');
const song = {id:'127', title:'Daylight', artist:'Kei', album:'Spring', position:4,
    duration:245, volume:0.5, speed:1, playing:false, repeat:'none', shuffle:false};
class Node extends EventTarget {
    children = [];
    style = {};
    classList = {add() {}};
    constructor(localName) { super(); this.localName = localName; }
    append(...children) { this.children.push(...children); }
    replaceChildren(...children) { this.children = children; }
    click() { this.dispatchEvent(new Event('click')); }
}
const tick = () => new Promise(resolve => setImmediate(resolve));
async function start(setup, options = {}) {
    const outgoing = [], parent = {postMessage(msg, origin) {
        assert.equal(origin, '*');
        outgoing.push(JSON.parse(JSON.stringify(msg)));
    }};
    const listeners = new EventTarget(), tags = new Map();
    const context = {
        parent, navigator:{}, console, URL, EventTarget, Event, CustomEvent, Blob, setTimeout, clearTimeout, queueMicrotask,
        HTMLElement:Node,
        addEventListener: listeners.addEventListener.bind(listeners),
        document: {head:new Node('head'), body:new Node('body'), createElement:tag => new Node(tag)},
        customElements: {get:name => tags.get(name), define:(name, type) => tags.set(name, type)},
        girlie:{id:'demo', name:'Demo', config:{}, state:song, main:'plugin.js',
            files:{'plugin.js':'data:text/javascript,', 'audio/space.wav':'data:audio/wav;base64,AA=='}, ...options},
        fixtureModule:{default:{identifier:'demo', setup() { return setup.call(this, context); }}}
    };
    context.window = context;
    await vm.runInNewContext(fixture, context);
    function post(data, source = parent) {
        listeners.dispatchEvent(Object.assign(new Event('message'), {data, source}));
    }
    return {context, outgoing, post, async run(index) { post({type:'run', index}); await tick(); }};
}

test('Cider menus and typed actions register, update and dispatch by index', async () => {
    const {outgoing, run, post, context} = await start(w => {
        const {Components, Stores, PAPIInstance} = w.__PLUGINSYS__;
        const player = Stores.appleMusicStore;
        const item = {label:'Toggle', onClick: () => player.playpause()};
        PAPIInstance.addEventListener('app:ready', () => Components.MainMenu.addMenuItem(item));
        Components.MainMenu.addMenuItem(item);
        Components.ImmersiveMenu.addMenuItem(item);
        Components.MediaItemContextMenu.addMenuItem({label:'Select song', onClick: s => player.player.playItemByID(s.id)});
        Components.CustomButtons.addCustomButton({title:'Forward', onClick:() => player.skipToNext()});
    });
    assert.deepEqual(outgoing.shift(), {type:'ready', commands:[{label:'Toggle'},{label:'Select song'},{label:'Forward'}]});
    post({type:'run', index:0}, {});
    await run(-1);
    await run('0');
    assert.deepEqual(outgoing, []);
    await run(0);
    post({type:'state', state:{...song, id:'99'}});
    await run(1);
    await run(2);
    assert.deepEqual(outgoing, [
        {type:'action', action:'toggle'}, {type:'action',action:'song',value:'99'}, {type:'action',action:'next'}
    ]);
    const menu = context.__PLUGINSYS__.Components.MediaItemContextMenu;
    menu.removeMenuItem(menu.items[0]);
    await tick();
    assert.deepEqual(outgoing.at(-1).commands, [{label:'Toggle'},{label:'Forward'}]);
});

test('MusicKit events, media controls and SDK helpers follow the native state', async () => {
    let next;
    const {context, post, outgoing} = await start(w => {
        w.MusicKit.getInstance().addEventListener('nowPlayingItemDidChange', e => { next = e.item; });
    });
    post({type:'state', state:{...song, id:'444', title:'Nightfall', playing:true, position:16}});
    assert.equal(next.attributes.name, 'Nightfall');
    assert.equal(next.attributes.durationInMillis, 245000);
    const {AppleMusic} = context.girliePluginKit;
    const audio = context.__PLUGINSYS__.Stores.appleMusicStore.audioElement;
    assert.equal(audio.currentTime, 16);
    assert.equal(audio.paused, false);
    audio.currentTime = 9;
    audio.volume = .3;
    audio.volume = 4;
    audio.playbackRate = .9;
    AppleMusic.setShuffleState();
    AppleMusic.setRepeatState();
    AppleMusic.playItemByHref({href:'https://music.apple.com/th/album/a/34?i=65'});
    assert.throws(() => AppleMusic.playItemByHref({href:'https://example.org/us/song/22'}));
    assert.throws(() => AppleMusic.playItemById({type:'albums', id:'44'}));
    assert.deepEqual(outgoing.slice(1).map(o => [o.action,o.value]),
        [['seek',9],['volume',.3],['speed',.9],['shuffle',true],['repeat','one'],['song','65']]);
    assert.equal(context.document.head.children.at(-1).type, 'importmap');
});

test('clipboard supports text results only, including promises of blobs', async () => {
    const {context:w, outgoing} = await start(() => {});
    const clip = w.navigator.clipboard;
    assert.equal(clip.readText, undefined);
    await clip.write([new w.ClipboardItem({'text/plain':Promise.resolve(new Blob(['Example text']))})]);
    assert.deepEqual(outgoing.at(-1), {type:'action', action:'copy', value:'Example text'});
    await assert.rejects(clip.write([new w.ClipboardItem({'image/jpeg':new Blob()})]));
    await assert.rejects(clip.writeText('x'.repeat(4097)));
    assert.equal(outgoing.length, 2);
});

test('only packaged WAV presets reach the host and the analyser requests a read-only spectrum', async () => {
    const {context, post, run, outgoing} = await start(w => {
        const audio = w.CiderAudio;
        audio.subscribe('ready', () => audio.store.spatialPresets.push(
            {name:'Space', file:'null/plugins/demo/./audio/space.wav'},
            {name:'Elsewhere', file:'https://example.org/foreign.wav'},
            {name:'Script', file:'plugin.js'}
        ));
    });
    assert.deepEqual(outgoing[0].commands, [{label:'Space'}]);
    await run(0);
    assert.deepEqual(outgoing[1], {type:'action', action:'preset', value:'audio/space.wav'});
    const analyser = context.CiderAudio.context.createAnalyser();
    assert.deepEqual(outgoing[2], {type:'spectrum',value:true});
    post({type:'spectrum', bins:Array(28).fill(95)});
    const bytes = new Uint8Array(analyser.frequencyBinCount);
    analyser.getByteFrequencyData(bytes);
    assert.equal(bytes[16],95);
    await tick();
    assert.equal(outgoing.at(-1).commands[0].label, 'Now Playing');
    await run(0);
    assert.equal(outgoing.at(-1).type, 'show');
});

test('raw immersive HTML tags follow timed lyrics and release stale views', async () => {
    const lyrics = [{time:1,text:'First'}, {time:3,text:'Second'}, {time:10,text:'Last'}];
    const {context, post} = await start(() => {}, {state:{...song, lyrics}});
    const Lyrics = context.customElements.get('cider-immersive-lyric-view');
    const root = new Lyrics();
    root.isConnected = true;
    root.connectedCallback();
    const visible = () => root.children[0].children.map(line => line.textContent);
    assert.deepEqual(visible(), ['Second', 'Last']);
    post({type:'state',state:{...song, lyrics, position:10}});
    assert.deepEqual(visible(), ['Last']);
    root.disconnectedCallback();
    post({type:'state',state:{...song, lyrics, position:1}});
    assert.deepEqual(visible(), ['Last']);
    root.connectedCallback();
    assert.deepEqual(visible(), ['First', 'Second', 'Last']);
});

test('custom settings, routing and immersive layouts open only on request', async () => {
    const {context:w, outgoing, run} = await start(function(w) {
        w.customElements.define('demo-page', class {});
        this.SettingsElement = 'demo-page';
        w.girliePluginKit.addImmersiveLayout({name:'Room', component:'demo-page', identifier:'room'});
    });
    assert.deepEqual(outgoing, [{type:'ready', commands:[{label:'Room'},{label:'Settings'}]}]);
    await run(0);
    assert.equal(outgoing.at(-1).type, 'show');
    assert.equal(w.document.body.children[1].children[0].localName, 'demo-page');
    await run(1);
    w.CiderApp.pluginRouter.push('/ugc/plugins/ce/demo-page');
    assert.throws(() => w.CiderApp.pluginRouter.push('https://example.org'));
    const cfg = w.girliePluginKit.definePluginContext({identifier:'demo'}).setupConfig({x:1});
    cfg.value.x = 2;
    w.localStorage.setItem('key','private');
    w.CiderApp.config.saveConfig();
    assert.deepEqual(outgoing.at(-1), {type:'config', value:{settings:{x:2},storage:{key:'private'}}});
});

test('invalid or incompatible bundles give a visible explanation', async () => {
    const bad = await start(() => {}, {id:'other'});
    assert.equal(bad.outgoing[0].type, 'error');
    const empty = await start(() => {});
    assert.match(empty.outgoing[0].commands[0].label, /compatibility/i);
    await empty.run(0);
    assert.equal(empty.outgoing[1].type,'show');
});
