"""Adds argument labels and categories to VooDew/assets/catalog.json, and writes the English descriptions and labels
to VooDew/i18n/default/catalog.json, where translators can find them.

Run from the VooDew repo root: python3 tools/build_catalog.py
Argument labels and precondition descriptions come from the decompiled 1.6.15 game code; command descriptions and
categories are written here. Argument types (used by the validator) are left as they are."""
import json, re

SOURCE = "../Stardew Valley Source 1.6.15/StardewValley/StardewValley/"
CATALOG = "VooDew/assets/catalog.json"
TRANSLATIONS = "VooDew/i18n/default/catalog.json"

# Categories from the design: Actor (farmer and NPCs), Item (items and props), World (the map and its look),
# Speech (dialogue, forks, questions), Event (flow, sound, unlocks, mail, and other rewards).
CATEGORY = {
    "Speech": "speak splitSpeak textAboveHead message spriteText addConversationTopic animalNaming catQuestion cave fork question questionAnswered quickQuestion",
    "Item": "addBigProp addFloorProp addItem addLantern addObject addProp restoreStashedItem showItemsLost removeItem removeObject itemAboveHead tossConcession awardFestivalPrize",
    "World": "action ambientLight bgColor changeLocation changeMapTile changeToTemporaryMap removeTile grandpaCandles locationSpecificCommand moveToSoup glow stopGlowing screenFlash",
    "Event": "addMailReceived addWorldState addCookingRecipe addCraftingRecipe mail mailToday hostMail friendship money gainSkill pause resetVariable grandpaEvaluation grandpaEvaluation2",
}

DESCRIPTIONS = {
    # Actor
    "addTemporaryActor": "Adds a character who only exists for this event, from any sprite sheet.",
    "advancedMove": "Moves an actor along a path of steps and pauses, optionally looping, while the event continues.",
    "animate": "Plays sprite frames on an actor, optionally looping.",
    "animateHeight": "Animates an actor's height above the ground.",
    "attachCharacterToTempSprite": "Attaches an actor to the last temporary sprite so they move together. The game never moves past this line by itself: the event waits here until every temporary sprite in the location has ended, then logs an error and goes on. Give the sprite a short life.",
    "changeName": "Changes the name shown for an actor.",
    "changePortrait": "Switches an NPC to another portrait sheet.",
    "changeSprite": "Switches an actor to another sprite sheet.",
    "changeYSourceRectOffset": "Shifts which row of an actor's sprite sheet is drawn.",
    "doAction": "Acts as if the farmer interacted with a tile, such as opening a door.",
    "drawOffset": "Draws an actor shifted by some pixels without moving them.",
    "dump": "Sets up the scene where the girls or the guys confront a farmer who dated several of them.",
    "emote": "Shows an emote bubble above an actor.",
    "extendSourceRect": "Makes an actor's sprite frame taller or wider, for oversized poses.",
    "eyes": "Sets the farmer's eyes (open, closed, and so on) and how long the blink lasts.",
    "faceDirection": "Turns an actor to face a direction.",
    "farmerAnimation": "Plays one of the farmer's built-in animations.",
    "farmerEat": "Makes the farmer eat an item.",
    "gainSkill": "Gives the farmer skill experience.",
    "hideShadow": "Hides or shows an actor's shadow.",
    "ignoreCollisions": "Lets an actor walk through other characters.",
    "jump": "Makes an actor jump.",
    "loadActors": "Adds the actors placed on a map layer.",
    "makeInvisible": "Hides the objects and terrain features on an area of the map for the event.",
    "move": "Walks an actor a number of tiles along one direction. Several actors can move at once.",
    "playerControl": "Gives the player control during the event, for festivals and minigames.",
    "positionOffset": "Nudges an actor by some pixels.",
    "proceedPosition": "Waits until an actor stops moving.",
    "removeSprite": "Removes the temporary sprite at a tile.",
    "removeTemporarySprites": "Removes all temporary sprites.",
    "replaceWithClone": "Replaces an NPC with a copy, so the event can change them without affecting the real one.",
    "setRunning": "Makes the farmer run.",
    "setSkipActions": "Sets what happens if the player skips the event, such as items to give.",
    "shake": "Shakes an actor for a while.",
    "showFrame": "Shows one sprite frame on an actor.",
    "showKissFrame": "Shows the kiss pose for an NPC.",
    "specificTemporarySprite": "Plays one of the game's built-in sprite effects by name.",
    "speed": "Sets how fast an actor walks.",
    "startJittering": "Makes the farmer shake in place.",
    "stopAdvancedMoves": "Stops all advanced moves. Add next to let them finish walking to their next turn first.",
    "stopAnimation": "Stops an actor's animation.",
    "stopJittering": "Stops the farmer shaking.",
    "stopRunning": "Makes the farmer walk again.",
    "stopSwimming": "Takes an actor out of swimming.",
    "swimming": "Makes an actor swim.",
    "temporaryAnimatedSprite": "Adds an animated sprite from any texture.",
    "temporarySprite": "Adds a simple temporary sprite from the game's cursors sheet.",
    "translateName": "Sets an actor's display name from a translation key.",
    "warp": "Moves an actor instantly to a tile.",
    "warpFarmers": "Places every farmer, for multiplayer: x y direction for each farmer in turn, then which way the rest line up (up, down, left or right), then x y direction for the first of the rest. Example: warpFarmers 10 12 2 right 11 12 2",
    # Item
    "addBigProp": "Places a big craftable (like a keg) as a prop.",
    "addFloorProp": "Places a floor prop the farmer can walk over.",
    "addItem": "Gives the farmer an item.",
    "addLantern": "Adds a lit lantern sprite.",
    "addObject": "Places an object on a tile.",
    "addProp": "Places a furniture prop.",
    "restoreStashedItem": "Takes away the item the farmer was holding up for the event, so their own is back in hand.",
    "showItemsLost": "Shows the menu of items lost after passing out.",
    "removeItem": "Takes an item from the farmer.",
    "removeObject": "Removes the object on a tile.",
    "itemAboveHead": "The farmer holds an item up over their head, with the message saying what they got.",
    "tossConcession": "Makes an actor toss a movie snack.",
    "awardFestivalPrize": "Gives an item: an item ID, or a prize name the game knows (pan, rod, sculpture, jukebox, sword...). With no item it gives the current festival's prize. When the item goes straight into the inventory, the game also skips the next line, so put a line there that can be missed, like pause 1, never end.",
    # World
    "action": "Runs a trigger action, like adding mail or items.",
    "ambientLight": "Sets the ambient light color.",
    "bgColor": "Sets the background color for maps with empty areas.",
    "changeLocation": "Moves the event to another location.",
    "changeMapTile": "Changes one map tile.",
    "changeToTemporaryMap": "Moves the event to a map that only exists for the event.",
    "removeTile": "Removes a map tile.",
    "grandpaCandles": "Lights Grandpa's shrine candles.",
    "locationSpecificCommand": "Runs a special effect built into the current location.",
    "moveToSoup": "Walks villagers around the Luau soup pot on the game's set paths (different in odd and even years).",
    "glow": "Makes the screen glow a color.",
    "stopGlowing": "Stops the screen glow.",
    "screenFlash": "Flashes the screen white.",
    # Speech
    "speak": "An NPC says a line in a dialogue box.",
    "splitSpeak": "An NPC says a different line depending on the answer to the last question.",
    "textAboveHead": "Shows a speech bubble above an actor.",
    "message": "Shows a message box with no speaker.",
    "spriteText": "Shows text in the game's large title font.",
    "addConversationTopic": "Starts a conversation topic so villagers comment on it for some days.",
    "animalNaming": "Opens the menu to name a new animal. Only works in a barn or coop.",
    "catQuestion": "Asks whether the farmer wants to adopt the pet (the pet type they chose for the farm).",
    "cave": "Asks the Demetrius cave question (mushrooms or fruit bats).",
    "fork": "Jumps to another event script if an answer or flag was set.",
    "question": "Asks a question with answers. Use fork to branch on the answer.",
    "questionAnswered": "Marks a dialogue answer as chosen.",
    "quickQuestion": "Asks a question where each answer runs its own commands.",
    # Event
    "addMailReceived": "Adds a mail flag without sending a letter.",
    "addWorldState": "Sets a world state for everyone.",
    "addCookingRecipe": "Teaches the farmer a cooking recipe.",
    "addCraftingRecipe": "Teaches the farmer a crafting recipe.",
    "mail": "Sends a letter that arrives tomorrow.",
    "mailToday": "Sends a letter that arrives today.",
    "hostMail": "Sends the host a letter that arrives tomorrow.",
    "friendship": "Changes friendship with an NPC.",
    "money": "Gives or takes money.",
    "pause": "Waits some milliseconds.",
    "resetVariable": "Clears the flag a question sets, so a later fork with no ID won't jump.",
    "grandpaEvaluation": "Runs Grandpa's evaluation.",
    "grandpaEvaluation2": "Runs Grandpa's second evaluation.",
    "addQuest": "Gives the farmer a quest.",
    "addSpecialOrder": "Starts a special order.",
    "beginSimultaneousCommand": "Starts a group of commands that run together.",
    "broadcastEvent": "Plays the event for every player.",
    "cutscene": "Plays one of the game's built-in cutscenes.",
    "elliottBookTalk": "Plays Elliott's book reading dialogue.",
    "end": "Ends the event. Options can choose where the farmer ends up.",
    "endSimultaneousCommand": "Ends a group of commands that run together.",
    "eventSeen": "Marks an event as seen or unseen.",
    "fade": "Fades the screen to black, or back.",
    "globalFade": "Fades the whole screen to black.",
    "globalFadeToClear": "Fades the whole screen back in.",
    "halt": "Stops every actor moving.",
    "hospitalDeath": "Plays the hospital scene after passing out.",
    "ignoreEventTileOffset": "Ignores the location's event tile offset.",
    "ignoreMovementAnimation": "Moves actors without their walking animation.",
    "mineDeath": "Plays the mine scene after passing out.",
    "null": "Does nothing, and the event never moves past it: it waits on this line until the player skips the event.",
    "playFramesAhead": "Runs the next commands for some frames at once.",
    "playMusic": "Plays a music track.",
    "playPetSound": "Plays the farmer's pet sound.",
    "playSound": "Plays a sound effect.",
    "precisePause": "Waits some milliseconds, exactly.",
    "removeQuest": "Removes a quest.",
    "removeSpecialOrder": "Removes a special order.",
    "requestMovieEnd": "Ends a movie in the theater.",
    "rustyKey": "Gives the rusty key.",
    "skippable": "Lets the player skip the event from here on.",
    "stopMusic": "Stops the music.",
    "stopSound": "Stops a looping sound.",
    "switchEvent": "Replaces the rest of the event with another event script.",
    "tutorialMenu": "Opens the old tutorial menu. Its pictures aren't in the game anymore, so in 1.6 it stops the event with a 'content file not found' error. Don't use it.",
    "unskippable": "Stops the player skipping the event.",
    "updateMinigame": "Sends data to the running minigame.",
    "viewport": "Moves the camera to a tile, or sets it to follow the farmer.",
    "waitForAllStationary": "Waits until every actor stops moving.",
    "waitForOtherPlayers": "Waits for other players, in multiplayer.",
    "waitForTempSprite": "Waits until the temporary sprite with this ID appears.",
}

# Labels for commands and preconditions whose arguments repeat or are parsed by hand, so they can't be read from the code.
COMMAND_LABELS = {
    # The x y form, which Pick camera and Off screen fill in. The other forms fit in "more".
    "viewport": ["x (or an actor, or move)", "y"],
    "move": ["actor name", "x tiles", "y tiles", "facing direction", "continue"],
    # The frames are the rest of the line, all in one box.
    "animate": ["actor name", "flip", "loop", "frame duration", "frames"],
    "advancedMove": ["actor name", "loop", "steps (x y pairs and pause times)"],
    "addFloorProp": ["prop index", "tile x", "tile y", "width", "height"],
    "end": ["where (blank, bed, newDay, warpOut, dialogue, position)"],
    "fade": ["unfade (blank or unfade)"],
    "gainSkill": ["skill", "level"],
    "itemAboveHead": ["item id", "show message"],
    "quickQuestion": ["question#answer 1#answer 2(break)commands for answer 1(break)commands for answer 2"],
    "showFrame": ["actor name (or a frame for the farmer)", "frame", "flip"],
    "extendSourceRect": ["actor name", "extra width (or reset)", "extra height", "keep size when frames change"],
    "moveToSoup": [],
    "tutorialMenu": [],
    # Triplets, then a direction, then a triplet: one box.
    "warpFarmers": ["positions"],
}
PRECONDITION_LABELS = {
    "ChoseDialogueAnswers": ["answer ids"], "DayOfMonth": ["days"], "DayOfWeek": ["days"], "NotDayOfWeek": ["days"],
    "Friendship": ["npc name and friendship points, repeated"], "GameStateQuery": ["query"],
    "NotActiveDialogueEvent": ["id"], "NotHostOrLocalMail": ["mail id"], "NotLocalMail": ["mail id"],
    "SawEvent": ["event ids"], "NotSawEvent": ["event ids"], "Season": ["seasons"], "NotSeason": ["seasons"],
    "NotSpouse": ["npc name"], "NotUpcomingFestival": ["days ahead"], "Shipped": ["item id and count, repeated"],
    "Tile": ["tile x and y, repeated"], "Time": ["from time", "to time"], "Skill": ["name", "min level"],
    "SendMail": ["mail id", "in mailbox today"],
}

# Labels read from the code that only make sense to a programmer, in plain words.
RENAMES = {
    "jump v": "jump strength", "no sound": "silent", "raw height": "height (or keep)", "raw gravity": "gravity (or keep)",
    "raw velocity": "upward speed (or keep)", "y source rect offset": "sprite row offset (pixels)", "tile pos x": "tile x",
    "tile pos y": "tile y", "initial parent sheet index": "light sprite index", "flash alpha": "flash strength (0 to 1)",
    "which": "which (girls or guys)",
}

POINT_TYPES = {"Point": ["x", "y"], "Vector2": ["x", "y"], "Rectangle": ["x", "y", "width", "height"]}


def words(name):
    return re.sub(r"(?<=[a-z0-9])([A-Z])", r" \1", name).lower()


def command_labels():
    src = open(SOURCE + "Event.cs").read()
    labels = {}
    for block in re.split(r"(?=\n\t\t(?:\[OtherNames[^\n]*\n\t\t)?public static void \w+\(Event @event)", src):
        m = re.search(r"public static void (\w+)\(Event @event, string\[\] args, EventContext context\)", block)
        if not m:
            continue
        found = {}
        for a in re.finditer(r'TryGet\w*\(args, (\d+),[^;]*?"([\w<>\[\],]+) (\w+)"\)', block):
            found.setdefault(int(a.group(1)), (a.group(2), a.group(3)))
        out, index = [], 1
        for i in sorted(found):
            if i < index:
                continue
            kind, name = found[i]
            parts = POINT_TYPES.get(kind)
            if parts:
                out += [f"{words(name)} {p}" for p in parts]
                index = i + len(parts)
            else:
                out.append(words(name))
                index = i + 1
        labels[m.group(1)[0].lower() + m.group(1)[1:]] = out
    return labels


def precondition_info():
    src = open(SOURCE + "Preconditions.cs").read()
    info = {}
    for m in re.finditer(r"/// <summary>(.*?)</summary>.*?public static bool (\w+)\(GameLocation location, string eventId, string\[\] args\)\s*\{(.*?)\n\t\}", src, re.S):
        desc = re.sub(r"<[^>]+>", "", m.group(1)).strip()
        args = [words(a) for a in re.findall(r'TryGet\w*\(args, 1,[^;]*?"[\w<>\[\],]+ (\w+)"\)', m.group(3))]
        info[m.group(2)] = (desc, args)
    return info


def main():
    catalog = json.load(open(CATALOG))
    labels = command_labels()
    for name, desc in DESCRIPTIONS.items():
        assert any(c["Name"] == name for c in catalog["Commands"]), name
    category = {n: cat for cat, names in CATEGORY.items() for n in names.split()}
    text = {}
    for c in catalog["Commands"]:
        c["Category"] = category.get(c["Name"], c["Category"])
        c.pop("Description", None)
        c["ArgNames"] = [RENAMES.get(a, a) for a in (COMMAND_LABELS[c["Name"]] if c["Name"] in COMMAND_LABELS else labels.get(c["Name"], []))]
        text[f"command.{c['Name']}"] = DESCRIPTIONS.get(c["Name"], "")
    pre = precondition_info()
    for p in catalog["Preconditions"]:
        desc, args = pre.get(p["Name"], ("", []))
        p.pop("Description", None)
        p["ArgNames"] = PRECONDITION_LABELS.get(p["Name"]) or args
        text[f"trigger.{p['Name']}"] = desc
    # Argument labels are translated by their English text, so a label shared by many commands is translated once.
    for label in sorted({a for x in catalog["Commands"] + catalog["Preconditions"] for a in x["ArgNames"]}):
        text[f"arg.{label}"] = label
    missing = [k for k, v in text.items() if not v]
    assert not any("{{" in v for v in text.values()), "SMAPI would read {{...}} as a token"
    json.dump(catalog, open(CATALOG, "w"), indent=2)
    with open(TRANSLATIONS, "w") as f:
        f.write("// English text for the event command catalog. Generated by tools/build_catalog.py.\n")
        f.write("// To translate, copy this file to i18n/<language>/catalog.json (like i18n/de/catalog.json) and change\n")
        f.write("// the text on the right. Leave the keys on the left as they are.\n")
        json.dump(text, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print(f"ok: {len(catalog['Commands'])} commands, {len(catalog['Preconditions'])} preconditions; missing descriptions: {missing}")

main()
