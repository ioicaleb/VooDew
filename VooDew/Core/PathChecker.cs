namespace VooDew.Core;

/// <summary>Whether a tile can be walked on, as the running game sees it.</summary>
public enum TileState { Open, Blocked, OffMap }

/// <summary>
/// Follows actors through the header, move, warp, and addTemporaryActor commands, and warns when one stands on or
/// walks through a blocked tile. Events don't stop actors at walls, so these show up as people walking through things.
/// </summary>
public static class PathChecker
{
    public static void Check(EventScript script, Func<int, int, TileState> tileAt, List<ValidationIssue> issues)
    {
        if (script.IsFragment || script.Commands.Count < EventScript.HeaderLength)
            return;

        var positions = new Dictionary<string, (int X, int Y)>(StringComparer.OrdinalIgnoreCase);
        ScriptCommand header = script.Commands[2];
        IReadOnlyList<string> t = header.Tokens;
        for (int i = 0; i + 3 < t.Count; i += 4)
        {
            if (TryPoint(t, i + 1, out int x, out int y))
                Place(header, t[i], x, y, tileAt, positions, issues, "starts on");
        }

        foreach (ScriptCommand command in script.Commands.Skip(EventScript.HeaderLength))
        {
            t = command.Tokens;
            switch (command.Name.ToLowerInvariant())
            {
                case "move":
                    for (int i = 1; i + 3 < t.Count; i += 4)
                    {
                        if (TryPoint(t, i + 1, out int dx, out int dy))
                            Move(command, t[i], dx, dy, tileAt, positions, issues);
                    }
                    break;
                case "warp" when t.Count >= 4 && TryPoint(t, 2, out int wx, out int wy):
                    Place(command, t[1], wx, wy, tileAt, positions, issues, "is warped onto");
                    break;
                case "addtemporaryactor" when t.Count >= 6 && TryPoint(t, 4, out int ax, out int ay):
                    Place(command, t.Count >= 10 ? t[9] : t[1], ax, ay, tileAt, positions, issues, "starts on");
                    break;
            }
        }
    }

    private static void Place(ScriptCommand command, string actor, int x, int y, Func<int, int, TileState> tileAt,
        Dictionary<string, (int X, int Y)> positions, List<ValidationIssue> issues, string verb)
    {
        positions[actor] = (x, y);
        TileState state = tileAt(x, y);
        if (state != TileState.Open)
            issues.Add(Warn(command, $"{actor} {verb} {Describe(state)} tile ({x}, {y})."));
    }

    private static void Move(ScriptCommand command, string actor, int dx, int dy, Func<int, int, TileState> tileAt,
        Dictionary<string, (int X, int Y)> positions, List<ValidationIssue> issues)
    {
        if (dx != 0 && dy != 0)
            issues.Add(Warn(command, $"{actor} can only move along one direction per move. Split it into two moves."));
        if (!positions.TryGetValue(actor, out (int X, int Y) from))
            return;

        // The game moves along x when x is set, otherwise along y.
        (int stepX, int stepY, int count) = dx != 0 ? (Math.Sign(dx), 0, Math.Abs(dx)) : (0, Math.Sign(dy), Math.Abs(dy));
        (int X, int Y) at = from;
        bool warned = false;
        for (int i = 0; i < count; i++)
        {
            at = (at.X + stepX, at.Y + stepY);
            TileState state = tileAt(at.X, at.Y);
            if (state != TileState.Open && !warned)
            {
                issues.Add(Warn(command, $"{actor} walks through {Describe(state)} tile at ({at.X}, {at.Y}) on the way from ({from.X}, {from.Y})."));
                warned = true;
            }
        }
        positions[actor] = at;
    }

    private static string Describe(TileState state) => state == TileState.OffMap ? "an off-map" : "a blocked";

    private static ValidationIssue Warn(ScriptCommand command, string message) =>
        new(IssueSeverity.Warning, command.Line == null ? $"command {command.Index}" : $"command {command.Index} (line {command.Line})", message);

    private static bool TryPoint(IReadOnlyList<string> tokens, int index, out int x, out int y)
    {
        x = y = 0;
        return index + 1 < tokens.Count && int.TryParse(tokens[index], out x) && int.TryParse(tokens[index + 1], out y);
    }
}
