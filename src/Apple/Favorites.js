// SPDX-License-Identifier: GPL-3.0-only
// Explicit song IDs only. A page button can belong to a different track.
// Reads may be batched. A write must target exactly one user-selected song.
(async (ids, desired = null) => {
    if (location.origin !== 'https://music.apple.com' || window !== window.top ||
        !Array.isArray(ids) || !ids.length || ids.length > 50 ||
        ids.some(id => typeof id !== 'string' || !/^[1-9][0-9]{0,19}$/.test(id)) ||
        (desired !== null && (typeof desired !== 'boolean' || ids.length !== 1))) return null;
    const kit = globalThis.MusicKit?.getInstance?.();
    const country = kit?.storefrontId;
    const current = () => kit?.isAuthorized === true && kit === globalThis.MusicKit?.getInstance?.() &&
        kit.storefrontId === country && /^[a-z]{2}$/.test(country);
    if (!current()) return null;
    async function read() {
        if (!current()) return null;
        const result = await kit.api.music('/v1/catalog/' + country + '/songs',
            { ids: ids.join(','), extend: 'inFavorites' });
        if (!current() || result?.data?.errors?.length || !Array.isArray(result?.data?.data)) return null;
        const flags = {};
        for (const row of result.data.data) {
            if (row?.type === 'songs' && ids.includes(row.id) && typeof row.attributes?.inFavorites === 'boolean')
                flags[row.id] = row.attributes.inFavorites;
        }
        return flags;
    }
    try {
        const flags = await read();
        if (desired === null) return flags;
        const id = ids[0];
        if (!current() || typeof flags?.[id] !== 'boolean') return null;
        if (flags[id] === desired) return flags;
        const result = await kit.api.music('/v1/me/favorites', { 'ids[songs]': id },
            { method: desired ? 'POST' : 'DELETE' });
        if (!current() || result?.data?.errors?.length || result?.status >= 400) return null;
        // Accepted writes can take a moment to reach the catalog. Retry
        // only the read, never the mutation.
        for (const delay of [0, 350, 900, 1800]) {
            if (delay) await new Promise(resolve => setTimeout(resolve, delay));
            const confirmed = await read();
            if (confirmed?.[id] === desired) return confirmed;
        }
    } catch { /* Keep any account and network details inside the player. */ }
    return null;
})
