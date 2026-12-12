# VooDew

Create and modify events with an in-game utility.

## Where it stands (v0.1)
The console tools are built: `voodew new/list/show/check/play/replay/stop/export`. Drafts are plain text files (a header
with location, id, and conditions, then `---`, then the commands) kept in a VooDew folder next to Saves. `check`
validates arguments against the 1.6.15 command code, `replay` re-runs a draft without restarting, and `export` writes a
Content Patcher content.json. The "typed codes first" phase from the ideas below is done.
Step 1 adds `voodew sandbox/set/pick/step/next` (see the README). Test events now only play in the sandbox.
Step 2 adds the editor menu (F7 or `voodew edit`). `tools/build_catalog.py` adds argument labels and categories to
`assets/catalog.json` and writes the English descriptions and labels to `i18n/default/catalog.json`; edit the
descriptions and categories in the script, not in the json.
All text a player sees is translatable (2026-11-27): menus and messages in `i18n/default/ui.json`, the command and
trigger descriptions in `i18n/default/catalog.json`. Console command names and event script syntax stay in English,
since that's what gets typed. Core code reads text through `Core/I18n.cs`, which the mod connects to SMAPI at startup.

## Decisions (2026-11-27)
- **VD1: an in-game SMAPI mod, not a separate program.** A separate program would have to rebuild maps, sprites,
  other mods' content, and event playback. The main strength is edit, replay, see it, and only an in-game mod can do that.
- **VD2: a sandbox opened from the title screen, never a real save.** A VooDew button on the title screen starts a
  throwaway game that goes straight into editing. Relying on players to use a test save invites mistakes, and a test
  event that hands out items, mail, or friendship could ruin a real save. The sandbox is never written to disk; only
  drafts and exports are saved.
- **VD3: time is frozen in the sandbox.** Nothing moves while you place things, and the day never ends. When an event
  needs a time of day (lighting, a night scene), you set the clock in the setup screen and it stays frozen there.
- **VD4: the console came first, so the menu comes next,** built in three steps that are each useful on their own.

## Plan
### Step 1: the sandbox and placement tools (built 2026-11-27, not yet tested in game)
- **Sandbox:** the title screen button (VD2). It starts a new game with a stand-in farmer, skips the intro, freezes time,
  and blocks saving. Setup options for world state that events check: season, weather, time of day, friendship, and
  mail flags (for example, the Community Center restored). Every installed mod loads as usual, so their maps and
  characters are available; anything those mods store goes into the sandbox and is thrown away with it.

The placement tools answer "how do I add and move characters with limited tools?" without a full menu.
- **Pick mode:** a tile grid over the map. Click a tile to copy its coordinates, or click to place an actor and get the
  line for it.
- **Path check:** warns when an actor starts on or walks through a blocked tile. The same check caught nine staging
  mistakes in the Singles Valley heart events.
- **Step mode:** advance one command at a time, with the current command shown on screen.
- **Auto-replay:** the event replays whenever the draft file is saved.

### Step 2: the editor menu (built 2026-11-27, not yet tested in game)
- **Setup screen:** event ID and location; triggers, built from the existing precondition catalog; music, with a
  preview; actors, added by clicking on the map.
- **Command list:** grouped into the five categories (below). Insert, edit, and reorder commands, with next and
  previous buttons, and preview from any step.
- **Files:** reads and writes the same draft text files, so you can switch between the menu and a text editor freely.
- **Existing events:** open any installed event (including ones other mods patched) and split it into commands to edit.

### Step 3: Animations (built 2026-11-27, reworked 2026-11-28, not yet tested in game)
**The animation tool lives in VooDew; Flipbook is the runtime** (decided 2026-11-28). Creators only download VooDew.
Players of the finished mod need Flipbook: exported packs list it as a requirement, so SMAPI tells players to download it.
- **Without Flipbook installed,** VooDew stands in for it: it registers `playAnimation` and loads Flipbook's asset
  using a copy of Flipbook's runtime code (`VooDew/Flipbook/`, kept identical by `tools/sync_flipbook.py`).
- **With Flipbook installed,** Flipbook plays everything, and VooDew hands it the tool's unsaved animations
  through its API.
- **The editor's Animation category:** **+ New animation...** opens the tool on the selected command's villager (or
  the first villager in the lineup) and comes back afterwards. Also `stopAnimation`, and a `playAnimation` row for
  every loaded animation. `voodew animate <npc> [name]` opens the tool from the console.
- **Emotes** (added 2026-12-12): the same category has a `playEmote` row for each emote content packs add, and the
  form's **Choose** button shows them as pictures. Emotes need Flipbook 0.2; VooDew stands in when it's missing or
  older. Exports that use them set Flipbook's `MinimumVersion`, so VooDew's release must not come before Flipbook 0.2.
- **Check** flags a `playAnimation` or `playEmote` whose name can't be found or can't play.
- **Export** writes `manifest.json` as well as `content.json`. When the event plays animations, it requires Flipbook,
  copies the tool's animations into the pack as `{{ModId}}_<name>`, and requires any other mod whose animations it
  uses. Re-exporting keeps the creator's edits to the manifest, and the emotes they added to `content.json`.

**Why this order:** step 1 is small and helps right away with staging the Singles Valley heart events, the Town Legacies
events, and the All Ages replacement events. Step 2 is the big piece of work, and step 3 depends on Flipbook.

## Ideas (kept from the original notes)
- **Command categories:**
  - Actor commands (affect the farmer and NPCs)
  - Item commands (give or take items, add or remove props)
  - World commands (change world elements)
  - Speech commands (forks, questions)
  - Event commands (unlocks, settings, mail)
- **Events are sequential:** handle the order of commands, and edit existing events by reading and splitting them.
- The codeless version needs custom UI; Harmony may help.

### The farmer in the tool (built 2026-11-28, not yet tested in game)
The farmer has no single sprite sheet, so the tool draws each frame through the game's FarmerRenderer (the overload that
takes a facing direction), using your own farmer's look. Frames are laid out six to a row like the farmer base sheet, and
a Facing button turns the preview, since hair, hats, and arms depend on direction.
