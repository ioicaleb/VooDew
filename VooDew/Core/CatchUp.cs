namespace VooDew.Core;

// Playing from the middle of an event skips the commands before it, but some of those set up what the scene looks
// like: the map, where the camera is, and where everyone stands. This works out how they'd leave things and
// returns quick commands that set the scene that way, so the chosen command starts in the right place.
// Dialogue, pauses, sounds, emotes, and fades are left out.
public static class CatchUp
{
    // Commands that change the map or add something to it. They run again as written, in order.
    private static readonly HashSet<string> Replayed = new(StringComparer.OrdinalIgnoreCase)
    {
        "changeLocation", "changeToTemporaryMap", "changeMapTile", "removeTile", "addObject", "addBigProp", "addProp",
        "addFloorProp", "removeObject", "addLantern", "addTemporaryActor", "positionOffset", "ambientLight", "skippable",
        "ignoreEventTileOffset", "ignoreCollisions", "makeInvisible"
    };

    // About 60 updates a second. viewport move shifts the camera by its x and y in pixels on each one.
    private const double UpdatesPerMs = 60 / 1000.0;

    public static List<string> Commands(IReadOnlyList<ScriptCommand> commands, int headerLength, int fromCommand)
    {
        var output = new List<string>();
        var actors = new Dictionary<string, (int X, int Y, int Facing)>(StringComparer.OrdinalIgnoreCase);
        var moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A pose (showFrame) lasts until the actor moves or turns, so only poses after that are kept.
        var frames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? camera = null;
        double cameraX = 0, cameraY = 0, panX = 0, panY = 0;
        string? cameraRest = null;
        string? music = null;

        // Where everyone starts.
        if (commands.Count >= headerLength)
        {
            IReadOnlyList<string> start = commands[headerLength - 1].Tokens;
            for (int i = 0; i + 3 < start.Count; i += 4)
                if (int.TryParse(start[i + 1], out int x) && int.TryParse(start[i + 2], out int y) && int.TryParse(start[i + 3], out int f))
                    actors[start[i]] = (x, y, f);
        }

        foreach (ScriptCommand command in commands.Where(c => c.Index >= headerLength && c.Index < fromCommand))
        {
            IReadOnlyList<string> t = command.Tokens;
            switch (command.Name.ToLowerInvariant())
            {
                case "move":
                    // Sets of [actor x y facing], and maybe a last true or false.
                    for (int i = 1; i + 3 < t.Count; i += 4)
                    {
                        if (!int.TryParse(t[i + 1], out int dx) || !int.TryParse(t[i + 2], out int dy) || !int.TryParse(t[i + 3], out int facing))
                            continue;
                        (int x, int y, _) = actors.TryGetValue(t[i], out var at) ? at : (0, 0, 2);
                        actors[t[i]] = (x + dx, y + dy, facing);
                        moved.Add(t[i]);
                        frames.Remove(t[i]);
                    }
                    break;
                case "warp" when t.Count >= 4 && int.TryParse(t[2], out int wx) && int.TryParse(t[3], out int wy):
                    actors[t[1]] = (wx, wy, actors.TryGetValue(t[1], out var before) ? before.Facing : 2);
                    moved.Add(t[1]);
                    frames.Remove(t[1]);
                    break;
                case "facedirection" when t.Count >= 3 && int.TryParse(t[2], out int face):
                    if (actors.TryGetValue(t[1], out var current))
                        actors[t[1]] = (current.X, current.Y, face);
                    else
                        actors[t[1]] = (-1, -1, face);
                    moved.Add(t[1]);
                    // Turning stands them up again, so an earlier pose no longer shows.
                    frames.Remove(t[1]);
                    break;
                case "showframe":
                    if (t.Count == 2)
                        frames["farmer"] = command.Raw;
                    else if (t.Count >= 3)
                        frames[t[1]] = command.Raw;
                    break;
                case "viewport" when t.Count >= 5 && t[1].Equals("move", StringComparison.OrdinalIgnoreCase):
                    if (int.TryParse(t[2], out int px) && int.TryParse(t[3], out int py) && int.TryParse(t[4], out int ms))
                    {
                        panX += px * ms * UpdatesPerMs;
                        panY += py * ms * UpdatesPerMs;
                    }
                    break;
                case "viewport" when t.Count >= 3 && int.TryParse(t[1], out int vx) && int.TryParse(t[2], out int vy):
                    camera = null;
                    cameraX = vx;
                    cameraY = vy;
                    panX = panY = 0;
                    // Keeps "clamp" but not a fade.
                    cameraRest = t.Count >= 4 && t[3].Equals("clamp", StringComparison.OrdinalIgnoreCase) ? " clamp" : "";
                    break;
                case "viewport" when t.Count >= 2:
                    // Centered on an actor.
                    camera = $"viewport {t[1]}";
                    cameraRest = null;
                    panX = panY = 0;
                    break;
                case "playmusic":
                    music = command.Raw;
                    break;
                case "stopmusic":
                    music = null;
                    break;
                default:
                    if (Replayed.Contains(command.Name))
                        output.Add(command.Raw);
                    break;
            }
        }

        foreach (string name in moved)
        {
            (int x, int y, int facing) = actors[name];
            if (x >= 0 && y >= 0)
                output.Add($"warp {name} {x} {y} true");
            output.Add($"faceDirection {name} {facing} true");
        }
        output.AddRange(frames.Values);
        if (music != null)
            output.Add(music);
        if (cameraRest != null)
        {
            int x = (int)Math.Round(cameraX + panX / 64), y = (int)Math.Round(cameraY + panY / 64);
            output.Add($"viewport {x} {y}{cameraRest}");
        }
        else if (camera != null)
            output.Add(camera);
        return output;
    }
}
