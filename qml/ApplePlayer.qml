import QtQuick
import QtWebEngine

// Apple owns playback, account entry and the media session. This view has
// no WebChannel. Only the top-level music page gets the transport controls.
Item {
    id: player
    property real volume: 0.7
    readonly property bool playing: state.playing
    readonly property real position: state.position
    readonly property real duration: state.duration
    readonly property bool loading: web.loading || state.pending
    readonly property bool preview: state.preview
    readonly property string currentUrl: isMusic(web.url) ? String(web.url) : ""
    readonly property var track: state.track
    signal finished()
    signal needsAttention(string message)
    signal issue(string message)

    QtObject {
        id: state
        property bool playing: false
        property bool preview: false
        property bool pending: false
        property real position: 0
        property real duration: 0
        property var track: ({})
        property var requested: null
        property string lastPage: ""
        property int sequence: 0
        property bool querying: false
        property bool ready: false
    }

    function isMusic(link) {
        return /^https:\/\/music\.apple\.com\//i.test(String(link))
    }
    function appleOrigin(link) {
        return /^https:\/\/(?:[a-z0-9-]+\.)*apple\.com(?::443)?(?:[/?#]|$)/i.test(String(link))
    }
    function reset() {
        state.sequence++
        state.ready = false
        state.querying = false
        state.playing = state.preview = state.pending = false
        state.duration = state.position = 0
        state.requested = null
        state.track = ({})
        deadline.stop()
    }
    function openPage(link, selection) {
        if (!isMusic(link)) {
            issue("Choose a secure music.apple.com link.")
            return
        }
        if (playing) control("pause", 0)
        reset()
        state.lastPage = link
        if (selection) {
            state.requested = selection
            state.pending = true
            deadline.restart()
        }
        if (web.url.toString() === link)
            web.reload()
        else
            web.url = link
    }
    function browse(link) { openPage(String(link), null) }
    function playTrack(item) {
        if (!item || !/^\d{1,20}$/.test(String(item.id))) {
            issue("Choose a song from Apple Music.")
            return
        }
        openPage(String(item.url), item)
    }
    function reload() {
        const item = state.pending ? state.requested : null
        if (currentUrl || state.lastPage) openPage(currentUrl || state.lastPage, item)
    }
    function goBack() {
        if (web.canGoBack) {
            reset()
            web.goBack()
        }
    }

    // Chromium world 1 is isolated from Apple's scripts. The code uses
    // public buttons, HTML media events and MediaSession metadata only.
    // Keep the cross-document calls small, even during playback.
    readonly property string transport: `(() => {
        if (location.origin !== 'https://music.apple.com') return false;
        const one = selector => document.querySelector(selector);
        const audio = () => one('audio');
        const click = b => {
            if (!b || b.disabled) return false;
            b.click();
            return true;
        };
        // An album's main button would play the wrong song for almost
        // every request. Only use a row whose linked song ID matches.
        function findButton(id) {
            for (const anchor of document.querySelectorAll('[role=row] a[href*="/song/"]')) {
                const link = new URL(anchor.href);
                if (link.origin === location.origin && link.pathname.split('/').pop() === id)
                    return anchor.closest('[role=row]').querySelector('button[data-testid="play-button"]');
            }
            const path = location.pathname.split('/');
            if (path.includes('song') && path.at(-1) === id) {
                const icon = one('.song-header-page__buttons button [data-testid="play-icon"]');
                if (icon) return icon.closest('button');
            }
            return null;
        }
        let clicked = false, ended = false, blocked = false, level = 0.7;
        function setVolume(value) {
            level = Math.max(0, Math.min(1, value));
            if (audio()) audio().volume = level;
        }
        document.addEventListener('play', event => {
            if (event.target instanceof HTMLAudioElement) event.target.volume = level;
        }, true);
        document.addEventListener('ended', event => {
            if (event.target instanceof HTMLAudioElement) ended = true;
        }, true);
        globalThis.girlie = {
            control(action, value) {
                const a = audio();
                if (action === 'volume') { setVolume(value); return true; }
                if (action === 'next' || action === 'previous')
                    return click(one('.playback-controls .' + action + ' button.skip__button'));
                if (!a) return false;
                if (action === 'seek') {
                    if (!Number.isFinite(a.duration)) return false;
                    a.currentTime = Math.max(0, Math.min(value, a.duration));
                } else if (action === 'pause' || !a.paused) {
                    a.pause();
                } else {
                    a.play().catch(() => { blocked = true; });
                }
                return true;
            },
            read(id, volume) {
                if (volume !== level) setVolume(volume);
                if (id && !clicked && one('.playback-controls'))
                    clicked = click(findButton(id));
                const a = audio();
                const playing = !!a && !a.paused && !a.ended && a.readyState > 0;
                const meta = playing && navigator.mediaSession?.metadata;
                const info = {
                    playing, ended, blocked, clicked,
                    position: a?.currentTime || 0,
                    duration: Number.isFinite(a?.duration) ? a.duration : 0,
                    preview: !!a && !!one('[data-testid="preview-badge"], [data-testid="sign-in-button"]')
                };
                if (meta) {
                    info.title = meta.title;
                    info.artist = meta.artist;
                    info.album = meta.album;
                    info.artwork = meta.artwork.at(-1)?.src || '';
                }
                ended = blocked = false;
                return info;
            }
        };
        return true;
    })()`

    function invoke(script, callback) {
        const serial = state.sequence
        web.runJavaScript(script, 1, result => {
            if (state.sequence === serial) callback(result)
        })
    }
    function control(name, value) {
        if (!state.ready || !currentUrl) return
        invoke("globalThis.girlie?.control(" + JSON.stringify(name) + "," +
               JSON.stringify(Number(value) || 0) + ")", ok => {
            if (!ok && name !== "pause" && name !== "volume")
                needsAttention("Use the playback controls in Apple Music.")
            poll()
        })
    }
    function toggle() {
        if (state.pending) pause()
        else if (state.ready && duration) control("toggle", 0)
        else needsAttention("Choose a song in Apple Music.")
    }
    function pause() {
        if (state.pending) {
            reset()
            web.stop()
            web.url = "about:blank"
        } else control("pause", 0)
    }
    function seek(seconds) { if (isFinite(seconds)) control("seek", seconds) }
    function previous() { control("previous", 0) }
    function next() { control("next", 0) }
    onVolumeChanged: control("volume", volume)

    function poll() {
        if (!state.ready || state.querying || !currentUrl) return
        state.querying = true
        const id = state.pending ? String(state.requested.id) : ""
        invoke("globalThis.girlie?.read(" + JSON.stringify(id) + "," +
               JSON.stringify(volume) + ")", result => {
            state.querying = false
            if (!result) return
            state.preview = result.preview
            state.position = result.position
            state.duration = result.duration
            if (result.playing && result.clicked && state.pending) {
                deadline.stop()
                state.pending = false
                state.track = state.requested
            }
            if (result.title && (result.title !== state.track.title ||
                    result.artist !== state.track.artist)) {
                const requested = state.requested
                const match = requested && result.clicked && requested.title === result.title
                const art = /^https:\/\/[a-z0-9.-]+\.mzstatic\.com\//i.test(result.artwork)
                state.track = {
                    id: match ? String(requested.id) : "",
                    title: result.title, artist: result.artist, album: result.album,
                    artwork: art ? result.artwork : match ? requested.artwork : "",
                    url: match ? requested.url : currentUrl,
                    duration: match ? requested.duration : result.duration
                }
            }
            state.playing = result.playing
            if (result.blocked) needsAttention("Press Play in Apple Music to continue.")
            if (result.ended) finished()
        })
    }
    Timer {
        interval: state.playing || state.pending ? 350 : 1100
        repeat: true
        running: state.ready
        onTriggered: player.poll()
    }
    Timer {
        id: deadline
        interval: 22000
        onTriggered: {
            state.pending = false
            player.needsAttention("Select the track in Apple Music or sign in for full playback.")
        }
    }
    WebEngineProfilePrototype {
        id: account
        storageName: "GirlieMusic"
    }
    WebEngineView {
        id: web
        anchors.fill: parent
        profile: account.instance()
        audioMuted: player.volume <= 0
        // Keep page console output out of desktop logs, including during sign-in.
        onJavaScriptConsoleMessage: () => {}
        // Set after the named profile exists. playTrack() comes from
        // the app's own playback controls, outside the web document.
        Component.onCompleted: settings.playbackRequiresUserGesture = false
        onNavigationRequested: request => {
            if (request.isMainFrame && request.url.toString() !== "about:blank" &&
                    !player.appleOrigin(request.url)) {
                request.reject()
                player.issue("Only Apple pages can open in this player.")
            }
        }
        onLoadingChanged: request => {
            if (request.status === WebEngineView.LoadStartedStatus) {
                state.sequence++
                state.ready = state.querying = false
                state.playing = false
            } else if (request.status === WebEngineView.LoadSucceededStatus && player.currentUrl) {
                player.invoke(player.transport, ok => {
                    state.ready = !!ok
                    player.poll()
                })
            } else if (request.status === WebEngineView.LoadFailedStatus) {
                player.reset()
                player.needsAttention("Apple Music could not load. Check the connection and retry.")
            }
        }
        onNewWindowRequested: request => {
            const link = request.requestedUrl.toString()
            if (!player.appleOrigin(web.url) ||
                    (link && link !== "about:blank" && !player.appleOrigin(link))) return
            const dialog = popup.createObject(player)
            request.openIn(dialog.view)
            dialog.show()
        }
        onRenderProcessTerminated: (reason, code) => {
            if (reason !== WebEngineView.NormalTerminationStatus) {
                player.reset()
                player.needsAttention("The Apple Music player stopped. Reload to try again.")
            }
        }
    }
    Component {
        id: popup
        Window {
            id: dialog
            property alias view: content
            title: "Girlie Music · Apple"
            width: 540
            height: 680
            onClosing: destroy()
            WebEngineView {
                id: content
                anchors.fill: parent
                profile: web.profile
                onJavaScriptConsoleMessage: () => {}
                onWindowCloseRequested: dialog.close()
                onNavigationRequested: request => {
                    if (request.isMainFrame && request.url.toString() !== "about:blank" &&
                            !player.appleOrigin(request.url)) request.reject()
                }
            }
        }
    }
}
