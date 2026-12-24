<img src="docs/cover.png" alt="OpusDive. Claude drives your Windows PC. You just talk." width="100%">

# OpusDive

**English** · [Italiano](README.it.md)

Claude drives your Windows PC: you talk or type, it uses the mouse and keyboard. It can play games too. C# / .NET 10, speech recognition on your own PC.

[<img src="docs/demo.gif" alt="Claude works out 18% of 249 in the calculator, draws a house with a sun in Paint and plays the dinosaur game" width="100%">](docs/demo.mp4)

Real speed, nothing sped up ([the film](docs/demo.mp4), 54 s). The two requests were typed by a script for the recording; the rest is Claude. PC in Italian.

> Unofficial project. Not affiliated with or endorsed by Anthropic or OpenAI. Claude and Opus are names used by Anthropic.

<img src="docs/island.png" alt="The island: text box, work in progress, request for permission, result" width="560">

[<img src="docs/dinosaur.gif" alt="Claude plays Chrome's dinosaur game and reaches 1232 points" width="100%">](docs/dinosaur.mp4)

The whole request was "open Chrome's dinosaur game, go full screen and play for two minutes". Real speed, enlarged from a full-screen recording, with the score moved closer. This is the end of the best of five games; [the film](docs/dinosaur.mp4) shows all five (293 to 1232 points).

**Status:** early version, tested on one PC (Windows 11). The on-screen island speaks Italian on an Italian Windows and English elsewhere (`OPUSDIVE_LANG=en` or `it` overrides it).

## Install

You need Windows 10 2004 or later (x64) and [Claude Code](https://code.claude.com/docs), signed in (`claude auth login`).

1. Download the zip from the [latest release](https://github.com/Ste2027/OpusDive/releases/latest) and unpack it.
2. Start `opusdivew.exe`. The program is not signed, so Windows SmartScreen may warn: "More info", then "Run anyway".

Or build it yourself with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The commands below use `build\`, where this puts it:

```powershell
git clone https://github.com/Ste2027/OpusDive
cd OpusDive
dotnet build src/opusdive.csproj -c Release -o build
```

`release.ps1` makes the release zip, which runs without .NET.

For voice, hold `Ctrl+Space`: the first time it asks to download the speech model (574 MB, checked against a fixed SHA-256). `opusdive.exe voice` does the same in a terminal. Voice also needs the [Microsoft Visual C++ Redistributable x64](https://aka.ms/vs/17/release/vc_redist.x64.exe), which most PCs already have.

`build\opusdive.exe doctor` checks that everything is there. Requests count against the limits of your Claude plan.

## Use

| Mode | Command | Brain |
|---|---|---|
| Island at the top of the screen, `Ctrl+Space` | `build\opusdive.exe` | Claude Code CLI with your plan |
| One request | `build\opusdive.exe run "open Notepad and write hello"` | same |
| Inside Claude (MCP) | `claude mcp add --scope user opusdive -- "<path>\build\opusdive.exe" mcp` | the open Claude session |

- Two ways to talk:
  - **Hold `Ctrl+Space`**, talk, release. A short tap opens a text box.
  - **`Ctrl+Alt+V`** (or the headset button on the island) keeps the microphone on: just talk, with a pause after each request. A small "Listening" sign stays in sight. The same keys, its X, or "stop" while nothing is running turn it off, and so do ten minutes without a request.
- **Dictate anywhere:** hold `Ctrl+Shift+Space` and talk. The text appears where your cursor is, in any app. Claude fixes punctuation and slips first, which takes about a second and can be switched off. It never presses Enter and never writes in password fields.
- The island stays above every app, also above windows that fill the screen. Only games in the old exclusive full-screen mode draw over it: choose "borderless" there.
- With several screens it stays on the main one of Windows. In the settings you can let it follow the active window.
- **The gear on the island** opens the settings: your own instructions ("always use Brave"), what it remembers about you, the two shortcuts, mouse speed, and whether it reads its answers aloud with a Windows voice.
- "Remember that my work playlist is Studio", "what do you know about me?" and "forget that..." manage its memory. It also keeps habits you mention in passing; one box in the settings turns that off.
- **"What did you do?"** lists the steps of the last task. **"Undo what you did"**, or the arrow on the island, puts things back: the PC itself restores fields, tick boxes, sliders and closes windows the task opened; Claude tries the rest inside the app. What you changed in the meantime stays. What was sent, bought or deleted for good does not come back.
- **"Teach me how to..."** or "guide me step by step" turns it into a teacher: it marks the next thing on the screen, waits until you have done it, and helps you back after a wrong click. It does not click for you unless you say "do it for me".
- "Tell me when the download is finished" makes it watch that window without using your plan until something changes there.
- Either way it starts while you are still talking: "Open the calculator, and then..." opens the calculator before you finish. Risky steps wait for the end of the sentence.
- "Show me where..." makes it draw on the screen: circles, boxes, arrows, short labels. `Esc`, scrolling or moving the window removes them.
- Hold it again while Claude works to correct it ("no, the other window"). It pauses, then goes on from there. With the box "Claude goes on working while I type a correction" ticked, it does not even pause.
- `Esc` stops everything.
- Take the mouse whenever you need it: Claude lets go at once, waits until you have left mouse and keyboard alone for 2.5 seconds, looks again and goes on. After two minutes it gives up. Inside Claude (MCP), taking the mouse is a stop.
- `opusdive.exe autostart on|off` starts the island with Windows.
- **Marked text:** mark something in any app, then ask "explain this", "translate" or "correct it". Claude gets the marked text. Your clipboard stays as it was.
- **Music and volume of single apps:** "Spotify at 30", "Discord a bit louder", "mute the browser", "which song is this?". No model needed: under 0.2 s in our checks.
- **"Where is last week's history PDF?":** finds your own files by name, contents, kind and time through the Windows search index, and shows the best five. "Open the first" marks it in its folder; nothing is opened by itself. For 30 random files, asked by two words of the name and the kind, the right one was among the first five 26 times.
- **By name:** say "your name is Jarvis", or choose Jarvis, Opus or Claude in the settings. Then "Jarvis, open Spotify" works without pressing anything. It is off at the start because it keeps the microphone on: only the beginning of each phrase is written down, on this PC, and without the name it is dropped and never reaches Claude.
- **Work in the background:** "Look up the best mouse under 50 euros while I play", "find my PDFs about history in the background". It uses no mouse, keyboard or window; the result shows on the island when you are done. "How is the search going" and "stop the search".
- **Diary:** "Where were we with HOI4?", "what did we do yesterday?", "note in the diary of HOI4: the flag is missing". The PC answers, without Claude. It knows only what you asked OpusDive for.
- **Phone (new):** "Connect my phone" shows a QR code. The app on the phone starts Steam games and routines, controls the music, takes requests and sends notifications for reminders and finished tasks. It needs [Tailscale](https://tailscale.com/download), which is free, on both. Risky steps are still allowed at the PC only. "Disconnect my phone" ends it.
- **Speaks up first**, three times a day at most and never over a full-screen game: disk errors or little space, battery, a task that broke off, something you ask for every evening at the same time. "Is there anything I should know?" asks at once, "stop telling me about the disk" drops a topic, "stop telling me things" ends it.
- **"Continue"** takes up a task that was broken off by `Esc`, the plan's limit or a crash, up to three days later. It looks at how far things got and must not send, buy or delete anything twice.
- "Save this as *work*" keeps the last finished request as a routine. "Do *work*" repeats it. Plain steps are repeated by the PC itself, without Claude (five routines in five Windows apps, ten times each with the window somewhere else: right 50 out of 50 times, 0.7 to 2.8 s). At the first difference Claude takes over. "Which routines do I have?" and "delete the routine *work*" manage them.
- **"Watch how I do it":** do something once by hand, then say "done". It lists the steps it saw. "Save this as *invoice*, the customer changes" keeps them, and "do *invoice* for Rossi" repeats them with the new name. While it watches, a red dot stays on the island; `Esc` ends it, and so do ten minutes.
- **"Watch a video and learn how to..., then do it":** it searches YouTube, looks through a fitting video, notes the steps in its own words, closes the tab and does the task. It sees nine pictures from beginning to end and reads the transcript, then looks closer at the parts that matter. An 8½-minute video took it 10 seconds. It waits for advertisements to end and downloads nothing.
- **"Watch how I play":** play a round, then say "done". It compares what was on the screen just before each key, tells you which rules it understood and what it is unsure of, and keeps that for "you play". Pictures stay in memory and a few go to Claude once.
- **Later, once:** "remind me in ten minutes to call Anna", "timer of 5 minutes", "in an hour open Spotify", "shut down the PC at 11 pm" (with a minute of warning). "Open the calculator after a countdown from 10" counts on the screen first. "Which reminders do I have?" and "cancel the timer" manage them.
- **At a set time:** "Tidy my downloads every Friday at 6 pm". "Which schedules do I have?" and "remove the schedule ..." manage them.
- **When something happens:** "When a PDF arrives in Downloads, move it to Study". It knows new files in a folder, an app being opened, and signing in to Windows. "Which events do I have?" lists them. A program that arrives this way is never opened by itself.
- Both work while the island is running. They wait until you have left the PC alone, show ten seconds of warning (`Esc` skips), ask before risky steps as always, and do not start on a locked PC or above 90% of the plan's 5-hour limit. A schedule that was missed asks you first.
- "How much have I used?" shows how much of your Claude plan is gone, for the 5 hours and the week. At 80% it says so by itself.
- `opusdive.exe block "My Bank"` adds an app or site name that Claude can neither see nor use, `unblock` removes it, `block` alone lists them.
- Other commands: `mic`, `look`, `act "line" ...`, `bench`, `test`.

## What it does

- **Picks the model by request:** Sonnet for most tasks, with less thinking in games, Opus for code and projects. A stuck model hands over to the next one. Force one with `/haiku`, `/sonnet` or `/opus`.
- **Reads windows as text** through UI Automation, and sends a screenshot only when needed.
- **Acts while you talk:** a clause counts when two transcripts in a row agree on it and the next clause has begun, or when you pause. In a 6.5 s recording the first action came after about 3 s.
- **Plays games:** held keys, mouse look, and a queue. While a long move runs, Claude already plans the next one from the current picture. A move that changes nothing on the screen is given up after 0.9 s.
- **Draws in paint programs:** curves and ovals with the brush, fills, shading, and a look at the result before it says done. Opus takes over for 3D or realistic pictures (a donut in Paint took 44 seconds).
- **Plays Snake by reflex:** Claude finds the board, then this PC steers by itself, without waiting for the model.
- **Reacts by itself in fast games:** Claude writes rules ("when something comes from the right here, press space"), this PC carries them out. In small test games it pressed 10 ms after a light changed and hit 60 of 60 falling notes, 1.5 ms off on average (medians, one PC). In runners it plays round after round and finds the right timing by itself. Chrome's dinosaur game on a 280 Hz screen: 1232 points in the film above, 2122 with rules we wrote by hand.
- **Follows moving things:** in games this PC looks at the screen 30 times a second and tells Claude what moves. Claude only says which one, the PC aims. On 25 made-up pictures with moving targets Claude hit none from the picture alone and 23 this way, just as fast (0.7 s). In a small browser game with bouncing balls, one run each: before 0 hits and 16 misses, now 6 hits and 1 miss.
- **Keeps looking in games:** where things take a second or more to arrive, Claude steers in short looks, about one a second, and is told when each moving thing reaches the edge, also while the ground scrolls. Two small test games of a minute each, version 0.3.1 against now: hits per round 7.3 before, 0.3 now (3 rounds each); balls caught 7 of 18 before, 16.5 now (2 rounds each). It takes about three times as many replies.
- **Knows Minecraft Java (new, still being tested):** reads your key and mouse settings, turns by degrees, crafts through the recipe book, stops when hearts are lost, and pauses your own world while Claude thinks. It uses only the screen, the settings file and the keys. First runs in one world: crafting table after 123 s instead of 355, first stone after 336 s instead of 451. A stone pickaxe within eight minutes: not reached yet.
- **Remembers:** the last 6 requests for 30 minutes, in memory only. What it learns about apps and games goes to plain text files in `notes`, which stay on your PC and out of git.

## Benchmark

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/benchmark-dark.svg">
  <img src="docs/benchmark-light.svg" alt="Median seconds per task. Web form: OpusDive 5.2, Claude Code with OpusDive 9.1, Claude Code with localdive 17.9, Open Skydive 27.1. Table: OpusDive 4.0, Claude Code with OpusDive 5.5, Claude Code with localdive 13.7, Open Skydive 68.9. Calculator: OpusDive 7.1, Claude Code with OpusDive 11.9, Claude Code with localdive 39.8, Open Skydive 40.5. Shop order: OpusDive 11.0, Claude Code with OpusDive 16.5, Claude Code with localdive 46.8, Open Skydive 89.6. Shapes: OpusDive 6.8, Claude Code with OpusDive 7.7, Claude Code with localdive not measured, Open Skydive 20.3." width="880">
</picture>

Five tasks, three rounds, the same PC, the same Claude plan and the same model (Sonnet 5.5) for everyone. The bars show the median of the runs with the right result. Wrong results: OpusDive 0 of 15, Claude Code with OpusDive 0 of 15, Claude Code with [localdive](https://github.com/EschatiaLabs/localdive) 1 of 12, [Open Skydive](https://github.com/Anil-matcha/open-skydive) 2 of 15.

Read it with care: the author of OpusDive made the test, ran it, and had used the same five tasks to fix OpusDive before. localdive ran without the parts that need a local model, and not on the shapes. OpenAI's Skydive was not measured (not on personal plans in Italy), nor were the projects that do not work on a Claude plan. Every run and the rules are in [docs/benchmark.json](docs/benchmark.json). To try any agent on the same tasks: `python bench/server.py`.

## Compared with others

Taken from each project's own page on 22 December 2026. A dash means the page does not mention it.

| | OpusDive | [Skydive](https://learn.chatgpt.com/docs/features/skydive) | [Freefall](https://github.com/walidboulanouar/freefall) | [Opensky](https://github.com/saadkamal/opensky) | [WINDOLIVE](https://github.com/mustafabushra/WINDOLIVE) | [Open Skydive](https://github.com/Anil-matcha/open-skydive) |
|---|---|---|---|---|---|---|
| Runs on a Claude plan, no API key | yes | no | – | – | – | yes |
| Games: held keys, move queue, local Snake | yes | – | – | – | – | – |
| Break in by voice while it works | yes | yes | yes | – | yes | – |
| Speech recognized on your PC | always | – | option | default | option | option |
| Saved routines | yes | – | – | – | yes | – |
| List of blocked apps | yes | – | hides apps (Mac) | – | one-app mode | one-app mode (Mac) |
| Live two-way voice | **no** | yes | yes | yes | yes | – |
| Acts while you are still talking | yes | yes | yes | – | yes | – |
| Draws and points on the screen | yes | yes | yes | yes | yes | yes |
| Models | Claude only | OpenAI only | any | many | any | any |
| Systems | Windows | Mac, Windows | Mac, Windows, Linux | Mac, Windows, Linux | Windows | Mac, Windows, Linux |

## Limits

- A decision in a game takes about 2.5 seconds. Reflex games need rules that run on the PC (`when` and `react`): that works for runners, falling notes, targets and Snake, not for games where every moment needs a new judgement.
- Apps without UI Automation work from screenshots only, which is slower.
- It can read its answers aloud, but there is no live two-way conversation.
- Claude does not see video. It gets still pictures, and in games also the list of what moves. That list follows a picture that scrolls, but stays empty when the camera turns, as in 3D games.
- With the microphone always on, it also hears other people and videos. Claude ignores what is not meant for it, but each such sentence uses a little of your plan, and its text goes to Claude. Hold `Ctrl+Space` instead when others are talking.
- Clauses are recognized in Italian and English only. In other languages it starts when you pause.

## Safety

- A question before sending shows the window, the field and the text that goes out. If any of it changes before your yes, nothing is sent. Where the text cannot be read, it says so.
- It says "done" only after a look when the PC could not confirm that a text or a click arrived.
- It asks before payments, deletions, sending or publishing, app permissions, commands in a terminal or the Run dialog, and programs started from a folder or a download (installed ones do not ask). Only a real mouse click counts as a yes.
- Blocked apps (password managers and home banking from the start, plus your own) are not read, are painted black in screenshots and cannot be opened or used. Matching is by program name and window title, so a site whose title does not name it can slip through.
- It refuses password fields and cannot control the Claude app, so it cannot approve its own permissions.
- These rules look at names and keys. They lower the risk, they do not remove it. Watch it while it works.
- Audio stays on your PC. The text of the windows it reads goes to Claude, and so do screenshots when needed, your instructions, what it remembers about you, and dictated text unless you turn its clean-up off.
- "Watch how I do it" keeps the buttons, shortcuts, window titles and what stands in a field when you leave it. No single keys, no pictures, nothing from password fields or blocked apps, no passwords made visible, card numbers or codes as far as the field name or the number gives them away. The steps stay on your PC in `routines`; Claude gets them when you repeat them.
- For the undo it remembers what stood in the fields it changed, in memory only and only for the last task. Password fields are never read.
- Work in the background has either the web search or your files, never both, and no other tool. Only your request goes to the web. For a question about files Claude gets names, dates and the beginning of the text of 40 files at most.
- The diary is one text file per month, `opusdive-diary-YYYY-MM.txt`, and stays on your PC: request, window and result. Lines with passwords, codes or blocked apps are not written. The settings turn it off.
- The phone app is off until you connect a phone. Its server can be reached from this PC only; Tailscale brings it to your own devices, encrypted. Every request is signed with a key that never leaves the phone. Notifications go through Google's or Apple's service, encrypted so that only the phone can read them. Tailscale's HTTPS puts your PC's name into a public list of certificates.
- Instructions, memory and settings are plain text files on your PC. Claude cannot open or change them by mouse and keyboard, so a web page cannot talk it into that.
- `build\logs` keeps a local record. For typed text it stores only the length. `logs\unfinished.txt` keeps the steps of a broken off task for "continue", without typed text. `logs\slow.txt` notes unusually slow answers, times only.

## Development

```
build\opusdive.exe test                       leave mouse and keyboard alone while it runs
node tests\mcp-smoke.mjs build\opusdive.exe   needs Italian Windows (opens "Calcolatrice")
```

## Roadmap

Done: type or talk, correct it while it works, take the mouse and let it go on afterwards, stop at any time, routines, blocked apps, continuous listening, acting while you talk, drawing on the screen, your own instructions, shortcuts, mouse speed, memory, spoken answers, dictation anywhere, correcting without a pause, watching a window, following moving things in games, a report with undo, teacher mode, schedules, events, a counter of what it uses of your plan, learning by watching you do something once, learning from videos, learning a game by watching you play, reminders and timers.

Next: requests from the phone, once that can be done safely.

For games: more reflexes that run on the PC, with the model only setting the goal ([plan, in Italian](docs/piano-riflessi.md)). An unfinished player that learns Geometry Dash levels by trying is in `src/Dash.cs`; Claude does not use it yet.

## Credits and license

Written from scratch, [MIT](LICENSE). Ideas studied in [Freefall](https://github.com/walidboulanouar/freefall), [Open Skydive](https://github.com/Anil-matcha/open-skydive), [Opensky](https://github.com/saadkamal/opensky) and [DeskDive](https://github.com/lymvista/DeskDive). Speech: [Whisper.net](https://github.com/sandrohanea/whisper.net) and [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
