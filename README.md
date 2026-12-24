# ATIS for CAN

Download the current C# desktop client from
[GitHub Releases](https://github.com/JianyueLab-Org/can-atis/releases).
Windows releases provide a versioned portable ZIP and `SHA256SUMS`.
Verify the checksum, extract the complete ZIP, and run `atis-for-can.exe`.

ATIS for CAN is the ATIS desktop client for the **Cerulean Aviation Network**.
It is based on the ATIS workflow and editor from the original project, but its
branding, service endpoints, login flow, and voice integration are adapted for
CAN.

## Features

中文使用文档：[ATIS for CAN 用户指南](doc/index.html)（可直接用浏览器打开）。
文档源码及构建方式见 [doc/README.md](doc/README.md)。

- ATIS station profiles, presets, templates, NOTAMs, and airport conditions
- METAR processing and ATIS letter management
- CAN FSD connection for controller/ATIS presence and text ATIS replies
- CAN Mumble voice integration
- English-only and bilingual Chinese/English ATIS (MH/T 4034-2012 order & MH/T 4014 phraseology), with side-by-side templates and toggled, offline auto-translated airport conditions and NOTAMs
- Dark CAN-themed Avalonia UI
- Local bundled airport data for first launch and offline configuration
- Compact CAN client UI adapted from [can-client-ui](https://github.com/JianyueLab-Org/can-client-ui)
  (`AtisClient`, revision `7039d3f`), with Chinese navigation and shared dark design tokens
- Station navigation on the left or across the top; change **用户设置 → 席位列表放在顶部**
- Native Windows audio backend built with MSVC

## CAN services

The desktop client uses these defaults:

```text
FSD:    fsd.ceruleanavi.net:6809
Mumble: audio.ceruleanavi.net:64738
Data:   https://data.ceruleanavi.net/v1/data.json
```

FSD authentication uses the CAN ID and network password. The client does not
use VATSIM authentication, the vATIS SignalR hub, or a VATSIM voice REST API.

## Text to Speech

Text to Speech uses the CAN TTS service ([can-tts](https://github.com/JianyueLab-Org/can-tts),
DECtalk **Huge Harry**). Select **Text to Speech** in the station configuration, choose
a voice and speech rate (120–240 WPM), save, and use **Sandbox** to preview audio.

```text
Synthesis: https://tts.ceruleanavi.net/speech/synthesize
Voices:    https://tts.ceruleanavi.net/speech/voices
```

Each synthesis request carries the CAN ID and network password from **User Settings**;
the service verifies them with the CAN auth API before synthesizing. The response is
raw mono 48 kHz signed 16-bit little-endian PCM. The CAN TTS service accepts English
ASCII text only.

On Windows, local Windows SAPI voices also appear in the voice list (prefixed with
`Windows: `). Selecting a `Windows: ` voice synthesizes audio offline with the local
Windows TTS engine without requiring CAN credentials, and supports any language
installed in Windows Speech (including Chinese).

`CAN_TTS_URL` and `CAN_TTS_VOICES_URL` override the endpoints, for example
`http://127.0.0.1:8080/speech/synthesize` for a local can-tts instance.

## Bilingual Chinese/English ATIS

Enable **中英双语 ATIS** when creating a station to initialize it with CAAC defaults (`ChineseAtisFormat`) following MH/T 4034-2012 broadcast order and MH/T 4014 radiotelephony pronunciation (serial digits read `0`/`1`/`2`/`7` as `洞`/`幺`/`两`/`拐`, `{...}` group-form altitudes such as `{1200}` read in hundreds/thousands, runway/taxiway phrasing, and Chinese METAR decoding). Toggling the setting on an existing station prompts before replacing formatting and separators, and backs up the current configuration so switching back can restore it.

- **Broadcast order and transport**: Bilingual output is always Chinese followed by English—separated by 1 second of 48 kHz mono silence for synthesized voice audio, and newline-separated UTF-8 wrapped to 64 characters or fewer per line for FSD text (English-only multi-line text keeps its existing line breaks).
- **Voice routing**: If a local `Windows: ` Chinese voice is chosen, it synthesizes the Chinese half and an installed English Windows SAPI voice is picked automatically for the English half. If a CAN TTS voice is chosen, enabling bilingual mode keeps that selection for the English half while the Chinese half routes to an installed Chinese Windows SAPI voice. Missing Chinese Windows SAPI voices, non-Windows platforms, and WAV voice pack mode fail with an error rather than falling back to an English voice.
- **Separate templates**: **通播配置 → 预设** displays `ATIS Template:` (English) beside `中文 ATIS Template:` (saved in each preset's `chineseTemplate`). Leaving `中文 ATIS Template:` blank keeps legacy single-template behavior; leaving the English template blank falls back to the built-in companion English template.
- **Bilingual airport conditions and NOTAMs**: On bilingual stations, both the main station panel and **通播配置 → 沙盒** add a header toggle (`中文 ⇄ 切英文` / `英文 ⇄ 切中文`), an **自动翻译** checkbox (off by default; when enabled, syncs Chinese edits one-way to English without overwriting manual Chinese text when editing English), and manual **译→英** / **译→中** buttons for **机场情况** (`englishAirportConditions`) and **航行通告** (`englishNotams`). The offline rule-based translator (`AirportConditionsTranslator`) covers common CAAC/ICAO operational phrases and preserves unrecognized text for manual editing; when an English field is left blank, `AtisBuilder` auto-translates the Chinese text.
- **NOTAM prefix**: Bilingual stations omit the `NOTAMS...` / `NOTICES TO AIR MISSIONS:` prefix in both the Chinese and English halves; English-only stations keep the default prefix.

## Build on Windows

### UI integration

The production client keeps Avalonia 11 and ReactiveUI. The Avalonia 12 UI prototype's
design tokens and ATIS layout are adapted in `Ui/Styles/CanTokens.axaml`,
`Ui/Styles/CanTheme.axaml`, and the existing `Ui/` views. Controls remain bound to
the production station view models for METAR overrides, ATIS acknowledgement,
airport conditions/NOTAM editing, presets, recording, preview, and CAN connection.
The station navigation preference is saved in the existing application configuration
and takes effect immediately after saving settings.

Run the desktop app from the repository root:

```powershell
dotnet run --project src/CanAtis.Desktop
```

### Single-file Windows release

The Python voice worker is **not in this repository**. It is maintained together
with the Python side in [can-audio](https://github.com/JianyueLab-Org/can-audio)
(`main` branch, `atis-worker/`), and every build compiles the latest
version from there.

```powershell
# Python 3.12 x64 with can-audio's requirements-build.txt installed:
./build-single-file.ps1 -Python C:/path/to/python.exe -CanAudio C:/path/to/can-audio
```

Without `-CanAudio`, the script clones can-audio's `main` branch into
`build/can-audio`. It runs can-audio's `atis-worker` tests, freezes the worker
with PyInstaller as `can-voice-worker.exe`, publishes the single-file client,
and runs `atis-for-can.exe --self-test`.

Output: `release/can-atis-single-file/atis-for-can.exe`, plus
`can-audio-commit.txt` naming the can-audio commit that was used.
`release/atis-for-can-<version>-win-x64.zip` contains that directory's files at
the archive root. The executable name remains `atis-for-can.exe`.
The executable embeds the .NET runtime, native audio, airport data, and the frozen
voice worker (including pymumble-udp and Opus). Runtime files are extracted
automatically. `atis-for-can.exe --self-test` checks the bundled airport data,
native audio initialization, and voice worker startup.

When running from source there is no embedded worker. Point `CAN_VOICE_WORKER`
at can-audio's `atis-worker/can_mumble_worker.py` (and `CAN_PYTHON` at a Python
with can-audio's `requirements-voice.txt`), or at a built `can-voice-worker.exe`.

### Linux and macOS UI

The production UI adapts can-client-ui's Linux/macOS update (`7039d3f`) to
Avalonia 11 and the existing ReactiveUI view models. It includes cross-platform
Chinese/symbol font fallbacks, vector window icons, and borderless resize handles
in the main and ATIS configuration windows. macOS uses pointer-driven resizing;
Linux delegates resizing to X11/XWayland. Linux uses `can-atis-client` as its
WM_CLASS and disables X session management. Under niri, the main window opens
floating and then restores resizing after activation (or a three-second fallback).

Linux requires fontconfig, ICU and a Chinese font such as Noto Sans CJK SC.
Wayland sessions need XWayland; niri needs xwayland-satellite. macOS targets
Apple Silicon (`osx-arm64`); Linux uses the common `linux-x64` target.

Installation is manual: extract the complete Linux package into
`~/.local/bin/CAN/atis-for-can`, or place the macOS `.app` in
`~/Applications/CAN`. Keep all bundled dependencies together. Close the client
before replacing its files for an update. To uninstall, delete only its application
folder or `.app`; user settings, profiles and voice packs remain unless separately
deleted. Manual installation does not register the client with CAN Downloader.
See [installation instructions](doc/content/installation.md).

### Releases

`.github/workflows/release.yml` builds and releases on every push to `main`,
following can-audio's release workflow: the patch number is the highest existing
`v3.0.*` tag plus one (the first release is `v3.0.0`), the workflow tags the
commit and publishes `atis-for-can-<version>-win-x64.zip` with a `SHA256SUMS`
file hashing the ZIP. GitHub's asset SHA-256 digest is used by the CAN API relay.
The major and minor version live in `<Version>` in `CanAtis.Desktop.csproj`; change it together
with `SERIES` in the workflow. Release notes in `doc/releases/v<version>.md` are
added to the release when present. A manual run (`workflow_dispatch`) only
uploads the build as an Actions artifact.

The CAN API provides ATIS updates and downloads only after the matching versioned
ZIP is published.
Releases 3.0.4 and earlier do not provide the ZIP required by that mapping.

At startup, portable and single-file clients check the CAN API JSON endpoint
`https://api.ceruleanavi.net/api/v1/clients/latest?client=atis-for-can&version=<current>`.
Only `update.available: true` with a newer version prompts the user. Accepting
opens `https://api.ceruleanavi.net/api/v1/clients/download/atis-for-can?v=<version>`.
The client does not download, install, restart, or downgrade itself.
Unavailable update checks do not block startup. Close the client before
replacing its files. Clicking the version opens that version's GitHub release notes.

Updater loopback smoke (no credentials or public service requests):

```powershell
dotnet test src/CanAtis.Desktop.Tests/CanAtis.Desktop.Tests.csproj --filter FullyQualifiedName~ClientUpdaterTests
```

The checks use a local TCP HTTP server and the production downloader. They cover
portable checks, the request query, relay links, no update, stale/downgrade
offers, malformed responses, and unavailable service responses.

Login uses the member's CAN ID, name and network password. No controller rating
selection is required; the FSD connection advertises the ATIS facility and the
base network rating. Pilot accounts can use the same login form.

The current station's bottom status bar shows FSD TCP RTT and the voice worker's
actual TCP/UDP transport and keepalive RTT. Missing measurements appear as `-- ms`.
Voice transport statistics reuse the Python CAN clients' `udp_active`,
`udp_ping_stats` and `ping_stats` logic. The worker remains connected and loops
the broadcast until stopped or the connection is lost.

Click **日志** in the main toolbar to open
the `Logs` folder beside `atis-for-can.exe`. Logs roll daily as
`can-atis-yyyyMMdd.log`, also roll at 20 MB, and retain the most recent 30 files.
They include FSD connection events, voice transport/latency changes, worker errors,
and application exceptions. Login packets and network passwords are excluded.

Requirements:

- Visual Studio with the Desktop C++ workload
- .NET 10 SDK
- CMake and Ninja

Build the native audio library from a **Visual Studio Developer PowerShell**:

```powershell
cd NativeAudio
cmake -S . -B build-msvc-release -G Ninja `
  -DCMAKE_BUILD_TYPE=Release `
  -DNATIVE_DLL_OUTPUT_DIR="$PWD/../src/CanAtis.Desktop/Voice/Audio/Native"
cmake --build build-msvc-release
```

Build and publish the desktop client:

```powershell
cd ..
dotnet publish src/CanAtis.Desktop/CanAtis.Desktop.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=false `
  -o release/can-atis-win-x64
```

Copy `NativeAudio.dll` to the publish directory if it is not copied by the
project file. The executable is `atis-for-can.exe`.

Updater regression tests use an IPv4 loopback server addressed as `localhost`.

## Repository layout

```text
src/CanAtis.Desktop/       C# CAN ATIS desktop application
src/CanAtis.Desktop.Tests/ Desktop and ATIS tests
src/Can.Network/           FSD protocol library used by the client
NativeAudio/              Native audio backend and CMake build
build-single-file.ps1     Windows self-contained single-file release build
.github/workflows/        Release workflow (build, tag, GitHub Release)
```

## License

GPL-3.0-or-later. Modified from [vATIS](https://github.com/vatis-project/vatis)
(© 2024 Justin Shannon); see [LICENSE](LICENSE) for the notice and full text.
