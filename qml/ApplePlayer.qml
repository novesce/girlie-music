import QtQuick
import QtWebEngine
import "MusicKit.js" as Kit
import "Library.js" as LibraryApi

// Apple owns playback, account entry and the media session. This view has
// no WebChannel. Only the top-level music page gets the transport controls.
Item {
    id: player
    property real volume: 0.7
    property string market: "th"
    property bool allowPreviews: false
    readonly property bool authorized: state.authorized
    readonly property bool accountReady: state.checked
    signal loginRequired()
    signal libraryResult(var result)
    readonly property bool playing: state.playing
    readonly property real position: state.position
    readonly property real duration: state.duration
    readonly property bool loading: web.loading || state.pending
    readonly property bool preview: state.preview
    readonly property string accountStatus: state.accountStatus
    readonly property bool signingIn: state.accountStatus === "dialog" || state.wantSignIn
    readonly property bool protectedAudio: state.protectedAudio
    readonly property bool persistentSession: web.profile && !web.profile.offTheRecord &&
        web.profile.storageName === "GirlieMusic" &&
        web.profile.persistentCookiesPolicy === WebEngineProfile.AllowPersistentCookies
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
        property bool checked: false
        property bool authorized: false
        property bool changedStore: false
        property int serial: 0
        property bool fetching: false
        property bool wantSignIn: false
        property string accountStatus: "unknown"
        property bool protectedAudio: false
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
        state.checked = false
        state.authorized = false
        cancelLibrary()
        state.ready = false
        state.querying = false
        state.playing = state.preview = state.pending = false
        state.duration = state.position = 0
        state.requested = null
        state.accountStatus = "unknown"
        state.protectedAudio = false
        state.wantSignIn = false
        signInDeadline.stop()
        state.track = ({})
        deadline.stop()
    }
    // A declarative binding to account.instance() runs too early on Qt 6.12
    // and can silently keep the default off-the-record browser profile.
    // The parent completes after the prototype and before the first URL.
    Component.onCompleted: {
        const profile = account.instance()
        if (profile) web.profile = profile
        web.settings.playbackRequiresUserGesture = false
    }
    function openPage(link) {
        if (!persistentSession) {
            issue("Apple Music storage is unavailable. Close any other Girlie Music windows and reopen the app.")
            return
        }
        if (!isMusic(link)) {
            issue("Choose a secure music.apple.com link.")
            return
        }
        if (playing) control("pause", 0)
        reset()
        state.lastPage = link
        if (web.url.toString() === link)
            web.reload()
        else
            web.url = link
    }
    function browse(link) { openPage(String(link)) }
    function ensurePlayer() {
        if ((!currentUrl || !state.ready) && !web.loading)
            openPage("https://music.apple.com/" + market + "/home")
    }
    function library(offset) {
        if (!authorized || !state.ready || !currentUrl) {
            libraryResult({error:"Sign in to Apple Music to load your songs."})
            return
        }
        state.fetching = true
        libraryDeadline.restart()
        invoke(LibraryApi.source(offset), () => {}, 0)
    }
    function cancelLibrary() {
        if (!state.fetching) return
        state.fetching = false
        libraryDeadline.stop()
        if (currentUrl)
            invoke("globalThis.girlieLibraryRequest = globalThis.girlieLibrary = null", () => {}, 0)
        libraryResult({error:"Couldn’t load your Apple Music songs. Try again."})
    }
    Timer {
        id: libraryDeadline
        interval: 18000
        onTriggered: player.cancelLibrary()
    }
    // The only sign-in action outside Apple's UI is pressing its visible
    // Sign In button. Never read the commerce frame, cookies or credentials.
    function signIn() {
        web.forceActiveFocus()
        if (!persistentSession || signingIn || authorized) return
        if (!state.ready && !web.loading) {
            openPage("https://music.apple.com/" + market + "/login")
            return
        }
        if (state.pending) pause()
        if (playing && preview) pause()
        state.wantSignIn = true
        signInDeadline.restart()
        poll()
    }
    function playTrack(item) {
        if (!item || !/^\d{1,20}$/.test(String(item.id))) {
            issue("Choose a song from Apple Music.")
            return
        }
        // Keep the authorized player alive across catalog selections. Loading
        // an album for each song can select a preview while Apple restores login.
        ensurePlayer()
        state.serial++
        state.changedStore = false
        state.requested = item
        state.track = item
        state.pending = true
        state.position = state.duration = 0
        state.preview = state.protectedAudio = state.playing = false
        if (signingIn && !authorized) {
            state.pending = false
            loginRequired()
            return
        }
        deadline.restart()
        poll()
    }
    // Switch only the embedded player, leaving the user's chart selection
    // and the account itself alone. Keep the pending song through navigation.
    function followStorefront(country) {
        if (state.changedStore || !/^[a-z]{2}$/.test(country)) {
            state.pending = false
            deadline.stop()
            issue("Apple Music could not open your subscription’s storefront. Try again.")
            return
        }
        state.changedStore = true
        cancelLibrary()
        state.sequence++
        state.ready = state.checked = state.querying = false
        state.lastPage = "https://music.apple.com/" + country + "/home"
        deadline.restart()
        if (String(web.url) === state.lastPage) web.reload()
        else web.url = state.lastPage
    }
    function reload() {
        if (currentUrl || state.lastPage) openPage(currentUrl || state.lastPage)
    }

    // Chromium world 1 is isolated from Apple's scripts. The code uses
    // public buttons, HTML media events and MediaSession metadata only.
    // Keep the cross-document calls small, even during playback.
    readonly property string transport: `(() => {
        if (location.origin !== 'https://music.apple.com') return false;
        const one = selector => document.querySelector(selector);
        let recentAudio;
        const audio = () => {
            if (recentAudio && !recentAudio.paused) return recentAudio;
            const elements = Array.from(document.querySelectorAll('audio'));
            return elements.find(a => !a.paused && !a.ended) ||
                (recentAudio?.isConnected ? recentAudio : null) ||
                elements.find(a => a.readyState > 0) || elements[0];
        };
        const click = b => {
            if (!b || b.disabled) return false;
            b.click();
            return true;
        };
        let ended = false, blocked = false, level = 0.7;
        let opening = false;
        const visible = selector => Array.from(document.querySelectorAll(selector))
            .find(el => el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden');
        function account(requested) {
            if (visible('iframe[src*="/includes/commerce/navigator"]')) {
                opening = false;
                return 'dialog';
            }
            const sign = visible('button[data-testid="sign-in-button"]');
            if (sign) {
                if (!requested) opening = false;
                if (requested && !opening && !sign.disabled) {
                    opening = true;
                    sign.click();
                    return 'opening';
                }
                return 'guest';
            }
            // A missing button during navigation is not evidence of a login.
            return visible('[data-testid="account-menu-button"], [data-testid="account-button"], [data-testid="user-profile-button"], a[href*="/library/songs"], a[href*="/library/albums"]')
                ? 'account' : 'unknown';
        }
        function setVolume(value) {
            level = Math.max(0, Math.min(1, value));
            if (audio()) audio().volume = level;
        }
        document.addEventListener('play', event => {
            if (event.target instanceof HTMLAudioElement) {
                recentAudio = event.target;
                recentAudio.volume = level;
            }
        }, true);
        document.addEventListener('ended', event => {
            if (event.target === recentAudio) ended = true;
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
            read(volume, signIn) {
                const status = account(signIn);
                if (volume !== level) setVolume(volume);
                const a = audio();
                const playing = !!a && !a.paused && !a.ended && a.readyState > 0;
                const meta = playing && navigator.mediaSession?.metadata;
                const info = {
                    playing, ended, blocked, status,
                    protectedAudio: !!a?.mediaKeys,
                    position: a?.currentTime || 0,
                    duration: Number.isFinite(a?.duration) ? a.duration : 0,
                    preview: !!a && (!!visible('[data-testid="preview-badge"]') ||
                        (status === 'guest' && !a.mediaKeys))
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

    function invoke(script, callback, world = 1) {
        const serial = state.sequence
        web.runJavaScript(script, world, result => {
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
            state.pending = false
            state.serial++
            deadline.stop()
            if (currentUrl) invoke("globalThis.girlieKit?.cancel()", () => {}, 0)
        }
        control("pause", 0)
    }
    function seek(seconds) { if (isFinite(seconds)) control("seek", seconds) }
    function previous() { control("previous", 0) }
    function next() { control("next", 0) }
    onVolumeChanged: control("volume", volume)

    function poll() {
        if (!state.ready || state.querying || !currentUrl) return
        state.querying = true
        const serial = state.serial
        invoke("globalThis.girlie?.read(" + JSON.stringify(volume) + "," +
               JSON.stringify(state.wantSignIn) + ")", result => {
            if (!result || serial !== state.serial) { state.querying = false; return }
            state.accountStatus = result.status
            if (result.status === "dialog" || result.status === "account") {
                state.wantSignIn = false
                signInDeadline.stop()
            }
            // Give the player a chance to restore a saved session before
            // treating its initial unauthenticated state as a signed-out user.
            const ready = authorized || allowPreviews || result.status === "guest"
            const id = state.pending && !signingIn && ready ? String(state.requested.id) : ""
            const query = "globalThis.girlieKit?.read(" + serial + "," + JSON.stringify(id) + "," + allowPreviews + ")"
            invoke(query, kit => {
                state.querying = false
                if (serial !== state.serial) return
                if (kit) {
                    state.checked = true
                    state.authorized = kit.authorized
                    if (kit.authorized && state.wantSignIn) {
                        state.wantSignIn = false
                        signInDeadline.stop()
                    }
                }
                if (state.fetching) {
                    if (!authorized) cancelLibrary()
                    else invoke("globalThis.girlieLibrary", data => {
                        if (!state.fetching || !data || !authorized) return
                        state.fetching = false
                        libraryDeadline.stop()
                        invoke("globalThis.girlieLibrary = null", () => {}, 0)
                        libraryResult(data)
                    }, 0)
                }
                if (state.pending) {
                    if (!kit || kit.serial !== serial) return
                    if (kit.phase === "storefront") {
                        followStorefront(kit.storefront)
                        return
                    }
                    if (["guest", "failed", "storeError"].includes(kit.phase)) {
                        deadline.stop()
                        state.pending = false
                        if (kit.phase === "guest") loginRequired()
                        else if (kit.phase === "storeError") issue("Couldn’t check your Apple Music storefront. Try again.")
                        else issue("Apple Music couldn’t start this song. Check your subscription and storefront.")
                        return
                    }
                    if (kit.phase !== "started" || !result.playing) return
                    deadline.stop()
                    state.pending = false
                    result.ended = false
                }
                applyMedia(result)
            }, 0)
        })
    }
    function applyMedia(result) {
        state.protectedAudio = result.protectedAudio
        state.preview = result.preview && !result.protectedAudio
        state.position = result.position
        state.duration = result.duration
        if (result.title && (result.title !== state.track.title || result.artist !== state.track.artist)) {
            const requested = state.requested
            const match = requested && requested.title === result.title
            const art = /^https:\/\/[a-z0-9.-]+\.mzstatic\.com\//i.test(result.artwork)
            state.track = {
                id: match ? String(requested.id) : "",
                title: result.title, artist: result.artist, album: result.album,
                artwork: art ? result.artwork : match ? requested.artwork : "",
                url: match ? requested.url : currentUrl,
                duration: match ? requested.duration : result.duration
            }
        }
        if (result.playing && preview && state.requested && !allowPreviews) {
            pause()
            state.playing = false
            issue("Apple is offering a preview. Check your subscription or choose another track.")
            return
        }
        state.playing = result.playing
        if (result.blocked) issue("Press Play again to continue.")
        if (result.ended && !signingIn) finished()
    }
    Timer {
        id: signInDeadline
        interval: 30000
        onTriggered: {
            state.wantSignIn = false
            player.issue("Use Sign In on Apple’s page, or open Library if you’re already signed in.")
        }
    }
    Timer {
        interval: state.playing || state.pending || state.wantSignIn || state.fetching ? 350 : 1100
        repeat: true
        running: state.ready
        onTriggered: player.poll()
    }
    Timer {
        id: deadline
        interval: 30000
        onTriggered: {
            player.pause()
            player.issue("Apple Music didn’t start. Check your connection or sign in again.")
        }
    }
    WebEngineProfilePrototype {
        id: account
        storageName: "GirlieMusic"
        persistentCookiesPolicy: WebEngineProfile.AllowPersistentCookies
    }
    WebEngineView {
        id: web
        anchors.fill: parent
        // Keep the full Apple sign-in form visible on compact displays.
        zoomFactor: Math.max(0.75, Math.min(1, height / 600, width / 820))
        audioMuted: player.volume <= 0
        // Keep page console output out of desktop logs, including during sign-in.
        onJavaScriptConsoleMessage: () => {}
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
                state.checked = false
                state.ready = state.querying = false
                state.playing = false
                state.accountStatus = "unknown"
                state.protectedAudio = false
            } else if (request.status === WebEngineView.LoadSucceededStatus && player.currentUrl) {
                player.invoke(Kit.setup, installed => {
                    if (!installed) return
                    player.invoke(player.transport, ok => {
                        state.ready = !!ok
                        player.poll()
                    })
                }, 0)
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
