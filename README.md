# OpusDive

**English** · [Italiano](README.it.md)

Claude drives your Windows PC: you talk or type, it uses the mouse and keyboard. It can play games too. C# / .NET 10, speech recognition on your own PC.

> Unofficial project. Not affiliated with or endorsed by Anthropic or OpenAI. Claude and Opus are names used by Anthropic.

**Status:** early version, tested on one PC (Windows 11). The on-screen island speaks Italian on an Italian Windows and English elsewhere (`OPUSDIVE_LANG=en` or `it` overrides it).

## Install

You need Windows 10 2004 or later, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Claude Code](https://code.claude.com/docs), signed in (`claude auth login`).

```powershell
dotnet build src/opusdive.csproj -c Release -o build
```

`release.ps1` makes a zip that runs without .NET: unpack it and start `opusdivew.exe`.

For voice, hold `Ctrl+Space`: the first time it asks to download the speech model (574 MB, checked against a fixed SHA-256). `opusdive.exe voice` does the same in a terminal. Voice also needs the [Microsoft Visual C++ Redistributable x64](https://aka.ms/vs/17/release/vc_redist.x64.exe), which most PCs already have.

`build\opusdive.exe doctor` checks that everything is there. Requests count against the limits of your Claude plan.

## Use

| Mode | Command | Brain |
|---|---|---|
| Island at the top of the screen, `Ctrl+Space` | `build\opusdive.exe` | Claude Code CLI with your plan |
| One request | `build\opusdive.exe run "open Notepad and write hello"` | same |
| Inside Claude (MCP) | `claude mcp add --scope user opusdive -- "<path>\build\opusdive.exe" mcp` | the open Claude session |

- Hold `Ctrl+Space`, talk, release. A short tap opens a text box.
- Hold it again while Claude works to correct it ("no, the other window"). It pauses, then goes on from there.
- `Esc` stops everything. So does moving the mouse during an action.
- `opusdive.exe autostart on|off` starts the island with Windows.
- "Save this as *work*" keeps the last finished request as a routine. "Do *work*" repeats it. "Which routines do I have?" and "delete the routine *work*" manage them.
- `opusdive.exe block "My Bank"` adds an app or site name that Claude can neither see nor use, `unblock` removes it, `block` alone lists them.
- Other commands: `mic`, `look`, `act "line" ...`, `bench`, `test`.

## What it does

- **Picks the model by request:** Haiku for simple actions, Sonnet for text, games and long tasks, Opus for code and projects. A stuck model hands over to the next one. Force one with `/haiku`, `/sonnet` or `/opus`.
- **Reads windows as text** through UI Automation, and sends a screenshot only when needed.
- **Plays games:** held keys, mouse look, and a queue. While a long move runs, Claude already plans the next one from the current picture. A move that changes nothing on the screen is given up after 0.9 s.
- **Plays Snake by reflex:** Claude finds the board, then this PC steers by itself, without waiting for the model.
- **Remembers:** the last 6 requests for 30 minutes, in memory only. What it learns about apps and games goes to plain text files in `notes`, which stay on your PC and out of git.

## Limits

- A decision in a game takes about 2.5 seconds. Reflex games are too fast for it, except Snake.
- Apps without UI Automation work from screenshots only, which is slower.
- Compared with one other agent so far, in a single round, so take it as a hint only: filling a web form took 5.5 s against 19.2 s for Open Skydive 0.1.5 (`claudecode:haiku`), a Calculator task 4.8 s against 31.2 s. Same PC, same Claude plan, all four results correct. Not compared with Skydive itself.

## Safety

- It asks before payments, deletions, sending or publishing, app permissions and terminal commands. Only a real mouse click counts as a yes.
- Blocked apps (password managers and home banking from the start, plus your own) are not read, are painted black in screenshots and cannot be opened or used. Matching is by program name and window title, so a site whose title does not name it can slip through.
- It refuses password fields and cannot control the Claude app, so it cannot approve its own permissions.
- These rules look at names and keys. They lower the risk, they do not remove it. Watch it while it works.
- Audio stays on your PC. The text of the windows it reads goes to Claude, and so do screenshots when needed.
- `build\logs` keeps a local record. For typed text it stores only the length. `logs\slow.txt` notes unusually slow answers, times only.

## Development

```
build\opusdive.exe test                       leave mouse and keyboard alone while it runs
node tests\mcp-smoke.mjs build\opusdive.exe   needs Italian Windows (opens "Calcolatrice")
```

## Roadmap

Done: type or talk, correct it while it works, take over with the mouse, stop at any time, routines, blocked apps.

Next, one at a time, to match [Skydive](https://learn.chatgpt.com/docs/features/skydive):

- your own standing instructions, shortcut and mouse speed
- drawing and notes on the screen, to point at things
- going on by itself after you took the mouse for a moment
- continuous listening, without holding a key
- starting to act while you are still talking

## Credits and license

Written from scratch, [MIT](LICENSE). Ideas studied in [Freefall](https://github.com/walidboulanouar/freefall), [Open Skydive](https://github.com/Anil-matcha/open-skydive), [Opensky](https://github.com/saadkamal/opensky) and [DeskDive](https://github.com/lymvista/DeskDive). Speech: [Whisper.net](https://github.com/sandrohanea/whisper.net) and [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
