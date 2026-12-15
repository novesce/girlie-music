import QtQuick
import QtQuick.Controls
Slider {
    id: s
    implicitHeight: 22
    leftPadding: 0; rightPadding: 0
    hoverEnabled: true
    background: Rectangle {
        y: (s.height-height)/2; height: 5; radius: 3
        width: s.width; color: "#443c4c"
        Rectangle { height: parent.height; radius: 3; width: s.visualPosition*parent.width; color: Window.window?.accent || "#ffafd5" }
    }
    handle: Rectangle {
        x: s.visualPosition*(s.width-width); y: (s.height-height)/2; radius: width/2
        width: 12; height: 12; color: "white"; visible: s.hovered || s.pressed || s.visualFocus
    }
}
