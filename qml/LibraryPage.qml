// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

ColumnLayout {
    id: library
    required property var app
    readonly property bool filtering: filter.activeFocus
    readonly property string query: filter.text.trim().toLowerCase()
    readonly property var songs: app.signedIn ? app.cloudSongs : []
    readonly property var rows: query ? songs.filter(t =>
        [t.title, t.artist, t.album].some(field => (field || "").toLowerCase().includes(query))) : songs
    readonly property var playable: rows.filter(t => !!t.id)
    spacing: 14

    function play(index) {
        if (index < 0 || index >= playable.length) return
        // Keep each snapshot within the desktop player's 1,000-track limit.
        const start = Math.max(0, Math.min(index, playable.length - 1000))
        app.playFrom(playable.slice(start, start + 1000), index - start)
    }

    RowLayout {
        Layout.fillWidth: true
        spacing: 10
        Column {
            Layout.fillWidth: true
            spacing: 3
            Txt { text: "Apple Music"; color: library.app.accent; strong: true; caps: true; px: 11 }
            Txt { text: "Your library"; font.weight: Font.Bold; px: 29 }
        }
        Btn {
            visible: library.app.signedIn
            glyph: "user"; text: "Account"
            onClicked: library.app.openAccount()
        }
        Btn {
            visible: library.app.signedIn
            glyph: "reload"; hint: "Refresh library"; enabled: !library.app.cloudLoading
            onClicked: library.app.fetchLibrary(false)
        }
        Btn {
            visible: library.songs.length > 0; enabled: library.playable.length > 0
            glyph: "play"; solid: true; primary: true
            text: library.query ? "Play results" : "Play all"
            onClicked: library.play(0)
        }
    }

    RowLayout {
        visible: library.songs.length > 0
        Layout.fillWidth: true
        spacing: 14
        TextField {
            id: filter
            Layout.fillWidth: true; Layout.maximumWidth: 380
            implicitHeight: 40; leftPadding: 39; rightPadding: 40
            color: "#faf7fc"; placeholderTextColor: "#b6a9bf"; font.pixelSize: 14
            placeholderText: "Filter loaded songs"; maximumLength: 150
            background: Rectangle {
                color: "#211d29"; radius: 12
                border.color: filter.activeFocus ? library.app.accent : "#302938"
            }
            Glyph { x: 13; anchors.verticalCenter: parent.verticalCenter; name: "search"; size: 17; color: "#bbb1c6" }
            Btn {
                visible: !!filter.text; anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter
                glyph: "close"; hint: "Clear filter"; onClicked: filter.clear()
            }
            Keys.onEscapePressed: { clear(); list.forceActiveFocus() }
            onAccepted: if (library.playable.length) { list.forceActiveFocus(); library.play(0) }
        }
        Item { Layout.fillWidth: true }
        Txt {
            color: "#b8aec3"; px: 13
            text: (library.query ? library.rows.length + " of " : "") + library.songs.length +
                  (library.songs.length === 1 ? " song" : " songs") + (library.app.cloudMore ? " loaded" : "")
        }
    }

    ListView {
        id: list
        Layout.fillWidth: true; Layout.fillHeight: true
        clip: true; spacing: 3; reuseItems: true
        boundsBehavior: Flickable.StopAtBounds
        ScrollBar.vertical: ScrollBar {}
        model: library.rows
        delegate: AbstractButton {
            id: row
            required property var modelData
            required property int index
            readonly property bool current: enabled && modelData.id === library.app.current.id
            width: list.width - 10; height: library.app.prefs.compact ? 49 : 64
            enabled: !!modelData.id; hoverEnabled: true; opacity: enabled ? 1 : 0.65
            Accessible.name: modelData.title + " · " + modelData.artist
            HoverHandler { cursorShape: Qt.PointingHandCursor }
            background: Rectangle {
                radius: 12; color: row.hovered ? "#282330" : row.current ? "#31202e" : "transparent"
                border.width: row.visualFocus ? 1 : 0; border.color: library.app.accent
            }
            onClicked: library.play(library.playable.indexOf(library.rows[index]))
            RowLayout {
                anchors.fill: parent; anchors.margins: 9; spacing: 14
                Txt {
                    Layout.preferredWidth: 30; horizontalAlignment: Text.AlignHCenter
                    text: row.current && library.app.playing ? "▮▮" : String(row.index + 1).padStart(2, "0")
                    color: row.current ? library.app.accent : "#94899e"; px: 13
                }
                Cover { Layout.preferredWidth: row.height - 18; Layout.preferredHeight: Layout.preferredWidth; art: row.modelData.artwork || "" }
                Column {
                    Layout.fillWidth: true; spacing: 2
                    Txt { width: parent.width; text: row.modelData.title; strong: true; color: row.current ? library.app.accent : "#f6f3fa"; px: 15 }
                    Txt { width: parent.width; text: row.modelData.artist; color: "#aea5b9"; px: 13 }
                }
                Txt { Layout.preferredWidth: row.width * 0.24; text: row.modelData.album || ""; color: "#aea5b9" }
                Txt {
                    text: !row.enabled ? "Unavailable" : row.modelData.duration ? library.app.time(row.modelData.duration) : ""
                    color: "#b7afc0"; px: 13
                }
                Btn { glyph: "more"; hint: "Song options"; onClicked: library.app.options(row.modelData, this) }
            }
        }

        Column {
            parent: list
            visible: !list.count
            anchors.centerIn: parent; width: Math.min(430, parent.width - 40); spacing: 14
            readonly property bool busy: library.app.cloudLoading || library.app.signingIn
            readonly property bool guest: !library.app.signedIn
            Glyph {
                anchors.horizontalCenter: parent.horizontalCenter; size: 44; color: library.app.accent
                name: library.query ? "search" : "music"
            }
            Txt {
                width: parent.width; strong: true; px: 22; horizontalAlignment: Text.AlignHCenter
                text: library.app.signingIn ? "Signing in…" : library.app.cloudLoading ? "Loading songs…" :
                      parent.guest ? "Connect Apple Music" : library.app.cloudError ? "Couldn’t load songs" :
                      library.query ? "No matching songs" : "No songs yet"
            }
            Txt {
                visible: !!text; width: parent.width; color: "#b8aec3"; wrapMode: Text.WordWrap
                horizontalAlignment: Text.AlignHCenter
                text: parent.busy ? "" : library.app.cloudError || (parent.guest ?
                      "Sign in to see your Apple Music songs here and play them in Girlie Music." :
                      library.query ? "Try a different title, artist or album." : "Songs you add to Apple Music will appear here.")
            }
            Btn {
                anchors.horizontalCenter: parent.horizontalCenter
                visible: !parent.busy; primary: true
                text: parent.guest ? "Sign in" : library.app.cloudError ? "Try again" : library.query ? "Clear filter" : "Discover music"
                onClicked: {
                    if (parent.guest) library.app.signIn()
                    else if (library.app.cloudError) library.app.fetchLibrary(false)
                    else if (library.query) filter.clear()
                    else library.app.navigate("Discover")
                }
            }
        }
    }
    RowLayout {
        visible: library.songs.length > 0 && (library.app.cloudMore || library.app.cloudLoading || !!library.app.cloudError)
        Layout.fillWidth: true; Layout.bottomMargin: 10
        Txt {
            Layout.fillWidth: true; color: "#d9b5cc"; wrapMode: Text.WordWrap
            text: library.app.cloudLoading ? "Loading songs…" : library.app.cloudError
        }
        Btn {
            visible: !library.app.cloudLoading
            glyph: "down"; text: library.app.cloudError ? "Try again" : "Load more songs"; active: true
            onClicked: library.app.fetchLibrary(library.app.cloudMore)
        }
    }
}
