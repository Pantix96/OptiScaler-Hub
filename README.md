# OptiScaler Hub

A Windows app that installs [OptiScaler F5](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass)
into your games and keeps their DLSS, FSR and XeSS files up to date.

You add your games to a list once. After that you install and update F5 with one click, update the
upscaler DLLs of your games and set the DLSS presets in the NVIDIA driver. Before the app replaces a
file in a game folder it backs up the old one, so every change can be undone.

The interface is in English or German; you pick the language on first start. The app contains no
code from OptiScaler F5. It downloads F5's official releases, and all rights to them belong to their
authors.

## Requirements

- Windows 10 (1903 or later) or Windows 11, 64-bit. .NET Framework 4.8 is already part of Windows.
- No administrator rights, except for the DLSS indicator.
- An NVIDIA card for driver presets, the DLSS indicator and the automatic download of the model file
  (RTX 20 to 50). Everything else works with any graphics card.

## Getting started

1. Download `OptiScaler-Hub.exe` from the [Releases](../../releases) and start it from any folder.
   There is no setup.
2. Choose your language. The app finds installed games from Steam, Epic, GOG, Ubisoft Connect,
   EA app, Battle.net, Xbox and your own library folders. Use the plus icon at the top to add a
   game by its EXE.
3. On a game's card, choose "Install". The app suggests the DLL name and the graphics API, which it
   reads from the game's exe ([how](DETAILS.md#installing-f5)); you can change both.

The exe is not signed, so Windows SmartScreen warns on first start. To check the download, compare
the output of this command with `OptiScaler-Hub.exe.sha256` from the same release (PowerShell prints
upper case, the file is lower case):

```
Get-FileHash .\OptiScaler-Hub.exe -Algorithm SHA256
```

## What the app does

### OptiScaler F5

Install, update and uninstall per game. On an update your own values in
`OptiScaler.ini` are kept. "Install previous version" goes back to an older release if a new one
causes trouble. Frame Generation, Neural Rendering, image quality and latency are set on the game
page, tab Graphics. A box at the top suggests values for your card and the game; "Use recommended"
fills them in and "Why?" says where each value comes from. Settings few people need stay hidden
until you switch on "All settings". F5Low, F5's own frame generation with up to 6X and low latency,
shows up as an output once the game has its files. Changes are written only when you click "Save"
(or press Ctrl+S).

Above the game list you can search by name (Ctrl+F) or show only games starting with one letter.

### Installations from other tools

If OptiScaler was installed by hand or with another tool, the
card says "Third-party installation". "Uninstall" moves its files into a backup folder in the game
folder. Nothing is deleted, and the app starts nothing from the other tool.

Games set up with janblade's own OptiScaler-F5 setup are recognised by its
`OptiScaler-F5.install.json`. The app does not install, update or uninstall OptiScaler in
them; it can still update the game's DLSS, FSR and XeSS files. To manage OptiScaler for such a
game here, choose "Remove" in that setup first.

### Model file for Neural Rendering

F5 needs `nvngx_dlssnr.dll`. When you install F5, the app
downloads the right one for your card from [janblade/dlssnr-runtimes](https://github.com/janblade/dlssnr-runtimes/releases):
the NVIDIA original for RTX 50, the modified version for RTX 20, 30 and 40. It accepts the NVIDIA
original only with a valid NVIDIA signature and the modified version only with a known checksum.
You can also download it with "Download newest" in Settings, or pick your own file. A model file
already in a game folder is never replaced. Details in [DETAILS.md](DETAILS.md#model-file).

### DLSS, FSR and XeSS files

The app updates these DLLs to the versions in the list of
[DLSS Updater](https://github.com/Recol/DLSS-Updater-DLLs). It shows every file before it replaces
anything, keeps a backup next to each one and lets you restore them. Only files with a valid vendor
signature go into a game. Games with anti-cheat are skipped when you update all games, and games on
DLSS Updater's block list are always skipped.

### ReShade

The app detects ReShade, updates it where it installed OptiScaler, and can move it to a
backup and back. The setup from reshade.me is used only if its certificate checks out.

### DLSS presets and indicator

With an NVIDIA card you set the driver presets for Super
Resolution, Ray Reconstruction and Frame Generation, for all games or for one. These apply to every
DLSS game, with or without OptiScaler. The DLSS indicator shows the running DLSS version in the game.

### Background check

Off by default. If you switch it on in Settings, the app checks for new
versions at sign-in and every 6 hours and shows a Windows notification.

### App updates

At every start and with "Check for updates" the app asks GitHub whether a newer version of itself
is out. If there is one, an "Update" button appears next to the app name. It shows what is new and
installs only after you confirm: the app downloads the new exe, checks its checksum, name and
version, puts it in place of the old one and restarts. If the exe sits in a folder the app cannot
write to, such as `Program Files`, it opens the release page instead. Details:
[DETAILS.md](DETAILS.md#app-updates).

## Network and data

The app has no server, no account and no telemetry. It talks directly to these services, and each of
them sees your IP address:

| Service | What for | What it learns about you |
|---|---|---|
| GitHub | F5 releases, DLL list and block list, model file from dlssnr-runtimes, new versions of this app | nothing |
| reshade.me | ReShade version and setup | nothing |
| Steam store | covers and Steam IDs | names of your games that have no Steam ID |
| Google Translate (browser, German interface only) | translating release notes | the release notes |

The game list, caches and logs are in `%LOCALAPPDATA%\OptiScaler-Hub`. `state.json` and `log.txt`
contain paths to your games and often your Windows user name. They stay on your PC; check them
before you attach them to a bug report. The full list of requests is in
[DETAILS.md](DETAILS.md#network-requests).

## Removing the app

First uninstall OptiScaler from each game and reset driver presets and the DLSS indicator in
Settings. Then "Remove all data and entries…" in Settings deletes the scheduled task, the registry
entries and the app's data. Your games keep their mods and backups. Delete the exe yourself.

## Administrator rights

Only the DLSS indicator needs them, because its registry value is under `HKLM`. The app then starts
Windows' own `reg.exe` elevated to set that one value, so the Windows prompt names reg.exe. The app
itself never runs elevated.

## For developers

No .NET SDK is needed; the C# compiler that comes with Windows is enough:

```
powershell -NoProfile -ExecutionPolicy Bypass -File app\build.ps1
```

This builds `OptiScaler-Hub.exe` and runs the self-test. Pushing a tag `vX.Y.Z` builds and publishes
a release. Tests and other notes are in [DETAILS.md](DETAILS.md#development).

## Sources

- [janblade/OptiScaler-F5-DLSSNR-Multipass](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass) (GPL-3.0): OptiScaler F5.
- [optiscaler/OptiScaler](https://github.com/optiscaler/OptiScaler) (GPL-3.0): the base of F5.
- [Recol/DLSS-Updater-DLLs](https://github.com/Recol/DLSS-Updater-DLLs) and
  [Recol/DLSS-Updater-Whitelist](https://github.com/Recol/DLSS-Updater-Whitelist): DLL list, vendor
  files and block list.
- [reshade.me](https://reshade.me) (ReShade, BSD 3-Clause) and the effect packs of
  [crosire/reshade-shaders](https://github.com/crosire/reshade-shaders/tree/list), each under its own licence.
- [janblade/dlssnr-runtimes](https://github.com/janblade/dlssnr-runtimes) (no licence stated): the model file `nvngx_dlssnr.dll`.
- Steam (Valve): game names and covers, shown only on your PC.

No code was taken from [DLSS Updater](https://github.com/Recol/DLSS-Updater) (AGPL-3.0). How driver
presets and the DLSS indicator work was learned from analysing it.

## Licence and trademarks

The app's source code is under the [MIT licence](LICENSE). The files it downloads are not part of
this repository and stay under their authors' terms. The background image was generated with
ChatGPT.

`nvngx_dlssnr.dll` is proprietary NVIDIA software. This project neither ships nor modifies it, and
the copy on dlssnr-runtimes may disappear at any time. The modified version does not come from NVIDIA, and
using it may violate NVIDIA's licence terms.

OptiScaler Hub is a non-commercial hobby project. It is not affiliated with or endorsed by the
developers of OptiScaler, OptiScaler F5, ReShade, DLSS Updater or RenoDX, nor by NVIDIA, AMD, Intel,
Microsoft or Valve. Please report problems with this app here, not to those projects. Product names
are trademarks of their owners.

Use at your own risk: the app replaces DLLs in game folders. In games with anti-cheat this can lead
to a ban, and the block list does not cover every game.
