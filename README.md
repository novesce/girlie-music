<p align="center"><img src="assets/girlie-music.svg" width="100" height="100" alt=""></p>

# Girlie Music

An independent **Apple Music client for Linux**, built with C# and Avalonia.
Listen to your library, tune in to [live radio](#live-radio), watch music
videos and sync song favorites. Songs and radio play in the background
while you use the desktop app.

[Binary packages](#binary-packages) · [Build on Arch or CachyOS](#install-on-arch-linux-or-cachyos) · [Sign in](#play-apple-music) · [Keyboard shortcuts](#controls-and-preferences) · [Verification](VERIFICATION.md)

| What you want to do | Where to start |
| --- | --- |
| Find a song or open an Apple Music link | **Ctrl+K** searches the catalog and accepts links. |
| Save a song across devices | Click its heart. **Girlie favorites** combines Apple Music favorites with songs saved on this device. |
| Save a song you hear on the radio | Open **Radio** with **Ctrl+6**, pick a station and click the heart beside the song. |
| Play your own lossless music | [Stream FLAC, ALAC or WAV](#stream-lossless-audio) from a direct link or [save an offline copy](#save-and-play-flac-files). |
| Play Apple Music downloads | Choose [Downloads → Apple Music](#apple-music-for-android) to browse songs on your Android device and play them in the background. |
| Move your own files between Linux and Android | Open [Downloads → Shared folder](#share-your-own-music) and click **Sync now**. |
| Customize playback | Import [stereo effects](#spatial-effects), save profiles or enable [Discord Rich Presence](#discord-rich-presence). |

Normal Apple Music playback uses a dedicated Firefox player with the Gecko engine. Full
songs require a subscription. Girlie uses libmpv for your own files,
which work without an Apple Account. Girlie saves unprotected files you
supply. Apple Music manages its own subscription downloads on Android.

## Binary packages

On **Arch Linux or CachyOS** (x86-64), install
[girlie-music-bin](https://aur.archlinux.org/packages/girlie-music-bin) from the AUR.

```sh
yay -S girlie-music-bin
```

On **Debian 13 or Ubuntu 24.04 and newer** (amd64), download the
`girlie-music_*_amd64.deb` from the newest
[Girlie Music release in Avernella Packaging](https://github.com/novesce/avernella-packaging/releases?q=girlie-music).
In the directory containing that one download, run

```sh
sudo apt install ./girlie-music_*_amd64.deb
```

Both packages include the .NET runtime and install `/usr/bin/girlie-music`.
For Apple Music, use a native Firefox installation with protected media enabled.
If Firefox is installed elsewhere, set `GIRLIE_FIREFOX` to its absolute executable
path. A sandboxed browser may be unable to open Girlie's dedicated profile.

If you previously used `./install.sh`, your per-user launcher and menu entry
may still take precedence. Run `/usr/bin/girlie-music` to try the packaged
version. Both installations use the same preferences and library.

Each push to `main` starts a [Debian build](https://github.com/novesce/girlie-music/actions/workflows/debian.yml)
for each new first-parent commit, including multi-commit pushes. The separate
[Avernella workflow](https://github.com/novesce/avernella-packaging/actions/workflows/girlie-music.yml)
checks the queue on a five-minute schedule, tests and publishes revisions in
order, and updates `girlie-music-bin` on the AUR. Scheduling and tests can delay
publication. The AUR recipe checks the published Debian package's SHA-256 and
repackages it for pacman.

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
3. Open **Girlie favorites** with **Ctrl+3** or **Ctrl+8**. You can also launch
   `girlie-music --favorites`. Switch tabs to see songs, albums, artists or
   playlists. **From favorite songs** groups the loaded songs by album or
   artist, even if you never starred those albums or artists separately.
4. Open [Radio](#live-radio) with **Ctrl+6** to choose a live station.
5. Open **Videos** with **Ctrl+9** or start with `girlie-music --videos`.
   Choose an artist from the chart or search by title or artist. Switch
   between **Songs** and **Videos** to reuse a search. Apple Music video
   links also work in the main search box. Select a video or **Play all**.
   The video opens in a visible Apple player window. Control playback,
   volume and seeking from Girlie. Click the cover to show the window
   again or press **Ctrl+I** to check resolution. Choosing a song or
   station returns to windowless playback. Video availability depends on
   your subscription and storefront.

### Live radio

Sign in, open **Radio** with **Ctrl+6** and choose a station such as
**Apple Music 1**. Girlie shows a starter list while Apple loads the
stations available in your subscription region. Changing the chart
country leaves that lineup alone. Choose **Refresh** to reload it.

The station tile changes from **Tuning in…** to **On air** when playback
starts. When the station identifies a song, the tile shows its title
and artist. The player also shows the cover and station name.

Click the **heart** in the full or mini player, or press **Ctrl+L**, to
save the song to [Girlie favorites](#girlie-favorites) on Apple Music.
The heart appears when Girlie can match the broadcast to a single song
in your regional catalog. During interviews or other segments without a
match, you can keep listening but there may be no heart.

Click the station again or press **Space** to pause. This stops the
stream and keeps the station selected. Press **Play** to rejoin the
live broadcast, or choose another station to change channels.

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

### Browse and search

Use **Refresh** to check for changes. **Load more** fetches another batch.
Filtering, sorting and Play all use the loaded items. Songs that lack a
playable catalog ID appear as unavailable. Library views are held in
memory and cleared when the session ends. Tracks you explicitly queue,
save or play can still appear in local lists and history.

Use **Ctrl+K** to search or paste an Apple Music link. Song links, including
album links with a song ID in `?i=`, play directly and keep your queue.
Album, artist and playlist links open in Girlie. For a song with a known
album, **Song options → View album** opens its track list.

When you switch songs, Girlie checks the current MusicKit queue. If Apple
can put the requested catalog song next, Girlie skips to it and verifies
the song ID. If the queue does not match, it loads the requested song
through the regular player. Radio, video and previews keep their own
playback paths. Streaming delays still depend on Apple and the connection.

Normal playback and media keys stay in Girlie. **Library → Account**,
**Open in Apple Music** and links that require Apple’s own interface open
a visible Apple window. Switching to that window stops the current stream.
Choose a song or station in Girlie to return to windowless playback.

### Account and playback help

Full songs require an active Apple Music subscription, an authorized
player session and support for protected playback. The region button
beside search changes charts and search results. For playback, Girlie
checks the country or region of your subscription. Individual tracks may be unavailable
in that region.

**Previews are off by default.** Girlie pauses detected catalog previews.
To opt in, open **Preferences → Playback → Allow Apple Music previews**.
If you see a preview or a sign-in error, check that **Apple Library**
shows your own songs, confirm your subscription and try another song.
If the player closed, reopen **Apple Library**. The first launch can
take a little longer while Firefox downloads its Widevine component.
Girlie enables [protected media](https://support.mozilla.org/en-US/kb/enable-drm)
in its dedicated profile. It leaves your normal Firefox profile alone.
The hidden player uses a smaller viewport. Girlie's default profile skips
spare content processes, limits the in-memory HTTP cache to 8 MiB and
disables rendered history pages. Custom `user.js` settings are preserved.
Sign-in and music videos still open at normal size.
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

## Apple Music for Android

Girlie’s experimental C# wrapper runs the **Apple Music Android app**
in a dedicated emulator on this computer. You can browse downloaded songs
and start playback in Girlie while Android runs in the background. The
Android app handles sign-in, audio quality and subscription downloads.
Apple may decline sign-in or playback on an emulator. Ordinary catalog
streaming still uses Firefox. Neither player requires Kapple.

**Choose the Google Play image.** In testing, Apple Music 7.1.0 beta
returned to the app without signing in on the basic Android 15 image.
The same package opened the subscriber’s library on the Google Play
image below. If sign-in still fails, Girlie’s normal **Sign in** button
remains available for streaming. The separate loader test cannot fix sign-in.

### Set up the test device

Use an x86-64 Linux PC with access to `/dev/kvm`, X11 or XWayland, and
an Apple Music APKM that includes x86-64 and xhdpi splits. Get the
[Android SDK command-line tools](https://developer.android.com/tools/sdkmanager)
from Google and review the [SDK terms](https://developer.android.com/studio/terms)
for development and testing. With `sdkmanager` on your PATH, run the
following commands and review any license prompts.

```bash
sudo pacman -S --needed android-tools jre-openjdk
sdk="${XDG_DATA_HOME:-$HOME/.local/share}/girlie-music/android-player/sdk"
mkdir -p "$sdk"
sdkmanager --sdk_root="$sdk" "platform-tools" "emulator" "build-tools;35.0.1" \
  "system-images;android-35;google_apis_playstore;x86_64"
```

To reuse another SDK, set `GIRLIE_ANDROID_SDK` to its absolute path
before starting Girlie. Restart after installing the SDK. Choose
**Downloads → Apple Music**. If the app is missing, click **Choose APKM**
and select your archive. Allow the Android window to open for sign-in.
Girlie reuses the installed app on later launches. Use **Preferences →
Android player → Install APKM** to update it manually.

Girlie verifies the package, version and signing certificates on all
three APKs before installing them together. The first boot can take a
few minutes. The emulator uses a 16 GiB virtual data disk that grows
as you add music. It has no camera or microphone input.

Girlie checks the emulator name and profile path and ignores connected
phones. The Google Play image takes priority over the basic Android 15
image if both are present. They have separate profiles, so changing
images does not carry over account data or downloads.

### Open a song and choose its quality

1. Open **Downloads → Apple Music → Open app**. In Apple Music, open **⋮ → Settings →
   Sign In**. Use Apple’s form for your account and verification code.
   Confirm that **Library** shows your music. If Settings still shows
   **Sign In**, the session did not complete.
2. In Girlie, choose **… → Open in Apple Music for Android** on a
   catalog song. The controls on **Downloads → Apple Music** send previous,
   play/pause and next when Apple Music owns Android’s media controls.
   Girlie ignores empty Google Search sessions and avoids sending keys
   if another player could receive them.
   If songs sound quieter than other desktop apps, click the **speaker**
   beside those controls. Use **Quieter** or **Louder** while music
   plays with Apple Music in the foreground in Android. The buttons
   adjust the virtual device by one step and leave Linux volume alone.
   On the tested image, 5/15 reduced the signal by 33 dB and 15/15
   applied no additional attenuation. Start low and adjust gradually.
3. In Android, choose **Settings → Audio Quality → Lossless Audio** and
   select the [streaming and download quality](https://support.apple.com/en-us/118295).
   The app’s setting cannot guarantee bit-perfect output through the
   emulator, Linux audio system or headphones.
4. In Apple Music, [add a song to your library and choose Download](https://support.apple.com/en-us/118288).
   Check **Library → Downloaded → Songs** in Android.
5. Choose **Preferences → Android player → Run hidden** and confirm the
   restart. Open **Downloads → Apple Music** in Girlie and click a song
   to play it. Click that row again to pause or resume.

### Switch between Android and desktop playback

The main player and mini player show **Apple Music · Android**, the song
title, artist and elapsed time when the Android session is active. Use
Play, Pause, Next and Previous there or with your desktop media keys.
Click the speaker to change Android’s media volume. The Android interface
does not expose reliable duration or seeking through this connection.
Use **Open app** for those controls, shuffle and repeat.

Choosing a desktop song, a video, a station or a local file first asks
Android to pause. If Girlie cannot confirm that an active Android player
paused, it holds the new song and shows a message. Selecting an Android
download stops the desktop output. Starting music inside the Android
window also switches the main controls over on the next session check.
The player checks only Girlie’s emulator. Browsing the download list
does not start music.

### Manage the background player

**Refresh** reads the list after you add or remove downloads. Girlie
starts Android hidden when needed and reuses a running window if one
is open. **Open app** brings up the Android interface for sign-in or
managing downloads. Changing window mode restarts only the emulator,
interrupting Android audio but keeping its data. You can shut it down
with **Preferences → Android player → Stop Android**.

Hidden launches request 2 GiB of guest RAM. The emulator also needs some
memory on Linux. While Girlie is running, it closes the hidden emulator
after five idle minutes, including time paused. This clears the paused
session and keeps your sign-in and downloads. Select a download again to
restart Android. Playback, buffering, folder syncs and download scans reset
the timer. Visible Android windows keep the device's usual RAM setting
and stay open until you close them.

Girlie uses ADB to navigate the app’s **Library → Downloaded → Songs**
screen. Leave the Android controls alone during refresh. The scan keeps
song titles and artists in memory and looks for the downloaded marker.
It was tested with the English interface of Apple Music 7.1.0 beta.
Different layouts or languages may require opening the app manually.
The scan stops after 60 scrolls or when no new songs appear. Versions
with identical titles and artists share a row. Use **Open app** to pick
a specific version.

Apple Music keeps subscription downloads on its Android disk. Girlie
cannot convert those downloads to FLAC. If you also have a unique
unprotected `Artist - Title.wav` or other supported audio file in your
[configured music folder](#set-up-the-download-button-beside-a-song),
**Local copy → FLAC** saves that file to **Linux files**. This matches
artist and title only, so check the recording if you have multiple mixes.

To run these actions from a terminal, replace the sample path and song
ID. Use `--stop-android` before switching back to a visible window.
`--android-background` restarts a visible emulator in the background.
`--android-downloads` prints the count and leaves playback alone.

```bash
girlie-music --install-apkm /path/to/apple-music.apkm
girlie-music --android
girlie-music --android 123456789
girlie-music --android-background
girlie-music --android-downloads
girlie-music --show-android-downloads
girlie-music --stop-android
```

### Share your own music

Go to **Downloads → Shared folder → Open folder**. Put regular audio
files in **Girlie Shared** inside your Linux Music directory, or in
`Music/GirlieShared` under Android’s internal storage. Click **Sync now**
or run `girlie-music --sync-music` to copy new files in both directions.
Then click a song to play the Linux copy or **Save as FLAC** to create
a separate file in **Linux files**.

Sync is manual. It skips conflicting names and never propagates deletions.
Rename one of two conflicting files to keep both versions. Girlie handles
top-level FLAC, WAV, AIFF, M4A, ALAC, MP3, AAC, Opus, OGG and OGA files
up to 1 GiB each. It skips hidden files, symbolic links and subfolders.
The shared folder has no access to Apple Music’s private downloads.

### If Android playback crackles

After updating Girlie, choose **Preferences → Android player → Stop Android**
and then **Run hidden** or **Open app**. The audio settings take effect when the virtual
device starts. Your Android data stays in place.

Girlie runs the emulator at 48 kHz with a 20 ms audio timer and extra
buffering. This can add a little playback delay. The changes apply only
to the emulator process. Linux audio settings and Firefox are unchanged.
For graphics, Girlie uses the host GPU to reduce CPU usage. If the Android
window renders incorrectly, close it and try
`GIRLIE_ANDROID_GPU=software girlie-music --android` or set
`GIRLIE_ANDROID_GPU=auto` to let the emulator choose.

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
reaches a Bluetooth device. Apple controls stream quality in the Firefox
player. Subscription quality settings and downloads are handled separately
in [Apple Music for Android](#apple-music-for-android).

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

**Use unprotected music you have permission to save.** Saving a FLAC
file needs a separate audio source. Girlie cannot export Apple Music
subscription streams, song pages or previews from your account.
Downloads use a separate connection without browser cookies.

### Set up the download button beside a song

Open **Downloads → Linux files → Sources** (or **Downloads → Sources** without Android). Choose a music folder, a JSON file of audio
links, or both. Click **Save and refresh**, then click the download arrow
beside a catalog song. A matching copy starts saving immediately. The
check mark opens the saved copy’s playback and folder controls.
Choose one of four filename patterns under **Preferences → Lossless &
offline**. The default is `{artist} - {title}`. Changes apply to future
song saves. Missing fields fall back to artist and title or just title.

An accented arrow indicates a match. A gray arrow means Girlie found
no copy. If the Android tools are set up, clicking it opens the catalog
song in Apple Music for Android so you can choose **Download** there.
Otherwise Girlie explains how to set up sources.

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

The desktop app uses .NET 10 and Avalonia. Small JavaScript adapters
connect the C# player to MusicKit in Firefox. The player, local library,
queue, downloads, MPRIS media controls and Discord integration run without
Qt, NAP or Kapple.

The launcher uses the scalable three-stripe [Girlie icon](assets/girlie-music.svg).
The window and tray use the matching PNG. To regenerate it after editing
the SVG, run `rsvg-convert -o assets/girlie-music.png assets/girlie-music.svg`
before rebuilding.

With the standard Linux directory defaults, Girlie uses these locations.

| Contents | Location |
| --- | --- |
| Preferences, profiles and selected source paths | `~/.config/girlie-music/preferences.json` |
| Local playlists, device favorites, queue and history | `~/.local/share/girlie-music/library.json` |
| Dedicated Firefox profile and Apple session | `~/.local/share/girlie-music/firefox/` |
| Optional Android SDK, virtual devices and Android downloads | `~/.local/share/girlie-music/android-player/` |
| Optional native loader test files | `~/.local/share/girlie-music/android-runtime/` |
| Imported stereo impulse responses | `~/.local/share/girlie-music/impulses/` |
| Chart metadata | `~/.cache/girlie-music/` |
| Public Discover artwork (up to 32 MiB) | `~/.cache/girlie-music/chart-artwork/` |
| Installed builds | `~/.local/lib/girlie-music/releases/` |

Keep the player profile private. Girlie sends catalog searches to Apple
when submitted. Girlie reuses recent search results in memory for up to two
minutes. While Discover is open, an authorized session can preload the first
page of songs in memory. Girlie's chart cache excludes personal library data,
searches and audio. The decoded artwork cache targets 96 covers or four
million pixels, whichever comes first.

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

### Optional native loader test

The C# port of the library-loading part of
[Kapple’s compatibility layer](https://github.com/Kapy2003/Kapple_Music/blob/64d0bfedda03c5b2bf5c266443fb979a3be8c895/drm/drm_hybris.c)
is a developer diagnostic. Neither player needs it. It has no sign-in,
streaming, license or download implementation for Apple Music.

On Linux x86-64 with `gcc`, `bubblewrap` and `util-linux`,
`girlie-music --install-android-runtime` explicitly fetches 22 Android
libraries and two host components from the third-party sources in the
[checksum list](third_party/Kapple-Music/fairplay-libs.lock). SHA-256
checks establish a match to that list. Apple provenance remains unverified.
The test loads them in a separate sandbox without network access,
account profiles or media. Run `girlie-music --check-android-runtime`
to repeat the checks offline. No Apple libraries or APKs are included
in the repository.

### Credits and licensing

Girlie Music is an independent project licensed under [GPLv3](LICENSE).
The [Google Sans font](assets/fonts/GoogleSans.ttf) is distributed separately
under the [SIL Open Font License 1.1](assets/fonts/OFL.txt).

The library browser draws on [Kapple Music’s MusicKit approach](https://github.com/Kapy2003/Kapple_Music/blob/64d0bfedda03c5b2bf5c266443fb979a3be8c895/electron/src/engine-playback.js#L6697-L6724).
Girlie also includes C# ports of the progressive reader and writer from
[Kapple’s streaming cache](https://github.com/Kapy2003/Kapple_Music/blob/960e32754902793c96960c574e6f425f97d2aad4/engine/core/diskcache/diskcache.go)
and the filename rules from
[Kapple’s export templates](https://github.com/Kapy2003/Kapple_Music/blob/960e32754902793c96960c574e6f425f97d2aad4/engine/core/export/template.go).
See the [upstream MIT license and copyright notices](third_party/Kapple-Music/LICENSE).

The favorite controls follow [Kapple’s song action](https://github.com/Kapy2003/Kapple_Music/blob/64d0bfedda03c5b2bf5c266443fb979a3be8c895/electron/src/engine-playback.js#L6209-L6255).
Girlie uses the signed-in MusicKit player to [add songs to favorites](https://developer.apple.com/documentation/applemusicapi/add-resource-to-favorites)
and checks the catalog’s `inFavorites` flag for the selected song.

Girlie is unaffiliated with Apple, Google, Discord or Kapple Music.
