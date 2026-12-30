# Byeblue

[![CI](https://github.com/LucasRedjaimia/Byeblue/actions/workflows/ci.yml/badge.svg)](https://github.com/LucasRedjaimia/Byeblue/actions/workflows/ci.yml)

Byeblue is a free, open-source Windows app that does one thing: it helps you understand why your PC crashes, and find which fix stops it.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/img/en-home-dark.webp">
  <img src="docs/img/en-home-light.webp" alt="Byeblue's Home page: a stability score of 68 out of 100, two leads to try and a chart of the last 30 days with six blue screens">
</picture>

**[Download the latest version](https://github.com/LucasRedjaimia/Byeblue/releases/latest)**: a single `Byeblue-<version>.exe`, no installation needed (Windows 10 / 11, 64-bit). If Windows or your browser warns you, see [Windows warnings](#windows-warnings).

**[See the presentation page](https://byeblue.app/)** (also [in French](https://byeblue.app/fr/)).

## Back to basics

Since version 8, Byeblue is only about crashes. The stability test and the Optimise page are gone, and the window has been redrawn in the style of Windows 11, in light and dark. No "PC boost", no stress test, no live gauges.

### It explains the crash

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/img/en-crashes-dark.webp">
  <img src="docs/img/en-crashes-light.webp" alt="Crashes page: six blue screens, and for the selected one the code 0x116, the driver nvlddmkm.sys and an explanation in plain words">
</picture>

It reads the Windows event logs and crash dumps, explains the crash in plain words and names the driver involved when the dump shows it. Otherwise it says so, or gives a lead marked as such.

### Known problems of your hardware

Some crashes come from one precise part with one precise version, or, new in 8.4, from parts that do not get along. Byeblue compares your BIOS, drivers, SSD firmware, memory sticks and recent crashes with 90 documented problems of AMD, Intel and NVIDIA hardware, motherboards, laptops and SSDs. It says whether your PC is affected, already fixed, or to check by hand, and opens the source. It installs nothing itself.

### Just before the crash

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/img/en-before-dark.webp">
  <img src="docs/img/en-before-light.webp" alt="Six curves of the ten minutes before a crash: graphics card load, memory and temperature, processor, Windows memory and drives. Graphics card memory is flagged as almost full, 99%">
</picture>

A dump shows the moment of the crash, not what led to it. If you turn on the Sentinel, Byeblue keeps the last ten minutes of your PC and shows them after a crash. What stands out is pointed out, as an observation, not as the cause. The recording stays on your PC.

### The Investigation

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/img/en-investigation-dark.webp">
  <img src="docs/img/en-investigation-light.webp" alt="Investigation page: 26 days without a crash since the second fix, and a day-by-day strip of crashes">
</picture>

For the crash that keeps coming back. You try one known Windows setting at a time and use your PC as usual. Byeblue counts the days without a crash and says whether the fix probably worked, or whether it is too early to tell.

*Captures made with simulated crashes.*

### And also

- **Checks the hardware**: BIOS, memory, graphics card, SSDs and drivers known to cause problems.
- **Applies fixes, only when you ask**: known Windows settings, matched to your hardware and to the crash. Changed settings can be undone from the history.
- **Warns you after a crash**, if the Sentinel is on.
- **14 languages.** An AI assistant is optional and needs your own API key; everything above works without it.

The full list is in [Features in detail](#features-in-detail). Byeblue was called **Dump Finder** up to version 6.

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

1. Undo the changes you no longer want in **Tools › History**: deleting the app does not undo them. This includes the settings applied from the Optimise page of versions up to 7.1.
2. In the settings, turn off the Sentinel and the start with Windows if you had turned them on (this removes what they added to Windows), and remove Byeblue from any AI client you connected.
3. Close it, then delete the exe and the folder `%LOCALAPPDATA%\DumpFinder` (it keeps the app's former name, so settings and history carried over).

## Privacy

No account, no telemetry. The [privacy policy](PRIVACY.md) lists every connection the app makes and what it sends.

At launch, the app checks GitHub for a newer version and shows what's new with a download link. No update is downloaded or installed automatically. The same check refreshes the [detection data](CONTRIBUTING.md#detection-data). You can turn this check off in **Settings › Updates**.

## Code signing policy

Windows releases are not signed yet; an application to SignPath Foundation is being prepared. See the [code signing policy](CODE_SIGNING_POLICY.md) for what will be signed, how it is built and who approves it.

## Features in detail

- **Home**: a stability score out of 100 with a sentence that explains it, the crashes of the last 30 days on a chart, and what to do next.
- **Investigation**: follows the kind of crash that weighs the most, over up to 120 days of logs.
  - One lead at a time, in order. Adding a second setting during a trial asks for confirmation, because nobody could tell which one worked.
  - A change made outside Byeblue (BIOS setting, part, cable) can be dated by hand and is followed like a fix. On NVIDIA cards, a new PCIe speed limit is noticed by itself.
  - A trial starts when the setting really takes effect: after a restart, for those Windows only reads at start-up.
  - "Probably worked" appears only when such a long quiet period would happen by chance at most once in 20 at the earlier pace of crashes. With fewer than three crashes before the trial, Byeblue only counts the days.
  - It also lists the updates, drivers and programs installed in the 30 days before the first crash. A close date is a lead, not proof.
- **Crashes**: reads the Windows event logs and crash dumps (minidumps), and explains them in plain words. The faulting driver is named only when the dump shows it; otherwise it is marked as a possible lead, or as not identified. If WinDbg is installed, its analysis can be run from the crash details and takes precedence over Byeblue's own reading.
- **Hardware**: BIOS, memory (EXPO/XMP), GPU, SSDs (SMART), risky drivers, Windows version, and the **GPU curve** (NVIDIA, with MSI Afterburner): the voltage/frequency curve of each saved profile and the one applied right now (read through Afterburner's documented control shared memory), over the stock curve, with a safer suggested version, tips (a point above the plateau, points pushed harder than the target, memory offset) and the values to set by hand. Read-only: Byeblue never writes the curve.
- **Sentinel** (optional): Byeblue stays in the notification area and sends a Windows notification when an app crashes or freezes, and after a blue screen or a sudden reboot once you are signed in again.
- **Just before the crash** (with the Sentinel; can be turned off on its own in Settings): every two seconds, the state of the PC is written over the oldest line of a small file that holds ten minutes.
  - After a blue screen, a sudden reboot, an app crash or a graphics driver error, those minutes are kept and shown as curves in the crash details and in the Investigation.
  - For the graphics card: load, memory, temperature and power draw, plus the power state and PCIe link speed on NVIDIA. Byeblue points out a card that went back to rest just before the crash, after sustained use.
  - For a program that was in front during a crash, one average per minute of heavy use is also kept for 90 days. During a trial, the Investigation puts them next to the minutes before the crash.
  - What a PC does not let an app read stays blank. Processor temperature and voltages are not read: that needs a kernel driver, which Byeblue does not install. The last seconds before a power cut can be missing.
- **System**: the components of the PC on one page, ready to copy: CPU (topology, caches, instruction sets, microcode), memory modules, board / BIOS / Secure Boot, graphics, drives, Windows.
- **Fixes**: what needs doing comes first, the rest is folded. Known Windows settings (TDR, MPO, NVMe SSD HMB…), sorted by your hardware, and documented problems of precise parts or combinations (AMD, Intel and NVIDIA processors and graphics cards, motherboards, laptops, SSDs, network chips): Byeblue compares your BIOS, firmware and driver versions with the fixed ones and opens the page to read. It never installs them itself. Changed settings can be undone in **Tools › History**; one-off actions such as clearing the shader cache or repairing Windows files cannot.
- **AI assistant** (optional, with your own API key) and an MCP server.
- Interface in 14 languages: English, French, Spanish, German, Italian, Portuguese, Polish, Dutch, Turkish, Russian, Ukrainian, Simplified Chinese, Japanese and Korean.
- Keyboard and screen readers: every control has a name for Narrator / NVDA, **Ctrl+1…7** open the sections, **F5** runs a new scan, **Esc** closes the crash details; Windows contrast themes are followed.

## Build and contribute

See [CONTRIBUTING.md](CONTRIBUTING.md): build, self-tests, translations, detection data and publishing.

## License

[MIT](LICENSE).

## Third-party components

- [Anthropic SDK for C#](https://github.com/anthropics/anthropic-sdk-csharp) (Apache-2.0).
- [.NET libraries](https://github.com/dotnet) from Microsoft (MIT): the `System.*`, `Microsoft.Bcl.*` and `Microsoft.Extensions.AI.Abstractions` packages the library above depends on.
- [Costura.Fody](https://github.com/Fody/Costura) and [Fody](https://github.com/Fody/Fody) (MIT): bundle the dependencies into a single executable.