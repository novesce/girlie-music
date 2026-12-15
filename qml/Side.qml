// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls

Rectangle {
    id: rail
    required property var app
    readonly property bool compact: height < 680
    implicitWidth: 218
    width: implicitWidth
    color: "#18151f"

    Row {
        x: 22
        y: rail.compact ? 16 : 23
        spacing: 10
        Image {
            source: "../assets/girlie-music.svg"
            sourceSize: Qt.size(70, 70)
            width: 35
            height: 35
            smooth: true
        }
        Txt {
            anchors.verticalCenter: parent.verticalCenter
            text: "Girlie Music"
            px: 21
            font.weight: Font.Bold
            font.letterSpacing: -0.5
        }
    }

    component Nav: Btn {
        property string destination: text
        width: rail.width - 28
        height: rail.compact ? 36 : 41
        round: 11
        alignLeft: true
        iconSize: 19
        active: rail.app.page === destination
        tint: active ? rail.app.accent : "#ddd7e5"
        onClicked: rail.app.navigate(destination)
    }

    component Heading: Txt {
        x: 14
        caps: true
        strong: true
        px: 11
        color: "#a299b1"
        anchors.verticalCenter: parent.verticalCenter
    }

    Column {
        id: navigation
        x: 14
        y: rail.compact ? 68 : 82
        width: rail.width - 28
        spacing: 2
        Nav { text: "Discover"; glyph: "compass" }
        Nav { text: "Top 50"; glyph: "chart" }
        Nav { text: "Apple Library"; destination: "Apple Music"; glyph: "music" }
        Nav { text: "Radio"; glyph: "radio" }

        Item { width: 1; height: rail.compact ? 6 : 15 }
        Item {
            width: parent.width
            height: 30
            Heading { text: "Library" }
        }
        Nav { text: "Favorites"; glyph: "heart"; solid: active }
        Nav { text: "History"; glyph: "history" }
        Nav { text: "Downloads"; glyph: "download" }
        Nav { text: "Local Atmos"; glyph: "open" }

        Item { width: 1; height: rail.compact ? 6 : 15 }
        Item {
            width: parent.width
            height: 32
            Heading { text: "Playlists" }
            Btn {
                anchors.right: parent.right
                anchors.rightMargin: 4
                height: 32
                width: 32
                glyph: "plus"
                tint: "#ffacd3"
                hint: "New playlist"
                onClicked: rail.app.editPlaylist(false)
            }
        }
    }

    ListView {
        id: playlists
        anchors {
            left: navigation.left
            right: navigation.right
            top: navigation.bottom
            topMargin: 3
            bottom: audio.top
            bottomMargin: 12
        }
        clip: true
        spacing: 2
        boundsBehavior: Flickable.StopAtBounds
        model: rail.app.db.playlists
        ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
        delegate: Btn {
            required property var modelData
            width: playlists.width
            height: 36
            alignLeft: true
            round: 10
            glyph: "list"
            labelSize: 13
            text: modelData.name
            active: rail.app.page === "Playlist" && rail.app.listId === modelData.id
            tint: active ? rail.app.accent : "#c9c0d3"
            onClicked: {
                rail.app.listId = modelData.id
                rail.app.navigate("Playlist")
            }
        }
        Txt {
            visible: playlists.count === 0
            x: 14
            y: 9
            text: "No playlists yet"
            px: 13
            color: "#a299b1"
        }
    }

    AbstractButton {
        id: audio
        anchors {
            left: navigation.left
            right: navigation.right
            bottom: parent.bottom
            bottomMargin: 14
        }
        height: 64
        padding: 0
        hoverEnabled: true
        Accessible.name: "NAP audio settings, " + preset.text
        HoverHandler { cursorShape: Qt.PointingHandCursor }
        onClicked: rail.app.navigate("Audio")
        background: Rectangle {
            radius: 13
            color: audio.down || rail.app.page === "Audio" ? "#3b2538" :
                   audio.hovered ? "#322939" : "#25202e"
            border.width: audio.visualFocus ? 2 : 1
            border.color: audio.visualFocus ? "#ffb7d7" : "#3a3245"
        }
        contentItem: Item {
            Glyph {
                x: 13
                anchors.verticalCenter: parent.verticalCenter
                name: "sound"
                color: "#ffacd3"
                size: 21
            }
            Column {
                x: 46
                width: parent.width - 55
                anchors.verticalCenter: parent.verticalCenter
                spacing: 3
                Row {
                    spacing: 7
                    Txt { text: "NAP"; strong: true }
                    Rectangle {
                        anchors.verticalCenter: parent.verticalCenter
                        width: 7
                        height: 7
                        radius: 4
                        color: rail.app.nap.processing ? "#82e2b9" : "#8b8197"
                    }
                }
                Txt {
                    id: preset
                    width: parent.width
                    px: 12
                    color: "#c6bbd2"
                    text: rail.app.nap.routed ? rail.app.human(rail.app.nap.preset) : "Audio settings"
                }
            }
        }
    }
}
