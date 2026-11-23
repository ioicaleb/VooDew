# VooDew

VooDew helps Stardew Valley mod creators write, check, and replay events without restarting the game. Version 0.1 runs from the SMAPI console.

**Requirements:** Stardew Valley 1.6.15 or later and SMAPI 4.0 or later.

## Quick start

Load a single-player save on a test farm, then type these in the SMAPI console:

```text
voodew new MyEvent Town
voodew play MyEvent
```

Edit the draft file in any text editor, save it, then run:

```text
voodew replay
```

When the event works, create a Content Patcher file:

```text
voodew export MyEvent
```

Drafts and exports are stored in the `VooDew` folder inside your Stardew Valley save data folder, next to `Saves`. Updating the mod doesn't touch them.

## Commands

| Command | What it does |
| --- | --- |
| `voodew new <draft> <location>` | Creates a draft |
| `voodew list [location]` | Lists your drafts, or a location's events |
| `voodew show <target>` | Prints numbered commands |
| `voodew check <target>` | Validates without playing |
| `voodew play <target> [command]` | Plays, optionally from a command number |
| `voodew replay` | Reloads the last target and plays it again |
| `voodew stop` | Stops the test event |
| `voodew export <draft>` | Writes a Content Patcher `content.json` |

A `<target>` is a draft name or a game event written as `Location/EventId`, such as `Town/191393`.

## Draft format

```text
# Lines starting with # are ignored.
location: Town
id: {{ModId}}_MyEvent
conditions: f Lewis 500/t 600 1200
---
continue
64 15
farmer 64 16 2 Lewis 64 18 0
skippable
speak Lewis "Hello, @!"
pause 500
end
```

The first three commands are the music, viewport, and starting actors. Each actor is written as `name x y direction`.

## Good to know

- **Test events run for real.** Commands that give items, money, mail, or friendship change the loaded save, so use a test save.
- **Starting from a command skips everything before it.** Actors begin at their header positions, and earlier moves or changes don't happen.
- **Forks look in the location's game data.** A draft can't fork to another draft yet.
- **Fork branches can't play alone.** They have no header, so play the event that leads to them.
- **Validator warnings are advice.** Argument checks come from the game's 1.6.15 command code and cover most commands. A warning doesn't block playback.
