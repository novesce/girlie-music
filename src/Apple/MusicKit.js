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
                    if (m.isPlaying) await m.pause();
                    if (serial !== last) continue;
                    await m.setQueue(queue);
                    if (serial !== last) continue;
                    if (!previews && !m.isAuthorized) {
                        phase = 'guest';
                        continue;
                    }
                    await m.play();
                    if (serial === last) phase = 'started';
                    else await m.pause();
                } catch {
                    if (serial === last)
                        phase = !m?.isAuthorized && !previews ? 'guest' :
                            phase === 'checking' ? 'storeError' : 'failed';
                }
            }
        } finally { busy = false; }
    }
    globalThis.girlieKit = {
        read(serial, id, previews, stationId = '') {
            const m = instance();
            if (!m || typeof m.isAuthorized !== 'boolean' || typeof m.setQueue !== 'function')
                return null;
            if (!m.isAuthorized) storefront = '';
            if ((id || stationId) && serial !== last) {
                const song = stationId === '' && typeof id === 'string' && /^[1-9][0-9]{0,19}$/.test(id);
                const station = id === '' && typeof stationId === 'string' && /^ra\.[1-9][0-9]{0,19}$/.test(stationId);
                last = serial;
                if (song || station) {
                    phase = 'loading';
                    const queue = station ? {station: stationId} : {song: id};
                    pending = {serial, queue, previews: song && previews === true};
                    pump();
                } else {
                    pending = null;
                    phase = 'failed';
                }
            }
            // MediaSession titles may be translated after a storefront change.
            // Use only a numeric catalog ID to match the original selection.
            const item = m.nowPlayingItem;
            const current = String(item?.attributes?.playParams?.catalogId ?? item?.id ?? '');
            const catalogId = /^[1-9][0-9]{0,19}$/.test(current) ? current : '';
            return {authorized: m.isAuthorized, phase, serial: last, storefront, catalogId};
        },
        cancel() {
            pending = null;
            last = -1;
            phase = 'idle';
        }
    };
    return true;
})()
