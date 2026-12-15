import QtQuick
import QtQuick.Controls
AbstractButton {
    id: b
    property string glyph
    property string hint
    property bool solid: false
    property bool primary: false
    property bool active: false
    property bool alignLeft: false
    property int iconSize: 18
    property int labelSize: 14
    property int round: height/2
    property color tint: primary ? "#30162d" : active ? (Window.window?.accent || "#ffacd3") : "#eee8f4"
    property color base: primary ? (Window.window?.accent || "#ffadd3") : active ? "#3b2538" : "transparent"
    implicitHeight: 38
    implicitWidth: text ? content.implicitWidth + 32 : height
    hoverEnabled: true
    opacity: enabled ? 1 : 0.4
    Accessible.name: hint || text
    ToolTip.visible: hovered && hint && !pressed
    ToolTip.text: hint
    ToolTip.delay: 600
    HoverHandler { cursorShape: Qt.PointingHandCursor }
    background: Rectangle {
        radius: b.round
        color: b.down ? Qt.darker(b.base,1.12) : b.hovered ? Qt.tint(b.base,"#18ffffff") : b.base
        border.color: "#ffb7d7"; border.width: b.visualFocus ? 2 : 0
    }
    contentItem: Item {
        Row {
            id: content
            x: b.alignLeft ? 14 : Math.round((parent.width-width)/2)
            anchors.verticalCenter: parent.verticalCenter
            spacing: b.alignLeft ? 13 : 9
            Glyph { visible: !!b.glyph; name: b.glyph; size: b.iconSize; color: b.tint; solid: b.solid; anchors.verticalCenter: parent.verticalCenter }
            Txt {
                visible: !!b.text; text: b.text; strong: true; px: b.labelSize; color: b.tint
                width: b.alignLeft ? Math.max(0,b.width-32-(b.glyph?b.iconSize+13:0)) : implicitWidth
                anchors.verticalCenter: parent.verticalCenter
            }
        }
    }
}
