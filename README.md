# Byeblue

[![CI](https://github.com/LucasRedjaimia/Byeblue/actions/workflows/ci.yml/badge.svg)](https://github.com/LucasRedjaimia/Byeblue/actions/workflows/ci.yml)

Byeblue is a free, open-source Windows app that helps you understand why a PC crashes (blue screens, GPU timeouts, sudden reboots) and suggests fixes.

![Byeblue's Crashes page: a list of five blue screens, and for the selected one the faulting driver (nvlddmkm.sys), an explanation in plain words and the values read from the dump file](docs/crash-diagnosis.png)

*Blue screens recorded on the developer's own PC, as Byeblue shows them.*

**[Download the latest version](https://github.com/LucasRedjaimia/Byeblue/releases/latest)**: a single `Byeblue-<version>.exe`, no installation needed (Windows 10 / 11, 64-bit).

**[See the presentation page](https://byeblue.app/)** (also [in French](https://byeblue.app/fr/)).

If Windows or your browser warns you about the download, see [Windows warnings](#windows-warnings).

**Mac (preview)**: [Byeblue for Mac](mac/README.md) for Apple Silicon is in early development, with its own versions: [Mac releases](https://github.com/LucasRedjaimia/Byeblue/releases?q=mac-v&expanded=true).

Byeblue was called **Dump Finder** up to version 6.

## What it does

- **Explains crashes.** It reads the Windows event logs and crash dumps, names the driver or component involved and lists its common causes.
- **Checks the hardware.** BIOS, memory, graphics card, SSDs and drivers known to cause problems.
- **Tests stability.** It puts the processor, memory, graphics card and drives under load, and checks the results for errors.
- **Applies fixes.** Well-known Windows settings that stabilise a PC, all reversible.
- **Cleans up.** Temporary files, startup programs, preinstalled apps and the largest files and folders.

An AI assistant is optional and needs your own API key; everything above works without it. The interface is available in 14 languages. See [Features in detail](#features-in-detail) for the full list.

![Stability test page: the list of tests, live CPU and GPU readings, and the result of the last quick test, with 7 of 7 stages passed and no errors found](docs/stability-test.png)

*The stability test, with the result of a real 24-minute quick test on the same PC.*

![Hardware page: BIOS version, memory speed, Resizable BAR and PCIe link, each marked Healthy](docs/hardware.png)

*The hardware checks on the same PC.*

## Was the diagnosis right?

Byeblue needs crashes from other PCs to get better. If you try it on a real blue screen, [tell me if it was right](https://github.com/LucasRedjaimia/Byeblue/issues/new/choose), in English or in French. It takes two minutes, and a wrong diagnosis is just as useful.

## Windows warnings

Releases are not signed yet, so Windows may not recognise a new version ([code signing policy](CODE_SIGNING_POLICY.md)). Download it only from the [releases of this repository](https://github.com/LucasRedjaimia/Byeblue/releases), then:

- **The browser says the file is not commonly downloaded**: open the menu next to the download and choose to keep it.
- **"Windows protected your PC"**: click **More info**, then **Run anyway**.
- **Smart App Control blocks the app** (Windows 11): it has no exception for a single app. Do not turn it off for Byeblue; wait for a signed version.
- **The antivirus names a threat** (for example `Trojan:…`): do not run the file. Please [open an issue](https://github.com/LucasRedjaimia/Byeblue/issues) with the exact name and the version.

To check a download, compare its SHA-256 with the one GitHub shows next to the file on the release page:

```powershell
Get-FileHash .\Byeblue-<version>.exe
```

## Uninstall

Byeblue is a single file, with no installer:

1. Undo the changes you no longer want in **Tools › History**: deleting the app does not undo them.
2. Turn off its start with Windows in the settings, if you had turned it on, and remove it from any AI client you connected.
3. Close it, then delete the exe and the folder `%LOCALAPPDATA%\DumpFinder` (it keeps the app's former name, so settings and history carried over).

## Privacy

No account, no telemetry. The [privacy policy](PRIVACY.md) lists every connection the app makes and what it sends.

At launch, the app checks GitHub for a newer version and shows what's new with a download link. No update is downloaded or installed automatically. The same check refreshes the [detection data](#detection-data). It can be turned off in **Settings › Updates**.

## Code signing policy

Windows releases are not signed yet; an application to SignPath Foundation is being prepared. See the [code signing policy](CODE_SIGNING_POLICY.md) for what will be signed, how it is built and who approves it.

## Features in detail

- **Crashes**: reads the Windows event logs and crash dumps (minidumps), identifies the driver or component involved and explains its common causes.
- **Hardware**: BIOS, memory (EXPO/XMP), GPU, SSDs (SMART), risky drivers, Windows version, and the **GPU curve** (NVIDIA, with MSI Afterburner): the voltage/frequency curve of each saved profile and the one applied right now (read through Afterburner's documented control shared memory), over the stock curve, with a safer suggested version, tips (a point above the plateau, points pushed harder than the target, memory offset) and the values to set by hand. Read-only: Byeblue never writes the curve.
- **Stability test**: every test checks its own results.
  - **Tests**: CPU all cores (small / medium / large data set, Normal or Extreme, steady or variable load, integer / SIMD, auto or fixed threads, errors counted per core), CPU core by core (all cores, P-cores or E-cores, 1 or 2 threads per core), Linpack-like matrices (verified by a Freivalds check and run-to-run checksums), memory with presets (standard, extreme, walking bits, bit fade, spikes, heat), CPU + RAM together, GPU compute with a steady, variable or switching load (down to 200 ms), VRAM, Power (CPU + GPU at full load), CPU + GPU load spikes, storage on any drive, and "monitoring only" to record a game session. Quick and thorough suites, Bronze to Platinum **stability certificates** (CPU, memory, GPU, system, system without GPU, 1 h to 12 h) and custom schedules. Safety: thermal cutoffs (CPU, GPU, GPU hot spot, memory junction), stop on error or on a WHEA error, sound alerts. HTML report / certificate export.
  - **Monitoring**: every sensor LibreHardwareMonitor reads (CPU, GPU, motherboard Super I/O, memory, drives, power supply) with min / max / average, filters and a graph; recorded to CSV during a run. The last readings are saved every few seconds, so after a crash the result shows the "last known status".
  - **Benchmarks**: CPU single / multi thread, memory bandwidth, cache and RAM latency, storage, compared with previous runs.
  - **System**: CPU (topology, caches, instruction sets, microcode), memory modules, board / BIOS / Secure Boot, graphics, drives, Windows.
- **Fixes**: well-known Windows settings that stabilise a PC (TDR, MPO, NVMe SSD HMB…), all reversible.
- **Optimise**: official Windows settings, preinstalled apps, startup programs, temporary file cleanup, and **Storage**: the largest programs (with their own uninstaller), folders (drill-down of the user folder or a whole drive) and files, each with Show in Explorer and Move to Recycle Bin (undoable from Tools › History). Windows, programs, the profile's standard folders, AppData's Microsoft parts and keys only get Show in Explorer.
- **AI assistant** (optional, with your own API key) and an MCP server.
- Interface in 14 languages: English, French, Spanish, German, Italian, Portuguese, Polish, Dutch, Turkish, Russian, Ukrainian, Simplified Chinese, Japanese and Korean.
- Keyboard and screen readers: every control has a name for Narrator / NVDA, **Ctrl+1…7** open the sections, **F5** runs a new scan, **Esc** closes the crash details; Windows contrast themes are followed.

## Build

Requirements: [.NET 8 SDK](https://dotnet.microsoft.com/download) (the project targets .NET Framework 4.8).

```powershell
.\build.ps1
```

The executable is written to the repository root: `Byeblue.exe`.

## Tests

The app has built-in self-tests. Each one writes a report and returns the number of failed checks as its exit code:

| Command | Checks |
|---|---|
| `Byeblue.exe --parse-selftest out.txt` | crash dump parsers on truncated / corrupted files (no exception, no hang); Afterburner curve and control memory decoding, active profile, curve analysis |
| `Byeblue.exe --detect-selftest out.txt` | detection rules (drivers, Windows versions, BIOS, NVMe), read-only |
| `Byeblue.exe --update-selftest out.txt` | version parsing, release link safety, one request to GitHub |
| `Byeblue.exe --optimize-selftest out.txt` | Optimise page; applies then undoes one harmless setting (Game Mode); Storage sizes, protection, Recycle Bin and undo in a temporary folder |
| `Byeblue.exe --stress-selftest out.txt [cpu,cpuopts,linpack,ram,ramopts,monitor,sensors,disk,gpu,bench]` | each stress engine and option set, clean (must pass) and with an injected fault (must fail) |
| `Byeblue.exe --ui-selftest out.txt` | opens the window: text contrast of both themes (WCAG AA), a screen-reader name on every control, keyboard shortcuts |

`dotnet run --project tools/I18nTool -- --check src src/Locales` checks the translations (missing keys, placeholders, plural forms).

GitHub Actions runs the build, the translation check and the self-tests (without the GPU stress test) on every pull request and on `main`. The Mac app is built only when its files, or the ones it shares with the Windows app, change.

## Translations

All interface texts live in `src/Locales/`, one JSON file per language (embedded in the exe at build time):

- `<code>.json`: interface texts, `"key": "text"`. `en.json` is the reference; a key missing in a language falls back to English.
- `<code>.engine.json`: texts built by the diagnostic engine, keyed by their exact English sentence (`en.engine.json` lists them all).

When translating:

- Keep placeholders such as `{0}`, `{1:HH:mm}` (they may move inside the sentence), emoji, `\r\n` line breaks and technical names (BSOD, TDR, NVMe, XMP…).
- Values written as `one: … | other: …` depend on a count. Use the plural forms of your language (`one`, `few`, `many`, `other` for Polish, Russian, Ukrainian; a single plain sentence for Chinese, Japanese, Korean).

To add a language: add a value to `AppLang` (`src/Core/Models.cs`, append only), a row to the `Codes`, `Cultures` and `Natives` tables in `src/Infrastructure/Localizer.cs`, and the two JSON files.

To check that longer texts fit, `Byeblue.exe --screenshot <folder> --lang qps` captures every page in a pseudo-language (English with accents, about 40% longer, each text in `[ ]`): a missing `]` shows a cut text.

`tools/I18nTool` helps with this work: `--check` validates every language, `--split` / `--merge` cut a language file into chunks for translators and put them back together, `--add` merges new keys. Its usage is described at the top of `tools/I18nTool/Program.cs`.

Several translations (Polish, Dutch, Turkish, Russian, Ukrainian, Chinese, Japanese, Korean) were machine-assisted: corrections from native speakers are welcome.

## Detection data

`data/detection.json` holds the detection tables: NVIDIA driver releases with a known problem (and minimum releases per GPU family), DRAM-less NVMe models and the Windows build affected by the HMB issue, Windows end-of-servicing dates per build and edition, and the catalog of risky kernel drivers.

- It is **data only**: version numbers, model tokens, dates, driver file names, and Locales keys (`detection_checks.*`, `risky_drivers.*`) for every explanation, never free text. Every field is validated; a file that does not match the schema is ignored as a whole.
- The copy in the repository is embedded in the exe as the default. When "check for updates at launch" is on (Settings › Updates), the app also downloads `https://raw.githubusercontent.com/LucasRedjaimia/Byeblue/main/data/detection.json` (10 s timeout, 256 KB max) and uses it only if it is valid and its `version` is higher; it is cached in `%LOCALAPPDATA%\DumpFinder\data`.
- It cannot widen what the app acts on: only drivers of the **embedded** catalog can be disabled or reverted. A driver added by a downloaded copy is shown as a warning under Hardware › Conflicts, without a fix button.

To update it: edit the file, increase `version` by one and set `updated` (`yyyy-MM-dd`), add any new explanation as a key in all `src/Locales/<code>.json` files (a key that does not exist in `en.json` makes the file invalid), run `--update-selftest`, then merge to `main`. Installed apps pick it up at their next launch; a new key or a new disableable driver needs a new release of the app.

## Publish a new version

The Windows and Mac apps have **separate version numbers** and tags, because they are at different stages:

| App | Tags | Release title | Script |
|---|---|---|---|
| Windows | `v6.2.0` | Byeblue 6.2.0 | `release.ps1` (below) |
| Mac | `mac-v0.1.0` | Byeblue for Mac 0.1.0 | `mac/release.sh` (see [mac/README.md](mac/README.md)) |

The Windows release is always the one marked **Latest** on GitHub: installed Windows apps check `/releases/latest` for updates. `release.ps1` passes `--latest` and `mac/release.sh` passes `--latest=false`; a Mac release must never be marked Latest by hand either.

Requirements: [GitHub CLI](https://cli.github.com/), signed in (`gh auth login`), on the `main` branch.

1. Run `.\release.ps1 -Version 6.1.0`. The first time, the script creates `release-notes\v6.1.0.md` and stops.
2. Write the new features and fixes in that file (Markdown).
3. Run `.\release.ps1 -Version 6.1.0` again. The script bumps the version number, checks that the app builds, commits, tags and pushes, then starts the [Release (Windows)](.github/workflows/release.yml) workflow. Add `-Draft` to get a draft release.
4. The workflow builds the exe from the tag and publishes the release, with the exe named after its version (`Byeblue-6.1.0.exe`) so downloaded updates never take an older version's file name. If it fails, start it again from the Actions page on the same tag.

### Turn on signing

Once SignPath has accepted the project:

1. In SignPath, link the GitHub.com trusted build system to the project and enter the artifact configuration of [`.signpath/artifact-configuration.xml`](.signpath/artifact-configuration.xml).
2. In GitHub (Settings › Secrets and variables › Actions), add the secret `SIGNPATH_API_TOKEN` and the variables `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`, and last `SIGNPATH_ORGANIZATION_ID`, which turns signing on.
3. Try it without publishing: start the workflow on `main`. It stops after the signature.
4. Update the status in [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md) and in the sections above.

From then on, each release waits up to five hours for its signing request to be approved on SignPath, and is not published without a valid signature.

Users see the new version the next time they open the app.

## License

[MIT](LICENSE).

## Third-party components

- [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0): CPU temperature, through the [PawnIO](https://pawnio.eu/) driver.
  It brings [PawnIO modules](https://github.com/namazso/PawnIO.Modules) (LGPL-2.1), [DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit), [RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) and [BlackSharp](https://github.com/Blacktempel/BlackSharp) (MPL-2.0), and [HidSharp](https://software.seekye.com/hidsharp) (Apache-2.0).
- [Anthropic SDK for C#](https://github.com/anthropics/anthropic-sdk-csharp) (Apache-2.0).
- [.NET libraries](https://github.com/dotnet) from Microsoft (MIT): the `System.*`, `Microsoft.Bcl.*` and `Microsoft.Extensions.AI.Abstractions` packages the two libraries above depend on.
- [Costura.Fody](https://github.com/Fody/Costura) and [Fody](https://github.com/Fody/Fody) (MIT): bundle the dependencies into a single executable.
- Mac app: [Avalonia](https://github.com/AvaloniaUI/Avalonia) (MIT) for the interface, [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT) for the icons.
