# OpusDive

**English** · [Italiano](README.it.md)

Claude drives your Windows PC: you talk or type, it uses the mouse and keyboard. It can play games too. C# / .NET 10, speech recognition on your own PC.

> Unofficial project. Not affiliated with or endorsed by Anthropic or OpenAI. Claude and Opus are names used by Anthropic.

**Status:** early version, tested on one PC (Windows 11). The on-screen island is in Italian only.

## Install

You need Windows 10 2004 or later, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Claude Code](https://code.claude.com/docs), signed in (`claude auth login`).

```powershell
dotnet build src/opusdive.csproj -c Release -o build
```

For voice, download the speech model (574 MB):

```powershell
mkdir models
curl.exe -L -o models\ggml-large-v3-turbo-q5_0.bin https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin
```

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
- Other commands: `mic`, `look`, `act "line" ...`, `bench`, `test`.

## What it does

- **Picks the model by request:** Haiku for simple actions, Sonnet for text, games and long tasks, Opus for code and projects. A stuck model hands over to the next one. Force one with `/haiku`, `/sonnet` or `/opus`.
- **Reads windows as text** through UI Automation, and sends a screenshot only when needed.
- **Plays games:** held keys, mouse look, and a queue. While a long move runs, Claude already plans the next one from the current picture.
- **Remembers:** the last 6 requests for 30 minutes, in memory only. What it learns about apps and games goes to plain text files in `notes`, which stay on your PC and out of git.

## Limits

- A decision in a game takes about 3 seconds. Reflex games are too fast for it.
- Apps without UI Automation work from screenshots only, which is slower.
- There is no head-to-head test against other agents, so no speed claim is made here.

## Safety

- It asks before payments, deletions, sending or publishing, app permissions and terminal commands. Only a real mouse click counts as a yes.
- It refuses password fields and cannot control the Claude app, so it cannot approve its own permissions.
- These rules look at names and keys. They lower the risk, they do not remove it. Watch it while it works.
- Audio stays on your PC. The text of the windows it reads goes to Claude, and so do screenshots when needed.
- `build\logs` keeps a local record. For typed text it stores only the length.

## Development

```
build\opusdive.exe test                       leave mouse and keyboard alone while it runs
node tests\mcp-smoke.mjs build\opusdive.exe   needs Italian Windows (opens "Calcolatrice")
```

## Credits and license

Written from scratch, [MIT](LICENSE). Ideas studied in [Freefall](https://github.com/walidboulanouar/freefall), [Open Skydive](https://github.com/Anil-matcha/open-skydive), [Opensky](https://github.com/saadkamal/opensky) and [DeskDive](https://github.com/lymvista/DeskDive). Speech: [Whisper.net](https://github.com/sandrohanea/whisper.net) and [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
