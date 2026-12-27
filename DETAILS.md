# OptiScaler Hub: details

Background for readers who want to know exactly what the app does. The short version is in the
[README](README.md).

## Installing F5

You choose the graphics API (DX12, DX11 or Vulkan) and the proxy DLL name under which the game loads
OptiScaler. "Install previous version" offers releases from the last 10.

The suggested API comes from the import tables of the game's exe files: the DLLs Windows loads for
them, including delay-loaded ones. A `D3D12\D3D12Core.dll` (Agility SDK) also counts as DX12. If no exe
imports `d3d12.dll`, `d3d11.dll` or `vulkan-1.dll`, for example because the engine loads its renderer
later, the app looks for these names as text in the folder's exe and DLL files. If several APIs
turn up, it suggests DX12 first, then Vulkan, then DX11.

By default the game search also adds games without their own upscaler, because F5 works there too.
Switch off "Also games without DLSS, FSR or XeSS" in Settings to list only games that ship DLSS, FSR
or XeSS. Games you removed from the list stay out. "Find games" in Settings runs the search by hand.

The app never deletes, moves or copies a file through a folder link (junction or symlink) inside a
game folder. If the backup folder, `OptiScaler\` or `reshade-shaders\` is such a link, it stops before
changing anything. A game folder that is itself a link, such as a Steam library moved to another
drive, works as usual. OneDrive folders don't count as links.

## Third-party installations

The app finds OptiScaler under any of the usual proxy names, as `OptiScaler.asi` or as an old
`nvngx.dll`. "Uninstall", and an F5 install over it, move its files (including `OptiScaler.ini`) to
`.optiscaler-hub-backups\<time>\altbestand` in the game folder. The app never starts the other tool's
uninstaller and downloads none of these tools. It reads each DLL's version info to decide whether it
belongs to a mod, so game DLLs such as the Windows `dbghelp.dll` stay.

## Model file

What the app downloads from [janblade/dlssnr-runtimes](https://github.com/janblade/dlssnr-runtimes/releases):

- RTX 50: the newest NVIDIA original, from packages named `nvngx_dlssnr_<version>-nvidia.zip`
  (currently 310.9.16).
- RTX 20, 30 and 40: the modified 310.9.16 by ShortFuse from `nvngx_dlssnr_310.9.16-shortfuse.zip`,
  the version F5's [guide](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass/blob/main/INSTALL-DLSSNR.md)
  names for these cards.
- AMD, Intel or an unrecognised card: nothing.

Checks before a download goes into the model store:

1. The ZIP must match the SHA-256 GitHub reports for it. The same file name in the same repo must
   also keep the checksum it had on the first download (`pakete.sha256`), so a silently replaced release is refused.
2. The ZIP must hold exactly one `nvngx_dlssnr.dll` of at most 1 GB. The app unpacks only that file,
   under a name of its own.
3. The modified version is accepted only if its SHA-256 is in the app's list. It has no NVIDIA
   signature, so a new modified version needs an app update.
4. An NVIDIA original is accepted if its SHA-256 is in the list, or if Windows confirms a valid
   Authenticode signature from NVIDIA Corporation (revocation of the whole chain checked online; no
   answer means rejected) and the file details say DLSSNR with the version from the package name.
   Newer originals therefore work without an app update; their checksum goes into
   `modell\nvidia-signiert.txt`.

If a check fails, nothing is adopted and the ZIP is deleted. A ZIP whose content failed is remembered
by its checksum (`modell\abgelehnt.sha256`) and not downloaded again. Without a network connection
the app uses what is already in the model store.

Known versions (by SHA-256):

- `310.9.16-nvidia`: NVIDIA original 310.9.16, RTX 50.
- `310.8-nvidia`: NVIDIA original 310.8, RTX 50.
- `310.9.16`: modified 310.9.16, RTX 20, 30 and 40, fallback on RTX 50.
- `310.8-mod`: modified 310.8, RTX 20, 30 and 40.

Downloaded and selected files go into the model store (`modell\<id>\` in the data folder) only if the
checksum still matches after copying. On each F5 install the app takes the newest fitting version
from the store or from another game in your list; with an unrecognised card it uses the file you
selected last. Before F5 is uninstalled, a known version missing from the store is copied there.

## DLL updates

From the DLSS Updater list the app takes only file names it knows for each technology (such as
`nvngx_dlss*.dll`, `sl.*.dll`, `libxess*.dll`, `amd_fidelityfx*.dll` and `dstorage.dll`), so the
list cannot make it replace any other DLL. Backups are `.dlsss` files next to the replaced DLL and can
be restored per game or one file at a time. `nvngx_dlssnr.dll` is never offered as an update.

A single game with anti-cheat is updated only after a confirmation. Until the block list has been
downloaded once, the app replaces nothing; after that it works offline with the saved lists.

ReShade effect packs come from their authors on github.com without a checksum; the app downloads
them again at most every 7 days. The ReShade setup's certificate is checked against the thumbprint
published on reshade.me.

## DLSS presets

Presets are set for all games in Settings or for one game on its page, tab Driver. The preset in the
OptiScaler tab applies only to OptiScaler. `OptiScaler-Hub.exe --nv-read [exe]` prints the presets
without changing anything (output in German). Toggling the DLSS indicator asks for administrator
rights each time and applies after the game restarts. Driver presets are written through
`nvapi64.dll` without elevation.

## Network requests

| When | Where | What is sent |
|---|---|---|
| Start and every update check | `api.github.com`, `raw.githubusercontent.com` | nothing about you: latest releases, DLL list, block list, latest release of this app |
| Start and every update check | `reshade.me` | nothing about you: latest ReShade version |
| Once per game folder outside Steam, and "Find cover images again" | `store.steampowered.com` | the game's name, to find its Steam ID and cover |
| Start, per game without a cover | `cdn.cloudflare.steamstatic.com` | the game's Steam ID |
| Dialog for matching a game to Steam | `store.steampowered.com` | the prefilled name and what you type |
| Install, update | `github.com`, `raw.githubusercontent.com`, `reshade.me` and GitHub's download servers | nothing about you: packages, DLLs, ReShade setup, effect packs |
| F5 install into a game without a model file, "Download newest" | `api.github.com`, `github.com` and GitHub's download servers | nothing about you: dlssnr-runtimes releases and the model file |
| "Install and restart" for an app update | `github.com` and GitHub's download servers | nothing about you: the new `OptiScaler-Hub.exe` |
| Clicking a GitHub link or "Source dlssnr-runtimes" | `github.com` (browser) | nothing about you |
| "Auf Deutsch übersetzen" (German interface only) | `translate.google.com` (browser) | the release notes |

The background check is a scheduled task for your user account. It runs at sign-in and every 6
hours, without administrator rights and only with a network connection, and shows at most three
notifications (new OptiScaler version, new DLSS files, new version of this app). It never installs
anything. It registers the protocol `optiscaler-hub:`
so a click on a notification opens the app. The task points to the running exe; moving the exe and
starting it again updates the task. Switching the check off removes the task and the protocol.

## App updates

The app compares its own version with the latest release of
[Pantix96/OptiScaler-Hub](https://github.com/Pantix96/OptiScaler-Hub/releases). Only tags like
`v1.6.0` with an asset named `OptiScaler-Hub.exe` count. A locally built exe (version 0.0.0) does
not look for updates. After you confirm, the app

1. downloads the exe as `OptiScaler-Hub-<tag>.exe` into the data folder and checks it against the
   SHA-256 GitHub lists for the asset. The checksum is remembered in `pakete.sha256`, so a release
   asset that is later replaced with a different file is refused;
2. reads the name and version from the file without running it. Both must match the release;
3. copies the new exe next to the running one and checks the copy, then renames the running exe to
   `<name>.exe.update-backup` and the copy to `<name>.exe`, and starts it. If a step fails, the old
   exe goes back. The new exe waits until the old process has ended and deletes the backup once its
   window is open, and only if the backup is an older version of this app. A file with the backup's
   name that is not an older version of this app stops the update before anything changes.

If the new exe exits within 3 seconds of starting (for example because an antivirus removed it),
the old exe goes back as well. The exe is not code-signed, so an antivirus may hold or remove the new
file; the error message then says that the old version stays, or where its backup is if it could not
be put back. Swapping the files takes two renames. A power cut between them leaves the old version
as `<name>.exe.update-backup`; renaming it back restores the app.

## Removing the app

"Remove all data and entries…" (or `OptiScaler-Hub.exe --uninstall-app`, which refuses to run while
the window is open) deletes only the app's own files in the data folder; other files there stay.

## Development

`app\build.ps1` builds an x64 `OptiScaler-Hub.exe` in the main folder, regenerates `app\icon.ico` and
`app\Version.g.cs` (ignored by git) and runs `OptiScaler-Hub.exe --selftest` with a temporary data
folder. `-Version X.Y.Z` sets the version (default `0.0.0`). The workflow
`.github/workflows/release.yml` builds a release for each pushed tag `vX.Y.Z` and publishes the exe
with `OptiScaler-Hub.exe.sha256`. If that release is already published, it only builds and runs the
self-test. The app is C# with WPF.

Texts are bilingual through `Lang.T("German", "English")` in `app/Lang.cs`; the fixed texts of
`app/Main.xaml` are translated in `app/Lang.Xaml.cs`, and the self-test checks that list is complete.

With `OSHUB_HOME` set, the app uses that folder as its data folder, leaves the scheduled task alone
and skips the language dialog (`OSHUB_LANG=en` for English). The test scripts always set it to a temp
folder and change no real game folders.

- `tests\regress.ps1`: command-line regression with real packages in throwaway folders. A run uses
  about 8 of the 60 GitHub API requests allowed per hour without sign-in, and downloads the model
  files once (about 390 MB). The DLSS Enabler case runs only if `OSHUB_TEST_ENABLER` points to a
  real `version.dll` of DLSS Enabler.
- `tests\shots.ps1`: UI smoke test through UI Automation; reads the real game list without changing
  it and saves screenshots to `tests\out`.
- `tests\dllshots.ps1`: UI test of the DLL update dialogs with temporary games.
- `tests\nvread.ps1`: reads values from the NVIDIA base profile; does not start the app.
