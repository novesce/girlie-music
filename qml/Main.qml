// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls
import QtQuick.Dialogs
import QtMultimedia
import QtCore

ApplicationWindow {
    id: win
    visible: true; color: "#110f16"
    width: Math.max(1240,minimumWidth); height: Math.max(860,minimumHeight)
    minimumWidth: mini ? 510 : Math.round(980*zoom)
    minimumHeight: mini ? 104 : Math.round(698*zoom)
    title: current.title ? current.title+" · Girlie Music" : "Girlie Music"
    font.family: "Adwaita Sans"; font.pixelSize: 14
    palette.window: "#211c2a"; palette.text: "#f7f3fa"; palette.windowText: "#f7f3fa"
    palette.base: "#1c1822"; palette.button: "#312b39"; palette.buttonText: "#f7f3fa"
    palette.highlight: accent; palette.highlightedText: "#221322"
    readonly property color rawAccent: preferences.accent
    readonly property color accent: rawAccent.hslLightness < 0.68 ? Qt.hsla(rawAccent.hslHue,rawAccent.hslSaturation,0.72,1) : rawAccent
    readonly property real zoom: mini ? 1 : preferences.scalePercent/100
    property alias prefs: preferences
    Settings {
        id: preferences
        property string market: "th"
        property real level: 0.7
        property string accent: "#ffadd3"
        property int scalePercent: 100
        property bool compact: false
        property bool showHero: true
        property bool showSide: true
        property bool rememberVolume: true
        property bool historyEnabled: true
        property bool autoplay: true
        property bool allowPreviews: false
        property bool restoreApple: false
        property string backend: "auto"
        property string keys: "{}"
        property string profiles: "[]"
        property bool discordEnabled: false
        property bool discordLocal: false
        property bool discordArt: true
        property string discordId: "1582405750058254399"
        onDiscordEnabledChanged: if (discordEnabled) Qt.callLater(win.report); else win.send("discord",{enabled:false})
        onDiscordLocalChanged: Qt.callLater(win.report)
        onDiscordArtChanged: Qt.callLater(win.report)
        onDiscordIdChanged: Qt.callLater(win.report)
    }
    function defaults() {
        prefs.accent="#ffadd3"; prefs.scalePercent=100; prefs.compact=false
        prefs.showHero=true; prefs.showSide=true; prefs.rememberVolume=true; prefs.level=0.7
        prefs.historyEnabled=true; prefs.autoplay=true; prefs.allowPreviews=false; prefs.backend="auto"; prefs.keys="{}"
        prefs.discordEnabled=false; prefs.discordLocal=false; prefs.discordArt=true; prefs.discordId="1582405750058254399"
        volume=0.7; repeatMode=0; shuffle=false
    }
    property string page: "Discover"
    property var markets: ({th:"Thailand", jp:"Japan", us:"United States", gb:"United Kingdom", kr:"South Korea",
        de:"Germany", fr:"France", ca:"Canada", br:"Brazil", au:"Australia", in:"India", id:"Indonesia", hk:"Hong Kong", tw:"Taiwan", sg:"Singapore", my:"Malaysia", ph:"Philippines", vn:"Vietnam"})
    readonly property string marketName: markets[prefs.market] || "Thailand"
    property var db: ({favorites:[],queue:[],history:[],playlists:[],stats:{}})
    property var charts: []
    property var results: []
    property var nap: ({})
    property bool switching: false
    property int listId: -1
    property string query: ""
    property bool gettingCharts: false
    property bool deferredCharts: false
    property bool searching: false
    property string chartError
    property string searchError
    readonly property bool catalogPage: page==="Top 50" || page==="Search" || page==="Discover"
    readonly property bool busy: page==="Search" ? searching : catalogPage && gettingCharts
    readonly property var playlist: db.playlists.find(p=>p.id===listId) || ({})
    readonly property var songs: page==="Search"?results:page==="Favorites"?db.favorites:page==="History"?db.history:
        page==="Queue"?db.queue:page==="Playlist"?(playlist.tracks || []):charts
    readonly property string emptyMessage: busy ? "Finding music…" : page==="Search" ? searchError || "No matches. Try another artist or song." :
        catalogPage ? chartError || "This chart is unavailable." : page==="Queue" ? "Choose Play next or Add to queue from any song." :
        page==="Favorites" ? "Tap a heart to save a song here." : page==="History" ? "Songs you play from the catalog appear here." :
        "Use a song’s menu to add it to this playlist."
    property string discordStatus: "Off"
    property bool mini: false
    property size normalSize: Qt.size(1240,860)
    property bool shuffle: false
    property int repeatMode: 0
    property int sleepMinutes: 0
    property real volume: 0.7
    property real lastLevel: 0.7
    property bool rendering: false
    property bool cancelling: false
    property var localInfo: ({})
    property var selected: ({})
    property string recorded: ""
    property bool session: false
    readonly property bool local: !!localInfo.url
    readonly property bool offline: localInfo.kind==="download"
    readonly property string musicFolder: String(StandardPaths.writableLocation(StandardPaths.MusicLocation))
    property var downloads: []
    property string downloadsFolder: ""
    property bool downloading: false
    property string downloadStage: ""
    property real downloadProgress: -1
    property string downloadError: ""
    property string downloadNotice: ""
    function refreshDownloads() { send("downloads",{music:musicFolder}) }
    function openDownloads() {
        if (!downloadsFolder || !Qt.openUrlExternally(downloadsFolder)) {
            refreshDownloads()
            toast("Couldn’t open the downloads folder. Try again.")
        }
    }
    function startDownload(source) {
        if (downloading) return false
        downloading=true; downloadStage="Preparing"; downloadProgress=-1
        downloadError=downloadNotice=""
        send("download",{source:source,music:musicFolder})
        return true
    }
    function cancelDownload() {
        if (!downloading) return
        downloadStage="Cancelling…"; downloadProgress=-1
        send("cancelDownload")
    }
    function downloadReply(topic,data,error) {
        if (topic==="downloadProgress") {
            if (downloading && downloadStage!=="Cancelling…") {
                downloadStage=data.stage
                downloadProgress=data.fraction
            }
            return
        }
        if (topic==="downloads") {
            if (error) { downloadError=error; return }
            downloads=data.tracks; downloadsFolder=data.folder
            return
        }
        downloading=false
        downloadError=error
        downloadNotice=error ? "" : topic==="downloadCancelled" ? "Cancelled" : "Saved “"+data.title+"” as FLAC"
        if (page!=="Downloads") toast(error || downloadNotice)
        if (!error) refreshDownloads()
    }
    function playDownload(index) {
        const track=downloads[index]
        if (!track) return
        if (offline && localInfo.url===track.url) { toggle(); return }
        if (rendering) { toast("Cancel the local render first."); return }
        if (apple) apple.pause()
        if (local) releaseLocal()
        selected={}; session=false; send("reset")
        localInfo={kind:"download",title:track.title,url:track.url}
        filePlayer.source=track.url
        filePlayer.play()
    }
    function advanceDownload(back,ended) {
        const n=downloads.length
        const index=downloads.findIndex(song=>song.url===localInfo.url)
        if (index<0 || (ended && repeatMode===0 && index===n-1)) return
        let next=(index+(back ? -1 : 1)+n)%n
        if (shuffle && n>1 && !back) next=(index+1+Math.floor(Math.random()*(n-1)))%n
        if (next===index) { filePlayer.position=0; filePlayer.play() }
        else playDownload(next)
    }
    readonly property bool webPage: page==="Account" || page==="Radio"
    readonly property bool signedIn: !!apple?.authorized
    readonly property bool signingIn: webPage && !!apple?.signingIn
    readonly property bool accountReady: !!apple?.accountReady
    property bool loginPending: false
    property string returnPage: "Apple Music"
    property var cloudSongs: []
    property bool cloudLoading: false
    property bool cloudMore: false
    property string cloudError: ""
    property int cloudOffset: 0
    function fetchLibrary(more=false) {
        if (!signedIn || !accountReady || cloudLoading) return
        cloudLoading=true; cloudError=""
        if (!more) cloudOffset=0
        apple.library(cloudOffset)
    }
    function openAccount() {
        page="Account"
        if (!apple || !apple.currentUrl) browse("https://music.apple.com/"+prefs.market+"/home")
    }
    onSignedInChanged: {
        if (!signedIn) {
            if (accountReady) prefs.restoreApple=false
            cloudSongs=[]; cloudMore=false; cloudError=""; cloudLoading=false; cloudOffset=0
        } else {
            prefs.restoreApple=true
            Qt.callLater(completeLogin)
        }
    }
    onAccountReadyChanged: if (accountReady && signedIn) Qt.callLater(completeLogin)
    function completeLogin() {
        if (!signedIn || !accountReady || signingIn) return
        if (loginPending && page==="Account") {
            loginPending=false
            navigate(returnPage)
            if (session && selected.id && !playing) playTrack(selected)
        } else if (page==="Apple Music" && !cloudSongs.length) fetchLibrary()
    }
    onSigningInChanged: if (!signingIn && signedIn) Qt.callLater(completeLogin)
    readonly property var apple: browser.item
    readonly property var current: local ? {title:localInfo.title,artist:offline?"Downloads":"NAP  •  "+localInfo.format,artwork:"",id:""} :
        (apple && apple.track.title ? apple.track : selected)
    readonly property bool playing: local ? filePlayer.playing : !!apple && apple.playing
    readonly property real position: local ? filePlayer.position/1000 : apple ? apple.position : 0
    readonly property real duration: local ? filePlayer.duration/1000 : apple ? apple.duration : 0

    function send(action,args) { host.request(action,JSON.stringify(args||{})) }
    function toast(msg) { notification.text=msg; notification.visible=true; hideToast.restart() }
    function time(seconds) {
        return Math.floor(seconds/60)+":"+String(Math.floor(seconds%60)).padStart(2,"0")
    }
    function human(id) { return (id||"").split("-").map(w=>w.charAt(0).toUpperCase()+w.slice(1)).join(" ") }
    function liked(t) { return !!t.id && db.favorites.some(f=>f.id===t.id) }
    function fetch(refresh) {
        if (page==="Search") {
            searching=true; results=[]; searchError=""; send("search",{market:prefs.market,query:query})
        } else {
            deferredCharts=false
            gettingCharts=true; chartError=""; send("charts",{market:prefs.market,refresh:!!refresh})
        }
    }
    function navigate(name) {
        if (mini) toggleMini()
        pane.forceActiveFocus()
        if (name!=="Account") loginPending=false
        page=name
        if (deferredCharts && (name==="Discover" || name==="Top 50")) fetch(false)
        if (name==="Apple Music") {
            browser.active=true
            apple.ensurePlayer()
            if (signedIn && !cloudSongs.length) fetchLibrary()
        }
        if (name==="Downloads") refreshDownloads()
        if (name==="Audio") send("napStatus")
        if (webPage) {
            if (rendering) cancelRender()
            if (local) releaseLocal()
            if (!apple || name==="Radio" || !apple.currentUrl)
                browse("https://music.apple.com/"+prefs.market+(name==="Radio"?"/radio":"/home"))
        }
    }
    function signIn() {
        if (mini) toggleMini()
        if (rendering) cancelRender()
        if (local) releaseLocal()
        if (signedIn) { navigate("Apple Music"); return }
        returnPage=session && selected.id && !webPage ? page : "Apple Music"
        loginPending=true
        page="Account"
        if (!apple || (!apple.currentUrl && !apple.loading)) {
            // Apple's regional login page opens its own commerce sheet.
            browse("https://music.apple.com/"+prefs.market+"/login")
        } else apple.signIn()
    }
    function browse(url) {
        if (rendering) cancelRender()
        if (local) releaseLocal()
        if (!webPage) page="Account"
        browser.active=true; selected={}; session=false; send("reset")
        apple.browse(url)
    }
    function search(text) {
        query=text.trim()
        if (!query) { navigate("Discover"); return }
        if (/^https:\/\/music\.apple\.com\//i.test(query)) { browse(query); return }
        navigate("Search"); fetch(false)
    }
    function toggleMini() {
        if (!mini) {
            normalSize=Qt.size(width,height); mini=true; width=610; height=108
        } else {
            mini=false; width=Math.max(minimumWidth,normalSize.width); height=Math.max(minimumHeight,normalSize.height)
        }
    }
    function playFrom(list,index) {
        if (rendering) { toast("Cancel the local render first."); return }
        if (!list[index]) return
        if (current.id===list[index].id && duration>0 && list===charts && (playing || !apple?.preview)) { toggle(); return }
        send("select",{tracks:list,index:index})
    }
    function playQueued(i) {
        if (rendering) return
        if (i>0) send("moveQueued",{position:i,to:0})
        send("advance",{queued:true,explicit:true})
    }
    function playTrack(t) {
        if (local) releaseLocal()
        selected=t; recorded=""; session=true
        browser.active=true
        apple.playTrack(t)
    }
    function advance(back=false,ended=false) {
        if (rendering) return
        if (ended && !prefs.autoplay && repeatMode!==2) { pause(); return }
        if (back && position>4) { seek(0); return }
        if (offline && !(ended && repeatMode===2)) { advanceDownload(back,ended); return }
        if (local && (back || (ended && repeatMode===2))) { filePlayer.position=0; filePlayer.play(); return }
        if (session || db.queue.length) {
            send("advance",{back:back,ended:ended,queued:db.queue.length>0,repeat:repeatMode,shuffle:shuffle})
        } else if (!ended && apple && !local) {
            if (back) apple.previous()
            else apple.next()
        }
    }
    function toggle() {
        if (local) {
            if (playing) filePlayer.pause()
            else { if (filePlayer.mediaStatus===MediaPlayer.EndOfMedia) filePlayer.position=0; filePlayer.play() }
        } else if (apple && (apple.loading || apple.duration || webPage)) apple.toggle()
        else if (current.id) playTrack(current)
        else if (page==="Downloads") {
            if (downloads.length) playDownload(0)
            else toast("Save a track to play it offline.")
        }
        else if (page==="Queue" && db.queue.length) advance()
        else if (songs.length) playFrom(songs,0)
        else navigate("Apple Music")
    }
    function pause() { if (local) filePlayer.pause(); else if (apple) apple.pause() }
    function releaseLocal() {
        if (!offline) send("clearRender")
        filePlayer.stop(); filePlayer.source=""; localInfo={}
    }
    function stop() {
        if (rendering) cancelRender()
        if (local) releaseLocal()
        if (apple) { apple.pause(); browser.active=false }
        if (webPage) page="Discover"
        selected={}; session=false; send("reset")
    }
    function seek(s) { if (local) filePlayer.position=Math.round(s*1000); else if (apple) apple.seek(s) }
    function switchPreset(id) { switching=true; send("napSwitch",{preset:id,routeKey:nap.routeKey}) }
    function chooseFile() { if (!rendering) files.open() }
    function render(url) {
        if (rendering) return
        stop(); page="Local Atmos"; rendering=true; cancelling=false
        send("render",{url:String(url),backend:prefs.backend})
    }
    function cancelRender() { cancelling=true; send("cancelRender") }
    function editPlaylist(rename) {
        editor.rename=rename; nameInput.text=rename?playlist.name:""; editor.open()
        nameInput.forceActiveFocus(); nameInput.selectAll()
    }
    function confirm(action,label) { question.action=action; question.label=label; question.open() }
    function options(song,item) { menuSong=song; songMenu.showAt(item) }
    function record() {
        if (playing && !local && current.id && recorded!==current.id) {
            recorded=current.id
            if (prefs.historyEnabled) send("recent",{track:current})
        }
    }
    function report() {
        const state={track:current.title?current:null,playing:playing,position:position,duration:duration,volume:volume}
        host.media(JSON.stringify(state))
        if (prefs.discordEnabled)
            send("discord",Object.assign(state,{enabled:prefs.discordEnabled,id:prefs.discordId,
                local:local,shareLocal:prefs.discordLocal,art:prefs.discordArt}))
    }
    onPlayingChanged: { Qt.callLater(record); Qt.callLater(report) }
    onCurrentChanged: { Qt.callLater(record); Qt.callLater(report) }
    onDurationChanged: Qt.callLater(report)
    onVolumeChanged: {
        if (volume>0) lastLevel=volume
        if (prefs.rememberVolume) prefs.level=volume
        Qt.callLater(report)
    }
    Timer { interval: 1000; running: win.playing; repeat: true; onTriggered: win.report() }
    Timer { interval: win.page==="Audio"?5000:30000; running: win.visible; repeat: true; onTriggered: if (!win.switching) win.send("napStatus") }
    Timer { id: sleep; interval: 60000; repeat: true; onTriggered: if (--win.sleepMinutes<=0) { stop(); win.pause(); win.toast("Sleep timer finished") } }
    Timer { id: hideToast; interval: 4600; onTriggered: notification.visible=false }
    Component.onCompleted: {
        volume=prefs.rememberVolume?prefs.level:0.7
        report(); send("library"); send("napStatus")
        if (host.startDownloads) {
            deferredCharts=true
            showMaximized()
            navigate("Downloads")
            return
        }
        fetch(false)
        if (host.startSignIn) {
            showMaximized()
            Qt.callLater(signIn)
        } else if (prefs.restoreApple) {
            browser.active=true
            apple.ensurePlayer()
        }
    }
    Connections {
        target: host
        function onControl(action,value) {
            if (action==="raise") { win.showNormal(); win.raise(); win.requestActivate() }
            else if (action==="quit") win.close()
            else if (action==="next" || action==="previous") win.advance(action==="previous")
            else if (action==="seek") win.seek(value)
            else if (action==="volume") win.volume=value
            else if (action==="stop") win.stop()
            else if (action==="pause") win.pause()
            else if (action==="toggle" || (action==="play" && !win.playing)) win.toggle()
        }
        function onReply(topic,json,error) {
            const data=JSON.parse(json)
            if (topic.startsWith("download")) { win.downloadReply(topic,data,error); return }
            if (topic==="discordStatus") win.discordStatus=data.status
            if (topic==="charts") { win.gettingCharts=false; win.chartError=error }
            if (topic==="search") { win.searching=false; win.searchError=error }
            if (topic==="napSwitch") win.switching=false
            if (topic==="cancelled" || topic==="render") win.rendering=false
            if (error) { win.toast(error); return }
            if (topic==="charts") { win.charts=data.tracks; if (data.stale) win.toast("Offline · showing saved charts") }
            if (topic==="search") win.results=data.tracks
            if (topic==="library") win.db=data
            if (topic==="playTrack") win.playTrack(data)
            if (topic==="napStatus" || topic==="napSwitch") win.nap=data
            if (topic==="render") {
                if (win.cancelling) { win.send("clearRender"); return }
                win.localInfo=data; filePlayer.source=data.url; filePlayer.play()
            }
        }
    }
    FileDialog {
        id: files; title: "Play a local Atmos track"
        nameFilters: ["Atmos audio (*.eac3 *.ec3 *.thd *.truehd *.mlp *.mkv *.mka *.mp4 *.m4a *.mov *.m4v)","All files (*)"]
        onAccepted: win.render(selectedFile)
    }
    MediaPlayer {
        id: filePlayer
        audioOutput: AudioOutput { volume: win.volume }
        onErrorOccurred: (error,msg) => win.toast(win.offline ? "Couldn’t play the saved FLAC. Refresh Downloads and try again." : msg)
        onMediaStatusChanged: if (mediaStatus===MediaPlayer.EndOfMedia) win.advance(false,true)
    }

    // Commands drive the palette and the keyboard through the same actions.
    property bool editingKey: false
    readonly property var shortcuts: [
        {id:"find", name:"Search the catalog",key:"Ctrl+K"},
        {id:"commands", name:"Command palette",key:"Ctrl+Shift+P"},
        {id:"settings", name:"Preferences",key:"Ctrl+,"},
        {id:"toggle", name:"Play or pause",key:"Space"},
        {id:"next", name:"Next song",key:"Ctrl+Right"},
        {id:"previous", name:"Previous song",key:"Ctrl+Left"},
        {id:"forward", name:"Seek forward 10 seconds",key:"Alt+Right"},
        {id:"rewind", name:"Seek back 10 seconds",key:"Alt+Left"},
        {id:"up", name:"Raise volume",key:"Ctrl+Up"},
        {id:"down", name:"Lower volume",key:"Ctrl+Down"},
        {id:"mute", name:"Mute or unmute",key:"Ctrl+M"},
        {id:"heart", name:"Favorite current song",key:"Ctrl+L"},
        {id:"queue", name:"Open queue",key:"Ctrl+Q"},
        {id:"add", name:"New playlist",key:"Ctrl+N"},
        {id:"mini", name:"Toggle mini player",key:"Ctrl+Shift+M"},
        {id:"downloads", name:"Open downloads",key:"Ctrl+7"},
        {id:"local", name:"Open local Atmos file",key:"Ctrl+O"},
        {id:"side", name:"Toggle sidebar",key:"Ctrl+B"},
        {id:"shuffle", name:"Toggle shuffle",key:"Ctrl+S"},
        {id:"repeat", name:"Cycle repeat mode",key:"Ctrl+R"},
        {id:"sound", name:"NAP audio settings",key:"Ctrl+E"},
        {id:"web", name:"Open Apple Library",key:"Ctrl+1"},
        {id:"home", name:"Discover",key:"Ctrl+2"},
        {id:"favorites", name:"Favorites",key:"Ctrl+3"},
        {id:"history", name:"Listening history",key:"Ctrl+4"},
        {id:"chart", name:"Top 50",key:"Ctrl+5"},
        {id:"radio", name:"Apple Music radio",key:"Ctrl+6"}
    ]
    function keyFor(id) {
        const custom=JSON.parse(prefs.keys)
        return custom[id] || shortcuts.find(s=>s.id===id)?.key || ""
    }
    function assignKey(id,sequence) {
        const custom=JSON.parse(prefs.keys)
        const key=sequence || shortcuts.find(s=>s.id===id).key
        const other=shortcuts.find(s=>s.id!==id && keyFor(s.id).toLowerCase()===key.toLowerCase())
        if (other) return "Already used for "+other.name.toLowerCase()
        custom[id]=key; prefs.keys=JSON.stringify(custom)
        return ""
    }
    function command(id) {
        switch (id) {
        case "find": if (mini) toggleMini(); searchBox.forceActiveFocus(); searchBox.selectAll(); break
        case "commands": if (mini) toggleMini(); paletteInput.clear(); commands.open(); paletteInput.forceActiveFocus(); break
        case "settings": navigate("Preferences"); break
        case "toggle": toggle(); break
        case "next": advance(); break
        case "previous": advance(true); break
        case "forward": seek(Math.min(duration,position+10)); break
        case "rewind": seek(Math.max(0,position-10)); break
        case "up": volume=Math.min(1,volume+0.05); break
        case "down": volume=Math.max(0,volume-0.05); break
        case "mute": volume=volume>0?0:lastLevel; break
        case "heart": if (current.id) send("star",{track:current}); else toast("Choose a catalog song first."); break
        case "queue": navigate("Queue"); break
        case "add": if (mini) toggleMini(); editPlaylist(false); break
        case "mini": toggleMini(); break
        case "downloads": navigate("Downloads"); break
        case "local": if (mini) toggleMini(); chooseFile(); break
        case "side": prefs.showSide=!prefs.showSide; break
        case "shuffle": shuffle=!shuffle; break
        case "repeat": repeatMode=(repeatMode+1)%3; break
        case "sound": navigate("Audio"); break
        case "web": navigate("Apple Music"); break
        case "home": navigate("Discover"); break
        case "favorites": navigate("Favorites"); break
        case "history": navigate("History"); break
        case "chart": navigate("Top 50"); break
        case "radio": navigate("Radio"); break
        }
    }
    Instantiator {
        model: win.shortcuts
        delegate: Shortcut {
            required property var modelData
            sequence: win.keyFor(modelData.id)
            enabled: !(downloadsPage.item as DownloadsPage)?.typing && !(libraryPage.item as LibraryPage)?.filtering && !win.editingKey && !editor.visible && !question.visible && !commands.visible &&
                (!win.apple?.signingIn || !win.webPage) &&
                (!win.webPage || ["commands","find","home","settings"].includes(modelData.id)) &&
                (!searchBox.activeFocus || modelData.id==="find" || modelData.id==="commands")
            onActivated: win.command(modelData.id)
        }
    }

    Item {
        id: pane
        transformOrigin: Item.TopLeft; scale: win.zoom
        width: win.width/scale; height: win.height/scale
        Side {
            id: rail; app: win
            visible: !win.mini && win.prefs.showSide
            height: pane.height-deck.height
        }
        Item {
            id: center
            visible: !win.mini
            x: (rail.visible ? rail.width : 0)+32; width: pane.width-x-32; height: pane.height-deck.height
            RowLayout {
                id: tools
                height: 86; width: parent.width; spacing: 9
                Btn { visible: !rail.visible; glyph: "list"; hint: "Show sidebar"; onClicked: win.command("side") }
                Rectangle {
                    Layout.fillWidth: true; Layout.maximumWidth: 490; implicitHeight: 44; radius: 14
                    color: "#211d29"; border.width: 1; border.color: searchBox.activeFocus ? win.accent : "#302938"
                    Glyph { name: "search"; x: 15; size: 19; anchors.verticalCenter: parent.verticalCenter; color: "#bbb1c6" }
                    TextField {
                        id: searchBox; placeholderText: "Search songs and artists"; maximumLength: 200
                        placeholderTextColor: "#a9a1b7"; color: "#faf7fc"; font.pixelSize: 14
                        anchors { fill: parent; leftMargin: 40; rightMargin: 55 }
                        background: Item {}
                        onAccepted: win.search(text)
                        Keys.onEscapePressed: { clear(); pane.forceActiveFocus() }
                    }
                    Btn { visible: !!searchBox.text; anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter; glyph: "close"; onClicked: { searchBox.clear(); win.navigate("Discover") } }
                    Txt { visible: !searchBox.text; anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter } text: win.keyFor("find"); px: 12; color: "#ae9fb8" }
                }
                Item { Layout.fillWidth: true; Layout.maximumWidth: Math.max(0,tools.width-875) }
                Btn { glyph: "globe"; text: win.prefs.market.toUpperCase(); hint: win.marketName+" storefront"; onClicked: marketsMenu.showAt(this) }
                Btn { glyph: "command"; hint: "Commands  "+win.keyFor("commands"); onClicked: win.command("commands") }
                Btn { glyph: "settings"; hint: "Preferences"; active: win.page==="Preferences"; onClicked: win.navigate("Preferences") }
                Btn {
                    glyph: "user"
                    readonly property bool known: win.signedIn
                    text: known ? "Apple Library" : win.signingIn ? "Signing in…" : "Sign in"
                    hint: known ? "Open your Apple Music library" : "Sign in with Apple Music for full songs"
                    primary: !!win.apple?.preview && !win.apple?.signingIn
                    onClicked: known ? win.navigate("Apple Music") : win.signIn()
                }
            }
            Item {
                anchors { top: tools.bottom; bottom: parent.bottom; left: parent.left; right: parent.right }
                Explore { id: explore; anchors.fill: parent; app: win; visible: !win.webPage && !audio.visible && !settings.visible && !libraryPage.visible && !downloadsPage.visible }
                Loader {
                    id: downloadsPage; anchors.fill: parent; active: win.page==="Downloads"
                    visible: active; sourceComponent: DownloadsPage { app: win }
                }
                Loader {
                    id: libraryPage; anchors.fill: parent; active: win.page==="Apple Music"
                    visible: active; sourceComponent: LibraryPage { app: win }
                }
                Loader {
                    id: audio; anchors.fill: parent; active: win.page==="Audio" || win.page==="Local Atmos"
                    visible: active; sourceComponent: AudioPage { app: win }
                }
                Loader {
                    id: settings; anchors.fill: parent; active: win.page==="Preferences"
                    visible: active; sourceComponent: Preferences { app: win }
                }
                RowLayout {
                    id: webtools; visible: win.webPage; width: parent.width; height: 42
                    Btn { glyph: "left"; text: "Back to Girlie"; onClicked: win.navigate(win.loginPending ? win.returnPage : "Apple Music") }
                    Btn { glyph: "reload"; hint: "Reload"; onClicked: win.apple.reload() }
                    Txt {
                        text: win.apple?.signingIn ? "Sign in on Apple’s page" :
                              win.apple?.preview ? "Preview" : "Apple Music"
                        strong: true; px: 16; Layout.fillWidth: true
                    }
                    Btn {
                        text: "Retry song"; glyph: "play"; solid: true; primary: true
                        visible: !!win.selected.id && !win.playing && !win.apple?.signingIn && !win.apple?.loading
                        hint: "Reload the selected song with your current Apple Music session"
                        onClicked: win.playTrack(win.selected)
                    }
                    Btn { text: "Home"; onClicked: win.browse("https://music.apple.com/"+win.prefs.market+"/home") }
                    Btn { text: "Library"; onClicked: win.navigate("Apple Music") }
                    Btn { text: "Radio"; onClicked: win.navigate("Radio") }
                }
                Loader {
                    id: browser; active: false; visible: win.webPage
                    anchors { top: webtools.bottom; left: parent.left; bottom: parent.bottom; right: parent.right; topMargin: 10 }
                    sourceComponent: ApplePlayer {
                        volume: win.volume
                        market: win.prefs.market
                        allowPreviews: win.prefs.allowPreviews
                        onLoginRequired: win.signIn()
                        onLibraryResult: result => {
                            win.cloudLoading=false
                            if (!win.signedIn) return
                            win.cloudError=result.error || ""
                            if (result.songs) {
                                win.cloudSongs=win.cloudOffset ? win.cloudSongs.concat(result.songs) : result.songs
                                win.cloudOffset+=50
                                win.cloudMore=result.more
                            }
                        }
                        onNeedsAttention: msg => win.toast(msg)
                        onIssue: msg => win.toast(msg)
                        onFinished: if (!win.local && (win.session || win.db.queue.length)) win.advance(false,true)
                    }
                }
            }
        }
        Deck { id: deck; width: pane.width; height: win.mini ? pane.height : 102; anchors.bottom: parent.bottom; app: win
            onTimerMenu: button => timers.showAt(button) }
        Rectangle {
            visible: notification.visible; anchors.horizontalCenter: parent.horizontalCenter; y: Math.max(8,deck.y-height-16)
            width: notification.width+40; height: notification.height+24
            color: "#42334c"; radius: 14; border.color: "#614f6b"
            Txt { id: notification; visible: false; anchors.centerIn: parent; width: Math.min(implicitWidth,pane.width-100); wrapMode: Text.WordWrap; strong: true }
            MouseArea { anchors.fill: parent; onClicked: notification.visible=false }
        }
    }
    component Panel: Popup {
        id: panel
        parent: Overlay.overlay
        padding: 10
        width: 252
        margins: 10
        focus: true
        background: Rectangle { color: "#292331"; border.color: "#45394e"; radius: 16 }
        function showAt(button) {
            const point=button.mapToItem(parent,button.width,button.height+6)
            x=Math.max(10,point.x-width)
            y=point.y+height>parent.height-10 ? Math.max(10,point.y-height-button.height-12) : point.y
            open()
        }
    }
    component Option: Btn {
        width: parent?.width ?? 224; height: 39; round: 9; alignLeft: true
    }
    component Input: TextField {
        color: "#faf4fa"; placeholderTextColor: "#b1a3ba"; font.pixelSize: 15
        leftPadding: 12; height: 44; background: Rectangle { radius: 10; color: "#1b1721" }
    }
    Panel {
        id: marketsMenu; height: Math.min(win.height-90,440)
        contentItem: ListView {
            clip: true; model: Object.keys(win.markets)
            ScrollBar.vertical: ScrollBar {}
            delegate: Option {
                required property string modelData
                text: win.markets[modelData]; active: win.prefs.market===modelData
                onClicked: {
                    win.prefs.market=modelData; marketsMenu.close(); win.charts=[]
                    const searching=win.page==="Search"
                    win.navigate("Discover"); win.fetch(false)
                    if (searching) win.search(win.query)
                }
            }
        }
    }
    Panel {
        id: timers
        contentItem: Column {
            Repeater {
                model: [15,30,45,60,90,0]
                Option {
                    required property int modelData
                    text: modelData?modelData+" minutes":"Turn timer off"; glyph: "timer"
                    onClicked: {
                        timers.close(); win.sleepMinutes=modelData
                        if (modelData) sleep.restart(); else sleep.stop()
                        win.toast(modelData?"Pausing in "+modelData+" minutes":"Sleep timer off")
                    }
                }
            }
        }
    }
    property var menuSong: ({})
    Panel {
        id: songMenu
        contentItem: Column {
            Option { text: "Play next"; glyph: "next"; onClicked: { win.send("playNext",{track:win.menuSong}); songMenu.close() } }
            Option { text: "Add to queue"; glyph: "queue"; onClicked: { win.send("enqueue",{track:win.menuSong}); songMenu.close() } }
            Option { text: "Add to playlist"; glyph: "plus"; onClicked: { songMenu.close(); pickList.open() } }
            Option { text: "Copy Apple Music link"; glyph: "link"; onClicked: { host.copyLink(win.menuSong.url); songMenu.close(); win.toast("Link copied") } }
            Option { text: "Open in Apple Music"; glyph: "music"; onClicked: { songMenu.close(); win.browse(win.menuSong.url) } }
            Option { text: "More by this artist"; glyph: "search"; onClicked: { songMenu.close(); searchBox.text=win.menuSong.artist; win.search(searchBox.text) } }
        }
    }
    Panel {
        id: pickList; anchors.centerIn: parent; modal: true; width: 360
        contentItem: Column {
            spacing: 6
            Option { glyph: "plus"; text: "Create playlist"; onClicked: { pickList.close(); win.editPlaylist(false); editor.withSong=true } }
            ListView {
                width: parent.width; height: Math.min(contentHeight,320); clip: true; model: win.db.playlists
                delegate: Option {
                    required property var modelData
                    text: modelData.name; glyph: "list"
                    onClicked: { win.send("addToPlaylist",{playlist:modelData.id,track:win.menuSong}); pickList.close() }
                }
            }
        }
    }
    Panel {
        id: editor; anchors.centerIn: parent; modal: true; width: 380; padding: 20
        property bool rename
        property bool withSong: false
        onClosed: withSong=false
        function save() {
            if (!nameInput.text.trim()) return
            win.send(rename?"renamePlaylist":"newPlaylist",{name:nameInput.text.trim(),playlist:win.listId,track:withSong?win.menuSong:null})
            close()
        }
        contentItem: Column {
            spacing: 16
            Txt { text: editor.rename?"Rename playlist":"New playlist"; px: 21; strong: true }
            Input { id: nameInput; width: parent.width; placeholderText: "Playlist name"; maximumLength: 100; onAccepted: editor.save() }
            Row {
                spacing: 8; anchors.right: parent.right
                Btn { text: "Cancel"; onClicked: editor.close() }
                Btn { text: "Save"; primary: true; onClicked: editor.save() }
            }
        }
    }
    Panel {
        id: question; anchors.centerIn: parent; modal: true; width: 390; padding: 22
        property string action
        property string label
        contentItem: Column {
            spacing: 20
            Txt { text: question.label; px: 17; strong: true; width: parent.width; wrapMode: Text.WordWrap }
            Row {
                anchors.right: parent.right
                Btn { text: "Cancel"; onClicked: question.close() }
                Btn { text: "Confirm"; primary: true
                    onClicked: { win.send(question.action,{playlist:win.listId}); if (question.action==="deletePlaylist") win.navigate("Discover"); question.close() } }
            }
        }
    }
    Panel {
        id: commands; anchors.centerIn: parent; modal: true; width: 508; padding: 14
        function choose(id) { close(); win.command(id) }
        contentItem: Column {
            spacing: 10
            Input {
                id: paletteInput; width: parent.width; placeholderText: "Find a command…"
                onTextChanged: commandList.currentIndex=0
                onAccepted: if (commandList.currentIndex>=0) commands.choose(commandList.model[commandList.currentIndex].id)
                Keys.onDownPressed: commandList.incrementCurrentIndex()
                Keys.onUpPressed: commandList.decrementCurrentIndex()
            }
            ListView {
                id: commandList; width: parent.width; height: 355; clip: true
                model: win.shortcuts.filter(s=>s.name.toLowerCase().includes(paletteInput.text.toLowerCase()))
                delegate: Option {
                    required property var modelData
                    text: modelData.name; active: ListView.isCurrentItem
                    onClicked: commands.choose(modelData.id)
                    Txt { anchors.right: parent.right; anchors.rightMargin: 16; anchors.verticalCenter: parent.verticalCenter
                        text: win.keyFor(parent.modelData.id); color: "#c7b9cc"; px: 13 }
                }
                Txt { visible: commandList.count===0; text: "No commands match"; anchors.centerIn: parent }
            }
        }
    }
}
