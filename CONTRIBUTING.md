# Working on Byeblue

What the app does is in the [README](README.md). This page is for building, testing, translating and publishing it.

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
| `Byeblue.exe --detect-selftest out.txt` | detection rules (drivers, Windows versions, BIOS, NVMe), the investigation and the crash recorder on invented data; writes only to a temporary folder |
| `Byeblue.exe --recorder-selftest out.txt` | records this PC for 20 seconds in another process, stops it without warning, then checks what was saved. The report shows the values read and the processor time used. Not run by GitHub Actions |
| `Byeblue.exe --update-selftest out.txt` | version parsing, release link safety, one request to GitHub |
| `Byeblue.exe --undo-selftest out.txt` | changes made by an earlier version (former Optimise page) can still be undone; a forged journal is refused. Writes one harmless setting (Game Mode) and puts it back |
| `Byeblue.exe --ui-selftest out.txt` | opens the window: text contrast of both themes (WCAG AA), a screen-reader name on every control, keyboard shortcuts |

`dotnet run --project tools/I18nTool -- --check src src/Locales` checks the translations (missing keys, placeholders, plural forms).

GitHub Actions runs the build, the translation check and the other self-tests on every pull request and on `main`.

## Site and videos

The site is the `docs` folder (`python3 -m http.server --directory docs`). Its captures exist once per theme and language: `Byeblue.exe --screenshot <folder> --lang en --theme dark --scale 2` writes every page of the app.

The animation at the top is drawn by `promo/scenes.js` and encoded with the installed Chrome. Render it on Windows, for the Segoe UI fonts:

```powershell
node promo/render.mjs --web --lang en --theme dark
```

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

## Known hardware problems

`data/known-issues.json` is the catalogue shown on the Fixes page: one entry per documented problem of a precise part, with the versions that have it and the version that fixes it. It is embedded in the exe and never downloaded. The fields are described in `src/Core/Detection/KnownIssues.cs`.

- **Evidence first.** An entry needs a page of the maker or of Microsoft (`"evidence": "vendor"`, a press article quoting them is accepted when their page is gone), or many independent reports and a fix that was checked (`"community"`). A forum tip without a cause or a version does not get in.
- A problem with many independent reports but no single fix can get in when the entry names its stop code (`crash`): the PC is then "affected" only if that blue screen was recorded in the last 30 days, "to check" otherwise. The text must say that the cause varies, and list the tests in order.
- When the maker's fix is not proven (`fixUnproven`) or the fixed version is unknown (`affectedUnsure`), the card stays "to check".
- Match on what the PC reports exactly: processor signature, microcode, PCI identifier, BIOS family, SSD firmware. When the version cannot be compared, leave the version test out: the card then says "to check", never "affected".
- Compare Radeon driver versions only inside one driver branch: RX 5000/6000 and RX 7000/9000 use different numbers.
- Texts are the keys `known_issues.<id>.title` and `.what` (and `.fix` with `"ownFix": true`) in all the language files. `I18nTool --check` reports missing ones, and `--detect-selftest` runs the entries on simulated PCs: add one for each new entry.

## Publish a new version

Versions are tagged `v6.2.0` and released as "Byeblue 6.2.0". The newest release must stay the one marked **Latest** on GitHub: installed apps check `/releases/latest` for updates, and the release workflow passes `--latest`.

Requirements: [GitHub CLI](https://cli.github.com/), signed in (`gh auth login`), on the `main` branch.

1. Run `.\release.ps1 -Version 6.1.0`. The first time, the script creates `release-notes\v6.1.0.md` and stops.
2. Write the new features and fixes in that file (Markdown).
3. Run `.\release.ps1 -Version 6.1.0` again. The script bumps the version number, checks that the app builds, commits, tags and pushes, then starts the [Release (Windows)](.github/workflows/release.yml) workflow. Add `-Draft` to get a draft release.
4. The workflow builds the exe from the tag and publishes the release, with the exe named after its version (`Byeblue-6.1.0.exe`) so downloaded updates never take an older version's file name. If it fails, start it again from the Actions page on the same tag.

Users see the new version the next time they open the app.

### Turn on signing

Once SignPath has accepted the project:

1. In SignPath, link the GitHub.com trusted build system to the project and enter the artifact configuration of [`.signpath/artifact-configuration.xml`](.signpath/artifact-configuration.xml).
2. In GitHub (Settings › Secrets and variables › Actions), add the secret `SIGNPATH_API_TOKEN` and the variables `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`, and last `SIGNPATH_ORGANIZATION_ID`, which turns signing on.
3. Try it without publishing: start the workflow on `main`. It stops after the signature.
4. Update the status in [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md) and in the README.

From then on, each release waits up to five hours for its signing request to be approved on SignPath, and is not published without a valid signature.
