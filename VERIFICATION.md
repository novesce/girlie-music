# Verification

The release was tested on CachyOS x86-64 with .NET SDK 10.0.405, Qt 6.12,
Qt WebEngine 6.140 and FFmpeg 9.1. The managed tests run with warnings
treated as errors. Run `./build.sh` to rebuild the native bridge and run them.

## Desktop checks

- Search and charts returned 50 Thai tracks each. A cached chart opened
  in a separate temporary profile. The player remained unloaded until requested.
- Muted Apple Music previews played from song and album links. A multi-track
  album test exercised track selection, previous, next, seek, pause, resume
  and completion. A mismatched track ID did not start another song.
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

## Local object audio

The GUI opened the 48 kHz rendered WAVs from a local TrueHD Atmos track
using ZLUDA and an MP4 E-AC-3 JOC track using CUDA. These tests used a
private desktop without physical audio output. The NAP project documents
[CPU and GPU sample comparisons](https://github.com/novesce/nap/blob/main/VERIFICATION.md)
and end-to-end timings. Listening quality still depends on the headphones and listener.

## Remaining checks

The preview checks did not use an Apple account. Subscriber sign-in,
full-length protected playback and account-specific features still need
an authorized listening test. No feature or performance comparison with
other commercial players is claimed.
