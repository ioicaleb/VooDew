using System.Text;

namespace VooDew.Core;

/// <summary>One slash-separated command in an event script.</summary>
public sealed record ScriptCommand(int Index, int? Line, string Raw, IReadOnlyList<string> Tokens, bool HasUnbalancedQuote)
{
    public string Name => Tokens.Count > 0 ? Tokens[0] : "";
    public IEnumerable<string> Args => Tokens.Skip(1);
}

/// <summary>A parsed event, from a draft file or from the game's event data.</summary>
public sealed class EventScript
{
    /// <summary>Music, viewport, and actor setup. The game requires these first.</summary>
    public const int HeaderLength = 3;

    public string Location { get; init; } = "";
    public string Id { get; init; } = "";
    public string Conditions { get; init; } = "";
    public IReadOnlyList<ScriptCommand> Commands { get; init; } = Array.Empty<ScriptCommand>();
    public IReadOnlyList<string> FormatErrors { get; init; } = Array.Empty<string>();

    /// <summary>A fork or switch branch: it continues another event, so it has no header and can't play alone.</summary>
    public bool IsFragment { get; init; }

    /// <summary>The script as the game reads it.</summary>
    public string ToGameScript() => string.Join("/", Commands.Select(c => c.Raw));

    /// <summary>Keeps the header and starts playback at the given command.</summary>
    public string ToGameScript(int fromCommand)
    {
        if (fromCommand <= HeaderLength)
            return ToGameScript();
        return string.Join("/", Commands.Where(c => c.Index < HeaderLength || c.Index >= fromCommand).Select(c => c.Raw));
    }

    /// <summary>Parses a raw game script such as a value from Data/Events.</summary>
    public static EventScript FromGame(string location, string key, string script) =>
        FromCommands(location, key, SplitOutsideQuotes(script, '/'));

    /// <summary>Builds a script from commands already split by the game's parser.</summary>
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

    /// <summary>
    /// Parses a draft: "key: value" settings, a "---" line, then one command per line.
    /// Lines starting with # are comments.
    /// </summary>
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
                    errors.Add($"Line {i + 1}: expected 'setting: value' or '---'.");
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
            errors.Add("The draft has no '---' line separating settings from commands.");
        settings.TryGetValue("location", out string? location);
        settings.TryGetValue("id", out string? id);
        settings.TryGetValue("conditions", out string? conditions);
        if (string.IsNullOrWhiteSpace(location))
            errors.Add("The draft needs a 'location:' setting.");
        if (string.IsNullOrWhiteSpace(id))
            errors.Add("The draft needs an 'id:' setting.");

        return new EventScript
        {
            Location = location ?? "",
            Id = id ?? "",
            Conditions = conditions ?? "",
            Commands = commands,
            FormatErrors = errors
        };
    }

    /// <summary>Splits one command into its name and arguments, honoring quotes.</summary>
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
