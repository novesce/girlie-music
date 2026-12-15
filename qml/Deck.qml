pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Layouts
Rectangle {
    id: deck
    required property var app
    signal timerMenu(var button)
    color: "#1e1a25"
    readonly property bool narrow: app.mini || width<1080
    Rectangle { height: 1; width: parent.width; color: "#372e41" }
    RowLayout {
        anchors.fill: parent; anchors.leftMargin: deck.app.mini ? 14 : 24; anchors.rightMargin: anchors.leftMargin
        spacing: deck.app.mini?4:14
        RowLayout {
            Layout.preferredWidth: deck.app.mini?165:deck.width*.27
            spacing: 13
            Cover {
                Layout.preferredWidth: deck.app.mini?42:60; Layout.preferredHeight: Layout.preferredWidth
                art: deck.app.current.artwork || ""
                MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor
                    onClicked: deck.app.navigate(deck.app.offline?"Downloads":deck.app.local?"Local Atmos":"Apple Music") }
            }
            Column {
                Layout.fillWidth: true; spacing: 3
                Txt { width: parent.width; strong: true; px: 15; text: deck.app.current.title || (deck.app.rendering?"Rendering…":"Nothing playing") }
                Txt { width: parent.width; color: "#b8aec3"; px: 13; text: deck.app.current.artist || "Girlie Music" }
                Txt { visible: !!text; width: parent.width; color: deck.app.accent; px: 11; strong: true
                    text: deck.app.offline ? "FLAC  ·  Offline" : deck.app.local ? "Binaural  ·  "+String(deck.app.localInfo.backend||"").toUpperCase()
                          : deck.app.apple?.preview && deck.app.current.title ? "Apple Music preview" :
                            deck.app.apple?.protectedAudio && deck.app.playing ? "Apple Music" :
                            deck.app.apple?.loading ? "Loading Apple Music…" : "" }
            }
            Btn { visible: !deck.app.mini && !!deck.app.current.id; glyph: "heart"; solid: deck.app.liked(deck.app.current)
                tint: solid ? deck.app.accent : "#c5b8ce"; hint: "Favorite"; onClicked: deck.app.command("heart") }
        }
        ColumnLayout {
            spacing: 6; Layout.fillWidth: true
            Row {
                Layout.alignment: Qt.AlignHCenter; spacing: deck.app.mini?1:10
                Btn { visible: !deck.app.mini; glyph: "shuffle"; hint: "Shuffle"; active: deck.app.shuffle; onClicked: deck.app.command("shuffle"); anchors.verticalCenter: parent.verticalCenter }
                Btn { glyph: "previous"; hint: "Previous"; solid: true; iconSize: 21; anchors.verticalCenter: parent.verticalCenter; onClicked: deck.app.advance(true) }
                Btn { glyph: deck.app.playing?"pause":"play"; hint: deck.app.playing?"Pause":"Play"; primary: true; iconSize: 20; height: 46; solid: true
                    enabled: !deck.app.rendering; onClicked: deck.app.toggle() }
                Btn { glyph: "next"; hint: "Next"; solid: true; iconSize: 21; anchors.verticalCenter: parent.verticalCenter; onClicked: deck.app.advance() }
                Btn { visible: !deck.app.mini; glyph: "repeat"; hint: ["Repeat off","Repeat list","Repeat song"][deck.app.repeatMode]
                    active: deck.app.repeatMode>0; onClicked: deck.app.command("repeat"); anchors.verticalCenter: parent.verticalCenter
                    Txt { visible: deck.app.repeatMode===2; text:"1"; color: deck.app.accent; px: 10; anchors.centerIn: parent }
                }
            }
            RowLayout {
                spacing: 11
                Txt { text: deck.app.time(deck.app.position); px: 12; color: "#c1b6cf" }
                Level {
                    id: seek; Layout.fillWidth: true; Layout.minimumWidth: 76; Accessible.name: "Playback position"
                    enabled: deck.app.duration>0; to: Math.max(1,deck.app.duration)
                    Binding { target: seek; property: "value"; value: deck.app.position; when: !seek.pressed; restoreMode: Binding.RestoreNone }
                    onMoved: if (!pressed) deck.app.seek(value)
                    onPressedChanged: if (!pressed) deck.app.seek(value)
                }
                Txt { text: deck.app.time(deck.app.duration); px: 12; color: "#c1b6cf" }
            }
        }
        RowLayout {
            spacing: 2; Layout.preferredWidth: deck.app.mini?86:deck.width*.27
            Item { Layout.fillWidth: true }
            Btn { visible: !deck.app.mini; glyph: "timer"; hint: deck.app.sleepMinutes ? deck.app.sleepMinutes+" min left" : "Sleep timer"
                active: deck.app.sleepMinutes>0; onClicked: deck.timerMenu(this) }
            Btn { visible: !deck.app.mini; glyph: "queue"; hint: "Queue · "+deck.app.db.queue.length; active: deck.app.page==="Queue"; onClicked: deck.app.navigate("Queue") }
            Btn { glyph: deck.app.volume>0?"volume":"muted"; hint: "Mute"; onClicked: deck.app.command("mute") }
            Level { visible: !deck.app.mini; Accessible.name: "Volume"; Layout.preferredWidth: deck.narrow?62:92; value: deck.app.volume; onMoved: deck.app.volume=value }
            Btn { glyph: "mini"; hint: deck.app.mini?"Full player":"Mini player"; onClicked: deck.app.toggleMini() }
        }
    }
}
