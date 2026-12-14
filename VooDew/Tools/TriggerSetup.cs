using StardewModdingAPI;
using StardewValley;
using StardewValley.Delegates;

namespace VooDew.Tools;

// Before a test plays in the sandbox, makes the event's triggers true where it can: hearts, time, weather, season,
// day, year, mail flags, seen events, world states, and game state queries that a mod has told VooDew how to set up
// (IVooDewApi.RegisterQuerySetup). Triggers that already hold are left alone. The sandbox is never saved, so nothing
// here reaches a real save.
internal static class TriggerSetup
{
    // Game state query name → how to make it true. Gets the query's arguments after the name; returns what it did.
    private static readonly Dictionary<string, Func<string[], string?>> QuerySetups = new(StringComparer.OrdinalIgnoreCase)
    {
        // A few of the game's own queries. The player argument is ignored: the sandbox has one farmer.
        ["SEASON"] = args => args.Length > 0 && Sandbox.Change("season", args[..1]) != Sandbox.SetUsage ? args[0] : null,
        ["PLAYER_HAS_MAIL"] = args =>
        {
            if (args.Length < 2) return null;
            Game1.player.mailReceived.Add(args[1]);
            return $"mail {args[1]}";
        },
        ["PLAYER_HAS_SEEN_EVENT"] = args =>
        {
            if (args.Length < 2) return null;
            Game1.player.eventsSeen.Add(args[1]);
            return $"seen {args[1]}";
        },
        ["WORLD_STATE_ID"] = args =>
        {
            if (args.Length == 0) return null;
            Game1.netWorldState.Value.addWorldStateID(args[0]);
            return $"world state {args[0]}";
        },
    };

    public static void RegisterQuery(string name, Func<string[], string?> setUp) => QuerySetups[name] = setUp;

    // Returns what was set up, and the triggers it couldn't make true.
    public static (List<string> Done, List<string> Skipped) Apply(string location, string eventId, string conditions)
    {
        var done = new List<string>();
        var skipped = new List<string>();
        GameLocation? where = Game1.getLocationFromName(location) ?? Game1.currentLocation;
        foreach (string raw in conditions.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Event.CheckPrecondition(where, eventId, raw))
                continue;
            string[] args = ArgUtility.SplitBySpaceQuoteAware(raw);
            bool negated = args[0].StartsWith('!');
            string? result = null;
            if (Event.TryGetPreconditionHandler(negated ? args[0][1..] : args[0], out EventPreconditionDelegate handler))
            {
                try
                {
                    result = SetUp(handler.Method.Name, negated, args, raw);
                }
                catch (Exception)
                {
                    result = null;
                }
            }
            if (result != null && Event.CheckPrecondition(where, eventId, raw))
                done.Add(result);
            else
                skipped.Add(raw);
        }
        if (done.Count > 0)
            ContentRefresh.Run();
        return (done, skipped);
    }

    private static string? SetUp(string name, bool negated, string[] args, string raw)
    {
        string[] values = args[1..];
        switch (negated ? "!" + name : name)
        {
            case "Friendship":
                var hearts = new List<string>();
                for (int i = 0; i + 1 < values.Length; i += 2)
                {
                    if (!int.TryParse(values[i + 1], out int points))
                        return null;
                    if (!Game1.player.friendshipData.TryGetValue(values[i], out Friendship? friendship))
                        Game1.player.friendshipData[values[i]] = friendship = new Friendship();
                    friendship.Points = Math.Max(friendship.Points, points);
                    hearts.Add($"{values[i]} {points / NPC.friendshipPointsPerHeartLevel}♥");
                }
                return string.Join(", ", hearts);

            case "Time":
                return Sandbox.Change("time", values[..1]) is var time && time != Sandbox.SetUsage ? $"time {values[0]}" : null;

            case "Weather":
                string weather = values[0].ToLowerInvariant() switch
                {
                    "rainy" => "rain", "sunny" => "sun", "greenrain" => "rain", var other => other
                };
                Sandbox.Change("weather", new[] { weather });
                return weather;

            case "Season":
                Sandbox.Change("season", values[..1]);
                return values[0];

            case "NotSeason":
            case "!Season":
                string? season = new[] { "spring", "summer", "fall", "winter" }.FirstOrDefault(s => !values.Contains(s, StringComparer.OrdinalIgnoreCase));
                if (season == null) return null;
                Sandbox.Change("season", new[] { season });
                return season;

            case "DayOfMonth":
                Sandbox.Change("day", values[..1]);
                return $"day {values[0]}";

            case "DayOfWeek":
            case "NotDayOfWeek":
            case "!DayOfWeek":
                bool want = name == "DayOfWeek" && !negated;
                for (int day = 1; day <= 7; day++)
                {
                    string weekday = Game1.shortDayNameFromDayOfSeason(day);
                    if (values.Contains(weekday, StringComparer.OrdinalIgnoreCase) == want)
                    {
                        Sandbox.Change("day", new[] { day.ToString() });
                        return weekday;
                    }
                }
                return null;

            case "Year":
                if (!int.TryParse(values[0], out int year)) return null;
                Game1.year = year;
                return $"year {year}";

            case "DaysPlayed":
                if (!uint.TryParse(values[0], out uint days)) return null;
                Game1.stats.DaysPlayed = days + 1;
                return $"{days + 1} days played";

            case "LocalMail":
            case "HostMail":
            case "HostOrLocalMail":
                foreach (string flag in values)
                {
                    Game1.player.mailReceived.Add(flag);
                    Game1.MasterPlayer.mailReceived.Add(flag);
                }
                return $"mail {string.Join(", ", values)}";

            case "NotLocalMail":
            case "NotHostMail":
            case "NotHostOrLocalMail":
            case "!LocalMail":
            case "!HostMail":
            case "!HostOrLocalMail":
                foreach (string flag in values)
                {
                    Game1.player.mailReceived.Remove(flag);
                    Game1.MasterPlayer.mailReceived.Remove(flag);
                }
                return $"no mail {string.Join(", ", values)}";

            case "SawEvent":
                foreach (string id in values) Game1.player.eventsSeen.Add(id);
                return $"seen {string.Join(", ", values)}";

            case "NotSawEvent":
            case "!SawEvent":
                foreach (string id in values) Game1.player.eventsSeen.Remove(id);
                return $"not seen {string.Join(", ", values)}";

            case "WorldState":
                foreach (string id in values) Game1.netWorldState.Value.addWorldStateID(id);
                return $"world state {string.Join(", ", values)}";

            case "GameStateQuery":
                return SetUpQueries(ArgUtility.UnsplitQuoteAware(args, ' ', 1));

            default:
                return null;
        }
    }

    // Each query in a G trigger that isn't true yet, through the setup a mod registered for it.
    private static string? SetUpQueries(string queryString)
    {
        var done = new List<string>();
        foreach (GameStateQuery.ParsedGameStateQuery query in GameStateQuery.Parse(queryString))
        {
            if (query.Error != null || query.Query.Length == 0)
                return null;
            string single = (query.Negated ? "!" : "") + string.Join(' ', query.Query);
            if (GameStateQuery.CheckConditions(single))
                continue;
            if (query.Negated || !QuerySetups.TryGetValue(query.Query[0], out var setUp) || setUp(query.Query[1..]) is not { } result)
                return null;
            done.Add(result);
        }
        return done.Count > 0 ? string.Join(", ", done) : null;
    }
}
