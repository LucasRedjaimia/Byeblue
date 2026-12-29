# Privacy policy

This page covers Byeblue for Windows.

Byeblue has no account, no advertising and no telemetry. Its author receives nothing from your PC. Crash dumps, event logs, the list of installed programs (read by the Investigation) and scan results stay on your PC, except in the cases below. What the app saves (settings, history, analyses, and the hardware or BIOS changes you date in the Investigation or that it notices, such as the PCIe speed limit) is in `%LOCALAPPDATA%\DumpFinder` (the app's former name); exported reports go where you save them.

## When the app uses the internet

| When | Contacts | What is sent | How to avoid it |
|---|---|---|---|
| At launch | GitHub (`api.github.com`, `raw.githubusercontent.com`) | A request for the latest version and for the detection tables. Nothing about your PC. | Turn off the check in Settings › Updates |
| You install an update from the app | GitHub | A download request | Download it yourself, or do not update |
| You open the driver list | Windows Update, through Windows itself | What Windows sends for any driver search, including hardware identifiers. The answer is kept for 12 hours. | Do not open the driver list |
| You ask the AI assistant, after adding your own API key | Google (Gemini) or Anthropic (Claude), as you chose | Your key and the prompt described below | Do not set up an assistant, or use Ollama, which runs on your PC |
| You run the WinDbg analysis | Microsoft's symbol server (`msdl.microsoft.com`) | The names and identifiers of the Windows files and drivers in the crash dump. The dump itself is not sent. | Do not run this analysis |
| You click to install WinDbg | Microsoft, through `winget` | What `winget` sends for any installation | Install it yourself, or do without |
| You click a web link or a web search | The site or Google, in your browser | The address, or the search words | Do not click it |

As with any internet connection, these services see your IP address. Their own privacy policies apply: [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement), [Microsoft](https://privacy.microsoft.com/privacystatement), [Google](https://policies.google.com/privacy), [Anthropic](https://www.anthropic.com/legal/privacy).

### What the AI prompt contains

Your processor, graphics card, motherboard and Windows version; the last start time; the results of the checks; recent crashes with the driver and program involved; and the state of the fixes. Before it is sent, the Windows account name is removed from file paths, and web addresses are cut down to the site name. To read the general part first, use **Copy prompt** in the assistant settings; asking about one crash adds that crash's details.

API keys are encrypted with your Windows account (DPAPI) and are only sent to the provider selected in Settings. There is one key field: when you change provider, replace the key too.

### MCP server

If you connect Byeblue to an AI client (Claude Desktop, Claude Code, Gemini CLI, Antigravity), that client can read scan results and crash details, and may send them to its own provider. Byeblue is not connected to any client until you do it.

## What the Sentinel records

Only if you turn on the Sentinel. Every two seconds it writes, in `%LOCALAPPDATA%\DumpFinder\recorder`: the load of the processor, the graphics card, its memory, its temperature, its power draw, its power state and the speed of its PCIe link, memory in use, drive activity, and the file name of the program in front (for example `game.exe`, never the title of its window or what you do in it).

- The file holds ten minutes and is overwritten in a loop. A copy is kept when a program or the PC crashes, or when Byeblue is stopped abruptly: at most 30 copies after a sudden stop and 20 after other crashes.
- For programs that were in front in one of these copies, one average per minute of heavy use of the graphics card is kept for 90 days.
- These recordings are never sent: they are not part of the AI prompt, the forum summary, the exported reports or the MCP server.

Turn it off in **Settings › Record the last minutes**. Delete the folder to erase the recordings.

## Changes to your PC

Fixes are applied only when you ask for them. A connected AI client can request a fix, but nothing changes until you click Yes on screen. Changes are recorded in Tools › History.

## Remove Byeblue

See [Uninstall](README.md#uninstall) in the README.

## Questions

[Open an issue](https://github.com/LucasRedjaimia/Byeblue/issues) on GitHub.
