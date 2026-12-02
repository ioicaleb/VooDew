namespace VooDew.Core;

// Event commands and preconditions, loaded from assets/catalog.json.
public sealed class Catalog
{
    public string GameVersion { get; set; } = "";
    public List<CommandInfo> Commands { get; set; } = new();
    public List<PreconditionInfo> Preconditions { get; set; } = new();

    public CommandInfo? FindCommand(string name) =>
        Commands.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || c.Aliases.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)));

    // Short aliases are case-sensitive: "f" and "F" are different preconditions.
    public bool IsPrecondition(string name) =>
        Preconditions.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || p.Aliases.Contains(name));

    public PreconditionInfo? FindPrecondition(string name) =>
        Preconditions.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || p.Aliases.Contains(name));

    // The closest known command, for "did you mean" messages.
    public string? Suggest(string name)
    {
        string? best = null;
        int bestDistance = 4;
        foreach (CommandInfo command in Commands)
        {
            int distance = Distance(name.ToLowerInvariant(), command.Name.ToLowerInvariant());
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = command.Name;
            }
        }
        return best;
    }

    private static int Distance(string a, string b)
    {
        int[] previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int[] current = new int[b.Length + 1];
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            previous = current;
        }
        return previous[b.Length];
    }
}

public sealed class CommandInfo
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";

    // What the command does, in the player's language (from i18n/*/catalog.json).
    public string Description => I18n.Get("command." + Name);
    public List<string> Aliases { get; set; } = new();

    // English labels for each argument. They're translation keys too: see I18n.Arg.
    public List<string> ArgNames { get; set; } = new();

    // Required argument types: actor, int, float, direction, bool, or text. Null means unchecked.
    public List<string>? Args { get; set; }
    public List<string> Optional { get; set; } = new();

    // Whether any number of extra arguments can follow.
    public bool Rest { get; set; }

    // Whether the required arguments can repeat, as in a multi-actor move.
    public bool Repeat { get; set; }
}

public sealed class PreconditionInfo
{
    public string Name { get; set; } = "";

    // What the precondition checks, in the player's language (from i18n/*/catalog.json).
    public string Description => I18n.Get("trigger." + Name);
    public List<string> ArgNames { get; set; } = new();
    public List<string> Aliases { get; set; } = new();
}
