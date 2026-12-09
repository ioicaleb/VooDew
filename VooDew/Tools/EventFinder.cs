using System.Text.RegularExpressions;
using StardewModdingAPI;
using StardewValley;
using VooDew.Core;

namespace VooDew.Tools;

// An event the game knows about, for the event browser.
// Key is the whole entry key, ID and triggers, since a mod can give several versions of an event the same ID.
internal sealed record FoundEvent(string Location, string Id, string Key, string Source, string Cast)
{
    // The whole key, so importing picks this version and not the first one with the same ID.
    public string Target => $"{Location}/{Key}";

    public string Triggers => Key.Contains('/') ? Key[(Key.IndexOf('/') + 1)..] : "";

    // Which version this is, when there's more than one with its ID: "2 of 4".
    public string Version { get; init; } = "";
}

// Lists every event in the game, by location, and works out which mod added each one.
// The game doesn't record who added an event, so this compares against the unmodded game files, then looks for the
// event's ID in each mod's files.
internal sealed class EventFinder
{
    // JSON property names: event keys in Content Patcher's EditData entries look like "8185290/f Sophia 50".
    private static readonly Regex PropertyName = new("\"([^\"\\r\\n]{1,300})\"\\s*:", RegexOptions.Compiled);
    // Where a patch goes. Content Patcher allows several targets separated by commas.
    private static readonly Regex Target = new("\"Target\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private List<FoundEvent>? Found;

    // World states that events set, remove or check, like saloonSportsRoom: each ID and the first event that uses it.
    // An ID ends at a space, slash, backslash, or "(": a quickQuestion's answers run together with (break), like
    // Forest 3091462's "addWorldState m_painting0(break)speak".
    private static readonly Regex WorldStateCommand = new(@"(?:^|/|\\)\s*(?:add|remove)WorldState\s+([^\s/\\(]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex WorldStateTrigger = new(@"/\s*!?(?:\*|WorldState)\s+([^\s/]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private Dictionary<string, string> FoundWorldStates = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> WorldStates
    {
        get
        {
            All();
            return FoundWorldStates;
        }
    }

    public EventFinder(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
    }

    // Built the first time it's asked for, since reading every mod's files takes a moment.
    public List<FoundEvent> All() => Found ??= Build();

    // Mods can add events as the game goes on, so the list is rebuilt for a new save.
    public void Forget()
    {
        Found = null;
        FoundWorldStates = new(StringComparer.OrdinalIgnoreCase);
    }

    private List<FoundEvent> Build()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        List<ModFiles> mods = ReadMods();
        var found = new List<FoundEvent>();
        using var vanillaContent = new Microsoft.Xna.Framework.Content.ContentManager(Game1.game1.Content.ServiceProvider, Game1.game1.Content.RootDirectory);
        foreach (string location in LocationNames())
        {
            Dictionary<string, string> events;
            try
            {
                events = Helper.GameContent.Load<Dictionary<string, string>>($"Data/Events/{location}");
            }
            catch (Exception)
            {
                continue; // no events here
            }
            HashSet<string> vanilla = VanillaKeys(vanillaContent, location);
            foreach ((string key, string script) in events)
            {
                foreach (Match match in WorldStateCommand.Matches(script).Concat(WorldStateTrigger.Matches("/" + key)))
                    FoundWorldStates.TryAdd(match.Groups[1].Value, $"{location}/{key.Split('/')[0]}");
                EventScript parsed;
                try
                {
                    parsed = EventScript.FromCommands(location, key, Event.ParseCommands(script, Game1.player));
                }
                catch (Exception)
                {
                    continue;
                }
                // Question branches and other pieces an event jumps to aren't events of their own.
                if (parsed.IsFragment)
                    continue;
                string source = vanilla.Contains(key) ? I18n.Get("browse.vanilla") : SourceOf(parsed.Id, location, mods);
                found.Add(new FoundEvent(location, parsed.Id, key, source, CastOf(parsed)));
            }
        }
        // Numbers the versions of an event that share an ID.
        foreach (var same in found.GroupBy(e => (e.Location, e.Id)).Where(g => g.Count() > 1).ToList())
        {
            List<FoundEvent> versions = same.ToList();
            for (int i = 0; i < versions.Count; i++)
                found[found.IndexOf(versions[i])] = versions[i] with { Version = I18n.Get("browse.version", new { number = i + 1, count = versions.Count }) };
        }
        Monitor.Log($"Found {found.Count} events in {watch.ElapsedMilliseconds} ms.", LogLevel.Trace);
        return found;
    }

    // Every location that might have events: the ones in the world, and the ones locations data knows about.
    private static IEnumerable<string> LocationNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameLocation location in Game1.locations)
        {
            names.Add(location.Name);
            foreach (var building in location.buildings)
            {
                if (building.GetIndoorsName() is { Length: > 0 } indoors)
                    names.Add(indoors);
            }
        }
        foreach (string name in DataLoader.Locations(Game1.content).Keys)
            names.Add(name);
        return names;
    }

    // The event keys in the game's own files, read without any mod's changes.
    private HashSet<string> VanillaKeys(Microsoft.Xna.Framework.Content.ContentManager content, string location)
    {
        try
        {
            return content.Load<Dictionary<string, string>>(Path.Combine("Data", "Events", location)).Keys.ToHashSet();
        }
        catch (Exception)
        {
            return new HashSet<string>();
        }
    }

    // The farmer's name for the cast is left out, since everyone's in their own events.
    private static string CastOf(EventScript script)
    {
        if (script.Commands.Count < 3)
            return "";
        IReadOnlyList<string> t = script.Commands[2].Tokens;
        var names = new List<string>();
        for (int i = 0; i + 3 < t.Count; i += 4)
        {
            if (!t[i].Equals("farmer", StringComparison.OrdinalIgnoreCase))
                names.Add(t[i]);
        }
        return string.Join(", ", names);
    }

    private static string SourceOf(string id, string location, List<ModFiles> mods)
    {
        // Mods often put their own ID in their event IDs.
        foreach (ModFiles mod in mods)
        {
            if (id.Contains(mod.Id, StringComparison.OrdinalIgnoreCase))
                return mod.Name;
        }
        List<ModFiles> withId = mods.Where(m => m.Keys.Contains(id)).ToList();
        // When several mods use the same ID, the one that edits this location's events added it.
        ModFiles? match = withId.Count == 1 ? withId[0]
            : withId.FirstOrDefault(m => m.EventLocations.Contains(location))
            ?? (withId.Count == 0 ? SingleEditor(location, mods) : withId[0]);
        return match?.Name ?? I18n.Get("browse.unknown_mod");
    }

    // If only one mod edits a location's events, any event there that isn't the game's is probably theirs.
    private static ModFiles? SingleEditor(string location, List<ModFiles> mods)
    {
        List<ModFiles> editors = mods.Where(m => m.EventLocations.Contains(location)).ToList();
        return editors.Count == 1 ? editors[0] : null;
    }

    // Big mods split into parts name them like "Ridgeside Village (Content Patcher component)" or "[CP] Sunberry
    // Village". The part only matters to the mod's author, so the list shows "Ridgeside Village".
    private static readonly Regex PartTag = new(@"^\s*\[(CP|CC|FTM|JA|MFM|AT|BFAV|DGA|STF|SC|CS)\]\s*|\s*\((Content Patcher|CP|SMAPI|C#|Custom Companions|Farm Type Manager|FTM|Json Assets)?[^()]*\b(component|pack|part)\)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string ShortName(string name)
    {
        string shorter = PartTag.Replace(name, "").Trim();
        return shorter.Length > 0 ? shorter : name;
    }

    private sealed record ModFiles(string Id, string Name, HashSet<string> Keys, HashSet<string> EventLocations);

    private List<ModFiles> ReadMods()
    {
        var mods = new List<ModFiles>();
        foreach (IModInfo info in Helper.ModRegistry.GetAll())
        {
            // SMAPI knows where each mod is, but doesn't make it public.
            if (info.GetType().GetProperty("DirectoryPath")?.GetValue(info) is not string folder || !Directory.Exists(folder))
                continue;
            if (info.Manifest.UniqueID == Helper.ModRegistry.ModID)
                continue;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
                {
                    if (new FileInfo(file).Length > 20_000_000)
                        continue;
                    string text = File.ReadAllText(file);
                    foreach (Match match in PropertyName.Matches(text))
                    {
                        string name = match.Groups[1].Value;
                        int slash = name.IndexOf('/');
                        keys.Add(slash < 0 ? name : name[..slash]);
                    }
                    foreach (Match match in Target.Matches(text))
                    {
                        foreach (string target in match.Groups[1].Value.Split(','))
                        {
                            string t = target.Trim().Replace('\\', '/');
                            if (t.StartsWith("Data/Events/", StringComparison.OrdinalIgnoreCase))
                                locations.Add(t["Data/Events/".Length..]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Monitor.Log($"Couldn't read {info.Manifest.Name}'s files for the event browser: {ex.Message}", LogLevel.Trace);
            }
            if (keys.Count > 0 || locations.Count > 0)
                mods.Add(new ModFiles(info.Manifest.UniqueID, ShortName(info.Manifest.Name), keys, locations));
        }
        return mods;
    }
}
