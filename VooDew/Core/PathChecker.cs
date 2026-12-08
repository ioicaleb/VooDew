namespace VooDew.Core;

// Whether a tile can be walked on, as the running game sees it.
// Door: a closed interior door. Actors in a move don't open doors (only villagers on a path do), so they'd walk
// through it shut, unless a doAction on the door opened it first.
public enum TileState { Open, Blocked, OffMap, Door }

// Follows actors through the header, move, warp, and addTemporaryActor commands, and warns when one stands on or
// walks through a blocked tile. Events don't stop actors at walls, so these show up as people walking through things.
public static class PathChecker
{
    public static void Check(EventScript script, Func<int, int, TileState> tileAt,
        Func<string, Func<int, int, TileState>?> tilesFor, List<ValidationIssue> issues)
    {
        if (script.IsFragment || script.Commands.Count < EventScript.HeaderLength)
            return;

        var positions = new Dictionary<string, (int X, int Y)>(StringComparer.OrdinalIgnoreCase);
        // Doors a doAction has opened on the current map.
        var opened = new HashSet<(int X, int Y)>();
        TileState Tiles(int x, int y) => tileAt(x, y) == TileState.Door && opened.Contains((x, y)) ? TileState.Open : tileAt(x, y);
        ScriptCommand header = script.Commands[2];
        IReadOnlyList<string> t = header.Tokens;
        for (int i = 0; i + 3 < t.Count; i += 4)
        {
            if (TryPoint(t, i + 1, out int x, out int y))
                Place(header, t[i], x, y, Tiles, positions, issues, "starts");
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
                            Move(command, t[i], dx, dy, Tiles, positions, issues);
                    }
                    break;
                // The scene's on another map now. Temporary maps and unknown ones can't be checked.
                case "changelocation" when t.Count >= 2:
                    tileAt = tilesFor(t[1]) ?? Unchecked;
                    opened.Clear();
                    break;
                case "changetotemporarymap":
                    tileAt = Unchecked;
                    opened.Clear();
                    break;
                case "doaction" when TryPoint(t, 1, out int doorX, out int doorY):
                    opened.Add((doorX, doorY));
                    break;
                case "warp" when t.Count >= 4 && TryPoint(t, 2, out int wx, out int wy):
                    Place(command, t[1], wx, wy, Tiles, positions, issues, "warped");
                    break;
                case "addtemporaryactor" when t.Count >= 6 && TryPoint(t, 4, out int ax, out int ay):
                    Place(command, t.Count >= 10 ? t[9] : t[1], ax, ay, Tiles, positions, issues, "starts");
                    break;
            }
        }
    }

    private static TileState Unchecked(int x, int y) => TileState.Open;

    private static void Place(ScriptCommand command, string actor, int x, int y, Func<int, int, TileState> tileAt,
        Dictionary<string, (int X, int Y)> positions, List<ValidationIssue> issues, string how)
    {
        positions[actor] = (x, y);
        TileState state = tileAt(x, y);
        if (state is not (TileState.Open or TileState.Door))
            issues.Add(Warn(command, I18n.Get($"path.{how}_{Describe(state)}", new { actor, x, y })));
    }

    private static void Move(ScriptCommand command, string actor, int dx, int dy, Func<int, int, TileState> tileAt,
        Dictionary<string, (int X, int Y)> positions, List<ValidationIssue> issues)
    {
        if (dx != 0 && dy != 0)
            issues.Add(Warn(command, I18n.Get("path.diagonal", new { actor })));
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
            if (state == TileState.Door)
            {
                // Each closed door once, with the line that opens it.
                issues.Add(Warn(command, I18n.Get("path.walks_door", new { actor, x = at.X, y = at.Y })) with { Fix = $"doAction {at.X} {at.Y}" });
            }
            else if (state != TileState.Open && !warned)
            {
                issues.Add(Warn(command, I18n.Get($"path.walks_{Describe(state)}", new { actor, x = at.X, y = at.Y, fromX = from.X, fromY = from.Y })));
                warned = true;
            }
        }
        positions[actor] = at;
    }

    // The end of the message's translation key.
    private static string Describe(TileState state) => state == TileState.OffMap ? "offmap" : "blocked";

    private static ValidationIssue Warn(ScriptCommand command, string message) => ValidationIssue.At(command, IssueSeverity.Warning, message);

    private static bool TryPoint(IReadOnlyList<string> tokens, int index, out int x, out int y)
    {
        x = y = 0;
        return index + 1 < tokens.Count && int.TryParse(tokens[index], out x) && int.TryParse(tokens[index + 1], out y);
    }
}
