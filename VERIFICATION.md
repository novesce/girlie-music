# Verification

The C# client was tested on CachyOS x86-64 with .NET SDK 10.0.405,
Avalonia 11.3.23, FFmpeg 9.1 and Node.js 26.14.0. The application and
managed tests treat compiler warnings as errors.

## Repeatable checks

From the repository root, install the dependencies in the
[README](README.md), plus Node.js for the JavaScript tests. Run both commands.

```bash
GIRLIE_TEST_MEDIA=1 ./build.sh
./tests/check-player.sh
```

The first command runs the managed suite and builds the release. With
the environment variable set, the media checks use a private D-Bus
session and a silent libmpv output. Check the output for skipped codec
tests if FFmpeg or ffprobe is missing. The second command tests the four
Apple player adapters with simulated page and MusicKit responses.

- **Apple Music** checks windowless playback and reconnection, the explicit
  sign-in window, resuming the requested song, parsing shared song links,
  matching the subscription storefront while keeping the selected chart
  region, rejecting non-player origins, reconnecting after the player
  closes and handling previews. Library tests cover album and playlist
  links, tracks without catalog matches, favorite filters, pagination,
  stale requests and sign-out. Radio tests cover the subscription region,
  canceling a delayed start, pausing and rejoining a station, switching
  stations, switching back to songs and ignoring track boundaries.
- **Videos** checks catalog types, shared links, switching storefronts,
  sign-in, selecting the video rather than animated cover art, controls,
  one end event per video and returning to windowless audio.
- **Progressive playback** checks delayed and incomplete HTTP bodies,
  forward seeks, cancellation, cleanup, codec identification, reuse of
  an in-progress transfer for an offline save and all four filename
  patterns. The optional media tests hold back part of a FLAC or ALAC
  file until libmpv has started playing through a silent output.
- **Desktop playback** checks MPRIS transport commands, track IDs, seek
  bounds, shuffle, repeat, volume, radio capabilities and metadata. Synthetic WAV and FLAC tracks exercise
  source sample rate and channels, pause, seek, replay, replacement,
  end-of-track and error recovery.
- **Theme files** checks round trips, allowed appearance fields, validation
  and keeping account details out of exports.
- **Library and sharing** checks catalog responses, playlists, favorites,
  queue order, playback history and Discord activity over a test socket.
- **Source matching** checks song IDs, Unicode file names, artist and
  album matching, ambiguous copies, symbolic links, files removed after
  indexing and priority for explicit HTTPS links.
- **Downloads** checks redirects, cancellation, partial responses,
  collision handling and saved track associations. The encoder tests
  compare decoded PCM hashes for 16-bit WAV and 24-bit ALAC, check AAC
  conversion and verify that an existing FLAC stays byte-identical.

## Song switching

The JavaScript tests simulate an adjacent match, insertion at the end of
a queue, a different upcoming item, a rejected insert or skip, a changed
media type, preview-only playback, radio and a newer selection arriving
while an insert is pending. The tests verify the selected ID and whether
the player needed to pause or replace its queue.

With a warm, authorized in-memory `IMusicSurface`, we timed 11 requests
per condition from `ApplePlayer.PlayTrack` to the matching playing state.
The median recognition time with a simulated 150 ms readiness delay fell
from 301 to 181 ms. At 350 ms it fell from 601 to 361 ms. An immediately
ready player stayed at 0.2 ms. Girlie polls more frequently during the
first 1.5 seconds of an authorized start and near the end of a song.
These measurements exclude the network, actual playback and rendering.

## Android integration

The managed suite uses temporary files and simulated tool output for
the APKM checks. It covers the signing certificate pair, app ID, ABI,
split versions, missing or duplicate entries, cancellation and cleanup.
Tests reject untrusted song IDs, phone serials, unrelated emulator names
and paths, and playback commands when another app has a media session.
The tests never install an APK or use an Apple Account.

For a live smoke test, follow the [Android setup](README.md#apple-music-for-android).
With an empty Android 15 x86-64 profile and KVM, the installer verified
and installed the base, x86-64 and xhdpi APKs from Apple Music 7.1.0-beta
(1629). Android reported successful launches for the app and a catalog
song link while another emulator was connected. The original profile
was left alone. On the basic Android 15 image, an account sign-in attempt
returned to the app without completing authentication. On the Google
Play Android 15 image (revision 9), the installed desktop launcher
created a separate profile, installed the same three splits and opened
Apple Music. The subscriber confirmed their library appeared after
sign-in. Both images shipped WebView 124.0.6367.219. The different
outcomes do not establish which system component affected sign-in.

During a live test, the Android player reported a paused position of
104.6 seconds and resumed playback there. The listener confirmed audio
after Bluetooth reconnected. Android's media mixer reported −33 dB at
5/15 and 0 dB at 15/15. After a gradual increase, a simultaneous
sample of the emulator and the Linux output sink input showed RMS
levels within 0.1 dB. This describes the signal at that point in the
audio path. It does not establish equal perceived loudness on different
tracks, the subscription codec, or offline playback. The volume dialog
was also tested against a simulated ADB service at 1060 × 700.

### Media sessions and handoff

Session tests cover the Apple media-button owner, Google Search’s idle
session, conflicting players, inactive entries, missing metadata,
malformed reports and elapsed-time extrapolation. A private Xvfb and
D-Bus session used a simulated ADB service and silent audio output to
check the main player, MPRIS, play/pause, previous, next, stop, a second
click on a download and a song started externally in Android. A local
FLAC file stayed unopened while the pause response was delayed by
300 ms and when Android refused to pause. Once desktop playback started,
desktop Pause and Play sent no Android commands.

Android supplies a comma-separated description. Titles or artist names
containing a comma followed by a space can be split incorrectly.
The session checks cannot verify subscription entitlements or the codec
of the downloaded track.

### Download list and shared music

The managed tests cover hidden launch flags, Android screen parsing,
download markers, Unicode, controls obscured by the mini player and
rejection of foreign windows and forms. Shared folder tests exercise
the transfer commands against temporary directories, including filename
quoting, conflicts, linked files and interrupted transfers.

An isolated 980 × 698 desktop session with simulated ADB output showed
the first-use APKM prompt on a missing install. With synthetic songs,
the list forwarded a click to the matching row. Only the song with a
matching local file offered **Local copy → FLAC**. Saving that copy
sent no playback tap. Both that action and **Save as FLAC** in the
shared folder preserved the decoded samples of a generated 48 kHz WAV.

On the dedicated Google Play emulator, a restart with `-qt-hide-window`
kept the 48 kHz audio output registered and left no visible emulator
window. A refresh found one downloaded song with playback paused.
This check did not start the song or disconnect the network. Test WAV
files copied in both directions and matched byte for byte. A second
sync recognized both as unchanged.

### Android audio timing

On this Linux test system, a steady 997 Hz stereo tone revealed short
gaps even while PipeWire and the desktop processor reported zero buffer
misses. We used a 48 kHz Android AudioTrack in separate clean Android 15
Google Play profiles, each routed to a silent PipeWire output. No Apple
account, music or Bluetooth device was involved in this tone test.

To compare waveforms, ignore the first and last 50 ms. For each sample,
measure the difference between the sum of its two neighbors and
`2 × cos(2π × 997 / 48000)` times the sample. Count differences over 5%
of the median 1 ms RMS, grouping detections within 2 ms of one another.
The original configuration produced 92 groups in 8.9 seconds. At 48 kHz,
a 50 Hz emulator audio timer, 4096 samples and a 144 ms PulseAudio latency
request, one group remained in 30.9 seconds. There were no full 1 ms
level drops below 60% of the median in that run. A repeat had one
43 ms gap near startup and no further breaks over the next 25 seconds.
These measurements include the monitoring path. They do not rule out
brief startup glitches or occasional clicks under load.

An accepted link does not prove playback. To test a subscription, check
that the Android library shows your music, play a song past 90 seconds
and check its quality indicator in Apple Music. Try the Android controls
on Girlie’s Downloads page. Download a song, disconnect the virtual
device from the network and play it from **Library → Downloaded**.
Re-enable networking afterwards.

The optional native loader tests exercise pinned sources, SHA-256
validation, cancellation, concurrent installs and rejection of symlinks
and unexpected files. On the test PC, the isolated loader opened
`libCoreFP.so`, `libstoreservicescore.so` and `libandroidappmusic.so`.
This only tests library loading. No account or media enters that worker.

## Girlie favorites

Offline tests cover merging local and Apple songs by catalog ID, preserving
unmatched items and queue entries, and removing a local marker exactly
once. Simulated MusicKit tests cover batch reads, guest and origin checks,
explicit add and remove operations, delayed confirmations and sign-out
during a request. A 980 × 698 desktop fixture showed the local Sync action
and both shortcuts opening the same collection.

A separate, authorized live check selected one existing Apple library song
with a confirmed negative favorite flag. The player added the favorite,
read back a positive flag, removed it and verified the negative flag again.
A fresh player session verified the song was absent from Favorite Songs.
The test excluded existing device favorites. The automated suite never
writes to an Apple account.

## Firefox and spatial effects

The repeatable suite covers WebDriver endpoint parsing, player origin
checks, stream tags, stereo WAV validation, gain calibration and seeking
when Firefox reports an infinite media duration.

In a separate live check, Firefox 162 played a guest sample in headless
mode. With an authorized Firefox session and previews disabled, Girlie
reported protected playback of a 429-second song. Seeking to 102 seconds
advanced past 104 seconds and the player paused. Firefox initially
reported an infinite duration on the audio element. Girlie used the
MusicKit playback timeline until the element exposed a finite length.
This test used an isolated PipeWire output.

A private PipeWire server with a dummy sink received tagged and untagged
streams. Only the tagged streams moved through the effect. Switching
effects and bypassing worked during local playback and bypassing worked
during Firefox playback. All twelve privately supplied stereo responses
produced finite audio in both channels when fed synthetic noise. These
checks verify signal flow and do not measure subjective sound quality.

## Desktop checks

In an isolated X11 session, the client displayed a cached Thai chart.
A generated WAV named with the first song’s catalog ID was placed in
the test Music folder. Clicking the download arrow saved one FLAC
without opening an input dialog. A check mark appeared on the row and
the saved file appeared in Downloads. The test used synthetic audio.
The Preferences and mini player views were also opened.

The installed desktop process registered its MPRIS service and loaded
Avalonia. Its process mappings contained no Qt libraries.

A desktop test streamed a generated 24-bit, 96 kHz FLAC over an isolated
HTTPS server. The server withheld the end of the file while the test
clicked the download arrow beside the playing track. One GET produced
both playback and a byte-identical offline file. This used no Kapple
process and no subscription audio.

## Library, typography and radio

With an authorized session, the release player fetched the Favorite Songs
playlist, resolved an album from a favorite song, browsed library artists,
albums and playlists, and loaded live radio stations. These checks did
not modify favorites. Separate desktop fixtures
exercised the album grid, track list and back navigation without copying
account data into the repository.

A separate signed-in Firefox test loaded seven regional stations. With
previews disabled, Girlie played Apple Music 1, paused, rejoined the
broadcast and switched to a second live station. An isolated PipeWire
output showed audio during playback and zero connected streams after
each pause. Checking the output caught a case where pausing the media
element briefly changed the controls while the broadcast kept playing.
Girlie now stops the live stream through MusicKit when you pause radio.

On two live stations, Girlie received timed song metadata, matched the
song against the subscription catalog and read its favorite status.
Switching stations and pausing cleared the previous song. Rejoining
restored the current song. These radio checks made no account changes.

An isolated desktop test with a simulated Apple account saved a radio
song using the player heart, checked it in Girlie favorites and toggled
it with **Ctrl+L** in the mini player. Adapter tests cover multiple
editions, missing or ambiguous IDs and a late catalog response after a
song change, station switch or stop.

At 980 × 698 and 1440 × 804, check the expanded and collapsed navigation,
search, Discover, Radio, Downloads and the mini player. An isolated font
check resolved English, French and Thai to the bundled Google Sans and
Japanese, Chinese and Korean to Noto Sans CJK JP on the test system.

## Earlier desktop playback checks

On KDE Wayland, a cold launch with a saved Apple session followed by Play
and Next registered only the Girlie window with the window manager.
PipeWire reported active, unmuted stereo output for both selections.
Playback was paused after the check. An independent test with a fresh
profile and `--sign-in` opened the Apple form in a visible window.

### Music video check

An isolated, muted player using an authorized Apple session reported
a protected 273-second music video with a nonzero frame size. Playback
advanced, seeking to 100 seconds worked and pause stopped the video.
This was a check of one video and subscription.

### Earlier check of subscription duration

A subscriber signed in through the dedicated Apple Music window and
started a song in the desktop client. The player reported 200.08 seconds.
After resuming at 9.52 seconds, the playback position advanced past the
90-second preview boundary to 99.23 seconds. Pause and seek returned
the player to 9.52 seconds. This was a live check of one subscription
and track. The automated suites use no Apple account.

To repeat the check, leave previews disabled, sign in, open **Apple
Library** and start a song longer than three minutes. Check the displayed
duration and let the song play past 90 seconds without seeking. Confirm
that pausing, resuming and seeking work. Use **Apple Library → Account**
if you need to see the Apple player. Keep account details in Apple’s form.
