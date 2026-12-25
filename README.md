<p align="center"><img src="docs/icon.png" width="140" alt="AI Game Mate"></p>

# AI Game Mate

A little AI friend that floats over your PC game. Press one button and it looks at your screen, listens to your question, and talks back. It never plays for you.

**Idea and design by AI Empanada. Code written 100% by Claude.** Free and open source.

## Get it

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

It only speaks when you press the button. You can change the button to any key, mouse button or controller button.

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
- One picture of your screen, your question as text, that game's notes and the last few answers go to the AI **you** picked, only when you press the button. The picture is not kept by the app.
- Keys are encrypted by Windows for your user account.
- No ads, no tracking, no account with us.

Whatever is on that screen is in the picture, so do not press the button with private things showing.

## Online games

The app takes an ordinary screen picture and checks whether one button is down. It does not hook into games, read their memory or press anything. That is not a promise that every game allows it: some competitive games forbid outside help. Check the rules before you use it there.

## If something is wrong

See [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md). To build it yourself or change it, see [docs/BUILDING.md](docs/BUILDING.md).

## Legal

MIT license. An independent project, not affiliated with, endorsed by or sponsored by OpenAI, Anthropic, Google, xAI or any game company. Names belong to their owners. Parts made by others are listed in [THIRD-PARTY.md](THIRD-PARTY.md).
