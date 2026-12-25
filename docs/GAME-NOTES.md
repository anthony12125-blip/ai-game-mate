# Game notes

AI models know a lot about games, but they do not know *your* game: your goal, your mods, what a red bar means. Notes fix that, and they make small, cheap models feel much smarter.

1. Press the button once inside your game.
2. Open the app, go to **Game notes**, and choose **Write notes for this game**.
3. Write short, plain lines. Save. They are used right away.

Lines that start with `#` are ignored. About 6,000 characters are read, so keep it to what matters.

Each game uses its process name. When upgrading from a version that used window titles, open the old notes from the list and copy any notes you want into the new game file. A game’s notes go to whichever AI you choose. Keep personal information out of them.

## What helps most

- What kind of game it is, and what you are trying to do.
- What colors, bars and icons mean, and where they are on the screen.
- Rules it keeps getting wrong.
- Names it should know.
- If your camera is on screen while you stream: "The person in the corner is me."

## Example: Total War

```
- A strategy game in two halves: a turn-based campaign map, and real-time battles.
- In battle, green bars are my units and red bars are the enemy. Unit cards run along the bottom.
- Broad rule: spears beat cavalry; cavalry beats archers and artillery; archers need a line in front of them.
- Charging the rear or flank breaks morale.
- I am playing the elves and I want peace with the dwarfs.
```

The files are in `Documents\AI Game Mate Notes`. Share good ones: open a pull request that adds yours to `StarterNotes` in `src/GameMate.Core/GameMemory.cs`.
