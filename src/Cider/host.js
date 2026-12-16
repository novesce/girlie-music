// SPDX-License-Identifier: GPL-3.0-only
// Runs in a single plugin's isolated frame. The native host checks every
// request, including direct postMessage calls made by untrusted plugins.
(async () => {
    'use strict';
    const input = window.girlie;
    // Vue builds sometimes leave this build-time flag in the released JS.
    // Expose no operating-system process handle or environment.
    Object.defineProperty(window, 'process', {
        value: Object.freeze({env:Object.freeze({NODE_ENV:'production'})})
    });
    const send = message => parent.postMessage(message, '*');
    const action = (action, value) => send({type: 'action', action, value});
    const notice = text => send({type: 'toast', text: String(text).slice(0, 240)});
    const show = () => send({type: 'show'});
    const unavailable = () => { throw new Error('Unavailable in Girlie'); };
    const bounded = (value, max) => Number.isFinite(value) && value >= 0 && value <= max;
    let state = input.state || {}, plugin, commands = [], initialized = false;
    const papi = new EventTarget(), music = new EventTarget(), media = new EventTarget();
    const emit = (target, name, detail = {}) => target.dispatchEvent(new CustomEvent(name, {detail}));
    const events = new EventTarget();
    const messages = {
        addEventListener: events.addEventListener.bind(events),
        removeEventListener: events.removeEventListener.bind(events),
        dispatchEvent: (key, value) => emit(events, key, value)
    };

    // Only plain text writes are bridged. Even a successful request still
    // needs the user's approval in Girlie. There is no clipboard read API.
    class PlainItem {
        constructor(data) { this.data = data; }
        async getType(type) { return await this.data[type]; }
        get types() { return Object.keys(this.data); }
    }
    async function writeText(value) {
        if (typeof value !== 'string' || !value || value.length > 4096) return unavailable();
        action('copy', value);
    }
    async function write(items) {
        const item = items?.[0];
        if (items?.length !== 1 || !item.types.includes('text/plain')) return unavailable();
        const blob = await item.getType('text/plain');
        if (typeof blob === 'string') return writeText(blob);
        if (!(blob instanceof Blob) || blob.size > 16384) return unavailable();
        return writeText(await blob.text());
    }
    Object.defineProperty(window, 'ClipboardItem', {value: PlainItem});
    Object.defineProperty(navigator, 'clipboard', {value: {write, writeText}});

    function nowPlaying(s) {
        if (!s.title) return null;
        const id = String(s.id || '');
        const attributes = {
            name: s.title, artistName: s.artist, albumName: s.album,
            durationInMillis: Math.round((s.duration || 0) * 1000),
            artwork: s.artwork ? {url: s.artwork} : undefined,
            url: /^\d+$/.test(id) ? 'https://music.apple.com/us/song/' + id : '',
            playParams: {kind: 'song', id}
        };
        return {id, type: 'songs', ...attributes, attributes};
    }
    let current = nowPlaying(state);
    const playId = id => {
        if (!/^[1-9]\d{0,19}$/.test(String(id))) return unavailable();
        action('song', String(id));
    };
    function playUrl(href) {
        const url = new URL(href);
        if (url.origin !== 'https://music.apple.com') return unavailable();
        const song = url.pathname.match(/^\/(?:[a-z]{2}\/)?songs?\/(?:[^/]+\/)?(\d+)\/?$/i);
        const album = /^\/(?:[a-z]{2}\/)?albums?\//i.test(url.pathname);
        playId(song ? song[1] : album && url.searchParams.get('i'));
    }
    const repeatModes = ['none', 'one', 'all'];
    const store = {
        get nowPlayingItem() { return current; },
        get isPlaying() { return !!state.playing; },
        get repeatMode() { return state.repeat || 'none'; },
        get shuffleMode() { return state.shuffle ? 1 : 0; },
        play: () => action('play'), pause: () => action('pause'), stop: () => action('stop'),
        playpause: () => action('toggle'), skipToNext: () => action('next'),
        skipToPrevious: () => action('previous'),
        setShuffleMode: enabled => action('shuffle', !!enabled),
        setRepeatMode: mode => { if (repeatModes.includes(mode)) action('repeat', mode); },
        seekToTime: time => { if (bounded(time, state.duration)) action('seek', time); },
        setVolume: level => { if (bounded(level, 1)) action('volume', level); },
        setPlaybackRate: speed => { if (speed >= 0.5 && speed <= 2) action('speed', Number(speed)); },
        playItemByHref: playUrl, ensurePlayer: async () => {}, audioElement: media,
        player: {playItemByID: playId}
    };
    const appleMusic = {
        get nowPlayingItem() { return current; },
        get shuffleMode() { return store.shuffleMode; },
        get repeatMode() { return repeatModes.indexOf(store.repeatMode); },
        play: store.play, pause: store.pause, stop: store.stop, playPause: store.playpause,
        next: store.skipToNext, previous: store.skipToPrevious,
        setShuffleState: (value = !state.shuffle) => store.setShuffleMode(value),
        setRepeatState(mode = (appleMusic.repeatMode + 1) % 3) {
            store.setRepeatMode(typeof mode === 'number' ? repeatModes[mode] : mode);
        },
        playItemById: ({type, id}) => /^songs?$/.test(type) ? playId(id) : unavailable(),
        playItemByHref: ({href}) => playUrl(href)
    };
    const descriptors = {
        volume: {get: () => state.volume, set: store.setVolume},
        playbackRate: {get: () => state.speed, set: store.setPlaybackRate},
        currentTime: {get: () => state.position, set: store.seekToTime},
        duration: {get: () => state.duration}, paused: {get: () => !state.playing}
    };
    Object.assign(media, {play: store.play, pause: store.pause});
    Object.defineProperties(media, descriptors);
    Object.defineProperties(music, {
        ...descriptors, nowPlayingItem: {get: () => current}, isPlaying: {get: () => !!state.playing},
        currentPlaybackTime: descriptors.currentTime, currentPlaybackDuration: descriptors.duration,
        playbackState: {get: () => state.playing ? 2 : 3},
        shuffleMode: {get: () => store.shuffleMode, set: store.setShuffleMode},
        repeatMode: {get: () => appleMusic.repeatMode, set: appleMusic.setRepeatState}
    });
    Object.assign(music, {play: store.play, pause: store.pause, stop: store.stop, seekToTime: store.seekToTime,
        skipToNextItem: store.skipToNext, skipToPreviousItem: store.skipToPrevious});
    const eventNames = ['nowPlayingItemDidChange', 'playbackStateDidChange', 'playbackTimeDidChange',
        'playbackDurationDidChange', 'playbackVolumeDidChange', 'playbackRateDidChange'];
    window.MusicKit = {
        getInstance: () => music,
        Events: Object.fromEntries(eventNames.map(name => [name, name])),
        PlaybackStates: {none: 0, loading: 1, playing: 2, paused: 3, stopped: 4, ended: 5}
    };

    const create = (tag, text) => {
        const node = document.createElement(tag);
        if (text != null) node.textContent = text;
        return node;
    };
    function button(text, handler) {
        const node = create('button', text);
        node.type = 'button';
        node.addEventListener('click', e => invoke(handler, e));
        return node;
    }
    async function invoke(handler, arg) {
        try { await handler(arg); }
        catch { notice('This plugin action could not run in Girlie.'); }
    }

    const styles = create('style', `
        :root{color-scheme:dark;--keyColor:#ffadd3;--background:#19181f;--text-primary:#fcf6fb;--text-secondary:#c8c1ce}
        body{margin:0;background:var(--background);color:var(--text-primary);font:15px system-ui,sans-serif}
        #girlie-actions{display:flex;flex-wrap:wrap;gap:8px;padding:14px;background:#25232d}
        #girlie-pane{padding:20px;position:relative;overflow-wrap:anywhere}
        #girlie-pane>*{display:block;max-width:100%}
        #girlie-actions button,.girlie-dialog button,.girlie-transport button{color:#fff;background:#393543;
            border:none;border-radius:6px;padding:10px 15px;cursor:pointer;font:inherit}
        #girlie-actions button:hover,.girlie-dialog button:hover,.girlie-transport button:hover{background:#60495c}
        #girlie-actions button:focus-visible,.girlie-dialog button:focus-visible{outline:2px solid var(--keyColor)}
        .girlie-transport{display:flex;gap:6px}
        dialog{color:inherit;background:#25232d;border:none;border-radius:12px;padding:22px;max-width:85vw}
        dialog::backdrop{background:#0009}.girlie-dialog>*{margin:6px}
        .girlie-lyrics{white-space:pre-line;line-height:1.45;font-size:1.2em}
        .girlie-lyrics .lyric-line{font-size:var(--fontSize,inherit);font-weight:600}
        .girlie-lyrics .upcoming{opacity:.5}
        .girlie-playing{width:min(80vw,620px);margin:10vh auto;text-align:center;font-size:1.25rem}
        .girlie-playing canvas{padding:0!important;margin:2rem auto;max-height:20vh}
        .girlie-playing .playing-indicator{display:block;font-size:2rem;color:var(--keyColor)}
    `);
    const nav = create('nav'), pane = create('main');
    nav.id = 'girlie-actions'; pane.id = 'girlie-pane';
    document.head.append(styles);
    document.body.append(nav, pane);

    function element(name, props = {}) {
        if (typeof name !== 'string' || !customElements.get(name)) throw new Error('Unavailable plugin view');
        return Object.assign(create(name), props);
    }
    let immersive = false;
    function view(node, full = false) {
        pane.replaceChildren(node);
        if (immersive !== full) {
            immersive = full;
            emit(papi, full ? 'immersive:opened' : 'immersive:closed');
            emit(papi, 'shell:layout_type_changed', {type: full ? 'immersive' : 'browser'});
        }
        emit(papi, 'browser:page_changed', {name: node.localName});
        show();
    }
    const router = {
        push(route) {
            const path = typeof route === 'string' ? route : route?.path;
            const tag = /^\/ugc\/plugins\/ce\/([a-z][a-z0-9.-]*-[a-z0-9.-]+)(?:\?.*)?$/i.exec(path)?.[1];
            if (!tag) return unavailable();
            view(element(tag));
        },
        back: () => view(create('p', 'Choose a plugin action above.'))
    };

    const dialogAPI = {
        createAlert: async (message, title) => notice([title, message].filter(Boolean).join(' · ')),
        createAlertOptions: ({message, title}) => dialogAPI.createAlert(message, title),
        createDialog({component, componentProps}) {
            const dialog = create('dialog');
            return {
                close: () => dialog.close(),
                show() {
                    const content = element(component, componentProps);
                    dialog.append(content, button('Close', () => dialog.close()));
                    document.body.append(dialog);
                    dialog.showModal();
                    show();
                    return new Promise(resolve => dialog.addEventListener('close', () => {
                        dialog.remove();
                        resolve(dialog.returnValue);
                    }, {once:true}));
                }
            };
        }
    };
    // The SDK's createModal helper builds a dialog directly in the DOM.
    if (window.HTMLDialogElement) {
        const open = HTMLDialogElement.prototype.showModal;
        HTMLDialogElement.prototype.showModal = function () { open.call(this); show(); };
    }
    function question(prompt, message, title, opts = {}) {
        return new Promise(resolve => {
            const dialog = create('dialog'), field = create('input');
            dialog.className = 'girlie-dialog';
            const finish = value => { dialog.close(); resolve(value); };
            if (title) dialog.append(create('h3', title));
            dialog.append(create('p', message));
            if (prompt) dialog.append(field);
            dialog.append(button(opts.cancelLabel || 'Cancel', () => finish(null)),
                button(opts.okLabel || 'OK', () => finish(prompt ? field.value : true)));
            dialog.addEventListener('close', () => { dialog.remove(); resolve(null); }, {once:true});
            document.body.append(dialog);
            dialog.showModal();
        });
    }
    dialogAPI.createConfirm = (...args) => question(false, ...args);
    dialogAPI.createPrompt = (...args) => question(true, ...args);

    // Keep the opaque-origin frame isolated. These collections live in this
    // plugin's private settings, never in a browser profile.
    const saved = input.config || {};
    const config = {plugins: Object.create(null), audio: {ciderAudio: {}}};
    const unref = value => value?.__v_isRef ? value.value : value;
    let settings = saved.settings || {};
    const storage = new Map(Object.entries(saved.storage || {}));
    function saveConfig() {
        try {
            const json = JSON.stringify({settings: unref(settings), storage: Object.fromEntries(storage)});
            if (json.length > 32768) throw new RangeError();
            send({type: 'config', value: JSON.parse(json)});
        } catch { notice('Plugin settings are too large or cannot be serialized.'); }
    }
    let pending;
    function changed() {
        clearTimeout(pending);
        pending = setTimeout(saveConfig, 150);
    }
    Object.defineProperty(config.plugins, input.id, {
        enumerable: true, get: () => unref(settings), set: value => { settings = value; changed(); }
    });
    function makeStorage(map, save) {
        return {
            get length() { return map.size; },
            key: n => [...map.keys()][n] ?? null,
            getItem: key => map.get(String(key)) ?? null,
            setItem(key, value) {
                const name = String(key), text = String(value);
                if (name.length > 128 || text.length > 32768 || map.size >= 64 && !map.has(name)) throw new RangeError();
                map.set(name, text); save();
            },
            removeItem(key) { map.delete(String(key)); save(); },
            clear() { map.clear(); save(); }
        };
    }
    Object.defineProperty(window, 'localStorage', {value: makeStorage(storage, changed)});
    Object.defineProperty(window, 'sessionStorage', {value: makeStorage(new Map(), () => {})});

    // Frequency data comes from Girlie's read-only studio meter. Web Audio
    // node shims cannot record sources or alter the native signal chain.
    let bins = [], requested = false;
    function graphNode() { return {connect: target => target, disconnect() {}}; }
    function analyser() {
        if (!requested) { requested = true; send({type:'spectrum', value:true}); refresh(); }
        let fftSize = 2048;
        const frequency = index => {
            const hz = index * 48000 / fftSize;
            if (!hz || !bins.length || hz > 16000) return 0;
            return bins[Math.max(0, Math.min(bins.length - 1, Math.round(3 * Math.log2(hz / 31.25))))];
        };
        function fill(buffer, max, sample) {
            for (let i = 0; i < Math.min(buffer.length, max); i++) buffer[i] = sample(i);
        }
        return {
            ...graphNode(), minDecibels:-100, maxDecibels:-30, smoothingTimeConstant:0.8,
            get fftSize() { return fftSize; },
            set fftSize(v) { if (v >= 32 && v <= 32768 && (v & (v - 1)) === 0) fftSize = v; },
            get frequencyBinCount() { return fftSize / 2; },
            getByteFrequencyData(buffer) { fill(buffer, fftSize / 2, frequency); },
            getFloatFrequencyData(buffer) {
                fill(buffer, fftSize / 2, i => this.minDecibels + frequency(i) * (this.maxDecibels - this.minDecibels) / 255);
            },
            // The meter supplies no waveform data. Return the Web Audio silence levels.
            getFloatTimeDomainData(buffer) { buffer.fill(0, 0, fftSize); },
            getByteTimeDomainData(buffer) { buffer.fill(128, 0, fftSize); }
        };
    }
    const audioEvents = new EventTarget();
    const presetTypes = ['spatialPresets','capPresets','cocPresets','carPresets','user_ocprofiles','user_spprofiles'];
    const audioStore = {installedAddons:[]};
    const audio = window.CiderAudio = {
        store: audioStore, source: graphNode(), audioNodes: {}, fetchBufferCache: {},
        context: {
            sampleRate:48000, state:'running', get currentTime() { return state.position || 0; },
            createAnalyser: analyser, createChannelSplitter: graphNode, createChannelMerger: graphNode,
            createDelay: () => ({...graphNode(), delayTime:{value:0}}),
            createGain: () => ({...graphNode(), gain:{value:1}})
        },
        init: callback => callback?.(),
        subscribe(name, callback, opts) {
            audioEvents.addEventListener(name, e => callback(e.detail), opts);
            if (initialized && name === 'ready') queueMicrotask(() => callback(audio));
        },
        dispatchEvent: (name, detail) => emit(audioEvents, name, detail)
    };
    window.__BUILDINFO__ = {SPA_VERSION:'4.0.0'};
    // Bundled SDK builds may emit nominal asset URLs. Map only paths
    // present in this package, without fetching those URLs.
    const pathFor = file => {
        if (typeof file !== 'string') return;
        const prefix = '/plugins/' + input.id + '/';
        const raw = file.includes(prefix) ? file.split(prefix).pop() : file.replace(/^http:\/\/[^/]*:3058\//, '');
        const path = raw.replace(/^(?:\.\/|\/)+/, '');
        if (Object.hasOwn(input.files, path)) return path;
        if (file.startsWith('data:')) return Object.keys(input.files).find(k => input.files[k] === file);
    };

    // Registered commands can change after setup. Publish both menu labels
    // and matching indices together. Callbacks never cross the frame boundary.
    let queued = false;
    function refresh() {
        if (!initialized || queued) return;
        queued = true;
        queueMicrotask(() => { queued = false; publish(); });
    }
    function watched() {
        return new Proxy([], {set(list, key, value) { list[key] = value; refresh(); return true; }});
    }
    for (const key of presetTypes) audioStore[key] = watched();
    function registry(name, add, remove) {
        const entries = watched();
        return {
            [name]: entries,
            [add](item) { if (item && !entries.includes(item)) entries.push(item); return item; },
            [remove](item) { const i = entries.indexOf(item); if (i >= 0) entries.splice(i, 1); }
        };
    }
    const menu = () => registry('items', 'addMenuItem', 'removeMenuItem');
    const components = {
        MainMenu: menu(), ImmersiveMenu: menu(), MediaItemContextMenu: menu(),
        CustomButtons: registry('buttons', 'addCustomButton', 'removeCustomButton'),
        ImmersiveLayouts: registry('layouts', 'addLayout', 'removeLayout'),
        ImmersiveBackgrounds: registry('backgrounds', 'addBackground', 'removeBackground')
    };
    function removeLayoutByIdentifier(id) {
        const list = components.ImmersiveLayouts;
        list.removeLayout(list.layouts.find(layout => layout.identifier === id));
    }
    components.MediaItemContextMenu.removeLayoutByIdentifier = removeLayoutByIdentifier;
    components.ImmersiveLayouts.removeLayoutByIdentifier = removeLayoutByIdentifier;
    const onSelected = async (callback, arg) => {
        const before = new Set(document.body.children);
        await callback?.(arg);
        if ([...document.body.children].some(node => node !== pane && node !== nav &&
            node.style.display !== 'none' && (node.matches?.('canvas,dialog[open]') ||
            !before.has(node) && (node.localName.includes('-') || node.querySelector?.('button,input,select,textarea'))))) show();
    };
    function publish() {
        commands = [];
        nav.replaceChildren();
        function add(text, run, context) {
            const label = String(text || '').replace(/[\u0000-\u001f\u007f]/g, ' ').trim()
                .slice(0, 90).replace(/[\uD800-\uDBFF]$/, '');
            if (!label || commands.length >= 64 || commands.some(c => c.label === label)) return;
            const control = button(label, run);
            control.title = label;
            if (context) control.addEventListener('contextmenu', e => { e.preventDefault(); invoke(context, e); });
            nav.append(control);
            commands.push({label, run: () => control.click()});
        }
        for (const menu of [components.MainMenu, components.ImmersiveMenu, components.MediaItemContextMenu]) {
            for (const item of menu.items) if (item?.onClick) {
                add(item.label, () => onSelected(item.onClick.bind(item), current));
            }
        }
        for (const item of components.CustomButtons.buttons) {
            const click = (handler, tag) => e => handler ? onSelected(handler.bind(item), e) : view(element(tag));
            add(item.title || item.element, click(item.onClick, item.menuElement),
                item.onContextMenu || item.ctxMenuElement ? click(item.onContextMenu, item.ctxMenuElement) : null);
        }
        for (const item of [...components.ImmersiveLayouts.layouts, ...components.ImmersiveBackgrounds.backgrounds]) {
            add(item.name, () => view(element(item.component), true));
        }
        if (requested) add('Now Playing', showPlaying);
        if (plugin.SettingsElement) add('Settings', () => view(element(plugin.SettingsElement)));
        for (const key of presetTypes) for (const preset of audioStore[key]) {
            const path = pathFor(preset.file);
            if (path && /\.wav$/i.test(path)) add(preset.name || preset.id, () => action('preset', path));
        }
        if (!commands.length && [...document.body.children].some(node => node !== nav && node !== pane &&
            !['script','style','link'].includes(node.localName))) add('Open plugin', show);
        if (!commands.length) {
            pane.replaceChildren(create('p', 'This plugin did not register a supported command, setting or view.'));
            add('Check compatibility', show);
        }
        send({type:'ready', commands:commands.map(({label}) => ({label}))});
    }

    const renderers = new Map();
    // Visualizer plugins replace Cider's playing indicator using a DOM observer.
    // Reuse the same canvas across visits so plugins don't start another loop.
    let playingPane;
    function showPlaying() {
        if (!playingPane) {
            playingPane = create('section');
            playingPane.classList.add('girlie-playing');
            const display = create('div'), indicator = create('span', '♫');
            indicator.classList.add('playing-indicator');
            display.append(indicator);
            playingPane.append(display, create('cider-amp-metadata-mojave'));
        }
        view(playingPane);
    }
    const transport = {
        AMPrevAction:['Previous', store.skipToPrevious], AMPlayAction:['Play / pause', store.playpause],
        AMNextAction:['Next', store.skipToNext], AMShuffleAction:['Shuffle', appleMusic.setShuffleState],
        AMRepeatAction:['Repeat', appleMusic.setRepeatState]
    };
    function renderComponent({component, element: root}) {
        renderers.delete(root);
        mountComponent(component, root);
        return {unmount() { renderers.delete(root); root.replaceChildren(); }};
    }
    function mountComponent(component, root) {
        if (Object.hasOwn(transport, component)) {
            const [name, run] = transport[component];
            root.replaceChildren(button(name, () => run()));
            return;
        }
        if (['AMPlaybackActions','MojavePlayer'].includes(component)) {
            root.classList.add('girlie-transport');
            root.replaceChildren(...Object.values(transport).slice(0, 3).map(([name, run]) => button(name, run)));
            return;
        }
        if (['AMVolumeSlider','AMProgressBar','AMProgressWidget'].includes(component)) {
            const slider = create('input'), volume = component === 'AMVolumeSlider';
            slider.type = 'range'; slider.min = 0; slider.step = volume ? .01 : 1;
            slider.addEventListener('change', () => (volume ? store.setVolume : store.seekToTime)(+slider.value));
            root.replaceChildren(slider);
            renderers.set(root, () => {
                slider.max = volume ? 1 : state.duration;
                if (slider !== document.activeElement) slider.value = volume ? state.volume : state.position;
            });
        } else if (['ImmersiveArtwork','MediaItemArtwork'].includes(component)) {
            const img = create('img');
            img.style.maxWidth = '100%';
            root.replaceChildren(img);
            renderers.set(root, () => {
                if (state.artwork && state.artwork !== img.src) img.src = state.artwork;
                img.hidden = !state.artwork;
            });
        } else if (['LyricView','ImmersiveLyricView','SimpleLyricView'].includes(component)) {
            root.classList.add('girlie-lyrics');
            const view = create('div');
            view.classList.add('lyric-view');
            root.replaceChildren(view);
            let rendered;
            renderers.set(root, () => {
                const lines = state.lyrics || [];
                const index = lines.findLastIndex(line => line.time <= state.position);
                const visible = lines.slice(Math.max(0, index), index + 4).map(line => line.text);
                const key = JSON.stringify([index, visible]);
                if (rendered === key) return;
                rendered = key;
                if (!visible.length) visible.push('No timed lyrics for this song.');
                view.replaceChildren(...visible.map((text, i) => {
                    const line = create('div', text);
                    line.classList.add('lyric-line', (index < 0 || i) ? 'upcoming' : 'active');
                    return line;
                }));
            });
        } else if (component === 'AMTime') {
            renderers.set(root, () => { root.textContent = Math.floor(state.position / 60) + ':' +
                String(Math.floor(state.position % 60)).padStart(2, '0'); });
        } else {
            renderers.set(root, () => { root.textContent = [state.title, state.artist].filter(Boolean).join(' · '); });
        }
        renderers.get(root)();
    }

    // Immersive layouts may use the native custom tags directly instead of
    // RenderComponent. Both routes use Girlie's current snapshot and controls.
    for (const [tag, component] of Object.entries({
        'immersive-lyric-view':'ImmersiveLyricView', 'lyric-view':'LyricView',
        'immersive-artwork':'ImmersiveArtwork', 'media-item-artwork':'MediaItemArtwork',
        'lcdplayer-glass':'MojavePlayer', 'amp-metadata-mojave':'AMPMetadataMojave',
        'am-playback-actions':'AMPlaybackActions', 'am-volume-slider':'AMVolumeSlider',
        'am-progress-bar':'AMProgressBar', 'am-time':'AMTime'
    })) {
        customElements.define('cider-' + tag, class extends HTMLElement {
            connectedCallback() { mountComponent(component, this); }
            disconnectedCallback() { renderers.delete(this); }
        });
    }

    function update(next) {
        const old = state;
        state = next;
        const changedTrack = old.id !== next.id || old.title !== next.title;
        if (changedTrack || old.artwork !== next.artwork || old.duration !== next.duration) current = nowPlaying(next);
        const fire = (name, data, domName) => {
            music.dispatchEvent(Object.assign(new Event(name), data));
            emit(papi, name, data);
            emit(media, domName);
        };
        if (changedTrack) fire('nowPlayingItemDidChange', {item:current, nowPlayingItem:current}, 'loadedmetadata');
        if (old.playing !== next.playing) fire('playbackStateDidChange', {state:music.playbackState}, next.playing ? 'play' : 'pause');
        if (old.position !== next.position) fire('playbackTimeDidChange', {currentPlaybackTime:next.position}, 'timeupdate');
        if (old.duration !== next.duration) fire('playbackDurationDidChange', {duration:next.duration}, 'durationchange');
        if (old.volume !== next.volume) fire('playbackVolumeDidChange', {volume:next.volume}, 'volumechange');
        if (old.speed !== next.speed) fire('playbackRateDidChange', {playbackRate:next.speed}, 'ratechange');
        for (const [root, render] of renderers) {
            if (root.isConnected) render();
            else renderers.delete(root);
        }
    }

    function item(label, props, children) { return {label, enabled:true, ...props, children}; }
    const contextAPI = {
        createMenuItem:item, actionItem:(label,onClick,props) => item(label, {...props,onClick}),
        toggleItem:(label,checked,onClick,props) => item(label, {...props,onClick,checked}),
        menuSeperator:() => ({type:'separator'}), cascadeItem:(label,items,props) => item(label,props,items),
        createMenu(fn) {
            return {show() {
                const list = create('div');
                const draw = items => {
                    for (const option of items.filter(Boolean)) {
                        if (option.type === 'separator') { list.append(create('hr')); continue; }
                        const node = button(option.label, () => option.onClick?.());
                        node.disabled = option.enabled === false;
                        list.append(node);
                        if (option.children) draw(option.children);
                    }
                };
                draw(fn(contextAPI)); view(list);
            }};
        }
    };
    const useContextMenu = menu => ({menu, showContextMenu:e => menu.show(e)});
    window.CiderApp = {
        config:{getRef:() => config, saveConfig}, pluginRouter:router, router,
        musicKitStore:store, appleMusicStore:store, appState:{}, amURL:{openAppleMusicURL:playUrl},
        dialogs:{settings:() => view(element(plugin.SettingsElement))},
        v3:async () => unavailable()
    };
    window.__PLUGINSYS__ = {
        Components:components, Stores:{appleMusicStore:store}, PAPIInstance:papi, ExternalMessages:messages,
        Functions:{interact:resource => playId(resource?.id)},
        Quasar:{Dialog:{create:dialogAPI.createAlertOptions}}, Dialog:dialogAPI,
        App:{RenderComponent:renderComponent, Components:[...Object.keys(transport),'AMPlaybackActions',
            'AMPMetadataMojave','AMProgressWidget','AMProgressBar','AMTime','AMVolumeSlider','MediaItemArtwork',
            'ImmersiveArtwork','ImmersiveMetadata','LyricView','SimpleLyricView','ImmersiveLyricView','MojavePlayer']},
        ContextMenu:contextAPI, Composables:{useContextMenu}
    };

    // Most distributed bundles contain PluginKit already. Plain JS modules
    // can also import its supported helpers without resolving npm packages.
    function definePluginContext(options) {
        const customElementName = name => (options.ce_prefix || options.identifier) + '-' + name;
        return {
            customElementName, plugin:{...options, pluginKitVersion:4}, useCPlugin:() => options,
            goToPage:({name}) => router.push('/ugc/plugins/ce/' + customElementName(name)),
            getBundledAssetURL:path => {
                const key = pathFor(path);
                return !key ? '' : input.files[key] || key;
            },
            setupConfig(defaults) {
                const value = Object.assign(Object.create(null), defaults, unref(settings));
                const proxy = new Proxy(value, {set(target, key, v) {
                    target[key] = v; changed(); return true;
                }});
                settings = proxy;
                return {get value() { return settings; }, set value(data) { settings = data; changed(); }};
            }
        };
    }
    function subscribeEvent(name, handler, opts) {
        const listener = event => handler(event.detail);
        papi.addEventListener(name, listener, opts);
        return () => papi.removeEventListener(name, listener);
    }
    function registration(group) {
        return item => {
            const entry = group.addMenuItem(item);
            return () => group.removeMenuItem(entry);
        };
    }
    function createModal(opts = {}) {
        const dialogElement = create('dialog');
        if (opts.element) dialogElement.append(opts.element);
        if (!opts.noDefaultClass) dialogElement.classList.add('plugin-base-modal');
        for (const name of opts.className || []) dialogElement.classList.add(name);
        return {
            dialogElement, addClass: name => dialogElement.classList.add(name),
            openDialog() { document.body.append(dialogElement); dialogElement.showModal(); },
            closeDialog() { dialogElement.close(); dialogElement.remove(); }
        };
    }
    const sdk = window.girliePluginKit = {
        definePluginContext, saveConfig, createModal, AppleMusic:appleMusic, useMusicKit:() => music,
        useRouter:() => router, useCider:() => window.CiderApp, useCiderAudio:() => audio,
        DialogAPI:dialogAPI, ContextMenuAPI:contextAPI, useContextMenu, ExternalMessages:messages,
        addCustomButton:components.CustomButtons.addCustomButton,
        addMainMenuEntry:registration(components.MainMenu),
        addImmersiveMenuEntry:registration(components.ImmersiveMenu),
        addMediaItemContextMenuEntry:registration(components.MediaItemContextMenu),
        addImmersiveLayout:components.ImmersiveLayouts.addLayout,
        removeImmersiveLayout:components.ImmersiveLayouts.removeLayout, removeImmersiveLayoutById:removeLayoutByIdentifier,
        addImmersiveBackground:components.ImmersiveBackgrounds.addBackground,
        removeImmersiveBackground:components.ImmersiveBackgrounds.removeBackground,
        subscribeEvent, subscribeEventOnce:(event, cb) => subscribeEvent(event, cb, {once:true}),
        unsubscribeEvent:papi.removeEventListener.bind(papi), v3:window.CiderApp.v3,
        useMessageListener(name, listener, opts) {
            messages.addEventListener(name, listener, opts);
            return () => messages.removeEventListener(name, listener);
        }
    };
    const exports = Object.keys(sdk).join(',');
    const imports = {'@ciderapp/pluginkit': 'data:text/javascript;charset=utf-8,' +
        encodeURIComponent('export const {' + exports + '} = window.girliePluginKit;')};
    const map = create('script', JSON.stringify({imports}));
    map.type = 'importmap';
    document.head.append(map);

    window.addEventListener('message', event => {
        if (event.source !== parent) return;
        const msg = event.data;
        if (msg?.type === 'run' && Number.isInteger(msg.index)) commands[msg.index]?.run();
        if (msg?.type === 'state' && msg.state) update(msg.state);
        if (msg?.type === 'spectrum' && Array.isArray(msg.bins)) bins = msg.bins;
    });
    const entry = input.files[input.main];
    const mod = await import(entry);
    plugin = mod.default ?? mod.plugin;
    if (!plugin || typeof plugin.setup !== 'function' || plugin.identifier !== input.id)
        throw new Error('Invalid PluginKit entry');
    await plugin.setup();
    emit(papi, 'app:ready');
    audio.dispatchEvent('ready', audio);
    initialized = true;
    publish();
})().catch(() => parent.postMessage({type:'error',
    text:'Could not start this plugin. Use a bundled Cider plugin with supported PluginKit APIs.'}, '*'));
