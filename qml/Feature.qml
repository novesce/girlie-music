pragma ComponentBehavior: Bound
import QtQuick
Rectangle {
    id: feature
    required property var app
    property int rank: 0
    property var song: app.charts[rank] || ({})
    radius: 24
    height: Math.max(250, Math.min(320, width*0.29))
    gradient: Gradient {
        orientation: Gradient.Horizontal
        GradientStop { position: 0; color: "#45203e" }
        GradientStop { position: 0.56; color: "#824263" }
        GradientStop { position: 1; color: "#a976aa" }
    }
    Item {
        id: record
        width: feature.height*0.78; height: width
        anchors { right: parent.right; rightMargin: feature.width*0.066; verticalCenter: parent.verticalCenter }
        Rectangle { y: 6; width: parent.width; height: width; radius: width/2; color: "#32081324" }
        Image { anchors.fill: parent; source: "../assets/vinyl.svg"; sourceSize.width: 540 }
        Item {
            width: parent.width; height: width; rotation: -8; x: -width*0.45
            Repeater {
                model: 5
                Rectangle {
                    required property int index
                    x: -index*2; y: 5-index; width: record.width+4*index; height: width
                    radius: 12+index*2; color: "#120d0611"
                }
            }
            Cover { width: parent.width; art: feature.song.artwork || "" }
        }
        Glyph { name: "sparkle"; size: 29; color: "#ffdda8"; x: -width-parent.width*0.58; y: -6; solid: true }
        Glyph { name: "sparkle"; size: 20; color: "#ffe3eb"; x: parent.width+5; y: 21; solid: true }
    }
    Column {
        id: details
        x: Math.round(feature.width*0.04); width: record.x-record.width*0.52-x-30
        anchors.verticalCenter: parent.verticalCenter; anchors.verticalCenterOffset: -8
        spacing: 6
        Row {
            spacing: 9
            Glyph { name: "chart"; size: 15; color: "#ffc1de"; anchors.verticalCenter: parent.verticalCenter }
            Txt { text: feature.app.marketName+"   /   #"+String(feature.rank+1).padStart(2,"0"); px: 11; strong: true; caps: true; color: "#ffd2e7" }
        }
        Txt {
            text: feature.song.title || "Top songs"
            width: parent.width; px: Math.min(48, Math.round(feature.width*.048))
            font.weight: Font.Bold; fontSizeMode: Text.HorizontalFit; minimumPixelSize: 22
        }
        Txt { text: feature.song.artist || ""; width: parent.width; px: 18; color: "#f0dce9" }
        Item { width: 1; height: 9 }
        Row {
            spacing: 10
            Btn {
                text: feature.app.current.id === feature.song.id && feature.app.playing ? "Pause" : "Play now"
                glyph: text === "Pause" ? "pause" : "play"; solid: true; primary: true; height: 42; width: 126
                onClicked: feature.app.playFrom(feature.app.charts, feature.rank)
            }
            Btn {
                height: 42; glyph: "heart"; hint: "Favorite"; solid: feature.app.liked(feature.song)
                tint: solid ? feature.app.accent : "#fff6fc"; base: "#22ffffff"
                onClicked: feature.app.send("star",{track: feature.song})
            }
            Btn { height: 42; glyph: "more"; base: "#22ffffff"; hint: "Song options"; onClicked: feature.app.options(feature.song, this) }
        }
    }
    Row {
        x: details.x; y: parent.height-25; spacing: 7
        Repeater {
            model: Math.min(5,feature.app.charts.length)
            Rectangle {
                required property int index
                height: 6; width: index === feature.rank ? 19 : 6
                color: index === feature.rank ? "#ffd3e8" : "#70ffffff"; radius: 3
                MouseArea { anchors.fill: parent; anchors.margins: -3; cursorShape: Qt.PointingHandCursor; onClicked: feature.rank = parent.index }
            }
        }
    }
    Row {
        anchors { right: parent.right; bottom: parent.bottom; margins: 16 }
        spacing: 6
        Btn { glyph: "left"; hint: "Previous feature"; height: 32; base: "#950f0916"; onClicked: feature.rank=(feature.rank+4)%5 }
        Btn { glyph: "right"; hint: "Next feature"; height: 32; base: "#950f0916"; onClicked: feature.rank=(feature.rank+1)%5 }
    }
}
