# Verification

The C# app and managed tests target .NET 10 and treat compiler warnings
as errors. Automated account tests use synthetic responses. Earlier live
checks are identified separately below.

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
tests if FFmpeg or ffprobe is missing. The second command exercises the
Apple playback adapters with simulated page and MusicKit responses and
the Cider bridge with in-memory plugin fixtures.

- **Apple Music** checks windowless playback and reconnection, the explicit
  sign-in window, resuming the requested song, parsing shared song links,
  matching the subscription storefront while keeping the selected chart
  region, rejecting non-player origins, reconnecting after the player
  closes and handling previews. Library tests cover album and playlist
  links, tracks without catalog matches, favorite filters and pagination.
  Radio tests cover the subscription region,
  canceling a delayed start, pausing and rejoining a station, switching
  stations, switching back to songs and ignoring track boundaries.
- **Video tests** check catalog types, shared links, switching storefronts,
  sign-in, distinguishing video from animated cover art, controls,
  one end event per video and returning to windowless audio.
- **Progressive playback** checks delayed and incomplete HTTP bodies,
  forward seeks, cancellation, cleanup, codec identification, reuse of
  an in-progress transfer for an offline save and all four filename
  patterns. The optional media tests hold back part of a FLAC or ALAC
  file until libmpv has started playing through a silent output.
- **Desktop playback** checks MPRIS transport commands, track IDs, seek
  bounds, shuffle, repeat, volume, radio capabilities and metadata.
  Synthetic WAV and FLAC tracks exercise source sample rate and
  channels, pause, seek, replay, replacement,
  end-of-track and error recovery.
- **Theme file tests** check palette and translucency round trips, legacy
  imports, opacity bounds, contrast adjustments and exclusion of account data.
- **Library and sharing** checks catalog responses, playlists, favorites,
  queue order, playback history and Discord activity over a test socket.
- **Source matching** checks song IDs, Unicode file names, artist and
  album matching, ambiguous copies, symbolic links, files removed after
  indexing and priority for explicit HTTPS links.
- **Download tests** check redirects, cancellation, partial responses,
  collision handling and saved track associations. The encoder tests
  compare decoded PCM hashes for 16-bit WAV and 24-bit ALAC, check AAC
  conversion and verify that an existing FLAC stays byte-identical.

## Music tools

- The room tests use a loopback listener with a temporary invitation.
  They check unauthorized requests, a foreign origin, malformed links,
  restricted controls, valid song requests and shutdown.
- Synthetic listening tests cover LRC parsing, timing, seeking boundaries,
  smart playlist rules, local storage and simulated LRCLIB responses.
- Output tests use simulated devices to check routing to a selected sink,
  default fallback and the separation of unrelated playback streams.
- The catalog tests verify fallback to public search after a rejected
  developer token. They also exercise the chart cache across a change
  from a connected API session to a session without credentials.
- Synthetic library requests exercise song, video and album additions,
  delayed acknowledgements and cancellation. These tests leave real
  Apple Music libraries unchanged.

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

## Private Gecko runtime

`FirefoxRuntimeTests` checks runtime selection, invalid overrides and
separate Nightly and stable profile paths. `GeckoInstallerTests` checks
archive selection, signature status parsing, key fingerprints, invalid
signatures and build metadata. A matching build requests only the listing
and metadata. Invalid or missing metadata must still go through archive
verification. `GeckoScheduleTests` checks the timer, launcher paths,
retry limits and protection of unrelated unit files. These tests use fixtures.

On a systemd desktop, enable monthly checks in **Preferences → Private Gecko**.
Use `systemctl --user list-timers girlie-music-gecko-update.timer` to verify
the first day of the next month. Disable and re-enable the timer to check
that the setting persists. The following checks validate the generated
units and the local schedule without triggering an update.

```sh
systemd-analyze --user verify girlie-music-gecko-update.timer girlie-music-gecko-update.service
systemd-analyze calendar --iterations=3 '*-*-01 00:00:00'
```

For a live installation test, run `girlie-music --install-gecko` under
a fresh user data directory. Check that the `current` symlink resolves
to a verified Nightly release. Repeating the install should keep that
build selected. On a signed-in desktop the private Nightly build
`20261216095257` passed the read-only library checks below. This check
did not test protected playback.

## Firefox library fallback

With no developer credentials, start `girlie-music --library`. A saved
player sign-in should load your library without a visible browser or
autoplay. Check the Songs, Albums, Artists and Playlists tabs, then
Girlie favorites and Radio. For a signed-out profile, expect an Apple
sign-in action and access to local favorites. Opening a view sends no
library changes.

`SignInTests` exercises hidden session reuse, direct API priority and
discarding replies after a disconnect. `AppleSessionTests` uses synthetic
responses for library, favorites and playlist requests, including cancellation
and failed writes. `tests/session.test.mjs` runs the browser adapter against
a simulated MusicKit instance and checks the allowed routes, account changes
and data returned to Girlie.

A read-only test with a signed-in Firefox profile and no API keys loaded
songs, albums, artists, playlists, favorites and regional stations. It also
read a song’s favorite status. Playback stayed stopped. Mutations through
this adapter have only been tested with simulated responses.

## Apple Music API

API access and subscription playback have separate authorization paths.
The managed suite uses in-memory HTTP handlers. It needs no Apple account,
MusicKit key, desktop keyring or connection to Apple.

- `AppleApiTests` checks request method, origin, bearer authorization and
  Music User Token scope. A synthetic Thai subscriber browsing Japanese
  charts exercises the separation between storefront and catalog region.
  Search cases cover punctuation, Unicode, empty results and video IDs.
  Invalid credentials, canceled calls, malformed JSON, invalid storefronts,
  HTTP errors and simulated timeouts exercise failure handling. The tests
  check that synthetic tokens and private error details stay out of
  exceptions and console output.
- `AppleCredentialsTests` signs a developer token with a temporary P-256 key
  in memory. It verifies the ES256 signature, encoding, IDs and 30-day
  lifetime, rejects the wrong curve, checks saved credential parsing and
  inspects the fixed `secret-tool` arguments without starting it.
- `AppleConsentTests` uses an ephemeral loopback listener and synthetic
  credentials. It checks origin and session validation, encrypted replies,
  replay rejection, cancellation, denial and cleanup.
  `tests/consent.test.mjs` simulates the browser and MusicKit, including
  the click to authorize and the encrypted return to Girlie. Neither test
  confirms that Apple accepts a particular developer token or browser origin.
- `AppleApiCollectionsTests` exercises resource IDs, pagination, incomplete
  favorites and delayed confirmation of adds and removals.
  `ApplePlaylistsTests` checks editable playlists, creation and appending
  songs using simulated requests. Local tests cover merging favorites by
  catalog ID, unmatched songs and queue order.

For an optional live check, open **Preferences → Set up API**. Try a
developer token with **Use once**, check catalog search, then quit and
reopen. A preexisting saved connection should be unchanged. To test
personal access, choose **Authorize with Apple**, allow the popup and
approve access on Apple's page. Return to Girlie, select **Use once** and
open **Apple Library**. Check that changing the chart region leaves your
library intact. Use a separate test keyring for **Check and save**,
**Load saved** and **Forget**. Check that a locked keyring lets startup
continue and that Forget removes the saved item. Keep tokens and private
keys out of screenshots, shell commands and test fixtures.

## Studio and signal routing

`StudioTests` generates a 48 kHz stereo impulse, opens it with Girlie’s
impulse reader and checks identical channels and the calibrated response
of all ten bands against the selected curve within 0.25 dB. The spectrum
test feeds opposite-polarity 1 kHz stereo samples and silence directly to
the FFT. It also rejects invalid monitor names and checks the capture
command for disabled automatic links, fallback and reconnection. These
tests never start a recorder or connect to the desktop sound server.

For a manual check with a test audio session, play a local file in Girlie.
Open **Music tools → Audio studio**, choose **Warm** and press **Apply EQ**. Reopen Studio
and check the ten slider positions. Start **Live spectrum**. In the
PipeWire graph, confirm that the meter’s only inputs come from the left
and right monitor ports on Girlie’s private effect sink. A separate app
playing to its normal output should stay on that output. Minimize Girlie
or close Studio and check that the meter disappears. Repeat with
**Bypass** and verify that the spectrum is unavailable until an effect
is active again.

## Earlier desktop checks

The following observations predate the native Apple Music API and Studio
controls. They describe individual test runs and cannot establish current
account access, keyring behavior or spectrum routing.

### Firefox and spatial effects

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

### Desktop checks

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

### Earlier playback and library checks

The following observations predate the direct REST library. They document
the previous player and desktop tests. They do not verify live Apple API
access with the new credential dialog.

### Library, typography and radio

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
The test confirmed that pausing through MusicKit stopped the live stream.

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

### Desktop playback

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

To repeat the playback check, leave previews disabled and use
**Preferences → Player sign-in**. Keep account details in Apple’s form.
Choose a song longer than three minutes in Discover. Check the duration,
let the song play past 90 seconds without seeking, then try pause, resume
and seek.

## Cider plugins and appearance

The managed suite checks Cider manifests, archive paths, storage, removal,
sandbox arguments and command validation. Run these focused checks with
the [optional runtime](README.md#cider-plugins) on a local X11 or XWayland
display. The second command starts the isolated worker with a synthetic
plugin and checks command registration, a pause request and a text copy
request after a track change. It needs no Apple account or live playback.

```bash
node --test tests/cider.test.mjs
GIRLIE_TEST_CIDER=1 dotnet run --project tests/Tests.csproj --configuration Release
```

- Press **Ctrl+Alt+X**, use **Open folder** on [Phrase tools](examples/cider)
  and install it. Check that **Replay 12 seconds** appears in **Ctrl+Shift+P**
  only while the plugin runs. Try it on a seekable song with playback
  permission off, then stop and rerun with permission on. Only the second
  attempt should seek. Decline **Copy track and artist** during catalog
  playback and check that the clipboard stays unchanged.
- In an offline WebKitGTK worker on Xvfb, [Centered Lyrics](https://marketplace.cider.sh/plugins/20)
  showed the current and upcoming synthetic lyric lines and
  [Better Visualizer](https://marketplace.cider.sh/plugins/30) drew six bars
  from simulated spectrum levels. To test live levels, apply a Girlie EQ
  or spatial effect, allow spectrum sharing and open **Now Playing**.
- Under **Preferences → Appearance → Customize**, edit a swatch, press
  **Esc** and confirm the draft was discarded. Apply a new palette, enable
  **Window translucency**, change opacity and export the theme. Reimport
  after choosing another palette. Verify the colors and opacity return,
  text stays opaque and the window stays solid without compositing.

## Listening tools and network output

- The C# suite checks signed Last.fm requests with simulated responses,
  session handling, pause and seek accounting, replay and keyring separation.
  For a live check, use a test account and turn each sharing switch on
  independently. Scrobbling changes the connected account’s history.
- Check the lyric editor with a local test song. Enter two lines and a
  companion line, tap F8 on each cue, save and export. Reopen immersive
  lyrics and click the second line. Check the resulting playback position.
- Import a renamed example plugin. Check that disabling it removes its
  commands from the palette and that removing it survives a restart.
  Automated tests cover malformed files, duplicate fields, allowed actions,
  clip boundaries and seek throttling.
- Room tests use loopback and synthetic tracks. They cover permission checks,
  stale queue revisions, command validation and the mobile browser controls.
- The test suite checks RAOP module resolution, Cast discovery records,
  media payloads, relay access checks, HTTP streaming and shutdown. These
  checks do not need a receiver. For hardware testing use a trusted network
  and a test track. Discover each speaker separately, select it, change
  tracks and confirm sound. Check that other desktop apps retain their
  outputs. Stop casting and discovery, then verify that the temporary
  nodes are gone and the system default has not changed.
