// SPDX-License-Identifier: GPL-3.0-only
import QtQuick
import QtTest
import "../qml" as Client

TestCase {
    name: "AppleMusicProfile"
    when: windowShown
    Client.ApplePlayer { id: player }

    function test_liveProfileIsPersistentBeforeNavigation() {
        compare(player.currentUrl, "")
        verify(player.persistentSession)
        compare(player.accountStatus, "unknown")
        verify(!player.signingIn)
    }

    function test_musicHostOnly() {
        verify(player.isMusic("https://music.apple.com/th/login"))
        verify(!player.isMusic("https://music.apple.com.example.org/login"))
        verify(!player.isMusic("http://music.apple.com/th/login"))
        verify(!player.isMusic("https://account.apple.com/"))
    }
}
