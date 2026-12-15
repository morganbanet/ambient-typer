# Ambient Typer

A small app for Windows and Ubuntu Linux that plays keyboard and mouse sound effects whenever you type or click, in any program. It runs in the system tray.

![The Ambient Typer window on its Keyboard tab, with the Cherry MX Brown pack selected](docs/screenshots/keyboard.png)

## Install it

On Ubuntu or another Linux distribution, see [Linux](#linux).

Download **AmbientTyper-Setup.exe** from the [latest release](https://github.com/morganbanet/ambient-typer/releases/latest) and run it. (If you build from source, it's in `installer\`.) It needs no admin rights and no separate .NET install, so you can also give it to friends. It installs just for you, into `%LOCALAPPDATA%\Programs\Ambient Typer`, and adds:

- a Start menu shortcut, plus an optional desktop shortcut;
- optionally, starting with Windows;
- an entry in **Settings → Apps → Installed apps**, where you can uninstall it.

Running a newer setup updates the installed copy in place; if Ambient Typer is running, setup closes it first. Uninstalling keeps your settings and sound packs unless you tick **Also delete my settings and sound packs**.

Windows may show a "Windows protected your PC" warning the first time someone runs the setup, because it isn't code-signed. Click **More info → Run anyway**.

If you build from source, there's also a portable copy, `dist\AmbientTyper.exe`, that runs without installing. It needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

## Run it

Start Ambient Typer from the Start menu (or double-click the portable exe). A keycap icon appears in the system tray (you may need to click the `^` arrow to see it). The settings window opens whenever you start it yourself (and after installing); when it starts with Windows it stays quietly in the tray.

- **Left-click** the tray icon, or launch the exe again, to open the settings window.
- **Right-click** the tray icon for quick options: mute, mouse sounds, sound pack, volume and exit.
- Closing the window hides it. Ambient Typer keeps running in the tray until you choose **Exit**.

## The settings window

The switch at the top mutes or unmutes everything. Below it are four tabs. You can drag the window's edges to make it bigger, and it remembers its size.

### Keyboard

- **Sound pack**: click a card to switch packs. You hear a sample straight away. New installs start on **CherryMX Brown - ABS keycaps** from Mechvibes, which the app downloads on first run. The built-in packs are:
  - Mechanical (clicky)
  - Mechanical (thocky)
  - Typewriter: Enter plays a bell and the carriage sliding back.
  - Soft laptop keys
  - Bubble pop

  Packs you install or add also appear here.
- **Get more packs** opens the library tab. **Import .zip…** installs a Mechvibes pack you've downloaded; you can also drag a `.zip` or a folder of sounds onto the window. **Open folder** shows where packs are kept, and **Reload** picks up packs you've copied there.
- **Volume** (keyboard only; the mouse has its own), **Key release sounds** (a softer sound when a key comes back up), **Stereo spread** (off by default: left-hand keys sound from the left; best with headphones) and **Start with Windows**.
- **Live preview**: a keyboard that lights up as you press keys anywhere. With a Mechvibes pack, a dot marks each key that has its own recorded sound.

Holding a key down plays one sound, not a stream of repeats.

![The Mouse tab, with the Wooden pack selected and a live mouse preview](docs/screenshots/mouse.png)

### Mouse

- **Sound pack**: new installs start on Mechvibes' **Wooden** pack (downloaded on first run). There are also the built-in **Classic click** and **Soft click**, plus any mouse packs you install.
- **Mouse click sounds** turns mouse sounds on or off without muting the keyboard. It has its own **Mouse volume**.
- **Button release sounds** and **Scroll wheel sounds** can each be turned off. Not every Mechvibes mouse pack includes scroll sounds; with those, scrolling is silent.
- **Live preview**: a mouse that lights up as you click and scroll anywhere.

Left, right and middle clicks, the two side buttons and the scroll wheel all make sounds. Mouse sounds play slightly off-centre, to the right, where a mouse usually sits.

### Get more packs

Browse the [Mechvibes](https://mechvibes.com) community library and install packs with one click:

- Search by name, pick **Keyboard** or **Mouse**, and sort by **Newest** or **Popular**. **Official only** (on at first) shows just the packs made by Mechvibes; turn it off to see the whole community library.
- Click a pack's name to open its page on mechvibes.com.
- **Install** downloads the pack, checks it against the library's checksum and switches to it. Installed packs show **Use** or **In use**, and **Update** when the author has published a newer version.

![The Get more packs tab, listing the most popular official packs from the Mechvibes library](docs/screenshots/library.png)

### Settings

- **Appearance**: pick a theme. **Cafe** (the default) is a light latte look, **Midnight** is dark charcoal with teal, and **Rustic** is dark walnut with copper. The keycap app icon changes colour to match, in the window, taskbar, tray and the Start menu and desktop shortcuts. The exe file itself (and the installer) always uses the Cafe look.
- **Quiet apps**: apps where typing makes no sound, for example games, music software or video calls. Click **Add app…** to pick one that's open, or browse for its program file. Sounds stop while that app is in front and come back when you switch away. **Mute mouse clicks over them too** also silences clicks and scrolling over those apps' windows.

![The Settings tab, with the three themes and the quiet apps list](docs/screenshots/settings.png)

The three themes, Cafe, Midnight and Rustic:

![The Keyboard tab in the Cafe, Midnight and Rustic themes, side by side](docs/screenshots/themes.png)

The app follows your default audio device, so switching to headphones works. Settings are saved in `%APPDATA%\AmbientTyper\settings.json`.

## Linux

Ambient Typer also runs on Ubuntu 22.04 and newer (64-bit Intel/AMD), on both Wayland and X11, and on other Debian-based distributions. It has the same window, themes, packs and library as the Windows version.

![Ambient Typer on Ubuntu, on its Keyboard tab with the H key lit up in the live preview](docs/screenshots/linux.png)

### Install

Download **ambient-typer_<version>_amd64.deb** from the [latest release](https://github.com/morganbanet/ambient-typer/releases/latest), then install it from a terminal in your Downloads folder:

```bash
sudo apt install ./ambient-typer_*_amd64.deb
```

It includes everything it needs (no separate .NET install) and goes into `/opt/ambient-typer`, with an **Ambient Typer** entry in the app grid and an `ambient-typer` command. To remove it, run `sudo apt remove ambient-typer`. That keeps your settings and packs; delete `~/.config/AmbientTyper` and `~/.local/share/ambient-typer` to remove those too.

### First run: keyboard access

Linux only lets members of the **input** group read keyboards and mice directly, which Ambient Typer needs in order to hear typing in every app on both Wayland and X11. The first time you open it, a banner says it can't hear your keyboard yet. Click **Allow access…** and enter your password. Ambient Typer adds you to the group and starts playing sounds straight away, with no need to restart it or log out.

To do it by hand instead, run this and then log out and back in:

```bash
sudo usermod -aG input $USER
```

Being in the input group lets *any* program you run read your keyboard and mouse, not just Ambient Typer. That's usual on a personal computer, but think twice on a shared one. Ambient Typer itself only notices which key or button went down. It doesn't record, store or send keystrokes anywhere.

### Tray icon

Ubuntu shows the tray icon through its built-in AppIndicator extension. On other GNOME desktops, install the **AppIndicator and KStatusNotifierItem Support** extension (`gnome-shell-extension-appindicator`) to see it. Without a tray, open the window from the app grid instead: launching Ambient Typer again while it runs brings its window back, and **Quit Ambient Typer** is on the Settings tab.

### Differences from Windows

- **Quiet apps** isn't available: Wayland doesn't let apps see which window is in front. The Settings tab shows **Keyboard and mouse access** in its place.
- **Start when you log in** is on from the first run (it starts quietly in the tray), and you can turn it off on the Keyboard or Settings tab. It's an entry in `~/.config/autostart`.
- Settings are in `~/.config/AmbientTyper/settings.json` and packs in `~/.local/share/ambient-typer/sounds`.
- `.wav`, `.mp3`, `.ogg` and `.aiff` sounds work out of the box. `.flac` and `.m4a` need `ffmpeg` (`sudo apt install ffmpeg`).
- Tapping the touchpad to click makes a click sound too: one finger for a left click, two for a right click and three for a middle click. It follows Ubuntu's **Tap to Click** setting (Settings → Mouse & Touchpad), so taps are only heard when they really click. To silence taps but keep other clicks, turn off **Touchpad tap sounds** on the Mouse tab.
- Sound goes through PulseAudio or PipeWire, which is Ubuntu's default.
- If keys are silent, `ambient-typer --diagnose` lists the keyboards and mice it found, whether it can read them, and the keys you press for a few seconds.

## Mechvibes sound packs

Ambient Typer loads [Mechvibes](https://github.com/hainguyents13/mechvibes) sound packs: recordings of real keyboards and mice where every key or button has its own sound. Both config formats work:

- **v2**: `definitions`, keyed by names like `KeyA` or `MouseLeft`, with press and release timings.
- **v1**: `defines`, keyed by numeric keycodes, with press timings only.

Both the single-recording and one-file-per-key layouts are supported. Mouse packs are recognised automatically. Recordings play exactly as recorded, with no random pitch changes, unless the pack's config turns on `random_pitch`. Keys a pack doesn't define borrow a sound from its letter keys.

Packs are kept with your settings, in `%APPDATA%\AmbientTyper\sounds` (keyboard) and `%APPDATA%\AmbientTyper\sounds\mouse` (mouse), so updating or reinstalling never loses them. (Versions before 1.2 kept them in a `sounds` folder next to the exe; those are copied over automatically.) To install a pack by hand, copy its folder (the one containing `config.json`) there and click **Reload**.

**Licenses:** each pack has its own license, shown in the library list (many packs also include a `LICENSE.txt`). Some are free to share (CC0, CC BY, MIT), and CC BY packs need credit if you share them. Packs marked **Personal use** are for your own use only and can't be redistributed.

## Your own sounds

Click **Open folder** on the Keyboard tab, make a folder in there (its name becomes the pack name) and drop in short clips:

| File name               | Used for                                          |
|-------------------------|---------------------------------------------------|
| `key1.wav`, `key2.wav`… | regular keys (any other name counts as a key too) |
| `keyup1.wav`…           | key release (optional)                            |
| `space1.wav`…           | space bar (optional)                              |
| `enter1.wav`…           | Enter (optional)                                  |
| `backspace1.wav`…       | Backspace / Delete (optional)                     |

Mouse packs work the same way: click **Open folder** on the Mouse tab and use these names:

| File name                   | Used for                   |
|-----------------------------|----------------------------|
| `click1.wav`, `click2.wav`… | button presses (any other name counts too) |
| `release1.wav`…             | button release (optional)  |
| `wheel1.wav`…               | scroll wheel (optional)    |

`.wav`, `.ogg`, `.mp3`, `.flac`, `.aiff` and `.m4a` all work. Click **Reload** when you're done.

To get the built-in sounds as WAV files to start from, run `AmbientTyper.exe --export <folder>`. If a pack won't load, `AmbientTyper.exe --check-pack <folder>` reports what it found, for example from PowerShell:

```powershell
.\AmbientTyper.exe --check-pack "$env:APPDATA\AmbientTyper\sounds\My Pack" | Out-String
```

## Build from source

Requires the .NET 10 SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

The exe needs the .NET 10 Desktop Runtime. To get a larger exe that runs without it, use `--self-contained true`.

To build the installer (and refresh `dist`):

```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
```

This writes `installer\AmbientTyper-Setup.exe`, a self-contained copy of the app (about 50 MB) that installs itself when its file name contains "setup". The same exe also handles `--install`, `--uninstall` and `--silent`. `AmbientTyper.ico` is the exe's icon; regenerate it with `AmbientTyper.exe --write-icon AmbientTyper.ico Cafe`.

To build the Linux package from Windows (needs WSL with an Ubuntu distribution):

```powershell
powershell -ExecutionPolicy Bypass -File .\build-linux.ps1
```

This publishes the Linux app (`linux\AmbientTyper.Linux.csproj`, built with [Avalonia](https://avaloniaui.net)) and packs it into `installer\ambient-typer_<version>_amd64.deb`. Pass `-Distro <name>` to pick a WSL distribution. On Linux itself, run `dotnet publish linux -c Release -r linux-x64 --self-contained true -o out` and then `bash linux/packaging/build-deb.sh out <version> .`. The version number for both builds is in `Directory.Build.props`, and code shared by both versions sits in the root folder.

## Notes

- **Privacy:** the app uses standard Windows keyboard and mouse hooks only to find out *which key or button* was pressed, so it can play its sound and light it up in the preview. Mouse movement is ignored. It doesn't record, store or send keystrokes or clicks anywhere.
- **Network:** the app goes online on first run to download its default packs (Cherry MX Brown and Wooden, about 2 MB), and otherwise only when you open the **Get more packs** tab or install a pack. It then talks to mechvibes.com to list, download and show icons for packs. It sends no personal data.
- Windows doesn't let a normal app hear keystrokes or clicks in a window running **as administrator** (Task Manager, for example). To get sounds there too, run Ambient Typer as administrator.
- Every built-in sound is generated by code when the app starts, so there are no audio files to ship. The sound design is in `BuiltInPacks.cs`, the Mechvibes loader is in `MechvibesPack.cs` and the library client is in `LibraryClient.cs`.
- Library packs are made by the Mechvibes community; credit goes to each pack's author.

## License

Ambient Typer's code is released under the [MIT License](LICENSE). Sound packs from the Mechvibes library aren't part of this repository and keep their own licenses.
