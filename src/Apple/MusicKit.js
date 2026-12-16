// SPDX-License-Identifier: GPL-3.0-only
// Keep queue operations on the same MusicKit instance. Only report playback status.
(() => {
    if (location.origin !== 'https://music.apple.com' || (typeof window !== 'undefined' && window.top !== window)) return false;
    if (globalThis.girlieKit) return true;
    let pending = null, last = 0, busy = false, phase = 'idle';
    const instance = () => {
        try { return globalThis.MusicKit?.getInstance?.(); }
        catch { return null; }
    };
    // The selected chart can be in a different country from the subscriber.
    // Apple Music can be authorized there but still offer only previews.
    // Cache only for this document and discard it on sign-out.
    let storefront = '';
    async function matchStorefront(m) {
        if (!storefront) {
            const reply = await m.api.music('/v1/me/storefront');
            const country = reply?.data?.data?.[0]?.id;
            if (m !== instance() || !m.isAuthorized || !/^[a-z]{2}$/.test(country))
                throw new Error();
            storefront = country;
        }
        return storefront === m.storefrontId;
    }
    // A live stream can restart its media element after pause(). End that
    // stream instead. The desktop keeps the station ID for the next Play.
    let live = false;
    function interrupt(m) {
        return live && typeof m.stop === 'function' ? m.stop() : m.pause();
    }
    // Serialize queue changes. A newer selection supersedes any outstanding
    // request before it can start playing the wrong song.
    async function pump() {
        if (busy) return;
        busy = true;
        try {
            while (pending) {
                const {serial, queue, previews} = pending;
                pending = null;
                const m = instance();
                try {
                    if (!m || (!previews && !m.isAuthorized)) {
                        phase = 'guest';
                        continue;
                    }
                    if (m.isAuthorized) {
                        phase = 'checking';
                        const matches = await matchStorefront(m);
                        if (serial !== last) continue;
                        if (!matches) {
                            phase = 'storefront';
                            continue;
                        }
                        phase = 'loading';
                    }
                    if (serial !== last) continue;
                    if (m.isPlaying) await interrupt(m);
                    if (serial !== last) continue;
                    live = !!queue.station;
                    await m.setQueue(queue);
                    if (serial !== last) continue;
                    if (!previews && !m.isAuthorized) {
                        phase = 'guest';
                        continue;
                    }
                    // Set the requested level before the first video frame.
                    if (queue.musicVideos && videoLevel !== null) m.volume = videoLevel;
                    await m.play();
                    if (serial === last) phase = 'started';
                    else await interrupt(m);
                } catch {
                    if (serial === last)
                        phase = !m?.isAuthorized && !previews ? 'guest' :
                            phase === 'checking' ? 'storeError' : 'failed';
                }
            }
        } finally { busy = false; }
    }
    // The player has its own video container inside a shadow root. Videos
    // elsewhere on the page can be animated artwork, even during playback.
    const catalog = item => {
        const id = String(item?.attributes?.playParams?.catalogId ?? item?.id ?? '');
        return /^[1-9][0-9]{0,19}$/.test(id) ? id : '';
    };
    let selectedVideo = '', videoLevel = null, watched = null, ended = false, blocked = false;
    const currentVideo = m => {
        const item = m?.nowPlayingItem;
        if (!selectedVideo || item?.type !== 'musicVideo' || catalog(item) !== selectedVideo) return null;
        return m.videoContainerElement?.querySelector?.('video');
    };
    // MusicKit may detach the player before the next desktop poll.
    const finish = () => { ended = true; };
    function watch(video) {
        watched?.removeEventListener('ended', finish);
        watched = video;
        ended = blocked = false;
        video?.addEventListener('ended', finish);
    }
    const seconds = n => Number.isFinite(n) && n >= 0 ? n : 0;
    const duration = (m, video) => seconds(m.currentPlaybackDuration) || seconds(video.duration);
    const text = s => typeof s === 'string' ? s.trim().slice(0, 512) : '';
    const artwork = url => /^https:\/\/([a-z0-9-]+[.])+mzstatic[.]com\//.test(text(url))
        ? text(url).split(/[?#]/, 1)[0].replaceAll('{w}', '320').replaceAll('{h}', '180') : '';
    const pixels = n => Number.isSafeInteger(n) && n > 0 && n <= 65535 ? n : 0;
    function videoStatus(m, video) {
        const a = m.nowPlayingItem.attributes;
        return {
            playing: !video.paused && !video.ended && video.readyState > 0,
            ended, blocked,
            duration: duration(m, video),
            position: Number.isFinite(m.currentPlaybackTime) ? seconds(m.currentPlaybackTime) : seconds(video.currentTime),
            title: text(a?.name), artist: text(a?.artistName), album: text(a?.albumName), artwork: artwork(a?.artwork?.url),
            protectedAudio: !!video.mediaKeys,
            preview: !video.mediaKeys && (!m.isAuthorized || m.previewOnly === true || m.nowPlayingItem.isPreview === true),
            videoWidth: pixels(video.videoWidth), videoHeight: pixels(video.videoHeight)
        };
    }
    globalThis.girlieKit = {
        read(serial, id, previews, stationId = '', videoId = '', volume = null) {
            const m = instance();
            if (!m || typeof m.isAuthorized !== 'boolean' || typeof m.setQueue !== 'function')
                return null;
            if (!m.isAuthorized) storefront = '';
            if ((id || stationId || videoId !== '') && serial !== last) {
                const numeric = value => typeof value === 'string' && /^[1-9][0-9]{0,19}$/.test(value);
                const song = stationId === '' && videoId === '' && numeric(id);
                const station = id === '' && videoId === '' && typeof stationId === 'string' && /^ra\.[1-9][0-9]{0,19}$/.test(stationId);
                const movie = id === '' && stationId === '' && numeric(videoId);
                last = serial;
                watch(null);
                selectedVideo = movie ? videoId : '';
                videoLevel = movie && Number.isFinite(volume) ? Math.max(0, Math.min(volume, 1)) : null;
                if (song || station || movie) {
                    phase = 'loading';
                    const queue = movie ? {musicVideos: [videoId]} : station ? {station: stationId} : {song: id};
                    pending = {serial, queue, previews: song && previews === true};
                    pump();
                } else {
                    pending = null;
                    phase = 'failed';
                }
            }
            // MediaSession titles may be translated after a storefront change.
            // Use only a numeric catalog ID to match the original selection.
            const catalogId = catalog(m.nowPlayingItem);
            const status = {authorized: m.isAuthorized, phase, serial: last, storefront, catalogId};
            // Gecko can report Infinity on the media element for an on-demand
            // encrypted stream. Use the current player timeline, never the
            // advertised catalog length, which could conceal a preview.
            if (m.isAuthorized && !selectedVideo && !m.previewOnly && !m.nowPlayingItem?.isPreview &&
                seconds(m.currentPlaybackDuration)) status.songDuration = m.currentPlaybackDuration;
            const video = currentVideo(m);
            if (video && phase === 'started') {
                const level = Number.isFinite(volume) ? Math.max(0, Math.min(volume, 1)) : null;
                if (level !== null && (video !== watched || level !== videoLevel)) {
                    videoLevel = level;
                    video.volume = level;
                }
                if (video !== watched) watch(video);
                status.video = videoStatus(m, video);
            } else if (ended) status.video = {playing: false, ended: true};
            ended = blocked = false;
            return status;
        },
        async stopStation() {
            const m = instance();
            if (!live || !m) return false;
            try {
                await interrupt(m);
                return true;
            } catch { return false; }
        },
        videoControl(action, value) {
            const m = instance();
            const video = currentVideo(m);
            if (!video) return false;
            try {
                if (action === 'volume' && Number.isFinite(value)) {
                    video.volume = Math.max(0, Math.min(value, 1));
                } else if (action === 'seek' && Number.isFinite(value)) {
                    const length = duration(m, video);
                    if (!length) return false;
                    video.currentTime = Math.max(0, Math.min(value, length));
                } else if (action === 'pause' || (action === 'toggle' && !video.paused)) {
                    video.pause();
                } else if (action === 'toggle') {
                    video.play().catch(() => { if (video === watched) blocked = true; });
                } else return false;
                return true;
            } catch { return false; }
        },
        cancel() {
            pending = null;
            watch(null);
            last = -1;
            phase = 'idle';
        }
    };
    return true;
})()
