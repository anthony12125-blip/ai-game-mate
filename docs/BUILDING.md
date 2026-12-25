# Building and changing it

You need the .NET 10 SDK. Nothing else.

```
dotnet test tests/GameMate.Tests
dotnet publish src/GameMate.App -c Release -o out
```

The result is one file, `out/AI Game Mate.exe`. It also builds from a Mac or Linux.

## How it is put together

| Part | What it does |
| --- | --- |
| `GameMate.Core/Brains.cs` | The one interface every AI sits behind, and the list of choices |
| `CodexBrain`, `ClaudeBrain`, `OpenAiStyleBrain` | The three ways to connect |
| `Speech.cs`, `Pieces.cs` | Offline speaking and hearing, and the checked downloads |
| `Talk.cs` | Personalities, and splitting answers into sentences so it can start talking early |
| `GameMemory.cs` | Notes and short memory for each game |
| `GameMate.App/Engine.cs` | Press, look, listen, think, talk |
| `AvatarView.cs`, `AvatarWindow.cs` | The floating mate, drawn by code |
| `MainWindow.cs` | The settings window |

**Add an AI:** if it speaks the OpenAI chat format, add one entry to `BrainCatalog.All`. Otherwise implement `IBrain`.
**Add a personality:** add one line to `Personalities.All`.

## Checks

`"AI Game Mate.exe" --selftest some-folder` opens every page, draws every face, takes a screen picture, speaks and listens to itself, starts the ChatGPT helper, and presses the button with a pretend AI. It writes screenshots and `report.txt`. It uses your real settings folder, so set `AIGAMEMATE_HOME` to an empty folder first. GitHub runs this on Windows for every change.

Some tests need the internet or an account and are off by default: `LIVE_SPEECH=1`, and `LIVE_CHATGPT=1` (uses your own allowance).

**Release:** push a tag such as `v1.0.0`.
