# OptiScaler Hub

Install OptiScaler and keep DLSS, FSR and XeSS up to date, game by game.

OptiScaler Hub is a Windows app for PC gamers who want to use
[OptiScaler F5](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass) in their games without
copying files into game folders by hand. You add your games to a list once. After that you install
and update F5 with one click, bring the DLSS, FSR and XeSS files of your games up to date, and set
the DLSS presets in the NVIDIA driver. Before the app replaces a file in a game folder, it backs up
the old one, so you can undo any file change it makes.

The interface is available in English and German. You pick the language on first start and can
change it later in Settings (it applies from the next start).

Not a fork: the app contains no code from OptiScaler F5. It downloads F5's official releases and
installs them. All rights to the package belong to its authors, see [Sources](#sources).

## Requirements

- Windows 10 version 1903 or later, or Windows 11, 64-bit. The required .NET Framework 4.8 is
  already part of these systems.
- No administrator rights, except for the DLSS indicator (see [Administrator rights](#administrator-rights)).
- For driver presets and the DLSS indicator, an NVIDIA graphics card. The app picks the model file
  for Neural Rendering automatically only on an RTX 20 to 50 card. Everything else works with any
  graphics card.

## Download and first start

1. Download `OptiScaler-Hub.exe` from the [Releases](../../releases).
2. Put the exe in any folder and start it. There is no setup: the app runs from any folder, does
   not copy itself, and creates no Start menu entry and no entry under "Apps".
3. Choose your language. On every start the app looks for installed games in Steam, Epic, GOG,
   Ubisoft Connect, EA app, Battle.net, Xbox and your own library folders and adds new ones to the
   list. F5 also works in games without their own upscaler, so by default the search adds those
   too; switch off "Also games without DLSS, FSR or XeSS" in Settings to get only games that ship
   DLSS, FSR or XeSS. Games you removed from the list stay out. "Find games" in Settings
   runs the same search by hand. To add a single game, use "Add game" (the plus icon at the top)
   and select its EXE.
4. On a game's card, choose "Install". The app suggests the graphics API and the DLL name; you can
   change both.

The exe is not signed, so Windows SmartScreen warns on first start. To check that the file is
unchanged, compare it with `OptiScaler-Hub.exe.sha256` from the same release:

```
Get-FileHash .\OptiScaler-Hub.exe -Algorithm SHA256
```

The hash shown must match the value in the `.sha256` file (PowerShell prints it in upper case, the
file holds it in lower case).

## What the app does

### Install, update and remove OptiScaler F5

You choose the graphics API (DX12, DX11 or Vulkan) and the name of the proxy DLL under which the
game loads OptiScaler. On an update the app keeps the values you changed yourself in
`OptiScaler.ini`. "Install previous version" takes you back to an older release (from the last 10)
if a new one causes problems. Frame Generation and the F5 Neural Rendering options are set on the game page, tab OptiScaler; the app
shows the detected values there together with a recommendation.

The app never deletes, moves or copies a file through a folder link (junction or symlink) inside a
game folder. If the backup folder, `OptiScaler\` or `reshade-shaders\` is such a link, it stops with
an error before changing anything. A game folder that is itself a link, for example a Steam library
you moved to another drive, works as usual. OneDrive folders don't count as links.

### Detect and remove third-party installations

The app detects installations it did not make itself, for example OptiScaler installed by hand or
with another tool. It finds them under any of the usual proxy names, as `OptiScaler.asi` or as an
old `nvngx.dll`. The game card then shows "Third-party installation".

"Uninstall" removes such an installation and backs up its files (including an `OptiScaler.ini`) to
`.optiscaler-hub-backups\<time>\altbestand` in the game folder. Nothing is deleted, and the app never
starts the uninstaller of the other tool; it downloads none of these tools and runs nothing from
them. An F5 install moves a third-party installation aside in the same way first. The app reads a
DLL's version info to decide whether it belongs to a mod, so game DLLs such as the Windows
`dbghelp.dll` stay where they are.

### Model file for Neural Rendering

F5 needs the file `nvngx_dlssnr.dll` for Neural Rendering. When you install F5 into a game that has
no model file yet, the app downloads the newest one for your graphics card from the releases of
[RankFTW/rhi-repo](https://github.com/RankFTW/rhi-repo/releases), the repository the RHI installer
also uses. "Download newest" in Settings does the same at any time. You can still pick a file
yourself with "Choose model file…". Which version fits which card is explained in F5's guide:
[INSTALL-DLSSNR.md](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass/blob/main/INSTALL-DLSSNR.md).

What the app downloads depends on the card:

- RTX 50: the newest NVIDIA original (releases tagged `dlssnr-<version>-nvidia`, currently
  310.9.16).
- RTX 20, 30 and 40: the modified 310.9.16 (release `dlssnr-310.9.16`), which F5's guide names for
  these cards.
- AMD, Intel or a card the app does not recognise: nothing. Pick a file yourself if you need one.

Before anything goes into the model store, the app checks the download in several steps:

1. The ZIP must match the SHA-256 that GitHub reports for it, and the same file name must still have
   the checksum it had the first time the app downloaded it (`pakete.sha256`). A silently replaced
   release is refused.
2. The ZIP must contain exactly one `nvngx_dlssnr.dll`, at most 1 GB. The app unpacks only this file,
   under a name of its own, so the ZIP cannot write anywhere else.
3. The modified version is accepted only if its SHA-256 is in the app's own list. It has no NVIDIA
   signature, so a new modified version needs an app update.
4. An NVIDIA original is accepted if its SHA-256 is in the list, or if Windows confirms a valid
   Authenticode signature from NVIDIA Corporation, with the revocation lists of the whole chain checked
   online (no answer means rejected), and the file details say DLSSNR with the version
   from the release tag. Newer originals therefore work without an app update; the app records their
   checksum in `modell\nvidia-signiert.txt`.

If a check fails, nothing is adopted and the ZIP is deleted. A ZIP whose content failed is remembered
by its checksum (`modell\abgelehnt.sha256`) and not downloaded again. Without a network connection the app
uses what is already in the model store.

The app knows these versions by their SHA-256:

- `310.9.16-nvidia`: the NVIDIA original 310.9.16, for RTX 50.
- `310.8-nvidia`: the NVIDIA original 310.8, for RTX 50.
- `310.9.16`: the modified 310.9.16, for RTX 20, 30 and 40, and a fallback on RTX 50.
- `310.8-mod`: the modified 310.8, for RTX 20, 30 and 40.

Downloaded and selected files go into a model store in the data folder (`modell\<id>\`), but only if
the checksum still matches after copying. On every F5 install the app takes the newest version that
fits your graphics card from the model store or from another game in your list. If it does not
recognise the graphics card, it uses the version you selected last. A model file already in the game
folder is never replaced. Before F5 is uninstalled, a known version is copied into the model store if
it is not there yet.

`nvngx_dlssnr.dll` is proprietary NVIDIA software. This project neither ships nor modifies it; the
app downloads it from rhi-repo, a third-party repository, and the file may disappear from there at
any time. The modified version does not come from NVIDIA, and getting or using it may violate
NVIDIA's licence terms. Whether you use it is your decision and your risk.

### Update DLSS, FSR and XeSS files

The app brings the DLSS, Streamline, XeSS, FSR and DirectStorage DLLs of one game or of all games to
the versions in the DLL list of DLSS Updater
([Recol/DLSS-Updater-DLLs](https://github.com/Recol/DLSS-Updater-DLLs)). Before replacing anything
it shows every file with its old and new version for you to confirm. Every replaced file is backed
up as a `.dlsss` file next to it and can be restored per game or one file at a time. Only files
with a valid signature from the vendor (NVIDIA, Intel, AMD, Microsoft) go into a game folder;
`nvngx_dlssnr.dll` is never offered as an update. From the list the app takes only file names it
knows for each technology (such as `nvngx_dlss*.dll`, `sl.*.dll`, `libxess*.dll`,
`amd_fidelityfx*.dll` and `dstorage.dll`), so the list cannot make it replace any other DLL of a game.

Games on the block list of DLSS Updater and games you exclude yourself are skipped. Games with
anti-cheat (for example Easy Anti-Cheat or BattlEye) are skipped when you update all games; a single
game with anti-cheat is updated only after a confirmation. If the block list has never been
downloaded, for example because there was no network on first use, the app replaces nothing. After
that it works offline with the saved lists.

### ReShade

The app detects ReShade, updates it in games where it installed OptiScaler, and on request moves it
to a backup and brings it back from there. It uses the setup from reshade.me only if the setup is
unchanged and carries the ReShade certificate, checked against the thumbprint published on
reshade.me. The effect packs from the official ReShade list come from their authors on github.com
and have no checksum; the app downloads them again at most every 7 days.

### DLSS presets and DLSS indicator

With an NVIDIA card the app sets the presets for Super Resolution, Ray Reconstruction and Frame
Generation in the driver, either for all games (Settings) or for a single game (game page, tab
Driver; the exe is suggested and can be changed). The driver applies these presets to DLSS games
without OptiScaler too. The preset in the OptiScaler tab, by contrast, only applies to OptiScaler.
Without a window, `OptiScaler-Hub.exe --nv-read [exe]` prints the presets that are set without
changing anything (its output is in German). The DLSS indicator shows the running DLSS version and
preset in the game. You switch it on and off in Settings; Windows asks for administrator rights each
time, and the change applies after the game restarts.

### Background check

If you want, the app checks for new OptiScaler versions and new DLSS files in the background and
shows a Windows notification when one of your games is affected. The switch is in Settings and is
off by default. Details under [Network and data](#network-and-data).

## Network and data

The app has no server of its own, no account, no telemetry and no crash reports, so the author
receives no data. All requests go directly from your PC to the services below, and like every
request, each of these services sees your IP address.

| When | Where | What is sent |
|---|---|---|
| Start and every update check | `api.github.com`, `raw.githubusercontent.com` | nothing about you: latest releases, DLL list, block list |
| Start and every update check | `reshade.me` | nothing about you: latest ReShade version |
| Once per game folder outside Steam (start, adding a game), and "Reassign cover images" | `store.steampowered.com` | the game's name, to find its Steam ID and cover |
| Start, per game without a cover | `cdn.cloudflare.steamstatic.com` | the game's Steam ID |
| Dialog for matching a game to Steam | `store.steampowered.com` | the prefilled game name and what you type in the search box |
| Install, update | `github.com`, `raw.githubusercontent.com`, `reshade.me` and the download servers GitHub redirects to | nothing about you: packages, DLLs, ReShade setup, effect packs |
| Clicking a GitHub link | `github.com` (in your browser) | nothing about you |
| F5 install into a game without a model file, "Download newest" in Settings | `api.github.com`, `github.com` and the download servers GitHub redirects to | nothing about you: releases of RankFTW/rhi-repo and the model file |
| Clicking "Source rhi-repo" | `github.com` (in your browser) | nothing about you |
| Clicking "Auf Deutsch übersetzen" (German interface only) | `translate.google.com` (in your browser) | the text of the release notes |

So Steam learns which games without a Steam ID are in your list.

The background check creates a scheduled Windows task for your user account. It runs at sign-in and
every 6 hours without administrator rights and only with a network connection, queries GitHub and
shows at most two Windows notifications: one for a new OptiScaler version, one for new DLSS files.
For this the app also registers the protocol `optiscaler-hub:`, so clicking a notification opens the
app. The task points to the exe that is currently running. If you move the exe, the next start
updates the task. If you switch the check off, the app removes the task and the protocol again.

The game list, covers, the package, DLL and ReShade cache and the model store are in
`%LOCALAPPDATA%\OptiScaler-Hub`. The files `state.json` and `log.txt` there contain paths to your
game folders and therefore often your Windows user name. They never leave your PC. Look through them
before you share them in a bug report.

## Removing the app

"Remove all data and entries…" in Settings (or `OptiScaler-Hub.exe --uninstall-app`) deletes the
scheduled task, the app's registry entries and the app's files in the data folder (game list,
caches, model store). Other files in the data folder stay, together with their folders. Your games
stay as they are, with their mods and backups. If the exe is outside the data folder, delete it
yourself afterwards. `--uninstall-app` refuses to run while the app window is open.

This does not reset driver presets or the DLSS indicator; set them back to default in Settings
first. Uninstall OptiScaler from each game with "Uninstall" before that if you installed it with
the app.

## Administrator rights

The app runs without administrator rights. Only the DLSS indicator needs them, because the value
`ShowDlssIndicator` is under `HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore`. When you toggle it,
the app starts Windows' own `reg.exe` from System32 with administrator rights to set this one value.
The Windows prompt therefore names reg.exe (Registry Console Tool), not OptiScaler Hub. The app
itself never runs elevated. Driver presets need no elevation: the app writes them through
`nvapi64.dll` and reports an error if that fails.

## For developers

### Building

No .NET SDK or NuGet is needed; the C# compiler that ships with the .NET Framework 4 in Windows is
enough:

```
cd app
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

The script builds an x64 `OptiScaler-Hub.exe` in the main folder, regenerates `app\icon.ico` and the
version file `app\Version.g.cs` (ignored by git), and then runs the self-test
(`OptiScaler-Hub.exe --selftest`, output "Selbsttest OK") with its own temporary data folder.
`-Version X.Y.Z` sets the program version (default `0.0.0`). A release is built by the workflow
`.github/workflows/release.yml` as soon as a tag `vX.Y.Z` is pushed; it publishes the exe together
with `OptiScaler-Hub.exe.sha256`. The app is written in C# with WPF.

User-visible texts are bilingual through `Lang.T("German", "English")` in `app/Lang.cs`; the fixed
texts of `app/Main.xaml` are translated through the dictionary in `app/Lang.Xaml.cs`, and the
self-test checks that it is complete.

### Tests

With the environment variable `OSHUB_HOME` the app uses that folder instead of
`%LOCALAPPDATA%\OptiScaler-Hub`, leaves the scheduled task alone and does not show the language
dialog (`OSHUB_LANG=en` selects English, otherwise German). The test scripts start the app only with
`OSHUB_HOME` pointing to a temp folder and change no real game folders.

- `tests\regress.ps1`: command-line regression with real packages in throwaway folders (install,
  update, third-party installations, DLL updates, restore, game search). By its own estimate a run
  needs about 8 of the 60 GitHub API requests allowed per hour without sign-in. The DLSS Enabler
  case runs only if `OSHUB_TEST_ENABLER` points to a real `version.dll` of DLSS Enabler.
- `tests\shots.ps1`: UI smoke test through UI Automation; reads the real game list without changing
  it and saves screenshots to `tests\out`.
- `tests\dllshots.ps1`: UI test of the DLL update dialogs with temporary games, screenshots to
  `tests\out`.
- `tests\nvread.ps1`: reads values from the NVIDIA base profile; does not start the app.

```
powershell -NoProfile -ExecutionPolicy Bypass -File tests\regress.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests\shots.ps1
```

## Sources

- [janblade/OptiScaler-F5-DLSSNR-Multipass](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass) (GPL-3.0):
  OptiScaler F5, its releases through the GitHub API, and the guide to the model file.
- [optiscaler/OptiScaler](https://github.com/optiscaler/OptiScaler) (GPL-3.0): OptiScaler, which F5 is based on.
- [Recol/DLSS-Updater-DLLs](https://github.com/Recol/DLSS-Updater-DLLs): version list (`manifest.json`)
  and the vendor files for the DLL updates.
- [Recol/DLSS-Updater-Whitelist](https://github.com/Recol/DLSS-Updater-Whitelist): block list
  (`whitelist.csv`) of games whose DLLs are not replaced.
- [reshade.me](https://reshade.me) (ReShade, BSD 3-Clause, Patrick Mours): latest ReShade version and
  the ReShade setup, whose certificate the app checks. The effect packs come from the official list
  [crosire/reshade-shaders](https://github.com/crosire/reshade-shaders/tree/list); each pack has its
  own author and licence.
- [RankFTW/rhi-repo](https://github.com/RankFTW/rhi-repo) (no licence stated): the model file
  `nvngx_dlssnr.dll` from its releases, checked as described under
  [Model file for Neural Rendering](#model-file-for-neural-rendering).
- Steam (Valve): game names and covers from the Steam store, only for display on your PC.

No code was taken from [Recol/DLSS-Updater](https://github.com/Recol/DLSS-Updater) (AGPL-3.0). The
app only reads the public version list and block list and downloads the vendor files; it checks
whether a file is genuine itself, through Windows signature verification. How driver presets and the
DLSS indicator work (NVAPI function IDs, setting IDs and values, registry keys) comes from an
analysis of DLSS Updater; only this knowledge was used.

## Licence and trademarks

The source code of this app is under the [MIT licence](LICENSE). This applies only to the app
itself. The packages, DLLs, shaders and covers it downloads to your PC are not part of this
repository and remain under the terms of their authors and vendors. The app's background image was
generated with ChatGPT (see `app/hintergrund.png.txt`).

OptiScaler Hub is a non-commercial hobby project. It is not affiliated with, endorsed or reviewed by
the developers of OptiScaler or OptiScaler F5, ReShade, DLSS Updater or RenoDX, nor by NVIDIA, AMD,
Intel, Microsoft or Valve. Please report problems with this app here, not to those projects. DLSS, FSR, XeSS, DirectStorage, Steam and the other product
names are trademarks of their owners and are used here only for description.

Use at your own risk: the app replaces DLLs in game folders. In games with anti-cheat this can lead
to a ban, and the block list does not cover every game.
