// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls
import QtQuick.Dialogs
import QtQuick.Layouts

Flickable {
    id: page
    required property var app
    readonly property var prefs: app.prefs
    readonly property color swatch: prefs.accent
    readonly property color accent: app.accent
    readonly property bool split: width >= 940
    readonly property real startY: heading.height + 18 + (profiles.visible ? 54 : 0)
    property string recording: ""
    property bool confirming: false
    clip: true
    boundsBehavior: Flickable.StopAtBounds
    contentWidth: width
    contentHeight: Math.max(startY + general.height, shortcuts.y + shortcuts.height) + 24
    ScrollBar.vertical: ScrollBar {}
    onRecordingChanged: app.editingKey = !!recording
    Component.onDestruction: if (recording && app) app.editingKey = false
    onVisibleChanged: if (!visible) { recording = ""; confirming = false }

    function reveal(item) {
        if (!item.activeFocus || !visible) return
        const pos = item.mapToItem(page.contentItem, 0, 0)
        const offset = split && pos.x < general.width ? general.y - startY : 0
        if (pos.y < contentY) contentY = Math.max(0, pos.y - offset - 12)
        else if (pos.y + item.height > contentY + height)
            contentY = Math.max(0, Math.min(contentHeight - height, pos.y + item.height - height + 12))
    }

    function setKey(id, sequence) {
        const message = app.assignKey(id, sequence)
        if (message) app.toast(message)
        else recording = ""
    }

    function capture(event) {
        event.accepted = true
        const key = event.key
        if (event.isAutoRepeat || [Qt.Key_Shift, Qt.Key_Control, Qt.Key_Alt, Qt.Key_Meta,
              Qt.Key_AltGr, Qt.Key_CapsLock, Qt.Key_NumLock, Qt.Key_ScrollLock].includes(key)) return
        if (key === Qt.Key_Escape) { recording = ""; return }
        const modifier = event.modifiers & (Qt.ControlModifier | Qt.AltModifier | Qt.MetaModifier)
        const functionKey = key >= Qt.Key_F1 && key <= Qt.Key_F35
        const mediaKey = key >= Qt.Key_MediaPlay && key <= Qt.Key_MediaTogglePlayPause
        if (!modifier && !functionKey && !mediaKey) {
            app.toast("Use Ctrl, Alt, Meta, a function key or a media key.")
            return
        }
        const sequence = host.key(key, event.modifiers)
        if (sequence) setKey(recording, sequence)
        else app.toast("Try another key combination.")
    }

    component Section: Rectangle {
        id: section
        required property string title
        required property string icon
        default property alias rows: contents.data
        radius: 18
        color: "#1c1823"
        border.color: "#302a39"
        height: contents.height + 30
        Column {
            id: contents
            x: 20; y: 15; width: section.width - 40
            Row {
                height: 40
                spacing: 11
                Glyph { name: section.icon; color: page.accent; size: 20; anchors.verticalCenter: parent.verticalCenter }
                Txt { text: section.title; px: 20; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter }
            }
        }
    }

    component Rule: Rectangle {
        width: parent.width
        height: 1
        color: "#322c3a"
    }

    component Toggle: Switch {
        id: toggle
        required property string setting
        width: parent.width
        height: 49
        padding: 0
        hoverEnabled: true
        checked: !!page.prefs[setting]
        onToggled: page.prefs[setting] = checked
        onActiveFocusChanged: page.reveal(toggle)
        HoverHandler { cursorShape: Qt.PointingHandCursor }
        contentItem: Txt {
            text: toggle.text
            rightPadding: 52
            color: toggle.hovered ? "white" : "#e9e3f0"
        }
        indicator: Rectangle {
            x: toggle.width - width; y: (toggle.height - height) / 2
            width: 40; height: 23; radius: 12
            color: toggle.checked ? page.accent : toggle.hovered ? "#655a70" : "#504759"
            border.width: toggle.visualFocus ? 2 : 0
            border.color: "#ffffff"
            Rectangle {
                width: 15; height: 15; radius: 8
                x: toggle.checked ? 21 : 4; y: 4
                color: toggle.checked ? "#251b28" : "#eee7f6"
                Behavior on x { NumberAnimation { duration: 105 } }
            }
        }
    }

    RowLayout {
        id: heading
        width: page.width - 12; height: 44; spacing: 8
        Txt {
            Layout.fillWidth: true
            text: page.confirming ? "Reset all preferences?" : "Preferences"
            px: page.confirming ? 23 : 29; font.weight: Font.Bold
        }
        Btn {
            visible: !page.confirming
            glyph: "user"; text: "Profiles"; active: profiles.visible
            onClicked: {
                if (profiles.visible) profiles.visible = false
                else {
                    profiles.visible = true
                    if (profiles.list.length) profiles.mode = "choose"
                    else profiles.create()
                }
            }
        }
        Btn {
            visible: page.confirming; text: "Cancel"
            onClicked: page.confirming = false
        }
        Btn {
            text: page.confirming ? "Reset all" : "Restore defaults"
            glyph: "reload"
            base: page.confirming ? "#ffb9bd" : "#302737"
            tint: page.confirming ? "#381d29" : "#f1eaf5"
            onClicked: {
                if (!page.confirming) { profiles.visible = false; page.confirming = true; return }
                page.confirming = false
                page.recording = ""
                page.app.defaults()
                page.app.toast("Preferences restored.")
            }
        }
    }

    RowLayout {
        id: profiles
        y: heading.height + 10; width: heading.width; height: 40; spacing: 6
        visible: false
        property string mode: "choose"
        readonly property var fields: ["accent", "scalePercent", "showHero", "showSide", "compact",
            "autoplay", "historyEnabled", "rememberVolume", "keys", "backend"]
        readonly property var list: {
            try {
                const saved = JSON.parse(page.prefs.profiles || "[]")
                return saved.filter(p => p && typeof p.name === "string" &&
                    /^#[0-9a-f]{6}$/i.test(p.accent) && Number.isInteger(p.scalePercent) &&
                    p.scalePercent >= 85 && p.scalePercent <= 125 &&
                    ["auto", "cpu", "cuda", "zluda"].includes(p.backend) &&
                    typeof p.keys === "string" && JSON.parse(p.keys) instanceof Object &&
                    fields.slice(2, 8).every(k => typeof p[k] === "boolean"))
            } catch (_) { return [] }
        }
        readonly property var selected: list[choice.currentIndex]
        function create() {
            mode = "new"
            profileName.clear()
            profileName.forceActiveFocus()
        }
        function cancel() {
            mode = "choose"
            if (!list.length) visible = false
        }
        function save() {
            const name = mode === "new" ? profileName.text.trim() : selected.name
            if (!name) return
            if (mode === "new" && list.some(p => p.name.toLowerCase() === name.toLowerCase())) {
                page.app.toast("That profile already exists. Choose another name.")
                return
            }
            const copy = list.slice()
            const index = mode === "new" ? copy.length : choice.currentIndex
            const snapshot = {name: name}
            for (const key of fields) snapshot[key] = page.prefs[key]
            copy[index] = snapshot
            page.prefs.profiles = JSON.stringify(copy)
            choice.currentIndex = index
            mode = "choose"
            page.app.toast("Saved profile “" + name + "”.")
        }
        function load() {
            const snapshot = selected
            if (!snapshot) return
            for (const key of fields) page.prefs[key] = snapshot[key]
            page.app.toast("Applied profile “" + snapshot.name + "”.")
        }
        function remove() {
            const copy = list.slice()
            copy.splice(choice.currentIndex, 1)
            page.prefs.profiles = JSON.stringify(copy)
            cancel()
        }
        ComboBox {
            id: choice
            visible: profiles.mode === "choose"
            Layout.fillWidth: true; Layout.minimumWidth: 110; Layout.preferredHeight: 36
            model: profiles.list; textRole: "name"
            Accessible.name: "Saved preference profile"
            background: Rectangle { radius: 9; color: "#211c29"; border.color: choice.visualFocus ? page.accent : "#484051" }
            contentItem: Txt { leftPadding: 10; rightPadding: 30; text: choice.displayText }
        }
        TextField {
            id: profileName
            visible: profiles.mode === "new"
            Layout.fillWidth: true; Layout.preferredHeight: 36
            placeholderText: "Profile name, e.g. Desk or Travel"
            placeholderTextColor: "#a99eb6"; color: "#f3eef8"; leftPadding: 12
            maximumLength: 36; selectByMouse: true
            background: Rectangle { radius: 9; color: "#211c29"; border.color: profileName.activeFocus ? page.accent : "#484051" }
            onAccepted: profiles.save()
            Keys.onEscapePressed: profiles.cancel()
        }
        Txt {
            visible: profiles.mode === "delete" || profiles.mode === "update"
            Layout.fillWidth: true
            text: (profiles.mode === "delete" ? "Delete" : "Overwrite") + " profile “" + (profiles.selected?.name || "") + "”?"
        }
        Btn { visible: profiles.mode === "choose"; text: "Apply"; primary: true; onClicked: profiles.load() }
        Btn { visible: profiles.mode === "choose"; text: "Update"; onClicked: profiles.mode = "update" }
        Btn { visible: profiles.mode === "choose"; text: "New profile"; glyph: "plus"; onClicked: profiles.create() }
        Btn { visible: profiles.mode === "choose"; text: "Delete"; tint: "#ffb9bd"; onClicked: profiles.mode = "delete" }
        Btn { visible: profiles.mode !== "choose"; text: "Cancel"; onClicked: profiles.cancel() }
        Btn {
            visible: profiles.mode !== "choose"
            enabled: profiles.mode !== "new" || !!profileName.text.trim()
            text: profiles.mode === "delete" ? "Delete" : profiles.mode === "update" ? "Overwrite" : "Save profile"
            base: profiles.mode === "delete" ? "#ffb9bd" : page.accent
            tint: "#251c28"
            onClicked: profiles.mode === "delete" ? profiles.remove() : profiles.save()
        }
    }

    Column {
        id: general
        // Keep the playback controls in view while scrolling long shortcut lists.
        y: page.split ? Math.max(page.startY, page.contentY - Math.max(0, height - page.height + 12)) : page.startY
        width: page.split ? Math.round((heading.width - 18) * 0.55) : heading.width
        spacing: 18
        Section {
            width: general.width
            title: "Appearance"; icon: "sparkle"
            RowLayout {
                width: parent.width; height: 56; spacing: 9
                Txt { Layout.fillWidth: true; text: "Accent color" }
                Row {
                    spacing: 4
                    Repeater {
                        model: [
                            { name: "Rose", value: "#ffadd3" }, { name: "Peach", value: "#ffbe99" },
                            { name: "Honey", value: "#f8d47f" }, { name: "Mint", value: "#86e1be" },
                            { name: "Sky", value: "#8fceff" }, { name: "Lilac", value: "#c1acff" }
                        ]
                        delegate: AbstractButton {
                            id: chip
                            required property var modelData
                            width: 30; height: 32
                            checked: Qt.colorEqual(page.swatch, modelData.value)
                            Accessible.name: modelData.name
                            hoverEnabled: true
                            ToolTip.visible: hovered; ToolTip.text: modelData.name; ToolTip.delay: 500
                            onActiveFocusChanged: page.reveal(chip)
                            onClicked: page.prefs.accent = modelData.value
                            HoverHandler { cursorShape: Qt.PointingHandCursor }
                            background: Rectangle {
                                color: "transparent"; radius: 16
                                border.width: chip.visualFocus || chip.hovered ? 1 : 0; border.color: "white"
                                Rectangle {
                                    anchors.centerIn: parent
                                    width: 24; height: 24; radius: 12; color: chip.modelData.value
                                    Glyph { visible: chip.checked; anchors.centerIn: parent; name: "check"; size: 16; color: "#271829" }
                                }
                            }
                        }
                    }
                }
                TextField {
                    id: hex
                    Layout.preferredWidth: 112; Layout.preferredHeight: 35
                    leftPadding: 34; rightPadding: 6
                    color: complete ? "#f3eef8" : "#ffb8ae"
                    selectionColor: page.accent; selectedTextColor: "#251c28"
                    font.family: "monospace"; font.pixelSize: 13
                    Accessible.name: "Custom accent, six hexadecimal digits"
                    selectByMouse: true; maximumLength: 7
                    text: page.prefs.accent.toUpperCase()
                    readonly property bool complete: /^#?[0-9a-fA-F]{6}$/.test(text)
                    onEditingFinished: {
                        if (complete) page.prefs.accent = "#" + text.replace("#", "").toLowerCase()
                        else page.app.toast("Enter six hex digits, such as #FFADD3.")
                        text = Qt.binding(() => page.prefs.accent.toUpperCase())
                    }
                    onActiveFocusChanged: page.reveal(hex)
                    Keys.onEscapePressed: {
                        text = Qt.binding(() => page.prefs.accent.toUpperCase())
                        focus = false
                    }
                    background: Rectangle {
                        radius: 9; color: "#141119"
                        border.color: hex.activeFocus ? page.accent : "#484051"
                    }
                    Btn {
                        x: 2; width: 31; height: 31; anchors.verticalCenter: parent.verticalCenter
                        hint: "Pick a custom color"
                        onClicked: { picker.selectedColor = page.swatch; picker.open() }
                        Rectangle {
                            anchors.centerIn: parent
                            width: 17; height: 17; radius: 9
                            border.color: "#66ffffff"
                            color: page.swatch
                        }
                    }
                }
                ColorDialog {
                    id: picker
                    title: "Accent color"
                    onAccepted: page.prefs.accent = selectedColor.toString()
                }
            }
            Rule {}
            RowLayout {
                width: parent.width; height: 53; spacing: 14
                Txt { Layout.fillWidth: true; text: "Interface scale" }
                Slider {
                    id: zoom
                    Layout.preferredWidth: Math.min(230, general.width * 0.38)
                    Layout.preferredHeight: 28
                    padding: 0
                    Accessible.name: "Interface scale in percent"
                    from: 85; to: 125; stepSize: 5; snapMode: Slider.SnapAlways
                    value: page.prefs.scalePercent
                    onActiveFocusChanged: page.reveal(zoom)
                    onMoved: if (!pressed) page.prefs.scalePercent = Math.round(value)
                    onPressedChanged: if (!pressed) page.prefs.scalePercent = Math.round(value)
                    background: Rectangle {
                        anchors.verticalCenter: parent.verticalCenter
                        implicitHeight: 5; height: 5; width: zoom.width; radius: 3; color: "#494151"
                        Rectangle { height: 5; width: zoom.visualPosition * parent.width; radius: 3; color: page.accent }
                    }
                    handle: Rectangle {
                        implicitWidth: 15; implicitHeight: 15; radius: 8
                        anchors.verticalCenter: parent.verticalCenter
                        x: zoom.visualPosition * (zoom.width - width)
                        color: zoom.visualFocus || zoom.pressed ? "white" : page.accent
                        border.color: "#211724"; border.width: 1
                    }
                }
                Txt {
                    Layout.preferredWidth: 45; horizontalAlignment: Text.AlignRight
                    strong: true; color: page.accent; text: Math.round(zoom.value) + "%"
                }
            }
            Rule {}
            Toggle { text: "Compact song rows"; setting: "compact" }
            Rule {}
            Toggle { text: "Show featured banner on Discover"; setting: "showHero" }
            Rule {}
            Toggle { text: "Show sidebar"; setting: "showSide" }
        }
        Section {
            width: general.width
            title: "Playback"; icon: "sound"
            Toggle { text: "Autoplay the next song"; setting: "autoplay" }
            Toggle { text: "Allow Apple Music previews"; setting: "allowPreviews" }
            Rule {}
            Toggle { text: "Remember volume on startup"; setting: "rememberVolume" }
            Rule {}
            Toggle { text: "Save listening history on this device"; setting: "historyEnabled" }
            Rule {}
            RowLayout {
                width: parent.width; height: 60; spacing: 6
                Txt { Layout.fillWidth: true; text: "Local Atmos renderer" }
                Repeater {
                    model: ["auto", "cuda", "zluda", "cpu"]
                    delegate: Btn {
                        required property string modelData
                        Layout.preferredHeight: 32; Layout.preferredWidth: 66; round: 9
                        text: modelData === "auto" ? "Auto" : modelData.toUpperCase()
                        labelSize: 13
                        active: page.prefs.backend === modelData
                        base: active ? page.accent : "#322b3c"
                        tint: active ? "#23192a" : "#dbd3e6"
                        onActiveFocusChanged: page.reveal(this)
                        onClicked: page.prefs.backend = modelData
                    }
                }
            }
        }
        Section {
            width: general.width
            title: "Discord Rich Presence"; icon: "radio"
            Txt {
                width: parent.width; topPadding: 3; bottomPadding: 8
                color: "#bfb5c9"; px: 13; elide: Text.ElideNone; wrapMode: Text.Wrap
                text: "Your Discord activity can show others what you’re playing."
            }
            RowLayout {
                width: parent.width; height: 38
                Txt { Layout.fillWidth: true; text: "Application ID"; strong: true }
                Btn {
                    glyph: "link"; text: "Discord Developer Portal"
                    labelSize: 13; iconSize: 15; tint: page.accent
                    hint: "Open the Discord Developer Portal in your browser"
                    onActiveFocusChanged: page.reveal(this)
                    onClicked: {
                        if (!Qt.openUrlExternally("https://discord.com/developers/applications"))
                            page.app.toast("Could not open the Discord Developer Portal.")
                    }
                }
            }
            TextField {
                id: applicationId
                width: parent.width; height: 38
                leftPadding: 12; rightPadding: 12
                Accessible.name: "Discord Application ID"
                placeholderText: "17–20 digits"
                placeholderTextColor: "#a99eb6"; color: "#f3eef8"
                selectionColor: page.accent; selectedTextColor: "#251c28"
                font.pixelSize: 14; selectByMouse: true
                inputMethodHints: Qt.ImhDigitsOnly | Qt.ImhNoPredictiveText
                // Reject an entire invalid paste instead of truncating it to a valid-looking ID.
                validator: RegularExpressionValidator { regularExpression: /[0-9]{0,20}/ }
                function completeId() { return /^[0-9]{17,20}$/.test(text) }
                readonly property bool valid: completeId()
                text: page.prefs.discordId
                onActiveFocusChanged: page.reveal(applicationId)
                onTextEdited: {
                    if (text === page.prefs.discordId) return
                    page.prefs.discordEnabled = false
                    // textEdited fires before bindings on text refresh.
                    if (completeId() || !text) page.prefs.discordId = text
                }
                onEditingFinished: if (!valid) page.prefs.discordId = ""
                background: Rectangle {
                    radius: 9; color: "#141119"
                    border.color: applicationId.activeFocus ? page.accent : "#484051"
                }
            }
            Txt {
                width: parent.width; topPadding: 7; bottomPadding: 4
                readonly property bool partial: !!applicationId.text && !applicationId.valid
                color: partial ? "#ffbcab" : "#bfb5c9"; px: 13
                elide: Text.ElideNone; wrapMode: Text.Wrap
                text: partial ? "Enter all 17–20 digits of the Application ID."
                              : "Use the public ID only. Keep tokens and client secrets private."
            }
            Toggle {
                text: "Share listening activity"; setting: "discordEnabled"
                enabled: checked || (applicationId.valid && applicationId.text === page.prefs.discordId)
                opacity: enabled ? 1 : 0.55
            }
            Txt {
                width: parent.width; bottomPadding: 13
                color: page.prefs.discordEnabled ? page.accent : "#bfb5c9"; px: 13
                elide: Text.ElideNone; wrapMode: Text.Wrap
                text: page.app.discordStatus || "Off"
            }
            Rule {}
            Toggle { text: "Show Apple Music cover art"; setting: "discordArt" }
            Rule {}
            Toggle { text: "Share local track titles"; setting: "discordLocal" }
            Txt {
                width: parent.width; bottomPadding: 5
                color: "#bfb5c9"; px: 13; elide: Text.ElideNone; wrapMode: Text.Wrap
                text: page.prefs.discordLocal ? "Local tracks share their titles without cover art."
                                              : "Playing a local track clears your music status."
            }
        }
    }

    Section {
        id: shortcuts
        title: "Keyboard shortcuts"; icon: "command"
        x: page.split ? general.width + 18 : 0
        y: page.split ? page.startY : general.y + general.height + 18
        width: heading.width - x
        Txt {
            width: parent.width; topPadding: 3; bottomPadding: 14
            color: "#bfb5c9"; px: 13; elide: Text.ElideNone; wrapMode: Text.Wrap
            text: "Click a shortcut to change it. Esc cancels."
        }
        TextField {
            id: filter
            width: parent.width; height: 37
            leftPadding: 36; rightPadding: 36
            placeholderText: "Filter commands or keys"
            placeholderTextColor: "#a99eb6"
            color: "#f3eef8"; selectionColor: page.accent; selectedTextColor: "#251c28"
            font.pixelSize: 13
            Accessible.name: placeholderText
            selectByMouse: true
            readonly property string query: text.trim().toLowerCase()
            onActiveFocusChanged: page.reveal(filter)
            Keys.onEscapePressed: { clear(); focus = false }
            background: Rectangle {
                color: "#141119"; radius: 9
                border.color: filter.activeFocus ? page.accent : "#383040"
            }
            Glyph {
                x: 11; anchors.verticalCenter: parent.verticalCenter
                name: "search"; size: 16; color: "#bfb5c9"
            }
            Btn {
                visible: filter.text.length > 0; hint: "Clear filter"
                anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter
                height: 34; glyph: "close"; iconSize: 16
                onClicked: { filter.clear(); filter.forceActiveFocus() }
            }
        }
        Item { width: 1; height: 12 }
        Repeater {
            id: actions
            model: !filter.query ? page.app.shortcuts : page.app.shortcuts.filter(
                command => (command.name + " " + page.app.keyFor(command.id)).toLowerCase().includes(filter.query))
            delegate: Column {
                id: shortcutRow
                required property var modelData
                readonly property string current: page.app.keyFor(modelData.id)
                readonly property bool editing: page.recording === modelData.id
                width: parent.width
                Rule {}
                RowLayout {
                    width: parent.width; height: 52; spacing: 8
                    Txt { Layout.fillWidth: true; text: shortcutRow.modelData.name }
                    Btn {
                        id: record
                        Layout.preferredWidth: Math.min(shortcuts.width * 0.42, Math.max(114, keyLabel.implicitWidth + 24))
                        Layout.preferredHeight: 33; round: 9
                        Txt {
                            id: keyLabel
                            anchors.fill: parent; anchors.margins: 5
                            horizontalAlignment: Text.AlignHCenter
                            px: 13; strong: true; color: record.tint
                            fontSizeMode: Text.HorizontalFit; minimumPixelSize: 10
                            text: shortcutRow.editing ? "Press keys…" : shortcutRow.current
                        }
                        hint: shortcutRow.editing ? "Cancel recording" : "Change " + shortcutRow.modelData.name + " (" + shortcutRow.current + ")"
                        base: shortcutRow.editing ? page.accent : "#332c3d"
                        tint: shortcutRow.editing ? "#251c28" : "#e9e1f1"
                        onClicked: {
                            forceActiveFocus()
                            page.recording = shortcutRow.editing ? "" : shortcutRow.modelData.id
                        }
                        onActiveFocusChanged: {
                            page.reveal(record)
                            if (!activeFocus && shortcutRow.editing) page.recording = ""
                        }
                        Keys.onShortcutOverride: event => { if (shortcutRow.editing) event.accepted = true }
                        Keys.onPressed: event => { if (shortcutRow.editing) page.capture(event) }
                    }
                    Btn {
                        glyph: "reload"; Layout.preferredHeight: 30; Layout.preferredWidth: 30; iconSize: 15
                        enabled: shortcutRow.current !== shortcutRow.modelData.key
                        hint: "Restore " + shortcutRow.modelData.key
                        onClicked: page.setKey(shortcutRow.modelData.id, shortcutRow.modelData.key)
                    }
                }
            }
        }
        Txt {
            visible: !actions.count
            text: "No matching shortcuts"
            color: "#bfb5c9"; topPadding: 6; bottomPadding: 6
        }
    }
}
