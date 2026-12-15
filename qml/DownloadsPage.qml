// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls
import QtQuick.Dialogs
import QtQuick.Layouts

ColumnLayout {
    id: page
    required property var app
    readonly property bool typing: link.activeFocus || filter.activeFocus || picker.visible
    readonly property string query: filter.text.trim().toLowerCase()
    readonly property var rows: query ? app.downloads.filter(t => t.title.toLowerCase().includes(query)) : app.downloads
    readonly property string error: validation || app.downloadError
    property string validation: ""
    spacing: 16

    function save(source, picked) {
        if (app.downloading) return
        if (!picked && !/^https:\/\//i.test(source)) {
            validation = "Paste a direct HTTPS link or choose a file from your computer."
            return
        }
        validation = ""
        if (app.startDownload(source)) {
            link.clear()
            filter.clear()
            list.forceActiveFocus()
        }
    }

    function fileSize(bytes) {
        if (bytes < 1024 * 1024) return Math.ceil(bytes / 1024) + " KB"
        return (bytes / (1024 * 1024)).toFixed(1) + " MB"
    }

    FileDialog {
        id: picker
        title: "Choose an audio file to save as FLAC"
        nameFilters: ["Audio files (*.flac *.wav *.aif *.aiff *.m4a *.alac *.mp3 *.aac *.ogg *.oga *.opus)", "All files (*)"]
        onAccepted: page.save(String(selectedFile), true)
    }

    RowLayout {
        Layout.fillWidth: true
        spacing: 10
        Column {
            Layout.fillWidth: true
            spacing: 3
            Txt { text: "Offline"; color: page.app.accent; strong: true; caps: true; px: 11 }
            Txt { text: "Downloads"; font.weight: Font.Bold; px: 29 }
        }
        Btn { glyph: "reload"; hint: "Refresh downloads"; onClicked: page.app.refreshDownloads() }
        Btn { glyph: "open"; text: "Open folder"; base: "#282230"; onClicked: page.app.openDownloads() }
    }

    Rectangle {
        Layout.fillWidth: true
        implicitHeight: form.implicitHeight + 36
        radius: 18
        border.color: "#493548"
        gradient: Gradient {
            orientation: Gradient.Horizontal
            GradientStop { position: 0; color: "#332032" }
            GradientStop { position: 1; color: "#241d31" }
        }
        ColumnLayout {
            id: form
            anchors.fill: parent; anchors.margins: 18
            spacing: 11
            RowLayout {
                Layout.fillWidth: true
                spacing: 10
                Glyph {
                    Layout.preferredWidth: 21; Layout.preferredHeight: 21
                    name: "download"; size: 21; color: page.app.accent
                }
                Txt {
                    Layout.fillWidth: true; strong: true; px: 18
                    text: page.app.downloading ? page.app.downloadStage : "Add music"
                }
                Txt {
                    visible: page.app.downloading && page.app.downloadProgress >= 0
                    text: Math.round(page.app.downloadProgress * 100) + "%"
                    strong: true; color: page.app.accent
                }
                Btn {
                    implicitHeight: 34
                    text: page.app.downloading ? "Cancel" : "Choose file"
                    glyph: page.app.downloading ? "close" : "open"
                    base: "#14ffffff"; labelSize: 13; iconSize: 16
                    hint: page.app.downloading ? "Cancel download" : "Save a local audio file as FLAC"
                    onClicked: page.app.downloading ? page.app.cancelDownload() : picker.open()
                }
            }
            RowLayout {
                visible: !page.app.downloading
                Layout.fillWidth: true
                spacing: 12
                TextField {
                    id: link
                    Layout.fillWidth: true
                    implicitHeight: 44; leftPadding: 41; rightPadding: 40
                    color: "#faf7fc"; placeholderTextColor: "#b6a9bf"; font.pixelSize: 14
                    placeholderText: "Paste a direct HTTPS audio link"
                    Accessible.name: "Direct HTTPS audio link"
                    inputMethodHints: Qt.ImhUrlCharactersOnly | Qt.ImhNoPredictiveText
                    background: Rectangle {
                        color: "#18141f"; radius: 12
                        border.color: link.activeFocus ? page.app.accent : "#47384d"
                    }
                    Glyph { x: 13; anchors.verticalCenter: parent.verticalCenter; name: "link"; size: 18; color: "#c5aecb" }
                    Btn {
                        visible: !!link.text; anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter
                        glyph: "close"; hint: "Clear link"; onClicked: link.clear()
                    }
                    onTextChanged: page.validation = ""
                    onAccepted: page.save(text.trim(), false)
                    Keys.onEscapePressed: { clear(); list.forceActiveFocus() }
                }
                Btn {
                    text: "Save FLAC"; primary: true; implicitHeight: 44
                    enabled: !!link.text.trim(); onClicked: page.save(link.text.trim(), false)
                }
            }
            ProgressBar {
                id: progress
                visible: page.app.downloading
                Layout.fillWidth: true; Layout.preferredHeight: 8
                indeterminate: page.app.downloadProgress < 0
                value: Math.max(0, page.app.downloadProgress)
                background: Rectangle { radius: 4; color: "#51405a" }
                contentItem: Item {
                    Rectangle {
                        height: parent.height; radius: 4; color: page.app.accent
                        width: parent.width * (progress.indeterminate ? 0.26 : progress.position)
                        x: progress.indeterminate ? sweep * (parent.width - width) : 0
                        property real sweep: 0
                        SequentialAnimation on sweep {
                            running: progress.visible && progress.indeterminate
                            loops: Animation.Infinite
                            NumberAnimation { to: 1; duration: 900; easing.type: Easing.InOutSine }
                            NumberAnimation { to: 0; duration: 900; easing.type: Easing.InOutSine }
                        }
                    }
                }
                Accessible.name: page.app.downloadStage
            }
            Txt {
                Layout.fillWidth: true; px: 13
                wrapMode: Text.Wrap; elide: Text.ElideNone
                color: page.error ? "#ffb3b9" : page.app.downloadNotice ? "#92e6bf" : "#cdbed1"
                text: page.error || page.app.downloadNotice ||
                      "Apple Music streams are protected. FLAC can’t restore detail lost in MP3 or AAC."
            }
        }
    }

    RowLayout {
        Layout.fillWidth: true; spacing: 12
        Txt { text: "Saved tracks"; font.weight: Font.Bold; px: 20 }
        Txt { Layout.fillWidth: true; color: "#c2b5ca"; text: page.query ? list.count + " of " + page.app.downloads.length : page.app.downloads.length }
        TextField {
            id: filter
            visible: page.app.downloads.length > 0 || !!text
            Layout.preferredWidth: Math.min(306, page.width * 0.42)
            implicitHeight: 38; leftPadding: 38; rightPadding: 36
            color: "#faf7fc"; placeholderTextColor: "#b6a9bf"; font.pixelSize: 14
            placeholderText: "Filter downloads"
            background: Rectangle {
                color: "#211d29"; radius: 12
                border.color: filter.activeFocus ? page.app.accent : "#302938"
            }
            Glyph { x: 13; anchors.verticalCenter: parent.verticalCenter; name: "search"; size: 17; color: "#bbb1c6" }
            Btn {
                visible: !!filter.text; anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter
                glyph: "close"; hint: "Clear filter"; onClicked: filter.clear()
            }
            Keys.onEscapePressed: { clear(); list.forceActiveFocus() }
            onAccepted: if (list.count) {
                list.forceActiveFocus()
                page.app.playDownload(page.app.downloads.indexOf(page.rows[0]))
            }
        }
    }

    ListView {
        id: list
        Layout.fillWidth: true; Layout.fillHeight: true
        clip: true; spacing: 3; reuseItems: true
        boundsBehavior: Flickable.StopAtBounds
        ScrollBar.vertical: ScrollBar {}
        model: page.rows
        delegate: AbstractButton {
            id: row
            required property var modelData
            required property int index
            readonly property bool current: page.app.localInfo.url === modelData.url
            readonly property bool playing: current && page.app.playing
            width: list.width - 10; height: page.app.prefs.compact ? 49 : 61
            hoverEnabled: true
            Accessible.name: (playing ? "Pause " : "Play ") + modelData.title
            HoverHandler { cursorShape: Qt.PointingHandCursor }
            onClicked: page.app.playDownload(page.app.downloads.indexOf(page.rows[index]))
            background: Rectangle {
                radius: 12; color: row.hovered ? "#282330" : row.current ? "#31202e" : "transparent"
                border.width: row.visualFocus ? 1 : 0; border.color: page.app.accent
            }
            RowLayout {
                anchors.fill: parent; anchors.margins: 10; spacing: 14
                Rectangle {
                    Layout.preferredWidth: page.app.prefs.compact ? 32 : 39
                    Layout.preferredHeight: Layout.preferredWidth
                    radius: width / 2
                    color: row.current || row.hovered ? page.app.accent : "#302739"
                    Glyph {
                        anchors.centerIn: parent; name: row.playing ? "pause" : "play"; solid: true; size: 17
                        color: row.current || row.hovered ? "#30162d" : "#eed0e8"
                    }
                }
                Txt {
                    Layout.fillWidth: true
                    text: row.modelData.title; color: row.current ? page.app.accent : "#f6f3fa"; strong: true; px: 15
                }
                Txt { text: "FLAC"; color: "#c1b3c6"; caps: true; px: 11; strong: true }
                Txt {
                    Layout.preferredWidth: 90; horizontalAlignment: Text.AlignRight
                    text: page.fileSize(row.modelData.bytes); color: "#c1b3c6"; px: 13
                }
            }
        }
        Column {
            anchors.centerIn: parent
            visible: !list.count
            width: Math.min(400, parent.width - 28); spacing: 10
            Glyph {
                anchors.horizontalCenter: parent.horizontalCenter
                name: page.query ? "search" : "music"; size: 36; color: page.app.accent
            }
            Txt {
                width: parent.width; horizontalAlignment: Text.AlignHCenter
                text: page.query ? "No matching tracks" : "No downloads yet"
                font.weight: Font.Bold; px: 19
            }
            Txt {
                width: parent.width; horizontalAlignment: Text.AlignHCenter; color: "#b8aec3"
                text: page.query ? "Try another title." : "Saved files appear here for offline playback."
            }
        }
    }
}
