namespace VooDew.Core;

/// <summary>
/// Follows the camera through changes of map. An event should fade out and move the camera away before changeLocation,
/// place everyone, then bring the camera back. Otherwise the player watches everyone jump, or is left on a black screen.
/// Every changeLocation in the game's events and Stardew Valley Expanded's follows the two rules about fading.
/// </summary>
public static class SceneChecker
{
    /// <summary>Half the screen in tiles, roughly. Anyone closer than this to the camera can be seen.</summary>
    private const int ViewX = 15, ViewY = 9;

    private static readonly HashSet<string> Acting = new(StringComparer.OrdinalIgnoreCase)
        { "move", "advancedMove", "emote", "jump", "shake", "animate", "playAnimation" };

    public static void Check(EventScript script, Func<string, Func<int, int, TileState>?> tilesFor, List<ValidationIssue> issues)
    {
        if (script.IsFragment || script.Commands.Count < EventScript.HeaderLength)
            return;

        bool hidden = IsAway(script.Commands[1].Tokens, 0);
        Func<int, int, TileState>? tiles = null;
        string map = "";
        var positions = new Dictionary<string, (int X, int Y)>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> header = script.Commands[2].Tokens;
        for (int i = 0; i + 3 < header.Count; i += 4)
        {
            if (TryPoint(header, i + 1, out int x, out int y))
                positions[header[i]] = (x, y);
        }

        for (int i = EventScript.HeaderLength; i < script.Commands.Count; i++)
        {
            ScriptCommand command = script.Commands[i];
            IReadOnlyList<string> t = command.Tokens;
            switch (command.Name.ToLowerInvariant())
            {
                case "globalfade" or "fade":
                    hidden = true;
                    break;
                case "globalfadetoclear":
                    hidden = false;
                    break;
                case "warp" when TryPoint(t, 2, out int wx, out int wy):
                    positions[t[1]] = (wx, wy);
                    break;
                case "move":
                    for (int j = 1; j + 3 < t.Count; j += 4)
                    {
                        if (TryPoint(t, j + 1, out int dx, out int dy) && positions.TryGetValue(t[j], out (int X, int Y) from))
                            positions[t[j]] = (from.X + dx, from.Y + dy);
                    }
                    break;
                case "changetotemporarymap":
                    tiles = null;
                    break;
                case "changelocation" when t.Count > 1:
                    map = t[1];
                    tiles = tilesFor(map);
                    bool ends = i + 1 >= script.Commands.Count || Is(script.Commands[i + 1], "end");
                    if (!ends && !hidden)
                        issues.Add(Warn(command, I18n.Get("scene.not_hidden", new { map })));
                    else if (!ends && StaysDark(script, i))
                        issues.Add(Warn(command, I18n.Get("scene.stays_dark", new { map })));
                    break;
                case "viewport" when t.Count > 1 && !t[1].Equals("move", StringComparison.OrdinalIgnoreCase):
                    hidden = IsAway(t, 1);
                    if (!hidden && tiles != null && TryPoint(t, 1, out int cx, out int cy))
                    {
                        foreach ((string actor, (int x, int y)) in positions)
                        {
                            if (Math.Abs(x - cx) <= ViewX && Math.Abs(y - cy) <= ViewY && tiles(x, y) == TileState.OffMap)
                                issues.Add(Warn(command, I18n.Get("scene.off_map", new { actor, x, y, map })));
                        }
                        tiles = null; // once per change of map
                    }
                    break;
            }
        }
    }

    /// <summary>Whether actors do things on the new map without the camera ever coming back.</summary>
    private static bool StaysDark(EventScript script, int change)
    {
        bool acting = false;
        foreach (ScriptCommand command in script.Commands.Skip(change + 1))
        {
            if (Is(command, "changeLocation") || Is(command, "changeToTemporaryMap"))
                break;
            if (Is(command, "globalFadeToClear") || Is(command, "switchEvent") || (Is(command, "viewport") && !IsAway(command.Tokens, 1)))
                return false;
            acting |= Acting.Contains(command.Name);
        }
        return acting;
    }

    private static bool IsAway(IReadOnlyList<string> tokens, int index) =>
        TryPoint(tokens, index, out int x, out int y) && (x < 0 || y < 0);

    private static bool Is(ScriptCommand command, string name) => command.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static ValidationIssue Warn(ScriptCommand command, string message) => ValidationIssue.At(command, IssueSeverity.Warning, message);

    private static bool TryPoint(IReadOnlyList<string> tokens, int index, out int x, out int y)
    {
        x = y = 0;
        return index + 1 < tokens.Count && int.TryParse(tokens[index], out x) && int.TryParse(tokens[index + 1], out y);
    }
}
