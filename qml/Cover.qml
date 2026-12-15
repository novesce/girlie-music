pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Effects
Rectangle {
    id: cover
    property string art
    property int resolution: width > 180 ? 500 : width > 70 ? 320 : 100
    color: "#382c45"; radius: width > 90 ? 12 : 7
    height: width
    Glyph { name: "music"; size: Math.min(32, parent.width/2); color: "#d497c9"; anchors.centerIn: parent; visible: image.status !== Image.Ready }
    Image {
        id: image; anchors.fill: parent
        source: cover.art ? cover.art.replace(/\/\d+x\d+bb\./,"/"+cover.resolution+"x"+cover.resolution+"bb.") : ""
        fillMode: Image.PreserveAspectCrop; asynchronous: true
        sourceSize: Qt.size(cover.resolution,cover.resolution)
        layer.enabled: GraphicsInfo.api !== GraphicsInfo.Software && status === Image.Ready
        layer.effect: MultiEffect {
            maskEnabled: true
            maskSource: mask
            maskThresholdMin: 0.5; maskSpreadAtMin: 1
        }
    }
    Rectangle { id: mask; anchors.fill: parent; radius: cover.radius; visible: false; layer.enabled: image.layer.enabled }
    Rectangle { anchors.fill: parent; color: "transparent"; border.color: "#16ffffff"; radius: cover.radius }
}
