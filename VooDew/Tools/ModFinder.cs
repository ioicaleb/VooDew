using System.Text.RegularExpressions;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Characters;
using StardewValley.GameData.Locations;
using VooDew.Core;

namespace VooDew.Tools;

// Finds the mods an event needs: the ones that add its commands, villagers, locations, music, sounds, and items. The game doesn't
// record who added what, so IDs that start with a mod's own ID are matched to it, and for other names the installed
// content packs are searched for the one that defines them.
internal sealed class ModFinder
{
    // Mods: The mods it needs, with one of the things each is needed for.
    // Unknown: Added by some mod, but which one couldn't be worked out.
    public sealed record Result(IReadOnlyDictionary<string, string> Mods, IReadOnlyList<string> Unknown);

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private readonly ModCommands Commands;

    public ModFinder(IModHelper helper, IMonitor monitor, ModCommands commands)
    {
        Helper = helper;
        Monitor = monitor;
        Commands = commands;
    }

    public Result Find(EventScript script, string? ownId)
    {
        var mods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var modIds = Helper.ModRegistry.GetAll().Select(m => m.Manifest.UniqueID).OrderByDescending(id => id.Length).ToList();

        // Read straight from the game's files, without any mod's changes.
        HashSet<string> gameCharacters, gameLocations;
        using (var files = new LocalizedContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory))
        {
            gameCharacters = files.Load<Dictionary<string, CharacterData>>("Data/Characters").Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            gameLocations = files.Load<Dictionary<string, LocationData>>("Data/Locations").Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        var modCharacters = Game1.characterData.Keys.Where(k => !gameCharacters.Contains(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modLocations = DataLoader.Locations(Game1.content).Keys.Where(k => !gameLocations.Contains(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Commands other mods add, like Farmer Yoga's changeFarmerSprite. Without the mod, the game skips them.
        foreach (ScriptCommand command in script.Commands)
        {
            if (Commands.Find(command.Name) is { } added && !added.ModId.Equals(ownId, StringComparison.OrdinalIgnoreCase))
                mods.TryAdd(added.ModId, command.Name);
        }

        IEnumerable<string> words = script.Commands.SelectMany(c => c.Tokens)
            .Concat(script.Conditions.Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            .Append(script.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (string word in words)
        {
            string? owner = modIds.FirstOrDefault(id => StartsWithId(word, id));
            if (owner == null && modCharacters.Contains(word))
                owner = Definer(word, "Data/Characters", "DisplayName");
            else if (owner == null && modLocations.Contains(word))
                owner = Definer(word, "Data/Locations", "CreateOnLoad");
            else if (owner == null)
                continue;

            if (owner == null)
                unknown.Add(word);
            else if (!owner.Equals(ownId, StringComparison.OrdinalIgnoreCase) && !mods.ContainsKey(owner))
                mods[owner] = word;
        }
        return new Result(mods, unknown);
    }

    // Whether something's ID starts with a mod's, like "Author.Mod_Thing". Items have "(O)" or similar before it.
    private static bool StartsWithId(string word, string modId)
    {
        int start = word.StartsWith('(') ? word.IndexOf(')') + 1 : 0;
        return word.Length > start + modId.Length
            && string.Compare(word, start, modId, 0, modId.Length, StringComparison.OrdinalIgnoreCase) == 0
            && word[start + modId.Length] is '_' or '.' or '/' or '\\';
    }

    // The one content pack that adds this entry to a data asset, or null if it can't be worked out. Packs that
    // only change an entry don't have the field that every full definition has.
    private string? Definer(string key, string asset, string definingField)
    {
        var entry = new Regex($"\"{Regex.Escape(key)}\"\\s*:\\s*\\{{[^\"]*(?:\"[^\"]*\"[^\"]*){{0,60}}?\"{definingField}\"", RegexOptions.IgnoreCase);
        var target = new Regex(asset.Replace("/", @"[/\\]{1,2}"), RegexOptions.IgnoreCase);
        var found = PackFiles()
            .Where(f => target.IsMatch(f.Text) && entry.IsMatch(f.Text))
            .Select(f => f.ModId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return found.Count == 1 ? found[0] : null;
    }

    // Every JSON file in the installed Content Patcher packs.
    private IEnumerable<(string ModId, string Text)> PackFiles()
    {
        foreach (IModInfo mod in Helper.ModRegistry.GetAll())
        {
            if (mod.Manifest.ContentPackFor?.UniqueID.Equals(ContentPatcherExporter.ContentPatcherId, StringComparison.OrdinalIgnoreCase) != true)
                continue;
            // SMAPI knows each mod's folder, but doesn't offer it to other mods.
            if (mod.GetType().GetProperty("DirectoryPath")?.GetValue(mod) is not string folder || !Directory.Exists(folder))
                continue;
            foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Monitor.Log($"Couldn't read {file}: {ex.Message}", LogLevel.Trace);
                    continue;
                }
                yield return (mod.Manifest.UniqueID, text);
            }
        }
    }
}
