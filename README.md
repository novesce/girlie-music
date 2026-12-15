# Girlie Music

Girlie Music is an independent Apple Music desktop client for Linux. Search
the catalog, open your Apple Music library, queue songs and
control playback from KDE. Use [NAP](https://github.com/novesce/nap) for
live stereo processing or render a local Atmos track for headphones.

The application core is C# on .NET 10. Qt Quick supplies the interface and
Qt WebEngine hosts Apple’s MusicKit player behind the desktop controls.
A small native bridge connects Qt and Linux media controls to the app.
The separate NAP renderer is written in Rust.

## Install on Arch Linux or CachyOS

Run the installer as your desktop user. It builds the release, runs the
tests and installs the application, icon and launcher under your home folder.

```bash
sudo pacman -S --needed git base-devel cmake ninja pkgconf dotnet-sdk qt6-base qt6-declarative qt6-svg qt6-webengine qt6-multimedia qt6-multimedia-ffmpeg glib2 json-glib ffmpeg
git clone https://github.com/novesce/girlie-music.git
cd girlie-music
./install.sh
~/.local/bin/girlie-music
```

Launch **Girlie Music** from the application menu after installation.
If you installed .NET 10 in `~/.dotnet`, you can skip the system SDK package.
The app needs the .NET 10 runtime at launch. Use a Qt 6.10 or newer build
with Qt Quick Controls, dialogs, WebEngine Quick and multimedia. For the
intended appearance, install Adwaita Sans and fonts for your preferred languages.

### Apple Music

1. Click **Sign in** in Girlie Music, or start with
   `~/.local/bin/girlie-music --sign-in`. Use the Apple Account with an
   active Apple Music subscription. Enter your details and complete
   verification only in Apple’s form inside Girlie. A login in Firefox or
   another app belongs to a separate session.
2. Open **Apple Library** to see your songs. You can filter the loaded
   songs or load the next 50. An upload without a matching catalog ID
   appears dimmed. Girlie reads songs on demand and clears this view on
   sign-out. Local favorites, playlists, queue and history are separate.
3. Play from **Discover**, **Apple Library**, a playlist or **Search**
   (**Ctrl+K**). Use the desktop controls for playback. The web view is
   visible for Apple’s account pages, radio and explicitly opened links.

The **TH** button selects a region for charts and search. The playback
engine checks the [storefront tied to your subscription](https://developer.apple.com/documentation/applemusicapi/get-a-user%27s-storefront)
and switches its player to that region when needed. This leaves both
your chart choice and your Apple Account country unchanged. Apple can
still limit availability for individual songs.

Catalog previews are off by default. Turn on **Preferences → Playback →
Allow Apple Music previews** to hear samples without a subscription.
If full songs are unavailable, check your Apple Library, subscription and
Widevine installation. Click **Account** in Apple Library to manage the
Apple session.

Streaming needs a Qt WebEngine build with AAC support. Protected playback
may also need a compatible, separately installed Widevine CDM. See the
[Qt playback requirements](https://doc.qt.io/qt-6/qtwebengine-features.html#html5-drm).
On Linux x86-64 Girlie Music checks standard Chromium, Google Chrome and
Vivaldi component directories. To specify a local installation, run

```bash
GIRLIE_WIDEVINE=/absolute/path/to/libwidevinecdm.so ~/.local/bin/girlie-music
```

Girlie uses a persistent Qt WebEngine profile. The project ships no CDM,
Apple credentials or audio. Streaming depends on Apple's MusicKit instance
and browser support. Changes to Apple's player may affect compatibility.

On Qt WebEngine builds based on Chromium 134 through 140, a
[WebAuthn capability check can hang after email entry](https://github.com/qutebrowser/qutebrowser/issues/8930).
Girlie uses Apple's password flow on those versions. This disables
passkeys and hardware security keys inside Girlie only. Apple still
controls verification. To try the engine’s normal WebAuthn support, run
`GIRLIE_WEBAUTHN=1 ~/.local/bin/girlie-music --sign-in`. On other
versions, set `GIRLIE_WEBAUTHN=0` to opt into the workaround.

### Downloads and offline FLAC

Open **Downloads** in the sidebar or press **Ctrl+7**. Paste a direct
HTTPS audio link and click **Save FLAC**, or use **Choose file** to
import an unprotected recording from your computer. Click a saved track
to play or pause it. The saved list, seek and transport controls work
offline without an Apple account. Launch directly into Downloads with
`~/.local/bin/girlie-music --downloads` to defer loading the Apple player
and catalog until you use them.

**Open folder** shows the files in the system Music directory under
`Girlie Music` (usually `~/Music/Girlie Music/`). The list is built from
the FLACs in that folder. Refresh it after moving or renaming files.
Duplicate names get a number. Cancelling a transfer discards its temporary
files and leaves completed songs alone.

- Use files you have permission to download. The link must return a
  complete audio file over HTTPS. Downloads use a separate connection
  without browser cookies. Signed download links work until they expire.
  Apple Music song pages and protected subscription streams cannot be
  exported as FLAC. For subscription downloads, use
  [Apple’s offline listening options](https://support.apple.com/en-us/118288).
- Existing FLAC files are verified and copied unchanged. Girlie uses
  FFmpeg and ffprobe for WAV, AIFF, Apple Lossless (M4A), AAC, MP3,
  Ogg Vorbis and Opus. It keeps the source rate and channels and retains
  supported tags and cover art. Converting MP3 or AAC to FLAC cannot
  restore discarded detail. Float and higher-precision PCM convert at
  up to 24 bits.
- One file can be saved at a time. The source limit is 1 GiB and the
  output must be under 2 GiB. Allow space for both during a download.
  FFmpeg verifies the finished file before it appears in the list.

## Make it yours

- Press **Ctrl+Shift+P** to find a command by name and see its current key.
  **Ctrl+,** opens Preferences. Filter and reassign shortcuts with conflict checks.
- Adjust accent color, interface scale, row density, sidebar and featured
  release visibility. Save named profiles for different setups. Switching
  profiles preserves the current volume and Discord privacy choices.
- Use the song menu to play next, queue, add to a playlist, copy a link or
  find more by that artist. Reorder the queue with the arrow controls.
  Favorites, playlists, queue and listening stats belong to this installation.
  They are separate from your Apple cloud library.
- Sort lists by song or artist, and history by play count. The history
  setting controls new catalog plays. Clear history to remove existing stats.
- Use **Space** for play or pause, **Ctrl+Right/Left** to skip, **Alt+Right/Left**
  to seek ten seconds and **Ctrl+Shift+M** for mini mode. Set a sleep timer
  from the moon button. Desktop controls use MPRIS.
- Shuffle, repeat and automatic advance apply to native catalog selections.
  Apple controls its own queue when you browse and play directly on the site.

## Audio and local Atmos

| Source | Processing |
| --- | --- |
| Apple Music web player | Stereo from the web player. Choose Apex Horizon in the NAP panel for virtual speakers on headphones. |
| Local TrueHD Atmos or E-AC-3 JOC | NAP decodes audio objects and renders the virtual 7.1.4 speaker feeds to a two-channel headphone mix. |

**Apple Music streaming does not supply Atmos objects to Girlie Music.**
Apex Horizon spatializes stereo. Only the local file workflow decodes objects.

For live processing, [install NAP and enable its PipeWire routing](https://github.com/novesce/nap#install-on-arch-or-cachyos).
The panel reports the default NAP route, device, live preset and backend.
Individual apps can override the desktop route. Preset changes made here
are temporary and affect all apps routed through that NAP output. The installer
leaves your desktop audio configuration alone.

For local files, [install nap-atmos](https://github.com/novesce/nap#local-atmos-files)
in `~/.local/bin`, `/usr/local/bin` or `/usr/bin`. Open **Local Atmos** or
press **Ctrl+O**. Select an unencrypted 48 kHz TrueHD Atmos or E-AC-3 JOC
track, up to 30 minutes and under 512 MiB of encoded audio. MP4 and Matroska
containers up to 16 GiB require FFmpeg and ffprobe. The app plays the
rendered WAV after processing finishes. Allow around 2 GiB of temporary
space for long tracks. Use headphones and consider NAP Bypass to avoid
applying a second spatial effect to the binaural output.

Choose the local backend under **Preferences → Playback**.

- **Auto** tries native CUDA, or ZLUDA when `NAP_ZLUDA_DIR` is set. It can
  fall back to CPU.
- **CUDA** uses an NVIDIA GPU. **ZLUDA** uses an AMD GPU with the
  [experimental ZLUDA setup](https://github.com/novesce/nap/blob/main/ZLUDA.md).
  Build nap-atmos with `nvcc` for ZLUDA. Explicit ZLUDA selection defaults
  to `~/.local/opt/zluda` if no directory was configured.
- **CPU** works without GPU drivers. GPU acceleration covers binaural
  mixing. Decode and setup costs can make a complete CPU render faster.
  The local player shows the backend used for each file.

## Discord Rich Presence

Sharing starts **off**. Open **Preferences → Discord Rich Presence** with
Discord desktop running and enable **Share listening activity**. The
public application ID is prefilled. Forks can use their own ID from the
[Discord Developer Portal](https://discord.com/developers/applications).
A bot token and client secret are unnecessary.

The optional listening activity shows the song, artist, playback time,
Apple Music link and optional cover art. Pausing or stopping clears the
activity. Local file playback stays private unless you explicitly enable
local titles. File paths are excluded. Discord's activity privacy settings
also control visibility. The app uses the
[desktop RPC protocol](https://docs.discord.com/developers/topics/rpc)
over a local Unix socket and retries when Discord restarts.

## Storage and development

Under standard XDG defaults, Girlie Music keeps its library at
`~/.local/share/girlie-music/library.json` and chart metadata under
`~/.cache/girlie-music/`. Catalog searches go to Apple's public search
service on submission. The chart cache excludes search queries and audio.
Settings use Qt's configuration storage. Closing the app removes the current
temporary local render on a normal exit.

```bash
./build.sh
./install.sh --no-build
dotnet run --project tests/Tests.csproj -c Release
./tests/check-player.sh  # also requires Node.js 22+ and qmltestrunner
```

The test suite uses synthetic catalog and MusicKit replies, disposable profiles,
mock NAP commands and an isolated Discord socket. See [verification](VERIFICATION.md)
for the additional integration checks.

Girlie Music is an independent project licensed under [GPLv3](LICENSE).
Apple Music, Dolby Atmos and Discord are trademarks of their respective
owners. The project has no affiliation with those companies.
