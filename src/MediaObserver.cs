// SPDX-License-Identifier: GPL-3.0-only
namespace GirlieMusic;

internal static class MediaObserver
{
    // Only a wake-up signal crosses this binding. The player rereads its
    // own selected media through the regular adapters, including on timeout.
    internal const string Install = """
        if (typeof globalThis.girlieMediaChanged === 'function' && !globalThis.girlieObserving) {
            globalThis.girlieObserving = true;
            let queued = false;
            const wake = event => {
                if (queued || !event.isTrusted || !(event.target instanceof HTMLMediaElement)) return;
                queued = true;
                queueMicrotask(() => { queued = false; globalThis.girlieMediaChanged(''); });
            };
            for (const name of ['play', 'playing', 'pause', 'ended', 'loadedmetadata', 'seeked'])
                document.addEventListener(name, wake, true);
        }
        """;
}
