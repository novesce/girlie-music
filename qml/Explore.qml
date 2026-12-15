pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

ListView {
    id: view
    required property var app
    property bool home: app.page === "Discover"
    readonly property int columns: width >= 870 ? 5 : 4
    property bool queue: app.page === "Queue"
    property bool playlist: app.page === "Playlist"
    property int sortMode: 0
    property bool sortable: ["Search","History","Favorites","Playlist"].includes(app.page)
    readonly property var songs: {
        const rows=app.songs
        if (!sortable || !sortMode) return rows
        if (sortMode===3) return rows.slice().sort((a,b)=>(b.plays||0)-(a.plays||0))
        const prop=sortMode===1?"title":"artist"
        return rows.slice().sort((a,b)=>(a[prop]||"").localeCompare(b[prop]||""))
    }
    clip: true; spacing: 3; reuseItems: true
    boundsBehavior: Flickable.StopAtBounds
    ScrollBar.vertical: ScrollBar {}
    model: home ? songs.slice(view.columns+1,16) : songs
    function jumpToTop() {
        forceLayout()
        positionViewAtBeginning()
    }
    onModelChanged: Qt.callLater(jumpToTop)
    Connections {
        target: view.app
        function onPageChanged() { view.sortMode=0; Qt.callLater(view.jumpToTop) }
        function onChartsChanged() { if (view.home) Qt.callLater(view.jumpToTop) }
    }
    header: Column {
        width: view.width
        spacing: 16
        Feature { visible: view.home && view.app.prefs.showHero && view.app.charts.length > 0; width: parent.width; app: view.app }
        RowLayout {
            width: parent.width; height: 44
            Txt {
                text: view.home ? "In heavy rotation" : view.playlist ? view.app.playlist.name || "Playlist" :
                    view.app.page === "Search" ? "Results for “"+view.app.query+"”" : view.app.page
                Layout.fillWidth: true; font.weight: Font.Bold; px: view.home ? 23 : 29
            }
            Btn { visible: view.home; text: "See top 50"; glyph: "chart"; tint: view.app.accent; onClicked: view.app.navigate("Top 50") }
            Btn { visible: view.app.page === "Top 50"; glyph: "reload"; hint: "Refresh chart"; onClicked: view.app.fetch(true) }
            Btn {
                visible: view.sortable && view.count>1
                text: ["Original","Title","Artist","Plays"][view.sortMode]
                glyph: "down"; hint: "Change sorting order"
                onClicked: view.sortMode=(view.sortMode+1)%(view.app.page==="History"?4:3)
            }
            Btn { visible: view.playlist; text: "Rename"; onClicked: view.app.editPlaylist(true) }
            Btn { visible: view.playlist; text: "Delete"; onClicked: view.app.confirm("deletePlaylist","Delete this playlist?") }
            Btn { visible: view.app.page==="History" && view.count>0; text: "Clear history"; onClicked: view.app.confirm("clearHistory","Clear listening history and stats?") }
            Btn { visible: view.queue && view.count>0; text: "Clear queue"; onClicked: view.app.confirm("clearQueue","Clear the queue?") }
            Btn {
                visible: !view.home && view.count>0; primary: true; text: view.queue ? "Play next" : "Play all"; glyph: "play"; solid: true
                onClicked: view.queue ? view.app.advance() : view.app.playFrom(view.songs,0)
            }
        }
        Txt {
            visible: view.app.page==="History" && view.count>0
            property var stats: view.app.db.stats
            width: parent.width; color: "#e0b4d0"
            text: (stats.plays||0)+" plays     •     "+(stats.uniqueTracks||0)+" songs     •     Top artist    "+(stats.topArtist||"")
        }
        Row {
            id: covers
            width: parent.width; spacing: 18
            visible: view.home && view.songs.length>1

            Repeater {
                model: covers.visible ? view.songs.slice(1,view.columns+1) : []
                Item {
                    id: card
                    required property int index
                    required property var modelData
                    width: (covers.width - (view.columns-1)*covers.spacing) / view.columns
                    height: width+59
                    Cover { width: card.width; art: card.modelData.artwork || "" }
                    Txt { y: card.width+10; text: card.modelData.title; strong: true; width: parent.width; px: 15 }
                    Txt { y: card.width+32; text: card.modelData.artist; color: "#aca4b8"; width: parent.width; px: 13 }
                    MouseArea {
                        id: area; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                        acceptedButtons: Qt.LeftButton | Qt.RightButton
                        onClicked: e => e.button === Qt.RightButton ? view.app.options(card.modelData,this) : view.app.playFrom(view.songs,card.index+1)
                    }
                    Btn { y: card.width-52; x: card.width-52; visible: area.containsMouse || hovered; primary: true; glyph: "play"; solid: true
                        onClicked: view.app.playFrom(view.songs,card.index+1) }
                }
            }
        }
        Txt { visible: view.home && view.count>0; text: "More to explore"; px: 23; font.weight: Font.Bold }
        Column {
            visible: !view.count
            width: parent.width
            spacing: 14
            Item { width: 1; height: 70 }
            Glyph { anchors.horizontalCenter: parent.horizontalCenter; size: 42; name: view.app.busy ? "sound" : "music"; color: view.app.accent }
            Txt {
                width: parent.width; horizontalAlignment: Text.AlignHCenter; px: 16; color: "#c6bfce"
                text: view.app.emptyMessage
            }
            Btn {
                anchors.horizontalCenter: parent.horizontalCenter
                visible: !view.app.busy; text: view.app.catalogPage ? "Try again" : "Discover music"
                onClicked: view.app.catalogPage ? view.app.fetch(true) : view.app.navigate("Discover")
            }
        }
        Item { height: 1; width: 1 }
    }
    delegate: Rectangle {
        id: row
        required property int index
        required property var modelData
        readonly property bool current: modelData.id === view.app.current.id
        height: view.app.prefs.compact ? 49 : 64; width: view.width; radius: 12; color: hover.hovered ? "#282330" : current ? "#31202e" : "transparent"
        HoverHandler { id: hover; cursorShape: Qt.PointingHandCursor }
        MouseArea {
            anchors.fill: parent
            acceptedButtons: Qt.LeftButton | Qt.RightButton
            onClicked: e => {
                if (e.button===Qt.RightButton) view.app.options(row.modelData,this)
                else if (view.queue) view.app.playQueued(row.index)
                else view.app.playFrom(view.songs,row.index+(view.home?view.columns+1:0))
            }
        }
        RowLayout {
            anchors.fill: parent; anchors.margins: 9; spacing: 14
            Txt { text: row.current && view.app.playing ? "▮▮" : String(row.index+(view.home?view.columns+2:1)).padStart(2,"0"); px: 13
                color: row.current ? view.app.accent : "#94899e"; Layout.preferredWidth: 24; horizontalAlignment: Text.AlignHCenter }
            Cover { Layout.preferredWidth: row.height-18; Layout.preferredHeight: row.height-18; art: row.modelData.artwork || "" }
            Column {
                Layout.fillWidth: true; spacing: 2
                Txt { text: row.modelData.title; strong: true; color: row.current ? view.app.accent : "#f6f3fa"; width: parent.width; px: 15 }
                Txt { text: row.modelData.artist; color: "#aea5b9"; width: parent.width; px: 13 }
            }
            Txt { visible: !view.queue; text: row.modelData.plays ? row.modelData.plays+" plays" : row.modelData.album || ""
                  color: "#aea5b9"; Layout.preferredWidth: row.width*0.24 }
            Txt { text: row.modelData.duration ? view.app.time(row.modelData.duration) : ""; color: "#b7afc0"; px: 13 }
            Btn { visible: view.queue; glyph: "up"; enabled: row.index>0; hint: "Move up"; onClicked: view.app.send("moveQueued",{position:row.index,to:row.index-1}) }
            Btn { visible: view.queue; glyph: "down"; enabled: row.index<view.count-1; hint: "Move down"; onClicked: view.app.send("moveQueued",{position:row.index,to:row.index+1}) }
            Btn { visible: view.queue || view.playlist; glyph: "close"; hint: "Remove"; onClicked: view.app.send(view.queue?"removeQueued":"removeFromPlaylist",{position:row.index,playlist:view.app.listId,track:row.modelData}) }
            Btn { glyph: "heart"; hint: "Favorite"; solid: view.app.liked(row.modelData); tint: solid ? view.app.accent : "#b4a8c0"
                onClicked: view.app.send("star",{track:row.modelData}) }
            Btn { glyph: "more"; hint: "Song options"; onClicked: view.app.options(row.modelData,this) }
        }
    }
    footer: Item { width: 1; height: 24 }
}
