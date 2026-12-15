# Verification

The release was tested on CachyOS x86-64 with .NET SDK 10.0.405, Qt 6.12,
Qt WebEngine 6.140 and FFmpeg 9.1. The managed tests run with warnings
treated as errors. Run `./build.sh` to rebuild the native bridge and run them.

## Apple Music sign-in and playback

- Reproduced Qt’s WebAuthn capability check timing out on a secure test
  page. The app-specific compatibility setting removed the unresponsive
  capability. Verified that a named persistent profile was active before
  loading Apple’s page.
- With an active subscription, confirmed in-app sign-in and the listener’s
  own songs in Apple Library. The player initially returned 90-second
  previews in a different storefront. Loading the subscription storefront
  produced protected songs over three minutes long. A 200-second track
  played beyond three minutes.
- Restarted from the installed desktop launcher with the same profile and
  started another full-length song through the native Discover controls.
  This verifies this configuration. Apple, account or browser changes may
  affect results. Tests never require login information in this repository.
- With a fresh, signed-out profile, selecting a catalog song brought up
  Apple’s login with the selection retained. With previews explicitly
  enabled, verified the selected ID, next song, seeking and pause.
- Run `./tests/check-player.sh` with Node.js 22+, Qt Test, qmake6 and
  dbus-run-session. It runs offline using disposable storage, simulated
  MusicKit responses and the real QML player component. Tests cover
  sign-out, superseded queue requests, storefront mismatch, invalid
  responses, library metadata and switching from preview to protected audio.

To repeat the subscriber check, sign in within Girlie, open Apple Library,
and play a catalog song longer than three minutes. Check progress beyond
90 seconds, restart and play from Discover. The chart region may differ from
the account region. Keep previews off during this check.

## Desktop checks

- Search and charts returned 50 Thai tracks each. A cached chart opened
  in a separate temporary profile. The player remained unloaded until requested.
- In the complete app, a manually queued song followed the first preview,
  two history entries appeared and the explicit queue emptied.
- Checked favorites, playlist creation with a first song, queue reordering,
  mini mode, the command palette, accent and scale changes, saved profiles,
  keyboard reassignment and collision feedback.
- The installed desktop launcher registered its MPRIS service. Separate
  D-Bus checks covered playback actions, volume, metadata and seek bounds.
- Discord accepted the application ID in a local handshake. Activity frames,
  artwork selection, timestamps, ping, pause, disable and local-track privacy
  were tested against an isolated socket. No listening status was posted
  to a real Discord account.

## Downloads

- The managed suite compares decoded PCM hashes for stereo 16-bit WAV
  and 24-bit ALAC against the resulting FLAC files. It also checks
  byte-identical FLAC copying, artist and title tags, AAC import and
  rejection of corrupt files, web pages and playlists. FFmpeg and ffprobe
  must be installed to run the audio checks.
- A simulated HTTPS server covers redirects, blocked downgrades, size
  limits, partial downloads, cancellation, filename collisions and
  rebuilding the list from disk.
- In an isolated desktop session, a local HTTPS server redirected the
  running app to a generated ALAC track. The app saved the FLAC, imported
  a WAV from disk and played both through the native controls. No Apple
  account or physical audio output was used in this test.

## Local object audio

The GUI opened the 48 kHz rendered WAVs from a local TrueHD Atmos track
using ZLUDA and an MP4 E-AC-3 JOC track using CUDA. These tests used a
private desktop without physical audio output. The NAP project documents
[CPU and GPU sample comparisons](https://github.com/novesce/nap/blob/main/VERIFICATION.md)
and end-to-end timings. Listening quality still depends on the headphones and listener.

## Limits

The streaming checks used one Linux installation and an active subscription.
They do not establish support for all regions, security keys, catalog items,
or uploads without catalog matches. No feature or performance comparison
with other commercial players is claimed.
