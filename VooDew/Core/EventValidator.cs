using System.Globalization;

namespace VooDew.Core;

public enum IssueSeverity { Warning, Error }

// A problem found by the checks. Command is the command's index, or -1 when it isn't about one command.
public sealed record ValidationIssue(IssueSeverity Severity, string Where, string Message, int Command = -1)
{
    // A line that fixes it when added just before the command, like doAction for a closed door. Null if there's none.
    public string? Fix { get; init; }

    public static ValidationIssue At(ScriptCommand command, IssueSeverity severity, string message) =>
        new(severity, WhereIs(command), message, command.Index);

    public static string WhereIs(ScriptCommand command) => command.Line == null
        ? I18n.Get("where.command", new { index = command.Index })
        : I18n.Get("where.command_line", new { index = command.Index, line = command.Line });
}

// What the validator needs to ask the running game.
public interface IGameInfo
{
    bool IsCommand(string name);
    bool IsNpc(string name);

    // Whether an event can play in this location. True when that can't be known yet (no game loaded).
    bool IsLocation(string name) => true;

    // Reads a location's tiles, or null when the location isn't loaded.
    Func<int, int, TileState>? TilesFor(string location);

    // Why playAnimation can't find this animation, or null if it can.
    string? AnimationError(string name) => null;

    // Why playEmote can't play this emote, or null if it can.
    string? EmoteError(string name) => null;

    // Whether a location's events have this entry, for switchEvent and fork. True when that can't be known yet.
    bool HasEvent(string location, string key) => true;
}

// Finds problems in an event script without running it.
public sealed class EventValidator
{
    // A portrait code: $h, $s, $u, $l, $a, or a number. The game matches these case-sensitively.
    public static readonly System.Text.RegularExpressions.Regex FaceCode = new(@"\$([hsula]|\d+)");
    private static readonly string[] ActorAddingCommands = { "addTemporaryActor", "loadActors" };
    private readonly Catalog Catalog;
    private readonly IGameInfo Game;

    public EventValidator(Catalog catalog, IGameInfo game)
    {
        Catalog = catalog;
        Game = game;
    }

    public List<ValidationIssue> Validate(EventScript script)
    {
        var issues = new List<ValidationIssue>();
        foreach (string error in script.FormatErrors)
            issues.Add(new(IssueSeverity.Error, I18n.Get("where.draft"), error));

        if (!Game.IsLocation(script.Location))
            issues.Add(new(IssueSeverity.Error, I18n.Get("where.draft"), I18n.Get("check.unknown_location", new { name = script.Location })));

        CheckConditions(script, issues);
        foreach (ScriptCommand command in script.Commands.Where(c => c.HasUnbalancedQuote))
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.unclosed_quote")));

        if (script.IsFragment)
        {
            foreach (ScriptCommand command in script.Commands)
                CheckCommand(command, new HashSet<string>(), addsActors: true, issues);
            return issues;
        }

        if (script.Commands.Count < EventScript.HeaderLength)
        {
            issues.Add(new(IssueSeverity.Error, I18n.Get("where.header"), I18n.Get("check.short_header")));
            return issues;
        }

        HashSet<string> actors = CheckHeader(script, issues);
        bool addsActors = script.Commands.Any(c => ActorAddingCommands.Any(a => a.Equals(c.Name, StringComparison.OrdinalIgnoreCase)));
        List<EventScript.Section> sections = script.Sections();
        var branches = new HashSet<string>();
        foreach (ScriptCommand command in script.Commands.Skip(EventScript.HeaderLength))
        {
            if (EventScript.IsBranch(command))
            {
                if (command.Tokens.Count != 2)
                    issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.branch_name")));
                else if (!branches.Add(command.Tokens[1]))
                    issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.branch_twice", new { key = command.Tokens[1] })));
                continue;
            }
            CheckCommand(command, actors, addsActors, issues);
        }
        // switchEvent and fork restart the event at the branch's first command, and the game only moves on after a
        // dialogue box closes when the event isn't on its first command. A branch that opens with one shows it forever.
        // A fork with only a key is safe: it goes only after a fork question's first answer, which lets the box move on.
        var restarted = new HashSet<string>(script.Commands.Skip(EventScript.HeaderLength)
            .Where(c => !(c.Name.Equals("fork", StringComparison.OrdinalIgnoreCase) && c.Tokens.Count == 2))
            .SelectMany(EventScript.Targets), StringComparer.OrdinalIgnoreCase);
        foreach (EventScript.Section section in sections.Where(s => s.Key != null && s.Start < s.End && restarted.Contains(s.Key)))
        {
            ScriptCommand first = script.Commands[section.Start];
            if (BoxCommands.Any(c => c.Equals(first.Name, StringComparison.OrdinalIgnoreCase)))
                issues.Add(ValidationIssue.At(first, IssueSeverity.Error, I18n.Get("check.branch_starts_with_box", new { command = first.Name })));
        }

        // Where switchEvent and fork go: a branch in the draft, or an entry the location already has. An export only
        // adds the draft's branches, so an event moved to a new location needs its branches with it.
        foreach (ScriptCommand command in script.Commands.Skip(EventScript.HeaderLength))
        {
            foreach (string key in EventScript.Targets(command))
            {
                if (branches.Contains(key))
                    continue;
                string location = script.LocationAt(command.Index);
                if (!Game.HasEvent(location, key))
                    issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.no_branch", new { key, location })));
            }
        }

        // Each part is checked from where the game would reach it, with everyone where the event left them there.
        // Problems in the commands on the way are reported with their own part.
        foreach (EventScript.Section section in sections)
        {
            EventScript view = sections.Count == 1 ? script : script.ViewOf(section);
            var found = new List<ValidationIssue>();
            if (Game.TilesFor(script.Location) is { } tileAt)
                PathChecker.Check(view, tileAt, Game.TilesFor, found);
            SceneChecker.Check(view, Game.TilesFor, found);
            issues.AddRange(found.Where(i => i.Command < 0 || (section.Key == null && i.Command < EventScript.HeaderLength)
                || (i.Command >= section.Start && i.Command < section.End)));

            ScriptCommand? lastCommand = section.End > section.Start ? script.Commands[section.End - 1] : null;
            string last = lastCommand?.Name ?? "";
            if (!(last.Equals("end", StringComparison.OrdinalIgnoreCase) || last.Equals("switchEvent", StringComparison.OrdinalIgnoreCase)))
                issues.Add(ValidationIssue.At(lastCommand ?? section.Marker ?? script.Commands[EventScript.HeaderLength - 1], IssueSeverity.Warning, I18n.Get("check.no_end")));
        }
        return issues;
    }

    private void CheckConditions(EventScript script, List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(script.Conditions))
            return;
        foreach (string condition in script.Conditions.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string name = condition.Split(' ', 2)[0].TrimStart('!');
            if (!Catalog.IsPrecondition(name))
                issues.Add(new(IssueSeverity.Error, I18n.Get("where.conditions"), I18n.Get("check.unknown_trigger", new { name })));
        }
    }

    private HashSet<string> CheckHeader(EventScript script, List<ValidationIssue> issues)
    {
        ScriptCommand viewport = script.Commands[1];
        List<string> position = viewport.Tokens.ToList();
        if (position.Count < 2 || !int.TryParse(position[0], out _) || !int.TryParse(position[1], out _))
        {
            if (!position.FirstOrDefault("").Equals("follow", StringComparison.OrdinalIgnoreCase))
                issues.Add(ValidationIssue.At(viewport, IssueSeverity.Warning, I18n.Get("check.viewport")));
        }

        var actors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScriptCommand setup = script.Commands[2];
        if (setup.Tokens.Count == 0 || setup.Tokens.Count % 4 != 0)
        {
            issues.Add(ValidationIssue.At(setup, IssueSeverity.Error, I18n.Get("check.actor_groups")));
            return actors;
        }
        for (int i = 0; i < setup.Tokens.Count; i += 4)
        {
            string name = setup.Tokens[i];
            actors.Add(name);
            if (!int.TryParse(setup.Tokens[i + 1], out _) || !int.TryParse(setup.Tokens[i + 2], out _) || !IsDirection(setup.Tokens[i + 3]))
                issues.Add(ValidationIssue.At(setup, IssueSeverity.Error, I18n.Get("check.actor_numbers", new { name })));
            if (!IsFarmer(name) && !Game.IsNpc(name))
                issues.Add(ValidationIssue.At(setup, IssueSeverity.Warning, I18n.Get("check.unknown_npc", new { name })));
        }
        return actors;
    }

    // Commands that wait for a dialogue box to close.
    private static readonly string[] BoxCommands = { "speak", "message", "splitSpeak" };

    private void CheckCommand(ScriptCommand command, HashSet<string> actors, bool addsActors, List<ValidationIssue> issues)
    {
        if (command.Name.Length == 0)
        {
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.empty")));
            return;
        }
        if (!Game.IsCommand(command.Name))
        {
            string? suggestion = Catalog.Suggest(command.Name);
            string message = suggestion == null
                ? I18n.Get("check.unknown_command", new { name = command.Name })
                : I18n.Get("check.did_you_mean", new { name = command.Name, suggestion });
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, message));
            return;
        }

        if (command.Name.Equals("playAnimation", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 2
            && Game.AnimationError(command.Tokens[2]) is { } animationError)
        {
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.animation", new { error = animationError })));
        }

        if (command.Name.Equals("playEmote", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 2
            && Game.EmoteError(command.Tokens[2]) is { } emoteError)
        {
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.emote", new { error = emoteError })));
        }

        // Choice boxes don't replace @ with the player's name; their font draws it as an arrow. What each answer does comes
        // after (break), and @ works in the dialogue there.
        if (command.Name.Equals("quickQuestion", StringComparison.OrdinalIgnoreCase) || command.Name.Equals("question", StringComparison.OrdinalIgnoreCase))
        {
            if (command.Raw.Split("(break)")[0].Contains('@'))
                issues.Add(ValidationIssue.At(command, IssueSeverity.Warning, I18n.Get("check.at_in_question")));
        }

        // The game shows one face per dialogue box: the first code it finds. Any other code in the box shows as text.
        if (command.Name.Equals("speak", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 2
            && command.Tokens[2].Split('#').Any(box => FaceCode.Matches(box).Count > 1))
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.two_faces")));

        // advancedMove reads its steps two numbers at a time; a number left over is an error in the game.
        if (command.Name.Equals("advancedMove", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 3 && (command.Tokens.Count - 3) % 2 != 0)
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.advanced_move_pairs")));

        // addBigProp and farmerEat add the item type themselves, so a qualified ID doubles it.
        if ((command.Name.Equals("addBigProp", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 3 && command.Tokens[3].StartsWith('('))
            || (command.Name.Equals("farmerEat", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 1 && command.Tokens[1].StartsWith('(')))
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.bare_item_id", new { command = command.Name })));

        // A location that doesn't exist breaks the event.
        if (command.Name.Equals("changeLocation", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 1 && !Game.IsLocation(command.Tokens[1]))
            issues.Add(ValidationIssue.At(command, IssueSeverity.Error, I18n.Get("check.unknown_location", new { name = command.Tokens[1] })));

        CommandInfo? info = Catalog.FindCommand(command.Name);
        if (info?.Args == null)
            return;
        List<string> args = command.Args.ToList();
        List<string>? types = ExpectedTypes(info, args.Count);
        if (types == null)
        {
            issues.Add(ValidationIssue.At(command, IssueSeverity.Warning, I18n.Get("check.arg_count", new { command = info.Name, usage = Usage(info), count = args.Count })));
            return;
        }
        for (int i = 0; i < types.Count; i++)
            CheckArgument(command, types[i], args[i], actors, addsActors, issues);
    }

    private void CheckArgument(ScriptCommand command, string type, string value, HashSet<string> actors, bool addsActors, List<ValidationIssue> issues)
    {
        bool valid = type switch
        {
            "int" => int.TryParse(value, out _),
            "float" => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
            "direction" => IsDirection(value),
            "bool" => bool.TryParse(value, out _),
            _ => true
        };
        if (!valid)
            issues.Add(ValidationIssue.At(command, IssueSeverity.Warning, I18n.Get("check.wrong_type", new { value, type = I18n.Get("type." + type) })));
        if (type == "actor" && !addsActors && !IsFarmer(value) && !actors.Contains(value))
            issues.Add(ValidationIssue.At(command, IssueSeverity.Warning, I18n.Get("check.not_in_event", new { name = value })));
    }

    private static List<string>? ExpectedTypes(CommandInfo info, int count)
    {
        List<string> required = info.Args!;
        if (info.Repeat)
        {
            int optional = count % required.Count;
            if (count == 0 || optional > info.Optional.Count)
                return null;
            var types = new List<string>();
            for (int i = 0; i < count / required.Count; i++)
                types.AddRange(required);
            types.AddRange(info.Optional.Take(optional));
            return types;
        }
        // The game ignores extra arguments, so only missing ones are a problem.
        if (count < required.Count)
            return null;
        return required.Concat(info.Optional).Take(count).ToList();
    }

    private static string Usage(CommandInfo info)
    {
        string usage = string.Join(" ", info.Args!.Select(a => $"<{a}>"));
        if (info.Repeat)
            usage += " " + I18n.Get("check.repeatable");
        if (info.Optional.Count > 0)
            usage += " " + string.Join(" ", info.Optional.Select(a => $"[{a}]"));
        if (info.Rest)
            usage += " ...";
        return usage;
    }

    // Matches the game's direction parsing: 0-3 or up, right, down, left.
    private static bool IsDirection(string value) =>
        (int.TryParse(value, out int direction) && direction is >= 0 and <= 3)
        || new[] { "up", "right", "down", "left" }.Contains(value, StringComparer.OrdinalIgnoreCase);

    internal static bool IsFarmer(string name) =>
        name.StartsWith("farmer", StringComparison.OrdinalIgnoreCase) || name.Equals("otherFarmers", StringComparison.OrdinalIgnoreCase);
}
