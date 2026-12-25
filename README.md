<p align="center"><img src="docs/icon.png" width="140" alt="AI Game Mate"></p>

# AI Game Mate

A little AI friend that floats over your PC game. Press one button and it looks at your screen, listens to your question, and talks back. It never plays for you.

**Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).** Free and open source.

## Build it with your own AI

Give your coding assistant [the standalone build guide](docs/BUILD-WITH-AI.md). It includes a prompt, a complete feature specification, pinned downloads and tests for a new implementation. If you have this repository, [build the existing source](docs/BUILDING.md) for the same app.

<p align="center"><img src="docs/faces.png" alt="The avatar resting, listening, looking, thinking and talking"></p>

## Who made this

> I'm a nobody DoorDash delivery driver who just screws around with AI. I came up with this idea a year ago, and the tech finally reached the point where I could bring it to fruition.
>
> **AI Empanada**

## Get it

<img src="docs/start-page.png" width="640" alt="The start page with three steps">

1. Download `AI-Game-Mate.exe` from the **Releases** page. There is no installer and nothing else to install.
2. Open it. Windows may say "Windows protected your PC", because this free app is not signed with a paid certificate. Choose **More info**, then **Run anyway**. You can compare the file with `sha256.txt` first, or build it yourself.
3. The app walks you through three steps: download its voice (about 150 MB, once), pick an AI, and try the button.

Needs 64-bit Windows 10 (version 2004 or newer) or Windows 11.

## Use it

| Do this | It does this |
| --- | --- |
| **Tap F8** | Looks at your screen and tells you what it thinks |
| **Hold F8 and talk** | Answers your question about what is on screen |
| **Press again** | Stops talking |

While the app is thinking or speaking, press once to stop. Release the button before asking something new.

Use most keyboard keys, the middle or side mouse buttons, or digital buttons on the first XInput controller. Escape cancels reassignment. The left and right mouse buttons, Windows keys and analog triggers are unavailable.

## Bring your own AI

| You have | How it connects |
| --- | --- |
| ChatGPT account | Normal sign-in, through OpenAI's own Codex app-server. Uses your plan's Codex allowance |
| Claude | Your API key. Anthropic does not allow other apps to sign in with a Claude subscription. Some plans include monthly API credits |
| OpenAI, Gemini, Grok, OpenRouter | Your API key |
| Ollama, LM Studio | Free, on your own graphics card. No key |
| Anything else | Any address that speaks the OpenAI chat format |

Pick a model that can see pictures. API keys are billed by their company, by use.

## Make it yours

- **Voices**: eight quick ones, plus four British ones for fast PCs.
- **Personality**: friendly buddy, grumpy old veteran, hype commentator, calm coach, polite villain, or write your own.
- **Look**: pick a color and size, or drop in your own picture to replace the avatar. Add a second picture with an open mouth and it "talks".
- **Game notes**: a plain text file for each game. Tell it what the colors mean and what you are trying to do. This is the best way to make it smarter. See [docs/GAME-NOTES.md](docs/GAME-NOTES.md).

## Privacy

- Your voice is turned into words on your PC. The sound is never saved or sent.
- When you ask, the selected AI receives your question as text, the app or game name, your chosen personality, game notes and recent conversation with that AI. The game name comes from its process, so a private window caption stays out of the text.
- If **Let me see the screen** is on, one picture of the entire active monitor also goes to that AI. During normal play, the app keeps it in memory only. Changing AI or turning pictures off cancels the pending question. It cannot recall a request already sent.
- The last eight exchanges per game and provider are stored as local text. Only the past 12 hours are included in new questions. Custom services have separate histories by address. Switching accounts within one service uses the same history. Use **Game notes → Forget it all** to erase local history. This leaves your notes and any provider records alone.
- Windows encrypts saved keys for your user account. Custom keys are tied to the service address, including its path. When upgrading, enter any old custom key again after checking the address. Old history without a provider label stays out of new requests.
- No ads, no tracking, no account with us.

Whatever is on that screen is in the picture, so do not press the button with private things showing.

## Online games

The app takes an ordinary screen picture and checks whether one button is down. It does not hook into games, read their memory or press anything. That is not a promise that every game allows it: some competitive games forbid outside help. Check the rules before you use it there.

## If something is wrong

See [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md). To build it yourself or change it, see [docs/BUILDING.md](docs/BUILDING.md).

## Legal

MIT license. An independent project, not affiliated with, endorsed by or sponsored by OpenAI, Anthropic, Google, xAI or any game company. Names belong to their owners. Parts made by others are listed in [THIRD-PARTY.md](THIRD-PARTY.md).
