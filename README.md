# Girlie Music

Girlie Music is an independent Apple Music desktop client for Linux. Search
the catalog, browse your Apple Library, build playlists, control playback
with your desktop media keys and play saved FLAC files offline.

The desktop interface, library, queue, downloads and MPRIS controls are
written in C# with .NET 10 and Avalonia. For streaming, Girlie runs Apple’s
web player in a sandboxed Chrome process without a browser window. Small
JavaScript adapters connect the desktop controls to the player. Offline playback uses libmpv and
works without Chrome or an Apple Account.

## Install on Arch Linux or CachyOS

The installer targets **Linux x86-64**. Use an X11 desktop or enable
XWayland on Wayland. Install the build and playback dependencies first.

```bash
sudo pacman -S --needed git dotnet-sdk ffmpeg mpv dbus fontconfig libx11 libice libsm libxrandr libxrender libxcursor xorg-xwayland
```

For Apple Music streaming, install Google Chrome separately. On Arch with
an AUR helper such as `yay`, run the following as your desktop user.

```bash
yay -S google-chrome
```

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
For Thai or East Asian titles, install fonts that cover those scripts.
The interface prefers Noto Sans Thai and Noto Sans CJK JP when available.

## Play Apple Music

1. Click **Sign in** or start with `~/.local/bin/girlie-music --sign-in`.
   Enter your Apple Account details and verification code only in Apple’s
   sign-in form. Girlie uses a dedicated Chrome profile. Signing in to
   another browser or your regular Chrome profile leaves this session
   unchanged. After sign-in, Girlie closes the Apple window and reopens
   your session in the background. If a session expires, Girlie prompts
   you inside the app. Click **Sign in** to open Apple’s form.
2. Open **Apple Library** with **Ctrl+1** to check your account and load
   songs in batches of 50. Songs without a matching Apple Music catalog
   ID cannot be queued from the library.
3. Pick a song in **Discover**, **Top 50**, **Apple Library** or search
   with **Ctrl+K**. You can also paste an Apple Music song link, including
   an album link with a song ID in `?i=`, and press Enter. Girlie plays
   the song directly and keeps your queued songs.

Normal playback, media keys and track changes stay in Girlie. **Apple Library
→ Account**, **Radio**, **Open in Apple Music** and links to whole albums or
playlists open a visible Apple window. Switching to that window stops the
current stream. Choose another song in Girlie to return to windowless playback.

Full songs require an active Apple Music subscription, an authorized
player session and support for protected playback. The region button
beside search changes charts and search results. For playback, Girlie
checks your subscription’s storefront. Individual tracks may be unavailable
in that region.

**Previews are off by default.** Girlie pauses detected catalog previews.
To opt in, open **Preferences → Playback → Allow Apple Music previews**.
If you see a preview or a sign-in error, check that **Apple Library**
shows your own songs, confirm your subscription and try another song.
If the player closed, reopen **Apple Library**. For playback issues with
Chromium, try Google Chrome with protected content enabled.

Girlie checks common Chrome locations including `/opt/google/chrome/chrome`,
`/usr/bin/google-chrome-stable` and `~/.local/opt/girlie-chrome/chrome`.
It falls back to `/usr/bin/chromium` if present. To select a different
installation, point `GIRLIE_CHROME` at the executable.
Keep your browser updated. If you installed a private copy manually,
update that copy yourself or switch to a package-managed installation.

```bash
GIRLIE_CHROME=/absolute/path/to/chrome ~/.local/bin/girlie-music --sign-in
```

Chrome, Apple credentials, protected audio and content decryption modules
are not bundled. Changes to Apple’s web player can affect compatibility.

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
| Show the queue | Ctrl+Q |
| New playlist | Ctrl+N |
| Toggle mini player | Ctrl+Shift+M |
| Open Downloads | Ctrl+7 or Ctrl+O |

Use **Preferences** to change the accent, interface scale, song density,
sidebar, featured banner, autoplay and history. Select a shortcut to
reassign it. Press **Esc** to cancel. **Profiles** save appearance,
playback preferences and shortcuts while leaving your Apple session,
preview choice and Discord settings alone.

Favorites, playlists, queue and listening history belong to this
installation. They stay separate from your Apple cloud library. Use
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
| Local playlists, favorites, queue and history | `~/.local/share/girlie-music/library.json` |
| Dedicated Chrome profile and Apple session | `~/.local/share/girlie-music/player/` |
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
It is unaffiliated with Apple, Google or Discord.
