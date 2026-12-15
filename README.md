# Girlie Music

Girlie Music is an independent Apple Music desktop client for Linux. Search
the catalog, play a song through Apple’s web player, queue the next one and
control playback from KDE. Use [NAP](https://github.com/novesce/nap) for
live stereo processing or render a local Atmos track for headphones.

The application core is C# on .NET 10. Qt Quick supplies the interface and
Qt WebEngine hosts Apple Music. A small native bridge connects Qt and Linux
media controls to the app. The separate NAP renderer is written in Rust.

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

Press **Ctrl+K** and enter a song, artist or music.apple.com link. The
storefront button starts at **TH**. Changing it selects the charts and
search region. Your Apple account controls the storefront used by the web player.

Open **Account** and sign in on Apple’s page for subscriber features.
The Apple Music page also gives you access to the web library and radio.
Availability depends on your account, region and browser support. Girlie
Music shows when the player reports a preview. If Apple changes its web
controls or needs a click, use the visible player to continue.

Streaming needs a Qt WebEngine build with AAC support. Protected playback
may also need a compatible, separately installed Widevine CDM. See the
[Qt playback requirements](https://doc.qt.io/qt-6/qtwebengine-features.html#html5-drm).
On Linux x86-64 Girlie Music checks standard Chromium, Google Chrome and
Vivaldi component directories. To specify a local installation, run

```bash
GIRLIE_WIDEVINE=/absolute/path/to/libwidevinecdm.so ~/.local/bin/girlie-music
```

No CDM, account credentials or media files are distributed with the app.
The web player uses its own persistent Qt WebEngine profile. A subscription
does not guarantee playback in every embedded browser. Full subscriber
playback has not yet been verified.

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
```

The test suite uses synthetic catalog replies, local temporary storage,
mock NAP commands and an isolated Discord socket. See [verification](VERIFICATION.md)
for the additional integration checks.

Girlie Music is an independent project licensed under [GPLv3](LICENSE).
Apple Music, Dolby Atmos and Discord are trademarks of their respective
owners. The project has no affiliation with those companies.
