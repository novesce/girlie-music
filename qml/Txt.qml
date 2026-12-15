import QtQuick
Text {
    property int px: 14
    property bool strong: false
    property bool caps: false
    color: "#f8f4fb"
    font.family: "Adwaita Sans"
    font.pixelSize: px
    font.weight: strong ? Font.DemiBold : Font.Normal
    font.letterSpacing: caps ? 1.7 : px >= 24 ? -0.7 : 0
    font.capitalization: caps ? Font.AllUppercase : Font.MixedCase
    textFormat: Text.PlainText
    elide: Text.ElideRight
    verticalAlignment: Text.AlignVCenter
}
