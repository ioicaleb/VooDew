using StardewModdingAPI;
using StardewValley;
using StardewValley.Network;
using StardewValley.TokenizableStrings;
using VooDew.Core;
using Choice = VooDew.Editor.ChoicePicker.Choice;

namespace VooDew.Editor;

// The lists behind the Choose button, for arguments that only take certain values. Each is keyed by the argument's
// English label from the catalog, so every command and trigger with that argument gets the same list.
// Mods' villagers, items, locations and so on are included, since the lists are read from the game's data.
internal static class Choices
{
    // Arguments that hold several values: a choice is added to what's there rather than replacing it.
    private static readonly HashSet<string> Several = new() { "event ids", "seasons", "days" };

    // The game's special sprites for specificTemporarySprite (1.6.15). Mods can't add more.
    private static readonly string[] Sprites =
    {
        "abbyAtLake", "abbyGraveyard", "abbyManyBats", "abbyOneBat", "abbyOuija", "abbyOuijaCandles", "abbyvideoscreen",
        "alexDiningDog", "arcaneBook", "balloonBirds", "beachStuff", "BoatParrot", "BoatParrotLeave", "BoatParrotSquawk",
        "BoatParrotSquawkStop", "candleBoat", "candleBoatMove", "ccCelebration", "coldstarMiracle", "curtainClose",
        "curtainOpen", "dickBag", "dickGlitter", "doneWithSlideShow", "dropEgg", "EmilyBoomBox", "EmilyBoomBoxStart",
        "EmilyBoomBoxStop", "EmilyCamping", "EmilySign", "EmilySleeping", "EmilySongBackLights", "evilRabbit",
        "farmerForestVision", "farmerHoldPainting", "frogJump", "georgeLeekGift", "golemDie", "grandpaNight",
        "grandpaSpirit", "grandpaThumbsUp", "gridballGameTV", "haleyCakeWalk", "haleyRoomDark", "harveyKitchenFlame",
        "harveyKitchenSetup", "heart", "iceFishingCatch", "islandFishSplash", "jasGift", "jasGiftOpen", "jojaCeremony",
        "joshDinner", "joshDog", "joshFootball", "JoshMom", "joshSteak", "junimoCage", "junimoCageGone", "junimoCageGone2",
        "junimoShow", "junimoSpotlight", "krobusBeach", "krobusraven", "leahHoldPainting", "leahLaptop",
        "leahPaintingSetup", "leahPicnic", "leahShow", "leahStopHoldingPainting", "leahTree", "LeoLinusCooking",
        "LeoWillyFishing", "linusCampfire", "linusLights", "linusMoney", "luauShorts", "marcelloLand", "maruBeaker",
        "maruElectrocution", "maruTelescope", "maruTrapdoor", "missingJunimoStars", "moonlightJellies", "morrisFlying",
        "movieBush", "movieFrame", "movieTheater_screen", "movieTheater_setup", "pamYobaStatue", "parrotGone",
        "parrotHutSquawk", "parrotPerchHut", "parrots1", "pennyCook", "pennyFieldTrip", "pennyMess", "qiCave",
        "raccoonbutterflies", "raccoonCircle", "raccoonCircle2", "raccoondance1", "raccoondance2", "raccoonSong",
        "removeSprite", "robot", "samSkate1", "samTV", "sauceFire", "sauceGood", "sebastianFrog", "sebastianFrogHouse",
        "sebastianGarage", "sebastianRide", "secretGift", "secretGiftOpen", "shakeBush", "shakeBushStop", "shakeTent",
        "shaneCliffProps", "shaneCliffs", "shaneHospital", "shanePassedOut", "shaneThrowCan", "skateboardFly",
        "springOnion", "springOnionRemove", "staticSprite", "stopShakeTent", "sunroom", "swordswipe",
        "terraria_cat_leave", "terraria_warp_begin", "trashBearMagic", "trashBearPrelude", "trashBearTown",
        "trashBearUmbrella1", "umbrella", "waterShane", "waterShaneDone", "wed", "wedding", "willyCrabExperiment",
        "WillyWad", "witchFlyby", "WizardPromise", "wizardSewerMagic", "wizardWarp", "wizardWarp2", "woodswalker"
    };

    // Every world state the game's code and events use (1.6.15). Their notes are in i18n as worldstate.(ID).
    private static readonly string[] GameWorldStates =
    {
        "beachBridgeFixed", "forestStumpFixed", "trashBear1", "trashBear2", "trashBear3", "trashBearDone",
        "elliottGone", "golemGrave", "m_painting0", "m_painting1", "m_painting2", "saloonSportsRoom", "sebastianFrog",
        "shanePK"
    };

    // Whether this argument has a list. command: the command or trigger name, since a few labels depend on it.
    public static bool Has(string label, string command) => label switch
    {
        "actor name" or "actor name (or a frame for the farmer)" or "npc name" or "item id" or "location name"
            or "recipe key" or "quest id" or "order id" or "event id" or "event ids" or "mail id" or "facing direction"
            or "face direction" or "seasons" or "weather" or "gender" or "skill" or "layer id" or "sprite id"
            or "pet type" or "world state id" => true,
        "name" => command.Equals("Skill", StringComparison.OrdinalIgnoreCase),
        "days" => command.Contains("DayOfWeek", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    // Whether a choice is added to the box's text instead of replacing it.
    public static bool AddsTo(string label) => Several.Contains(label);

    // A list box adds each pick to what's there, so its heading says so.
    public static string Heading(string label) => I18n.Get(AddsTo(label) ? "choices.heading_add" : "choices.heading", new { what = I18n.Arg(label) });

    // cast: the actors in the event being edited.
    public static List<Choice> For(string label, string command, IEditorHost host, IEnumerable<string> cast)
    {
        switch (label)
        {
            case "actor name":
            case "actor name (or a frame for the farmer)":
                return cast.Prepend("farmer").Distinct(StringComparer.OrdinalIgnoreCase).Select(Villager).ToList();
            case "npc name":
                return Villagers();
            case "item id":
                // These two add the type themselves ((BC) and (O)), so they take the bare ID: (BC)(BC)130 is an error item.
                if (command.Equals("addBigProp", StringComparison.OrdinalIgnoreCase))
                    return Items("(BC)");
                if (command.Equals("farmerEat", StringComparison.OrdinalIgnoreCase))
                    return Items("(O)");
                return Items();
            case "location name":
                return Locations();
            case "recipe key":
                return (command.Contains("Cooking", StringComparison.OrdinalIgnoreCase)
                        ? DataLoader.CookingRecipes(Game1.content) : DataLoader.CraftingRecipes(Game1.content))
                    .Keys.OrderBy(k => k).Select(k => new Choice(k)).ToList();
            case "quest id":
                return DataLoader.Quests(Game1.content)
                    .Select(p => new Choice(p.Key, TokenParser.ParseText(p.Value.Split('/').ElementAtOrDefault(1) ?? "")))
                    .OrderBy(c => c.Note).ToList();
            case "order id":
                return DataLoader.SpecialOrders(Game1.content)
                    .Select(p => new Choice(p.Key, TokenParser.ParseText(p.Value.Name ?? ""))).OrderBy(c => c.Id).ToList();
            case "event id":
            case "event ids":
                return host.FindEvents().GroupBy(e => e.Id).Select(g => g.First())
                    .Select(e => new Choice(e.Id, $"{e.Location}  {e.Cast}  ({e.Source})")).OrderBy(c => c.Note).ToList();
            case "mail id":
                return DataLoader.Mail(Game1.content).Keys.OrderBy(k => k).Select(k => new Choice(k)).ToList();
            case "facing direction":
            case "face direction":
                return Enumerable.Range(0, 4).Select(i => new Choice(i.ToString(), I18n.Facing(i))).ToList();
            case "seasons":
                return new[] { "spring", "summer", "fall", "winter" }.Select(s => new Choice(s)).ToList();
            case "days":
                return new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }.Select(d => new Choice(d)).ToList();
            case "weather":
                return new[] { "sunny", "rainy" }.Select(w => new Choice(w)).ToList();
            case "gender":
                return new[] { "male", "female" }.Select(g => new Choice(g)).ToList();
            case "skill":
            case "name":
                return new[] { "farming", "fishing", "foraging", "mining", "combat", "luck" }.Select(s => new Choice(s)).ToList();
            case "layer id":
                return new[] { "Back", "Buildings", "Paths", "Front", "AlwaysFront" }.Select(l => new Choice(l)).ToList();
            case "sprite id":
                return Sprites.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).Select(s => new Choice(s)).ToList();
            case "pet type":
                return DataLoader.Pets(Game1.content).Keys.Select(k => new Choice(k)).ToList();
            case "world state id":
                return WorldStates(host.FindWorldStates());
            default:
                return new List<Choice>();
        }
    }

    public static List<Choice> Villagers() =>
        Distinct(Game1.characterData.Keys.Select(Villager)).OrderBy(c => c.Shown.Length > 0 ? c.Shown : c.Id, StringComparer.OrdinalIgnoreCase).ToList();

    // Choices shown by a name that others share (several locations are all called "Farm", say) also show their ID,
    // so they can be told apart without hovering.
    private static IEnumerable<Choice> Distinct(IEnumerable<Choice> choices)
    {
        List<Choice> list = choices.ToList();
        var shared = list.Where(c => c.Shown.Length > 0).GroupBy(c => c.Shown, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1 || list.Any(o => o.Shown.Length == 0 && o.Id.Equals(g.Key, StringComparison.CurrentCultureIgnoreCase)))
            .Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return list.Select(c => c.Shown.Length > 0 && shared.Contains(c.Shown)
            ? c with { Note = c.Note.Length > 0 ? $"({c.Id})  {c.Note}" : $"({c.Id})" } : c);
    }

    // Installed mods (ID, name), longest ID first, to tell which mod a villager comes from. Set when the game launches.
    public static List<(string Id, string Name)> Mods = new();

    // A villager listed by the name players know. Mods' villagers have long IDs (like ioicaleb.townlegacies.content_Rhodes),
    // so they're listed by their display name, and hovering says which mod they're from.
    // The game's hidden "???" villager has the Shadow Brute's sprite and no real name, so it's listed by that.
    private static Choice Villager(string name)
    {
        if (name == "???")
            return new Choice(name, I18n.Get("choices.written_as", new { id = name }), Shown: I18n.Get("choices.shadow_brute"));
        string shown = ShownName(name);
        string? mod = ModOf(name);
        return new Choice(name, Shown: shown == name ? "" : shown, Hover: mod != null ? I18n.Get("choices.from_mod", new { mod }) : "");
    }

    // The name of the mod an ID comes from (IDs like ioicaleb.townlegacies.content_Rhodes start with the mod's), or null.
    private static string? ModOf(string id) => Mods.FirstOrDefault(m => id.StartsWith(m.Id + "_", StringComparison.OrdinalIgnoreCase)
        || id.StartsWith(m.Id + ".", StringComparison.OrdinalIgnoreCase)).Name;

    // A villager's display name, for showing a cast. The ID if it has none.
    public static string ShownName(string name) =>
        name == "???" ? I18n.Get("choices.shadow_brute")
        : Game1.characterData.TryGetValue(name, out var data) && data.DisplayName != null ? TokenParser.ParseText(data.DisplayName) : name;

    // Every item in the game by its qualified ID, like (O)128, with its name to search by. With onlyType, just that
    // type's items, by their bare ID (128).
    private static List<Choice> Items(string? onlyType = null)
    {
        var items = new List<Choice>();
        foreach (var type in ItemRegistry.ItemTypes)
        {
            if (onlyType != null && type.Identifier != onlyType)
                continue;
            foreach (string id in type.GetAllIds())
            {
                string qualified = type.Identifier + id;
                var data = ItemRegistry.GetData(qualified);
                if (data != null)
                    items.Add(new Choice(onlyType != null ? id : qualified, data.DisplayName));
            }
        }
        return items.OrderBy(c => c.Note, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static List<Choice> Locations()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameLocation location in Game1.locations)
            names.Add(location.Name);
        var data = DataLoader.Locations(Game1.content);
        foreach (string name in data.Keys)
            names.Add(name);
        // Listed by the name players see, like Caroline's Cottage. Hovering shows the ID the event uses, and the mod.
        return Distinct(names.Select(name =>
        {
            string shown = data.TryGetValue(name, out var location) && !string.IsNullOrWhiteSpace(location.DisplayName)
                ? TokenParser.ParseText(location.DisplayName) : "";
            string? mod = ModOf(name);
            string hover = mod != null ? I18n.Get("choices.location_from_mod", new { id = name, mod }) : I18n.Get("choices.location_id", new { id = name });
            return new Choice(name, Shown: shown == name ? "" : shown, Hover: hover);
        })).OrderBy(c => c.Shown.Length > 0 ? c.Shown : c.Id, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // The game's own, with what each does, then any that mods' events use.
    private static List<Choice> WorldStates(IReadOnlyDictionary<string, string> found)
    {
        string On(string id) => Context.IsWorldReady && NetWorldState.checkAnywhereForWorldStateID(id) ? I18n.Get("worldstates.on") : "";
        var states = GameWorldStates.Select(id => new Choice(id, I18n.Get("worldstate." + id), On(id))).ToList();
        foreach ((string id, string usedIn) in found.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (!GameWorldStates.Contains(id, StringComparer.OrdinalIgnoreCase))
                states.Add(new Choice(id, I18n.Get("worldstates.from_event", new { @event = usedIn }), On(id)));
        }
        return states;
    }
}
