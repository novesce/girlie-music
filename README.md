# Girlie Music

Girlie Music is an independent Apple Music desktop client for Linux. Search
the catalog, browse Apple Music favorites by song, album, artist or playlist,
watch music videos, tune in to live radio and build playlists. Stream
your own lossless audio and save FLAC files for offline listening.

The desktop interface, library, queue, downloads and MPRIS controls are
written in C# with .NET 10 and Avalonia. Apple Music playback uses a
dedicated Firefox process with the Gecko engine and small JavaScript adapters. Ordinary audio
plays without a browser window. Direct audio links and offline files use
libmpv and work without Firefox or an Apple Account. Girlie runs without
Kapple Music or its engine.

## Install on Arch Linux or CachyOS

The installer targets **Linux x86-64**. Use an X11 desktop or enable
XWayland on Wayland. Install the build and playback dependencies first.

```bash
sudo pacman -S --needed git dotnet-sdk ffmpeg mpv dbus firefox util-linux fontconfig libx11 libice libsm libxrandr libxrender libxcursor xorg-xwayland
```

Spatial effects are optional. They use PipeWire's built-in stereo
convolver, `pw-cli` and `pactl`. On an existing PipeWire desktop, check
that `pipewire`, `pipewire-pulse` and `libpulse` are installed. For
Apple Music, use an up-to-date Firefox build with WebDriver BiDi and
protected media support. This release was tested with Firefox 162.

Build, test and install Girlie Music under your home directory.

```bash
git clone https://github.com/novesce/girlie-music.git
cd girlie-music
./install.sh
~/.local/bin/girlie-music
```

You can also launch **Girlie Music** from your application menu. The
installer leaves a running copy alone. To update, run `git pull --ff-only`
and `./install.sh` in the checkout, then restart the app. To try the
previous installed release once, launch with
`GIRLIE_RELEASE=previous ~/.local/bin/girlie-music`.

You need the .NET 10 SDK to build and the .NET 10 runtime to launch.
If you already have the SDK in `~/.dotnet`, you can omit `dotnet-sdk`.
The installer restores the managed dependencies through NuGet.
Girlie embeds [Google Sans](assets/fonts/GoogleSans.ttf) for the interface,
including Thai. Install system fonts for scripts outside its coverage.
On Arch, `noto-fonts-cjk` provides Japanese, Chinese and Korean glyphs.
No global font settings are changed.

## Play Apple Music

1. Click **Sign in** or start with `~/.local/bin/girlie-music --sign-in`.
   Enter your Apple Account details and verification code only in Apple’s
   sign-in form. Girlie uses a dedicated Firefox profile. Signing in to
   another browser or your regular Firefox profile leaves this session
   unchanged. After sign-in, Girlie closes the Apple window and reopens
   your session in the background. If a session expires, Girlie prompts
   you inside the app. Click **Sign in** to open Apple’s form.
2. Open **Library** with **Ctrl+1**. Browse songs, albums, artists and
   playlists. Choose an artist to see their albums in your library.
   Open an album or playlist to play its tracks.
3. Open **Girlie favorites** with **Ctrl+3** or **Ctrl+8** or launch with
   `girlie-music --favorites`. Switch tabs to see songs, albums, artists or
   playlists. **From favorite songs** groups the loaded songs by album or
   artist, even if you never starred those albums or artists separately.
4. Press **Ctrl+6** for **Radio**. Pick a station to listen inside Girlie.
   The public directory appears while the regional lineup loads. Live
   stations have play and pause controls. Seeking and skipping are
   unavailable during live radio.
5. Open **Videos** with **Ctrl+9** or start with `girlie-music --videos`.
   Choose an artist from the chart or search by title or artist. Switch
   between **Songs** and **Videos** to reuse a search. Apple Music video
   links also work in the main search box. Select a video or **Play all**.
   The video opens in a visible Apple player window. Control playback,
   volume and seeking from Girlie. Click the cover to show the window
   again or press **Ctrl+I** to check resolution. Choosing a song or
   station returns to windowless playback. Video availability depends on
   your subscription and storefront.

### Girlie favorites

Click the **heart** beside a catalog song, use its **…** menu or press
**Ctrl+L** for the current song. When signed in, this updates your Apple
Music favorites. A filled heart marks a saved song. Click again to remove
the favorite. Girlie checks the song’s status with Apple after each write.
If the result is uncertain, use **Refresh** before trying again.

**Songs** combines Apple’s Favorite Songs playlist with songs previously
saved on this device. Shared catalog IDs appear once. Choose **Sync** next
to a local song to add it to Apple Music. Girlie removes the local marker
only after Apple confirms the save. Opening this view never uploads old
favorites. When signed out, you can still view local favorites and choose
**Save on device** from a heart.

If Apple’s playlist is unavailable, Girlie checks favorite flags on songs
in your Apple library and shows a warning. Albums, artists and playlists
remain browse-only. The sync action covers catalog songs.

Use **Refresh** to check for changes. **Load more** fetches another batch.
Filtering, sorting and Play all use the loaded items. Songs that lack a
playable catalog ID appear as unavailable. Library views are held in
memory and cleared when the session ends. Tracks you explicitly queue,
save or play can still appear in local lists and history.

Use **Ctrl+K** to search or paste an Apple Music link. Song links, including
album links with a song ID in `?i=`, play directly and keep your queue.
Album, artist and playlist links open in Girlie. For a song with a known
album, **Song options → View album** opens its track list.

Normal playback and media keys stay in Girlie. **Library → Account**,
**Open in Apple Music** and links that require Apple’s own interface open
a visible Apple window. Switching to that window stops the current stream.
Choose a song or station in Girlie to return to windowless playback.

Full songs require an active Apple Music subscription, an authorized
player session and support for protected playback. The region button
beside search changes charts and search results. For playback, Girlie
checks your subscription’s storefront. Individual tracks may be unavailable
in that region.

**Previews are off by default.** Girlie pauses detected catalog previews.
To opt in, open **Preferences → Playback → Allow Apple Music previews**.
If you see a preview or a sign-in error, check that **Apple Library**
shows your own songs, confirm your subscription and try another song.
If the player closed, reopen **Apple Library**. The first launch can
take a little longer while Firefox downloads its Widevine component.
Girlie enables [protected media](https://support.mozilla.org/en-US/kb/enable-drm)
in its dedicated profile. It leaves your normal Firefox profile alone.
If you previously signed in using Girlie’s Chrome player, sign in again
unless you already used Girlie’s separate Firefox profile. Girlie does
not transfer cookies between browsers.

Girlie starts `/usr/bin/firefox` by default. For a different installation,
point `GIRLIE_FIREFOX` at the executable.

```bash
GIRLIE_FIREFOX=/absolute/path/to/firefox ~/.local/bin/girlie-music --sign-in
```

Girlie starts Firefox with a temporary [WebDriver BiDi listener](https://firefox-source-docs.mozilla.org/remote/Security.html)
on the loopback interface. Only run the desktop player in a trusted
local session. Girlie checks the Firefox process ID before navigating,
controls only its own top-level Apple Music tab and closes that Firefox
process when you quit. It never attaches to a sign-in frame. Firefox,
Apple credentials, protected audio and decryption modules are not bundled.

## Spatial effects

Press **Ctrl+,** and open **Spatial effects**. Choose **Import WAV** to
add one or more stereo impulse responses, then select an effect in the
list. **Bypass** returns to ordinary output. The setting starts off and
Girlie remembers changes on this computer. **Ctrl+I** shows the selected
effect alongside the playing track’s source information.

Use a stereo RIFF WAV up to four seconds long, sampled at 44.1–192 kHz
in 16-, 24- or 32-bit PCM or 32-bit float. The importer skips duplicate
filenames. The files stay on your computer. No commercial impulse files
are distributed with Girlie.

The filter applies separate left and right convolution with a shared
gain estimate for headroom. Start at a comfortable volume when comparing
effects. This is a stereo listening effect. It does not decode Dolby
Atmos objects or select Apple's binaural mix. When enabled, Girlie
starts a temporary PipeWire sink and routes its own Firefox and local
playback through it. Your system default stays unchanged.

## Stream lossless audio

For an unprotected **FLAC, ALAC in M4A, or PCM WAV** file, open **Downloads**
(**Ctrl+7**), paste a direct HTTPS link and choose **Stream**. The download
arrow beside the playing track saves it as FLAC using the same transfer.
You can switch songs while a save finishes. Cancelling a save leaves
playback running.

To match copies to Apple Music songs, configure [Sources](#set-up-the-download-button-beside-a-song).
Choose **Try lossless copy** from a matching song’s menu, or turn on
**Preferences → Lossless & offline → Prefer lossless copies**. It starts
off. When enabled, selecting a song tries the saved copy first, then a
configured source if no saved copy exists. If the source is unavailable
or fails the format check, Girlie uses the regular Apple player. Use
**Play from Apple Music** in the song menu to skip a match.

Girlie checks the audio codec with ffprobe and displays the source format,
bit depth and sample rate when known. **Ctrl+I** also shows buffer status.
These describe the file. They cannot establish how it was mastered or what
reaches a Bluetooth device. The Apple subscription player determines its
own stream quality. Girlie cannot request subscription ALAC, export
protected audio or obtain Apple offline licenses.

The C# player buffers up to 1 GiB in a private temporary file. Some M4A
files need the entire file before playback can begin. If the server omits
the file size, seeking can be limited to buffered audio until replay.
The temporary file is released when playback and any save have both
released the track. Only explicit saves are added to Downloads.

## Save and play FLAC files

Open **Downloads** with **Ctrl+7** or start directly in offline mode with
`~/.local/bin/girlie-music --downloads`. This defers loading the Apple
player and catalog. Click **Choose file** to import an unprotected
recording or paste a direct HTTPS audio link and click **Save FLAC**.
Click a saved song to play or pause it.

**Use unprotected music you have permission to save.** The download
button needs a separate audio source. It cannot export Apple Music
subscription streams, song pages or previews from your account.
Downloads use a separate connection without browser cookies.

### Set up the download button beside a song

Open **Downloads → Sources**. Choose a music folder, a JSON file of audio
links, or both. Click **Save and refresh**, then click the download arrow
beside a catalog song. A matching copy starts saving immediately. The
check mark opens the saved copy’s playback and folder controls.
Choose one of four filename patterns under **Preferences → Lossless &
offline**. The default is `{artist} - {title}`. Changes apply to future
song saves. Missing fields fall back to artist and title or just title.

Arrows in your accent color indicate matches. A gray arrow means Girlie found no copy.
Clicking it explains where to set up sources without prompting for a URL.

By default Girlie looks in your system Music directory when it is a
dedicated folder. For a local collection, use any of these naming patterns.

```text
123456789.flac
Artist - Song Title.wav
Artist/Album/01 - Song Title.m4a
```

The number in the first example is the Apple Music **song** ID. Use
**… → Copy catalog ID** on a song to get it. For an
album link ending in `?i=123456789`, use `123456789`. For a song link,
use the number at the end of its path.

A numeric filename takes priority over a name match. Artist and title matches ignore
case and common Latin accents. Album folders also require a matching album.
Girlie skips ambiguous matches, hidden entries, symbolic links and its own
output folder. Use **Save and refresh** after editing your sources.

For remote files, save a JSON object with unique song IDs as keys.
Replace the examples with your own IDs and direct HTTPS links.

```json
{
  "123456789": "https://audio.example/first.flac",
  "987654321": "https://audio.example/second.wav"
}
```

An explicit link takes priority over a local file. The link must return
a complete audio file. Keep the JSON file private if it contains signed
links and refresh expired links before trying again. Indexing reads
names and mappings without downloading audio.

### Formats and storage

- **Open folder** shows the saved FLACs in your system Music directory
  under `Girlie Music`, usually `~/Music/Girlie Music/`. Refresh the list
  after moving or renaming files. Renaming a file can break its link to
  the catalog song. Duplicate filenames get a number.
- Existing FLACs are verified and copied unchanged. FFmpeg and ffprobe
  handle WAV, AIFF, Apple Lossless in M4A, AAC, MP3, Ogg Vorbis and Opus.
  Conversion keeps supported tags and cover art. Converting a lossy file
  to FLAC cannot recover discarded detail. Float and higher-precision PCM
  convert at up to 24 bits.
- Girlie saves one file at a time. Input may be up to 1 GiB and output
  must stay below 2 GiB. Allow space for both files. Cancelling discards
  temporary files and leaves completed songs alone.

## Controls and preferences

| Action | Default shortcut |
| --- | --- |
| Search the catalog | Ctrl+K |
| Find a command | Ctrl+Shift+P |
| Open Preferences | Ctrl+, |
| Play or pause | Space |
| Previous or next song | Ctrl+Left / Ctrl+Right |
| Seek ten seconds | Alt+Left / Alt+Right |
| Adjust volume or mute | Ctrl+Up / Ctrl+Down / Ctrl+M |
| Apple Library | Ctrl+1 |
| Library albums, artists or playlists | Ctrl+Shift+A / Ctrl+Shift+I / Ctrl+Shift+L |
| Girlie favorites | Ctrl+3 or Ctrl+8 |
| Toggle the current song’s favorite | Ctrl+L |
| Live radio | Ctrl+6 |
| Music videos | Ctrl+9 |
| Go back or forward | Ctrl+Alt+Left / Ctrl+Alt+Right |
| Toggle the sidebar | Ctrl+B |
| Audio details | Ctrl+I |
| Show the queue | Ctrl+Q |
| New playlist | Ctrl+N |
| Toggle mini player | Ctrl+Shift+M |
| Open Downloads | Ctrl+7 or Ctrl+O |

Use **Preferences** to change the accent, interface scale, song density,
sidebar, featured banner, autoplay and history. Select a shortcut to
reassign it. Press **Esc** to cancel. **Profiles** save appearance,
playback preferences and shortcuts while leaving your Apple session,
preview choice and Discord settings alone.

In **Preferences → Appearance**, adjust sidebar opacity or turn on
**Reduce motion** to disable page transitions. Export a theme as JSON
to share the accent, scale, sidebar, featured banner and row density.
Importing a theme leaves your accounts, shortcuts and music folders alone.

The mini player stays on top and includes volume and the same favorite heart.
Click the current song title to inspect the source. For local playback,
Girlie reports the decoded sample rate and channel count when available.
Apple Music controls its stream quality. Girlie displays no estimated
bitrate or lossless badge for it.

Use the tray menu for transport, the mini player or **Quit**. **Preferences
→ Playback → Minimize to the system tray** is optional. Girlie keeps its
taskbar entry when it cannot confirm a working tray. Desktop players can
control shuffle, repeat and volume through MPRIS.

Girlie playlists, the queue and listening history stay on this device. Use
the moon button for a sleep timer. Shuffle, repeat and automatic advance
apply to songs selected in Girlie. Apple manages the queue when you start
playback directly in its player.

### Discord Rich Presence

Sharing starts **off**. With Discord desktop running, go to
**Preferences → Discord Rich Presence** and enable **Share listening
activity**. The public application ID is prefilled. Forks can supply
their own public ID from the
[Discord Developer Portal](https://discord.com/developers/applications).
Keep bot tokens and client secrets private.

Activity can show a song, artist, playback time, Apple Music link and
optional artwork. Pausing or stopping clears the activity. Local titles
stay private unless you enable **Share local track titles**. File paths
and local artwork stay off Discord.

## Data and development

With the standard Linux directory defaults, Girlie uses these locations.

| Contents | Location |
| --- | --- |
| Preferences, profiles and selected source paths | `~/.config/girlie-music/preferences.json` |
| Local playlists, device favorites, queue and history | `~/.local/share/girlie-music/library.json` |
| Dedicated Firefox profile and Apple session | `~/.local/share/girlie-music/firefox/` |
| Imported stereo impulse responses | `~/.local/share/girlie-music/impulses/` |
| Chart metadata | `~/.cache/girlie-music/` |
| Installed builds | `~/.local/lib/girlie-music/releases/` |

Keep the player profile private. Girlie sends catalog searches to Apple
when submitted. The chart cache excludes queries and audio.

```bash
./build.sh
./install.sh --no-build
dotnet run --project tests/Tests.csproj -c Release
GIRLIE_TEST_MEDIA=1 ./build.sh
./tests/check-player.sh
```

The optional media checks start a private D-Bus session and play synthetic
tracks through a silent output. The final command requires Node.js and
tests the Apple player adapters against simulated responses. These tests
do not verify live account access or subscription playback. See
[verification](VERIFICATION.md) for more detail.

Girlie Music is an independent project licensed under [GPLv3](LICENSE).
The [Google Sans font](assets/fonts/GoogleSans.ttf) is distributed separately
under the [SIL Open Font License 1.1](assets/fonts/OFL.txt). The library
browser draws on [Kapple Music’s MusicKit approach](https://github.com/Kapy2003/Kapple_Music/blob/64d0bfedda03c5b2bf5c266443fb979a3be8c895/electron/src/engine-playback.js#L6697-L6724).
Girlie also includes C# ports of the progressive reader and writer from
[Kapple’s streaming cache](https://github.com/Kapy2003/Kapple_Music/blob/960e32754902793c96960c574e6f425f97d2aad4/engine/core/diskcache/diskcache.go)
and the filename rules from
[Kapple’s export templates](https://github.com/Kapy2003/Kapple_Music/blob/960e32754902793c96960c574e6f425f97d2aad4/engine/core/export/template.go).
See the [upstream MIT license and copyright notices](third_party/Kapple-Music/LICENSE).
Girlie is unaffiliated with Apple, Google, Discord or Kapple Music.

The favorite controls follow [Kapple’s song action](https://github.com/Kapy2003/Kapple_Music/blob/64d0bfedda03c5b2bf5c266443fb979a3be8c895/electron/src/engine-playback.js#L6209-L6255).
Girlie uses the signed-in MusicKit player to [add songs to favorites](https://developer.apple.com/documentation/applemusicapi/add-resource-to-favorites)
and checks the catalog’s `inFavorites` flag for the selected song. Kapple
is not required.
