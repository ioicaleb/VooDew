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

    // The script as the game reads it.
    public string ToGameScript() => string.Join("/", Commands.Select(c => c.Raw));

    // Keeps the header, sets the scene as the skipped commands would have left it, and starts at the given command.
    public string ToGameScript(int fromCommand)
    {
        if (fromCommand <= HeaderLength)
            return ToGameScript();
        IEnumerable<string> header = Commands.Where(c => c.Index < HeaderLength).Select(c => c.Raw);
        IEnumerable<string> rest = Commands.Where(c => c.Index >= fromCommand).Select(c => c.Raw);
        // The skipped commands usually include pauses that let the screen fade in. Without one, the first line shows
        // while the screen is still dark. An event's opening fade takes about 1.7 seconds (0.01 a tick).
        IEnumerable<string> fadeIn = new[] { "pause 2000" };
        return string.Join("/", header.Concat(CatchUp.Commands(Commands, HeaderLength, fromCommand)).Concat(fadeIn).Concat(rest));
    }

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
