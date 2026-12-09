using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flipbook;

namespace VooDew.Core;

// Where an export went, and the notes about it (missing triggers, mods it needs, and so on).
public sealed record ExportResult(string Folder, List<string> Notes);

// Writes an event as a Content Patcher pack: content.json and manifest.json.
public static class ContentPatcherExporter
{
    public const string Format = "2.0.0";
    public const string ContentPatcherId = "Pathoschild.ContentPatcher";
    public const string FlipbookId = "ioicaleb.flipbook";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // Keeps quotes and apostrophes in dialogue readable in the exported file.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // The animation names an event plays, in order of first use.
    public static List<string> AnimationsUsed(EventScript script) => script.Commands
        .Where(c => c.Name.Equals("playAnimation", StringComparison.OrdinalIgnoreCase) && c.Tokens.Count > 2)
        .Select(c => c.Tokens[2])
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    // script: The event.
    // animations: Animations to define in the pack, by short name.
    // leaveOut: Branches to leave out (location and key), since they match the game's.
    public static string ToJson(EventScript script, IReadOnlyDictionary<string, AnimationData>? animations = null, ICollection<(string Location, string Key)>? leaveOut = null)
    {
        // The slash stays even without triggers: the game never starts an event whose key has none.
        string key = $"{script.Id}/{script.Conditions}".TrimEnd();
        // The event, then each branch as its own entry, in the location the scene is in when it's reached.
        var byLocation = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase) { [script.Location] = new() };
        foreach (EventScript.Section section in script.Sections())
        {
            string location = section.Key == null ? script.Location : script.LocationAt(section.Start);
            if (section.Key != null && (section.Key.Length == 0 || leaveOut?.Contains((location, section.Key)) == true))
                continue;
            int start = section.Key == null ? 0 : section.Start;
            IEnumerable<ScriptCommand> commands = script.Commands.Skip(start).Take(section.End - start);
            if (!byLocation.TryGetValue(location, out Dictionary<string, string>? entries))
                byLocation[location] = entries = new();
            entries[section.Key ?? key] = string.Join("/", commands.Select(c => WithFullAnimationId(c, animations)));
        }
        var changes = new List<object>();
        foreach ((string location, Dictionary<string, string> entries) in byLocation)
        {
            if (entries.Count > 0)
                changes.Add(new { Action = "EditData", Target = $"Data/Events/{location}", Entries = entries });
        }
        if (animations?.Count > 0)
        {
            changes.Add(new
            {
                Action = "EditData",
                Target = AnimationPlayer.AssetName,
                Entries = animations.ToDictionary(p => "{{ModId}}_" + p.Key, p => p.Value)
            });
        }
        return JsonSerializer.Serialize(new { Format, Changes = changes }, Options);
    }

    // Uses the full ID for an animation this pack defines. Its short name could match another mod's animation too.
    private static string WithFullAnimationId(ScriptCommand command, IReadOnlyDictionary<string, AnimationData>? animations)
    {
        if (animations == null || command.Tokens.Count < 3 || !command.Name.Equals("playAnimation", StringComparison.OrdinalIgnoreCase))
            return command.Raw;
        string? name = animations.Keys.FirstOrDefault(k => command.Tokens[2].Equals(k, StringComparison.OrdinalIgnoreCase)
            || (command.Tokens[2].StartsWith(AnimationParser.DraftPrefix, StringComparison.Ordinal)
                && command.Tokens[2].Equals(AnimationParser.DraftPrefix + k, StringComparison.OrdinalIgnoreCase)));
        if (name == null)
            return command.Raw;
        return string.Join(" ", command.Tokens.Select((t, i) => i == 2 ? "{{ModId}}_" + name : t.Any(char.IsWhiteSpace) ? $"\"{t}\"" : t));
    }

    // The pack's UniqueID from an existing manifest, if there is one.
    public static string? ReadUniqueId(string? manifestJson)
    {
        try
        {
            return manifestJson == null ? null : JsonNode.Parse(manifestJson)?["UniqueID"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // Writes the manifest. An existing one keeps everything the creator filled in; only the dependencies VooDew manages
    // change: Flipbook is added when the event plays animations and removed when it no longer does, and mods the
    // event needs are added.
    // existing: The current manifest.json, or null to start a new one.
    // name: The draft's name.
    // usesFlipbook: Whether the event uses playAnimation.
    // otherMods: Other mods the event needs, for its villagers, locations, animations, and so on.
    public static string ToManifest(string? existing, string name, bool usesFlipbook, IEnumerable<string> otherMods)
    {
        JsonObject manifest;
        try
        {
            manifest = existing == null ? NewManifest(name) : JsonNode.Parse(existing) as JsonObject ?? NewManifest(name);
        }
        catch (JsonException)
        {
            manifest = NewManifest(name);
        }

        JsonArray dependencies = manifest["Dependencies"] as JsonArray ?? new JsonArray();
        manifest["Dependencies"] = dependencies;
        bool Has(string id) => dependencies.Any(d => string.Equals(d?["UniqueID"]?.GetValue<string>(), id, StringComparison.OrdinalIgnoreCase));

        if (!usesFlipbook)
        {
            foreach (JsonNode? d in dependencies.Where(d => string.Equals(d?["UniqueID"]?.GetValue<string>(), FlipbookId, StringComparison.OrdinalIgnoreCase)).ToList())
                dependencies.Remove(d);
        }
        foreach (string id in (usesFlipbook ? otherMods.Prepend(FlipbookId) : otherMods).Where(id => !Has(id)))
            dependencies.Add(new JsonObject { ["UniqueID"] = id });
        if (dependencies.Count == 0)
            manifest.Remove("Dependencies");

        return manifest.ToJsonString(Options);
    }

    private static JsonObject NewManifest(string name)
    {
        string id = new string(name.Where(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-').ToArray());
        return new JsonObject
        {
            ["Name"] = name,
            ["Author"] = "YourName",
            ["Version"] = "1.0.0",
            ["Description"] = "An event made with VooDew.",
            ["UniqueID"] = $"YourName.{(id.Length > 0 ? id : "MyEvent")}",
            ["UpdateKeys"] = new JsonArray(),
            ["ContentPackFor"] = new JsonObject { ["UniqueID"] = ContentPatcherId }
        };
    }
}
