namespace VooDew.Core;

/// <summary>An actor in the event's starting lineup.</summary>
public sealed class ActorPlacement
{
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Facing { get; set; } = 2;

    public override string ToString() => $"{Name} {X} {Y} {Facing}";
}

/// <summary>
/// A draft the editor menu can change: the settings, the three header commands split into parts, and the rest of the
/// commands as text. Saves to the same draft format the console tools read.
/// </summary>
public sealed class Draft
{
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Id { get; set; } = "";
    public List<string> Conditions { get; set; } = new();
    public string Music { get; set; } = "none";

    /// <summary>"x y" or "follow".</summary>
    public string Viewport { get; set; } = "0 0";
    public List<ActorPlacement> Actors { get; set; } = new();

    /// <summary>Commands after the header, one per entry.</summary>
    public List<string> Commands { get; set; } = new();

    public static Draft New(string name, string location, int x, int y) => new()
    {
        Name = name,
        Location = location,
        Id = "{{ModId}}_" + name,
        Music = "none",
        Viewport = $"{x} {y}",
        Actors = { new ActorPlacement { Name = "farmer", X = x, Y = y, Facing = 2 } },
        Commands = { "skippable", "pause 500", "end" }
    };

    public static Draft FromScript(string name, EventScript script)
    {
        var draft = new Draft
        {
            Name = name,
            Location = script.Location,
            Id = script.Id,
            Conditions = script.Conditions.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
        };
        IReadOnlyList<ScriptCommand> commands = script.Commands;
        if (commands.Count > 0)
            draft.Music = commands[0].Raw.Length > 0 ? commands[0].Raw : "none";
        if (commands.Count > 1)
            draft.Viewport = commands[1].Raw;
        if (commands.Count > 2)
        {
            IReadOnlyList<string> t = commands[2].Tokens;
            for (int i = 0; i + 3 < t.Count; i += 4)
            {
                if (int.TryParse(t[i + 1], out int x) && int.TryParse(t[i + 2], out int y) && int.TryParse(t[i + 3], out int facing))
                    draft.Actors.Add(new ActorPlacement { Name = t[i], X = x, Y = y, Facing = facing });
            }
        }
        draft.Commands = commands.Skip(EventScript.HeaderLength).Select(c => c.Raw).ToList();
        return draft;
    }

    /// <summary>The note at the top of a draft file, as # comment lines.</summary>
    public static string Comment()
    {
        var lines = new List<string>();
        string line = "#";
        foreach (string word in I18n.Get("draft.comment").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length + word.Length > 100 && line != "#")
            {
                lines.Add(line);
                line = "#";
            }
            line += " " + word;
        }
        lines.Add(line);
        return string.Join("\n", lines) + "\n";
    }

    public string ToText() =>
        Comment()
        + $"location: {Location}\nid: {Id}\nconditions: {string.Join("/", Conditions)}\n---\n"
        + $"{Music}\n{Viewport}\n{string.Join(" ", Actors)}\n"
        + string.Join("\n", Commands) + "\n";
}
