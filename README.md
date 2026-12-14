# VooDew

VooDew is an in-game event editor for Stardew Valley mod creators. Build a cutscene by clicking instead of hand-writing event script: place actors on the real map, pick music by ear, choose portrait faces and emotes from pictures, and test the event right away in a sandbox that never touches your saves. When it works, export it as a Content Patcher pack.

- **Every event command in one searchable list**, each with its own form, so there's no argument order to remember.
- **Pick on the map:** click a tile to place an actor, turn them to face the right way, and preview the camera before you use it. Works on modded maps.
- **A checker** that marks mistakes in red and warnings in orange as you work, and says how to fix each one.
- **Fast testing:** play the whole event, play from any line, or step through it one command at a time. The editor comes back when the event ends.
- **Works with other mods:** their villagers, maps, portraits and music are all available, and a browser lists every event in the game, grouped by location or by the mod that added it, ready to open as a draft.
- **Animations:** click frames on any villager's sprite sheet, or the farmer's, and save them as named animations.
- **Plain text underneath:** every draft is a text file you can also edit by hand, and the SMAPI console has tools for the same drafts. The editor has Undo (Ctrl+Z) too.

**Requirements:** Stardew Valley 1.6.15 or later and SMAPI 4.1.10 or later.

https://github.com/user-attachments/assets/6ebdd1b0-85b4-48c3-b85c-5c090ba64f06

![An event made in VooDew playing in game, with Stardew Valley Expanded's Sophia](docs/images/event-playing.png)

## Quick start

1. On the title screen, click the cauldron (**VooDew Sandbox**).
2. Press **F7** to open the editor. Type a name under Drafts and click **Create**.
3. On **Setup**, set the location, music and actors. On **Commands**, search for a command and click it to add it.
4. Click **Play** to watch it. Click **Export** to create a Content Patcher pack.

### From the console

If you'd rather write events in a text editor, type `voodew sandbox` in the SMAPI console, then:

```text
voodew new MyEvent Town
voodew play MyEvent
```

Edit the draft file in any text editor and save it. The event replays on its own. (You can also type `voodew replay`.)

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
| `voodew export <draft>` | Writes a Content Patcher pack (`content.json` and `manifest.json`) |
| `voodew animate <npc> [name]` | Opens the animation tool on a villager's sprite sheet |
| `voodew edit [draft\|target]` | Opens the event editor (F7), optionally on a draft or a game event |
| `voodew sandbox` | Starts the sandbox (from the title screen) |
| `voodew set <setting> <value>` | Changes the sandbox world; `voodew set` lists the settings |
| `voodew pick [actor\|off]` | Shows the tile grid (see below) |
| `voodew step [on\|off]` | Pauses the test event before each command |
| `voodew next` | In step mode, runs the next command |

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
pause 1000
speak Lewis "Hello, @!"
pause 500
end
```

The first three commands are the music, viewport, and starting actors. Each actor is written as `name x y direction`.

## The sandbox

The sandbox is a throwaway game for testing events. Time is frozen and nothing is ever saved, so test events can't give items, mail, or friendship to a real save. Events only play in the sandbox. Every installed mod loads as usual, so their maps and characters are there.

Set up the world an event needs with `voodew set`:

```text
voodew set time 1830          clock time
voodew set season fall        spring, summer, fall, or winter
voodew set day 12             day of the month
voodew set weather rain       sun, rain, storm, snow, or wind
voodew set hearts Lewis 8     friendship with a villager
voodew set mail ccDoorUnlock  add a mail flag (add 'off' to remove it)
voodew set event 1234         mark an event seen (add 'off' to unmark it)
voodew set moddata <key> <value>  a saved value on the farmer, like another mod's setting ('off' removes it)
```

**Triggers are set up for you.** When a test plays in the sandbox, VooDew first makes the event's triggers true where it can: hearts, time, weather, season, day of the month or week, year, days played, mail flags, seen events and world states, plus game state queries (`G`) that a mod has told VooDew how to set up. The console lists what it set, and any triggers it couldn't (the test plays anyway).

Content packs see each change right away, as they would after a new day, so events and dialogue that a pack adds only under some condition show up. **Browse** rechecks too, so a change made with another mod's own command shows there as well.

## The editor

Press **F7** (or type `voodew edit`) to open the editor. It works on the same draft files as the console tools, so you can switch between the editor and a text editor at any time.

Text boxes work like the ones in other programs: click or use the arrow keys to edit anywhere, drag or hold Shift to select, and copy, cut, and paste.

- **Drafts:** create a draft where you're standing, open one of yours, or copy a game event (`Location/EventId`) into a new draft to edit. **Browse** lists every event in the game, grouped by location or by the mod that added it, so you don't need to know its ID.
- **Setup:** the location, event ID, music (**Choose** opens a searchable list by song name that plays each one, including songs from other mods), camera position, the actors at the start, and the triggers. **Pick** hides the editor so you can click the spot on the map, and Escape cancels. In the sandbox, it takes you to the scene's map first, and for a command, if the event visits several maps, arrows at the top of the screen (or the left and right arrow keys) move between them. Add an actor by typing their name and clicking where they stand. Triggers are chosen from a list with a description of each one.
- **Commands:** search every event command by its name or what it does, or use the button beside the search to list one category (Actor, Item, World, Speech, Event, or Animation). Commands are checked as you add or change them. Hover over a command to see what it does, and click it to fill in its form and add it after the selected line. Select a line to edit, delete, or move it, and use Play from here to test from that line. The arrow keys move the selection. Commands that other mods add, like Farmer Yoga's `changeFarmerSprite`, are in the **Custom** category, which shows when you have any. VooDew doesn't know their arguments, so they're edited as text: see that mod's page for how to use them.
- **Forms:** one labeled box per argument. Text with spaces is quoted for you. Tile fields have a Pick button. In `speak`, **Face** shows the speaker's portraits so you can click the face for the line. In `emote`, **Choose** shows every emote playing as it does in game. **As text** switches to editing the whole line, for anything the form doesn't cover.
- **Save, Check, Play, Step, Export, and Undo** are at the bottom. **Step** pauses the test before each command until you press F9. **Undo** (or Ctrl+Z) takes back the last change. Check marks problem lines in red (errors) or orange (warnings). Hover over a marked line to see why. An event with errors saves, but doesn't play until they're fixed. When the event ends or you skip it, the editor comes back where you left it. Your changes are also saved when you close the editor, press Pick, open another draft, or close the game.

Saving from the editor rewrites the draft file, so `#` comments you added by hand are lost.

### Animations

The Commands tab has an **Animation** category. Pick an animation to add a `playAnimation` line, or choose
**+ New animation** to make one from a villager's sprite sheet. **Change** beside the tool's title switches to any other actor in the event, or the farmer. The editor comes back when the tool closes, and the
new animation is in the list. You can also open the tool from the console: `voodew animate Abigail`, or
`voodew animate Abigail Wave` to edit one (or start a new one with that name).

In the tool, click frames on the sheet to add them, then select a frame in the list to change its time, flip it,
copy it, move it, or remove it. The preview plays as you build. **Save** makes the animation playable right away
(`playAnimation Abigail Wave`), stores it in `animations.json` in the VooDew data folder, and copies a ready-to-paste
entry to your clipboard. For the farmer (`voodew animate farmer`, or Change in the tool), the tool draws your own farmer frame by frame. Hair and arms follow the way each frame faces, here and in events. Empty frames are hidden. Swimsuit frames only look right in events while the farmer is swimming.

`playAnimation` comes from **Flipbook**, a small separate mod. You don't need it to make or test animations, because
VooDew plays them itself. Your players do need it, so `voodew export` handles that for you:

- The animations your event uses go into the exported `content.json`, named after your mod.
- Flipbook (`ioicaleb.flipbook`) is added to `manifest.json` as a requirement. Mods whose
  commands, villagers, locations, music, items, or animations you use are added too, when VooDew can tell which mod they're from.
- If you edit the exported `manifest.json` (your name, the mod's ID), exporting again keeps your changes.

### Emotes

Content packs can add their own emotes through Flipbook 0.2 or later. Flipbook's page explains how to make them. The ones you have installed
show up in the **Animation** category as `playEmote` lines, and **Choose** beside the emote box shows them as pictures. For the farmer, an
emote can play an animation too. The event waits for the emote to finish; add `nowait` in **more** to keep going while it shows.

`voodew export` adds Flipbook, and the mod each emote comes from, to your pack's requirements. If you add your own emotes to the exported
`content.json`, exporting again keeps them.

### Requirements for your players

List Flipbook as a requirement on your mod page too if your event uses animations or emotes. Players who don't have it get a message from SMAPI telling them to download it.

## Staging tools

- **Pick mode** (F8, or `voodew pick`): shows a tile grid. Left-click a tile to copy its coordinates. With `voodew pick Lewis`, a left-click moves Lewis there and copies his header line (`Lewis 64 18 2`), and a right-click turns him.
- **Path check:** `check` and `play` warn when an actor starts on a blocked tile or walks through one, since events don't stop actors at walls.
- **Step mode** (the editor's Step button, or `voodew step`): the event pauses before each command and shows what's next. Press F9 (or type `voodew next`) to run it. Click Step again to turn it off.
- **Auto-replay:** saving the draft you're testing replays it. Turn this off in `config.json` with `"AutoReplay": false`.

The keys can be changed in `config.json`.

## Good to know

- **Starting from a command skips everything before it.** Actors begin at their header positions, and earlier moves or changes don't happen.
- **Forks look in the location's game data.** A draft can't fork to another draft yet.
- **Fork branches can't play alone.** They have no header, so play the event that leads to them.
- **Validator warnings are advice.** Argument checks come from the game's 1.6.15 command code and cover most commands. A warning doesn't block playback.

## Translating VooDew

All of VooDew's menus, messages, and command descriptions can be translated. The English text is in three files:

- `i18n/default/ui.json`: the menus, buttons, and messages.
- `i18n/default/catalog.json`: what each event command and trigger does, and the labels for their fields.
- `i18n/default/flipbook.json`: animation errors from the animation code VooDew shares with Flipbook.

To translate, make a folder for your language inside `i18n` (like `i18n/de` for German, `i18n/fr` for French, or
`i18n/zh` for Chinese), copy all three files into it, and change the text on the right side of each line. Keep these as
they are:

- The keys on the left.
- Words in `{{double braces}}`. The mod fills these in, but you can move them wherever your language needs them.
- Anything that's typed in the game, like `voodew play`, `end`, or `---`.

VooDew picks the file that matches the game's language. Any line you haven't translated shows in English. After
editing a translation, type `reload_i18n` in the SMAPI console to see the change without restarting.

## License

MIT. See [LICENSE](LICENSE).

## For mod authors: setting up your own game state query

If your events use a game state query from your mod (a `G` trigger), you can tell VooDew how to make it true in the sandbox. Copy this interface into your mod and register on `GameLaunched`:

```csharp
public interface IVooDewApi
{
    void RegisterQuerySetup(string queryName, Func<string[], string?> setUp);
}

helper.ModRegistry.GetApi<IVooDewApi>("ioicaleb.voodew")?.RegisterQuerySetup("YourMod_QUERY", args =>
{
    // args are the query's arguments after its name. Change the sandbox so the query is true,
    // then return a few words for the console, or null if you can't.
    return "what it set";
});
```

It only runs in the sandbox, which is never saved.
