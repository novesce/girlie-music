// SPDX-License-Identifier: GPL-3.0-only
pragma ComponentBehavior: Bound
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

Flickable {
    id: page
    required property var app
    readonly property bool local: app.page === "Local Atmos"
    readonly property var nap: app.nap
    readonly property var info: app.offline ? ({}) : app.localInfo
    readonly property bool loaded: !!info.format && !app.rendering
    readonly property bool canSwitch: !!nap.routed && !nap.switching && !app.switching
    readonly property string output: nap.output || nap.profile || nap.kind || ""
    readonly property string livePreset: nap.preset ? app.human(nap.preset) : "Custom preset"
    clip: true
    boundsBehavior: Flickable.StopAtBounds
    contentWidth: width
    contentHeight: body.height + 24
    ScrollBar.vertical: ScrollBar {}
    onLocalChanged: contentY = 0

    function technicalDetails() {
        const details = []
        if (local) {
            if (info.objects != null) details.push(info.objects + (info.objects === 1 ? " object" : " objects"))
            if (info.rate) details.push(info.rate / 1000 + " kHz")
            if (info.backend) details.push(info.backend.toUpperCase())
            if (info.gain_db != null) details.push(Number(info.gain_db).toFixed(1) + " dB gain")
        } else {
            if (nap.profile && nap.profile !== output) details.push(nap.profile)
            if (nap.codec) details.push(nap.codec)
            if (nap.rate) details.push(nap.rate / 1000 + " kHz")
            if (nap.backend) details.push(nap.backend)
        }
        return details.join("   ·   ")
    }

    component Note: Txt {
        color: "#bfb5c9"
        wrapMode: Text.Wrap
        elide: Text.ElideNone
        lineHeight: 1.22
    }

    component Title: Txt {
        px: 22
        font.weight: Font.Bold
    }

    Column {
        id: body
        width: page.width
        spacing: 18
        RowLayout {
            width: parent.width
            height: 44
            spacing: 8
            Txt {
                Layout.fillWidth: true
                text: page.local ? "Local Atmos" : "Audio settings"
                px: 29
                font.weight: Font.Bold
            }
            Btn {
                visible: !page.local
                glyph: "reload"
                hint: "Refresh NAP status"
                onClicked: page.app.send("napStatus")
            }
            Btn {
                text: "Open NAP"
                glyph: "link"
                base: "#302737"
                onClicked: page.app.send("openNap")
            }
        }

        Rectangle {
            id: banner
            width: parent.width
            height: Math.max(page.local ? 216 : 180, summary.height + 40)
            radius: 22
            gradient: Gradient {
                orientation: Gradient.Horizontal
                GradientStop { position: 0; color: page.local ? "#322547" : "#412039" }
                GradientStop { position: 0.64; color: page.local ? "#523469" : "#64304f" }
                GradientStop { position: 1; color: page.local ? "#754c85" : "#89486c" }
            }

            // A static illustration, independent of the route and playback state.
            Item {
                id: orbit
                width: Math.min(240, banner.width * 0.29)
                height: width
                anchors.verticalCenter: parent.verticalCenter
                anchors.right: parent.right
                anchors.rightMargin: banner.width * 0.05
                Repeater {
                    model: 3
                    Rectangle {
                        id: ring
                        required property int index
                        width: orbit.width
                        height: width * 0.45
                        radius: height / 2
                        anchors.centerIn: parent
                        rotation: (index - 1) * 33
                        color: "transparent"
                        border.width: 1
                        border.color: "#62ffcee7"
                        Rectangle {
                            anchors.verticalCenter: parent.verticalCenter
                            x: (ring.index === 0 ? 0 : parent.width) - width / 2
                            width: 8
                            height: 8
                            radius: 4
                            color: ring.index === 2 ? "#ffdcac" : "#ffc7e2"
                        }
                    }
                }
                Glyph { anchors.centerIn: parent; name: "sound"; size: 48; color: "#ffe3f0" }
                Glyph { name: "sparkle"; x: orbit.width * 0.14; y: orbit.width * 0.18; size: 22; solid: true; color: "#ffdbac" }
            }

            Column {
                id: summary
                x: 26
                width: orbit.x - x - 24
                anchors.verticalCenter: parent.verticalCenter
                spacing: 7
                Row {
                    spacing: 9
                    Rectangle {
                        width: 8
                        height: 8
                        radius: 4
                        anchors.verticalCenter: parent.verticalCenter
                        color: (page.local ? page.loaded : page.nap.processing) ? "#8ce5be" : "#ffc1de"
                    }
                    Txt {
                        text: page.local ? "NAP binaural" : page.nap.routed ? "Live preset" : "NAP stereo"
                        px: 11
                        caps: true
                        strong: true
                        color: "#ffd1e6"
                    }
                }
                Txt {
                    width: parent.width
                    px: Math.min(36, Math.round(banner.width * 0.042))
                    fontSizeMode: Text.HorizontalFit
                    minimumPixelSize: 22
                    font.weight: Font.Bold
                    text: page.local
                        ? page.app.rendering ? "Rendering for headphones…" : page.loaded ? page.info.title : "Listen in three dimensions"
                        : page.nap.routed ? page.livePreset : page.output || "Desktop audio"
                }
                Note {
                    width: parent.width
                    color: "#f5dff0"
                    text: page.local
                        ? page.loaded ? page.info.format + "   ·   " + page.app.time(page.info.frames / page.info.rate)
                            : "NAP renders the original audio objects into a binaural mix. Playback starts when the render finishes."
                        : page.app.switching ? "Switching presets…" : page.nap.message || "Checking NAP status…"
                }
                Txt {
                    visible: !page.local && !!page.nap.routed && !!page.output
                    width: parent.width
                    text: page.output
                    strong: true
                }
                Txt {
                    visible: (!page.local || page.loaded) && !!text
                    width: parent.width
                    px: 13
                    color: "#f0cde4"
                    text: page.technicalDetails()
                }
                Row {
                    visible: page.local
                    spacing: 8
                    Btn {
                        visible: page.loaded
                        text: page.app.playing ? "Pause" : "Play"
                        glyph: page.app.playing ? "pause" : "play"
                        primary: true
                        solid: true
                        onClicked: page.app.toggle()
                    }
                    Btn {
                        visible: page.loaded
                        glyph: "stop"
                        solid: true
                        hint: "Stop playback"
                        base: "#24ffffff"
                        onClicked: page.app.stop()
                    }
                    Btn {
                        visible: !page.app.rendering
                        enabled: !page.app.rendering
                        text: page.loaded ? "Another file" : "Choose file"
                        glyph: "open"
                        primary: !page.loaded
                        base: primary ? "#ffadd3" : "#24ffffff"
                        onClicked: page.app.chooseFile()
                    }
                    Btn {
                        visible: page.app.rendering
                        enabled: !page.app.cancelling
                        glyph: "close"
                        text: page.app.cancelling ? "Cancelling…" : "Cancel render"
                        base: "#24ffffff"
                        onClicked: page.app.cancelRender()
                    }
                }
            }
        }

        Column {
            visible: !page.local
            width: parent.width
            spacing: 8
            RowLayout {
                width: parent.width
                Title { text: "Stereo presets" }
                Txt {
                    Layout.fillWidth: true
                    horizontalAlignment: Text.AlignRight
                    visible: !!page.nap.assigned
                    text: page.nap.assigned ? "Saved preset   ·   " + page.app.human(page.nap.assigned) : ""
                    color: "#ada2b9"
                    px: 13
                }
            }
            Note {
                width: parent.width
                text: "Changes are temporary and affect every app using the current NAP output. Your saved preset stays the same."
            }
            Repeater {
                model: [
                    { key: "apex-clarity-deep", icon: "sound", detail: "Deep bass and clear vocals" },
                    { key: "apex-horizon", icon: "sparkle", detail: "Virtual speakers for Apple Music stereo on headphones" },
                    { key: "apex-reference", icon: "music", detail: "Gentle warmth with the original stereo image" },
                    { key: "apex-movie", icon: "volume", detail: "Centered dialogue and wide effects" },
                    { key: "bypass", icon: "right", detail: "Pass audio through without NAP effects" }
                ]
                Btn {
                    id: preset
                    required property var modelData
                    width: parent.width
                    height: 48
                    round: 12
                    alignLeft: true
                    glyph: modelData.icon
                    text: page.app.human(modelData.key)
                    enabled: page.canSwitch
                    active: !!page.nap.routed && modelData.key === page.nap.preset
                    base: active ? "#42253c" : "#231e2b"
                    Accessible.description: modelData.detail
                    onClicked: page.app.switchPreset(modelData.key)
                    Txt {
                        x: 204
                        width: parent.width - x - 48
                        anchors.verticalCenter: parent.verticalCenter
                        color: preset.active ? "#ffcee4" : "#bfb5c9"
                        px: 13
                        text: preset.modelData.detail
                    }
                    Glyph {
                        visible: preset.active
                        name: "check"
                        color: "#ffadd3"
                        anchors.right: parent.right
                        anchors.rightMargin: 16
                        anchors.verticalCenter: parent.verticalCenter
                    }
                }
            }
            RowLayout {
                width: parent.width
                spacing: 18
                Note {
                    Layout.fillWidth: true
                    text: "Apex Horizon spatializes stereo. For Atmos objects, open an original, unencrypted local track."
                }
                Btn { text: "Local Atmos"; glyph: "open"; tint: "#ffadd3"; onClicked: page.app.navigate("Local Atmos") }
            }
        }

        Column {
            visible: page.local
            width: parent.width
            spacing: 14
            Note {
                width: parent.width
                visible: page.loaded && !!page.info.lossy
                color: "#ffdbac"
                text: "The decoder reported that some information was lost during this render."
            }
            Title { text: "Listening on headphones" }
            Note {
                width: parent.width
                text: "NAP places objects around you using a virtual 7.1.4 speaker layout. Select CUDA, AMD via ZLUDA, or CPU in Preferences. Auto falls back to CPU."
            }
            RowLayout {
                width: parent.width
                spacing: 18
                Note {
                    Layout.fillWidth: true
                    text: page.nap.processing
                        ? page.livePreset + " is active. Select Bypass in Audio settings to avoid processing the headphone mix twice."
                        : "Use NAP Bypass to hear the headphone mix without extra stereo effects."
                }
                Btn { text: "Audio settings"; glyph: "sound"; tint: "#ffadd3"; onClicked: page.app.navigate("Audio") }
            }
            Rectangle { width: parent.width; height: 1; color: "#352d3b" }
            Title { text: "Supported files" }
            Note {
                width: parent.width
                text: "Choose an unencrypted 48 kHz TrueHD Atmos or E-AC-3 JOC track up to 30 minutes long and under 512 MiB. MP4 and Matroska containers can be up to 16 GiB."
            }
            Note { width: parent.width; text: "Protected Apple Music streams can’t be opened in Local Atmos." }
        }
    }
}
