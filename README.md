<div align="center">

<img src="src/JackBean.App/Assets/app_icon.png" alt="Memopaw app icon" width="128">

# Memopaw

**Your pet keeps your memos** — a free, open-source **desktop pet with memos and a drag-and-drop launcher** for Windows, macOS and Linux: click the pet to jot something down, or drop any file, folder or drive on it (or on a small always-on-top dock) and it opens with the app *your rules* choose.

[![Latest release](https://img.shields.io/github/v/release/jejezz/jacksbean-avalonia?include_prereleases&label=release&style=flat-square&color=4c9dff)](https://github.com/jejezz/jacksbean-avalonia/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jejezz/jacksbean-avalonia/total?style=flat-square&color=7c5cff)](https://github.com/jejezz/jacksbean-avalonia/releases)
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-34d399?style=flat-square)](#install)
[![.NET 10 NativeAOT](https://img.shields.io/badge/.NET%2010-NativeAOT-512BD4?style=flat-square)](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
[![License: MIT](https://img.shields.io/github/license/jejezz/jacksbean-avalonia?style=flat-square)](LICENSE)

English · [한국어](README.ko.md)

</div>

## Screenshots

| Home — dark | Home — light |
| :---: | :---: |
| <img src="docs/screenshots/home-dark.png" alt="Home window, dark theme: rules and apps" width="360"> | <img src="docs/screenshots/home-light.png" alt="Home window, light theme: rules and apps" width="360"> |

<img src="docs/screenshots/rules-editor-dark.png" alt="Rule editor: file types with extension groups and linked apps" width="720">

## Features

- **Rules you can read** — four targets: **drives**, **folders**, **file types** (by extension) and **everything else**. Each target links up to **10 apps**: one app opens at once; two or more asks you to choose among *only those apps* (drop a folder and you never see your PDF viewer).
- **Edit without touching JSON** — a rule editor with extension groups (images, music & voice, video, PDF, documents, spreadsheets, presentations, archives, text, code), up to **255 rules**, overlap checks, drag-free reordering of linked apps, and one-step **undo**. Pick any program with *Browse for another app…*.
- **“Always open this way”** — tick it in the chooser and the rule is saved for you.
- **Built-in image viewer** — opens in its own window, one window per file.
- **Sync across PCs with Google Drive** — sign in with Google in your browser and press *Sync now*. Rules and apps are merged **per item** (the more recent edit wins; deletions follow). The app can see only the files it created in your Drive, and the sign-in token lives only in the OS secure store (Credential Manager / Keychain / libsecret). Synced through GitHub before? Settings → Sync moves your rules over.
- **A dock that stays out of the way** — sits at a screen edge, remembers where you put it, shows a ring when you drag over it. A tray icon, a **global shortcut** (Ctrl+Alt+J, Windows) and **start at login** are in Settings.
- **Looks right** — light/dark, six color palettes including high contrast, 80–160% text size, Korean/English, bundled Gowun Dodum font with a system-font option for file names.
- **Small and fast** — one **NativeAOT** executable; no .NET runtime to install.

## Install

Download the file for your OS from the [latest release](https://github.com/jejezz/jacksbean-avalonia/releases/latest) (`<version>` stands for the release number):

| OS | File | Notes |
|---|---|---|
| Windows 10/11 (x64) | `JacksBean-<version>-windows-x64-setup.exe` | Not code-signed yet: SmartScreen shows “Windows protected your PC” — choose **More info → Run anyway**. |
| macOS (Apple Silicon, 11.0+) | `JacksBean-<version>-macos-arm64.dmg` | Not notarized yet: **right-click → Open** once, or `xattr -dr com.apple.quarantine "/Applications/Memopaw.app"`. |
| Linux (x64) | `JacksBean-<version>-linux-x64.tar.gz` | Unpack and run `./install.sh` (`--remove` uninstalls). X11/XWayland; the tray icon needs StatusNotifier support; no global shortcut. |

Check a download with `SHA256SUMS.txt`: `shasum -a 256 -c SHA256SUMS.txt --ignore-missing`.

**Memos**: click your pet to jot something down and press Enter. Similar memos show up as you type, so you can add to one instead of starting over. Double-click your pet for the memo board: every memo gets keywords automatically, and the colour of its paw shows how old it is. Set an alarm and your pet reminds you. Memos are stored on this PC; sign in with Google under *Settings → Memos* to sync them with the Notes2Hub phone app through your own Google Drive. With the dock, use the right-click menu.

**First run**: drop something on the dock (the small circle at the screen edge). Double-click it, or use the tray icon, to open the home window where rules and apps live. Your policy is a plain JSON file (`policy.<os>.json`) in the user data folder `JacksBean`.

## How it works

The dock is a separate always-on-top window, and the home window, settings, editors and built-in tools are **independent windows** too — that is the reason this app is written in Avalonia rather than a single-window toolkit. A drop is classified (drive / folder / file + extension), matched against the policy from top to bottom (most specific rule first), and launched **without a shell**, so odd file names can never be interpreted as commands.

## Development

```bash
dotnet build JackBean.slnx
dotnet test JackBean.slnx
dotnet run --project src/JackBean.App               # --home --settings --about open those windows too
./scripts/publish-aot.sh                            # NativeAOT → publish/aot (Windows: scripts\publish-aot.ps1)
```

Structure and conventions: [CLAUDE.md](CLAUDE.md) · plans and decisions: [ROADMAP.md](ROADMAP.md). Sync needs Google sign-in values at build time ([docs/GOOGLE_SETUP.md](docs/GOOGLE_SETUP.md)). To make a Release build without them (sync stays off), set the environment variable `GOOGLE_CLIENT_OPTIONAL=1`.

Releases are cut on a `vX.Y.Z` tag by running `gh workflow run release.yml --ref vX.Y.Z -f publish=true` (Daylight Taskbench does it; `.github/workflows/release.yml` builds the installers for all three OSes and publishes them together).

### Adding a built-in tool

Implement `IBuiltInTool` (one window per file), register it in `App.OnFrameworkInitializationCompleted`, and point an app in the policy at `jackbean:<id>`.

## Credits

- [Avalonia](https://avaloniaui.net) (MIT), [SkiaSharp](https://github.com/mono/SkiaSharp) and [HarfBuzzSharp](https://github.com/mono/SkiaSharp) (MIT)
- [Phosphor Icons](https://phosphoricons.com) (MIT)
- [Gowun Dodum](https://github.com/yangheeryu/Gowun-Dodum) font (SIL Open Font License)

Full license texts are in the app (*About → Open-source licenses*) and in `src/JackBean.App/Assets/Licenses`.

## License

[MIT](LICENSE) © 2026 Jongyun Ahn
