using System.Text;

namespace VooDew.Core;

// One slash-separated command in an event script.
public sealed record ScriptCommand(int Index, int? Line, string Raw, IReadOnlyList<string> Tokens, bool HasUnbalancedQuote)
{
    public string Name => Tokens.Count > 0 ? Tokens[0] : "";
    public IEnumerable<string> Args => Tokens.Skip(1);
}

// A parsed event, from a draft file or from the game's event data.
public sealed class EventScript
{
    // Music, viewport, and actor setup. The game requires these first.
    public const int HeaderLength = 3;

    public string Location { get; init; } = "";
    public string Id { get; init; } = "";
    public string Conditions { get; init; } = "";
    public IReadOnlyList<ScriptCommand> Commands { get; init; } = Array.Empty<ScriptCommand>();
    public IReadOnlyList<string> FormatErrors { get; init; } = Array.Empty<string>();

    // A fork or switch branch: it continues another event, so it has no header and can't play alone.
    public bool IsFragment { get; init; }

    // ---------- branches ----------
    // switchEvent and fork continue with another entry in the location's events (like SebastianRoom's enterRobin).
    // A draft keeps those entries after the event, each starting with a "branch <key>" line. VooDew adds them to the
    // game's events while testing and writes each as its own entry when exporting. The game never sees the line itself.
    public const string BranchCommand = "branch";

    public static bool IsBranch(ScriptCommand command) => command.Name.Equals(BranchCommand, StringComparison.OrdinalIgnoreCase);

    // A run of commands: the event itself (Key null), or a branch. Start is its first command and End is just past its
    // last; a branch's own "branch" line is Marker, just before Start.
    public sealed record Section(string? Key, int Start, int End, ScriptCommand? Marker);

    public List<Section> Sections()
    {
        var sections = new List<Section>();
        string? key = null;
        ScriptCommand? marker = null;
        int start = HeaderLength;
        foreach (ScriptCommand command in Commands.Skip(HeaderLength).Where(IsBranch))
        {
            sections.Add(new Section(key, start, command.Index, marker));
            key = command.Tokens.ElementAtOrDefault(1) ?? "";
            marker = command;
            start = command.Index + 1;
        }
        sections.Add(new Section(key, Math.Min(start, Commands.Count), Commands.Count, marker));
        return sections;
    }

    public Section SectionOf(int index) =>
        Sections().LastOrDefault(s => index >= s.Start || (s.Marker != null && index == s.Marker.Index)) ?? Sections()[0];

    // A branch's entry: the location whose events it's in, its key, and its script as the game reads it.
    public sealed record Branch(string Location, string Key, string Script);

    // Each branch, in the location the scene is in when the game reaches it.
    public List<Branch> Branches() => Sections()
        .Where(s => !string.IsNullOrEmpty(s.Key))
        .Select(s => new Branch(LocationAt(s.Start), s.Key!, string.Join("/", Commands.Skip(s.Start).Take(s.End - s.Start).Select(c => c.Raw))))
        .ToList();

    // The location the scene is in when the game runs this command. switchEvent and fork load their entry from this
    // location's events, so after a changeLocation they look in the new one (Town 191393's fork Punch is CommunityCenter's).
    public string LocationAt(int index)
    {
        string location = Location;
        foreach (ScriptCommand command in PathTo(index).Skip(HeaderLength))
        {
            if (command.Name.Equals("changeLocation", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 1)
                location = command.Tokens[1];
        }
        return location;
    }

    // The entries a command can continue with: switchEvent's, and fork's when it isn't a translation key.
    // A quickQuestion's answers can switch too, after (break).
    public static IEnumerable<string> Targets(ScriptCommand command)
    {
        IReadOnlyList<string> t = command.Tokens;
        switch (command.Name.ToLowerInvariant())
        {
            case "switchevent" when t.Count > 1:
                yield return t[1];
                break;
            case "fork" when t.Count == 2:
                yield return t[1];
                break;
            case "fork" when t.Count > 2 && !(t.Count > 3 && t[3].Equals("true", StringComparison.OrdinalIgnoreCase)):
                yield return t[2];
                break;
            case "quickquestion":
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(command.Raw, @"switchEvent\s+([^\s/\\""]+)"))
                    yield return m.Groups[1].Value;
                break;
        }
    }

    // The header and the commands the game runs before this one: up to the switchEvent or fork that leads into its
    // branch (the first one in the draft), then the branch up to it.
    public List<ScriptCommand> PathTo(int index)
    {
        return Commands.Take(HeaderLength).Concat(RunBefore(index, new HashSet<string>())).ToList();

        List<ScriptCommand> RunBefore(int at, HashSet<string> visited)
        {
            Section section = SectionOf(at);
            List<ScriptCommand> own = Commands.Skip(section.Start).Take(Math.Max(0, at - section.Start)).ToList();
            if (section.Key == null || !visited.Add(section.Key))
                return own;
            ScriptCommand? from = Commands.Skip(HeaderLength)
                .FirstOrDefault(c => (c.Index < section.Start - 1 || c.Index >= section.End) && Targets(c).Contains(section.Key));
            return from == null ? own : RunBefore(from.Index, visited).Append(from).Concat(own).ToList();
        }
    }

    // The script as the game reads it: the event, without its branches.
    public string ToGameScript() => string.Join("/", Commands.TakeWhile(c => c.Index < HeaderLength || !IsBranch(c)).Select(c => c.Raw));

    // Keeps the header, sets the scene as the skipped commands would have left it, and starts at the given command.
    // From inside a branch, the skipped commands are the ones on the way there.
    public string ToGameScript(int fromCommand)
    {
        if (fromCommand < Commands.Count && fromCommand >= HeaderLength && IsBranch(Commands[fromCommand]))
            fromCommand++;
        if (fromCommand <= HeaderLength)
            return ToGameScript();
        List<ScriptCommand> path = PathTo(fromCommand);
        IEnumerable<string> header = path.Take(HeaderLength).Select(c => c.Raw);
        Section section = SectionOf(fromCommand);
        IEnumerable<string> rest = Commands.Skip(fromCommand).Take(Math.Max(0, section.End - fromCommand)).Select(c => c.Raw);
        // The skipped commands usually include pauses that let the screen fade in. Without one, the first line shows
        // while the screen is still dark. An event's opening fade takes about 1.7 seconds (0.01 a tick).
        IEnumerable<string> fadeIn = new[] { "pause 2000" };
        return string.Join("/", header.Concat(CatchUp.Commands(path, HeaderLength, int.MaxValue)).Concat(fadeIn).Concat(rest));
    }

    // The header and the path to a section, then the section: what the checks follow, so a branch starts with
    // everyone where the event left them.
    public EventScript ViewOf(Section section) => new()
    {
        Location = Location,
        Id = Id,
        Conditions = Conditions,
        Commands = PathTo(section.Start).Concat(Commands.Skip(section.Start).Take(section.End - section.Start)).ToList()
    };

    // Builds a script from commands already split by the game's parser.
    public static EventScript FromCommands(string location, string key, IEnumerable<string> rawCommands)
    {
        int slash = key.IndexOf('/');
        var commands = new List<ScriptCommand>();
        foreach (string part in rawCommands.Where(c => !string.IsNullOrWhiteSpace(c)))
            commands.Add(ParseCommand(commands.Count, null, part.Trim()));
        return new EventScript
        {
            Location = location,
            Id = slash < 0 ? key : key[..slash],
            Conditions = slash < 0 ? "" : key[(slash + 1)..],
            Commands = commands,
            IsFragment = commands.Count < HeaderLength || !IsViewport(commands[1])
        };
    }

    private static bool IsViewport(ScriptCommand command) =>
        command.Raw == "follow"
        || (command.Tokens.Count == 2 && int.TryParse(command.Tokens[0], out _) && int.TryParse(command.Tokens[1], out _));

    // Parses a draft: "key: value" settings, a "---" line, then one command per line.
    // Lines starting with # are comments.
    public static EventScript FromDraft(string text)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var commands = new List<ScriptCommand>();
        var errors = new List<string>();
        bool inBody = false;
        string[] lines = text.Replace("\r\n", "\n").Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (!inBody)
            {
                if (line == "---")
                {
                    inBody = true;
                    continue;
                }
                int colon = line.IndexOf(':');
                if (colon <= 0)
                    errors.Add(I18n.Get("draft.bad_line", new { line = i + 1 }));
                else
                    settings[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                continue;
            }
            foreach (string part in SplitOutsideQuotes(line, '/'))
            {
                if (part.Trim().Length > 0)
                    commands.Add(ParseCommand(commands.Count, i + 1, part.Trim()));
            }
        }

        if (!inBody)
            errors.Add(I18n.Get("draft.no_separator"));
        settings.TryGetValue("location", out string? location);
        settings.TryGetValue("id", out string? id);
        settings.TryGetValue("conditions", out string? conditions);
        if (string.IsNullOrWhiteSpace(location))
            errors.Add(I18n.Get("draft.no_location"));
        if (string.IsNullOrWhiteSpace(id))
            errors.Add(I18n.Get("draft.no_id"));

        return new EventScript
        {
            Location = location ?? "",
            Id = id ?? "",
            Conditions = conditions ?? "",
            Commands = commands,
            FormatErrors = errors
        };
    }

    // Splits one command into its name and arguments, honoring quotes.
    public static IReadOnlyList<string> Tokenize(string raw) => ParseCommand(0, null, raw.Trim()).Tokens;

    private static ScriptCommand ParseCommand(int index, int? line, string raw)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        bool inQuote = false, hasToken = false;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '\\' && i + 1 < raw.Length)
            {
                current.Append(raw[++i]);
                hasToken = true;
            }
            else if (c == '"')
            {
                inQuote = !inQuote;
                hasToken = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuote)
            {
                if (hasToken)
                    tokens.Add(current.ToString());
                current.Clear();
                hasToken = false;
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }
        if (hasToken)
            tokens.Add(current.ToString());
        return new ScriptCommand(index, line, raw, tokens, inQuote);
    }

    private static IEnumerable<string> SplitOutsideQuotes(string text, char separator)
    {
        var current = new StringBuilder();
        bool inQuote = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length)
            {
                current.Append(c).Append(text[++i]);
                continue;
            }
            if (c == '"')
                inQuote = !inQuote;
            if (c == separator && !inQuote)
            {
                yield return current.ToString();
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        yield return current.ToString();
    }
}
