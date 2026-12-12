using System.Globalization;
using System.Text;

namespace Flipbook;

// The optional settings on a playAnimation command.
public sealed class PlayOptions
{
    public bool? Loop { get; private set; }
    public bool Mirror { get; private set; }
    public float Speed { get; private set; } = 1f;

    // Parses any of: loop, once, flip, speed <multiplier>.
    public static bool TryParse(IReadOnlyList<string> args, int start, out PlayOptions options, out string error)
    {
        options = new PlayOptions();
        error = "";
        for (int i = start; i < args.Count; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "loop":
                    options.Loop = true;
                    break;
                case "once":
                    options.Loop = false;
                    break;
                case "flip":
                    options.Mirror = true;
                    break;
                case "speed":
                    if (++i >= args.Count
                        || !float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float speed)
                        || !float.IsFinite(speed) || speed <= 0)
                    {
                        error = Text.Get("options.speed", "'speed' must be followed by a number above 0, like 'speed 1.5'");
                        return false;
                    }
                    options.Speed = speed;
                    break;
                default:
                    error = Text.Get("options.unknown", "unknown option '{{option}}'. Use loop, once, flip, or speed and a number", new { option = args[i] });
                    return false;
            }
        }
        return true;
    }
}

// Reads animation definitions and converts them to playable frames.
public static class AnimationParser
{
    private const int MaxFrames = 2000;

    // Parses frames written like "16-19 18:900 17:flip 12:400:noflip".
    public static bool TryParseFrames(AnimationData data, out List<PlayableFrame> frames, out string error)
    {
        frames = new List<PlayableFrame>();
        error = "";
        if (data.Duration <= 0)
        {
            error = Text.Get("frames.duration", "Duration must be above 0");
            return false;
        }

        string[] tokens = data.Frames.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            error = Text.Get("frames.none", "the animation has no frames");
            return false;
        }

        foreach (string token in tokens)
        {
            string[] parts = token.Split(':');
            if (!TryParseRange(parts[0], out int first, out int last))
            {
                error = Text.Get("frames.start", "'{{token}}' doesn't start with a frame number or range like 16-19", new { token });
                return false;
            }

            int duration = data.Duration;
            bool flip = data.Flip;
            bool hasDuration = false, hasFlip = false;
            foreach (string part in parts.Skip(1))
            {
                if (part.Equals("flip", StringComparison.OrdinalIgnoreCase) || part.Equals("noflip", StringComparison.OrdinalIgnoreCase))
                {
                    if (hasFlip)
                    {
                        error = Text.Get("frames.flip_twice", "'{{token}}' sets flip more than once", new { token });
                        return false;
                    }
                    flip = part.Equals("flip", StringComparison.OrdinalIgnoreCase);
                    hasFlip = true;
                }
                else if (!hasDuration && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value > 0)
                {
                    duration = value;
                    hasDuration = true;
                }
                else
                {
                    error = Text.Get("frames.bad_part", "'{{part}}' in '{{token}}' isn't a duration above 0, 'flip', or 'noflip'", new { part, token });
                    return false;
                }
            }

            int step = first <= last ? 1 : -1;
            for (int frame = first; ; frame += step)
            {
                if (frames.Count >= MaxFrames)
                {
                    error = Text.Get("frames.too_long", "the animation is longer than {{max}} frames", new { max = MaxFrames });
                    return false;
                }
                frames.Add(new PlayableFrame(frame, duration, flip));
                if (frame == last)
                    break;
            }
        }
        return true;
    }

    // Applies a command's speed and mirror options.
    public static List<PlayableFrame> ApplyOptions(IEnumerable<PlayableFrame> frames, PlayOptions options)
    {
        return frames.Select(f => new PlayableFrame(
            f.Frame,
            Math.Max(1, (int)MathF.Round(f.Duration / options.Speed)),
            options.Mirror ? !f.Flip : f.Flip)).ToList();
    }

    // The ID prefix for animations saved by the in-game tool but not yet copied into a content pack. They play
    // in tests, and step aside when a content pack has an animation with the same short name.
    public const string DraftPrefix = "FlipbookTool_";

    // The IDs a name could mean: the full ID, or every ID with that short name after the last underscore.
    public static List<string> Match<T>(IReadOnlyDictionary<string, T> entries, string name)
    {
        if (entries.ContainsKey(name))
            return new List<string> { name };

        List<string> matches = entries.Keys
            .Where(key => key.Equals(name, StringComparison.OrdinalIgnoreCase)
                || key.EndsWith("_" + name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (matches.Count > 1 && matches.Count(m => !m.StartsWith(DraftPrefix, StringComparison.Ordinal)) == 1)
            matches.RemoveAll(m => m.StartsWith(DraftPrefix, StringComparison.Ordinal));
        return matches;
    }

    // Finds an animation by full ID, or by its short name after the last underscore if that's unique.
    public static bool TryFind(IReadOnlyDictionary<string, AnimationData> animations, string name, out string id, out AnimationData? data, out string error)
    {
        error = "";
        if (animations.TryGetValue(name, out data))
        {
            id = name;
            return true;
        }

        List<string> matches = Match(animations, name);
        if (matches.Count == 1)
        {
            id = matches[0];
            data = animations[id];
            return true;
        }

        id = name;
        data = null;
        error = matches.Count == 0
            ? Text.Get("find.none", "no animation named '{{name}}'", new { name })
            : Text.Get("find.many", "'{{name}}' matches more than one animation, so use its full ID: {{matches}}", new { name, matches = string.Join(", ", matches) });
        return false;
    }

    // Converts animate arguments: [animate] actor flip loop duration frames...
    public static bool TryConvertAnimate(IReadOnlyList<string> args, out string actor, out AnimationData data, out string error)
    {
        actor = "";
        data = new AnimationData();
        error = Text.Get("convert.usage", "Usage: flipbook_convert [animate] <actor> <flip> <loop> <duration> <frames...>");
        int start = args.Count > 0 && args[0].Equals("animate", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (args.Count < start + 5
            || !bool.TryParse(args[start + 1], out bool flip)
            || !bool.TryParse(args[start + 2], out bool loop)
            || !int.TryParse(args[start + 3], out int duration) || duration <= 0)
        {
            return false;
        }

        var frames = new List<int>();
        for (int i = start + 4; i < args.Count; i++)
        {
            if (!int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out int frame))
            {
                error = Text.Get("convert.not_frame", "'{{value}}' isn't a frame number", new { value = args[i] });
                return false;
            }
            frames.Add(frame);
        }

        actor = args[start];
        data = new AnimationData { Frames = CompressFrames(frames), Duration = duration, Loop = loop, Flip = flip };
        error = "";
        return true;
    }

    // Writes runs of three or more consecutive frames as ranges.
    public static string CompressFrames(IReadOnlyList<int> frames)
    {
        var output = new StringBuilder();
        for (int i = 0; i < frames.Count;)
        {
            int end = i;
            int step = i + 1 < frames.Count ? frames[i + 1] - frames[i] : 0;
            if (step is 1 or -1)
            {
                while (end + 1 < frames.Count && frames[end + 1] - frames[end] == step)
                    end++;
            }

            if (output.Length > 0)
                output.Append(' ');
            if (end - i >= 2)
            {
                output.Append(frames[i]).Append('-').Append(frames[end]);
                i = end + 1;
            }
            else
            {
                output.Append(frames[i]);
                i++;
            }
        }
        return output.ToString();
    }

    // Writes frames as an animation: the most common time becomes AnimationData.Duration, the most common
    // flip becomes AnimationData.Flip, and only frames that differ get a :time or :flip.
    // Runs of three or more consecutive frames with the same settings become ranges. TryParseFrames
    // reads the result back to the same frames.
    public static AnimationData ToAnimation(IReadOnlyList<PlayableFrame> frames, bool loop)
    {
        if (frames.Count == 0)
            return new AnimationData { Loop = loop };

        int duration = frames.GroupBy(f => f.Duration).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
        bool flip = frames.Count(f => f.Flip) * 2 > frames.Count;

        var output = new StringBuilder();
        for (int i = 0; i < frames.Count;)
        {
            PlayableFrame start = frames[i];
            int end = i;
            int step = i + 1 < frames.Count ? frames[i + 1].Frame - start.Frame : 0;
            if (step is 1 or -1)
            {
                while (end + 1 < frames.Count && frames[end + 1].Frame - frames[end].Frame == step
                    && frames[end + 1].Duration == start.Duration && frames[end + 1].Flip == start.Flip)
                {
                    end++;
                }
            }
            if (end - i < 2)
                end = i;

            if (output.Length > 0)
                output.Append(' ');
            output.Append(start.Frame);
            if (end > i)
                output.Append('-').Append(frames[end].Frame);
            if (start.Duration != duration)
                output.Append(':').Append(start.Duration);
            if (start.Flip != flip)
                output.Append(start.Flip ? ":flip" : ":noflip");
            i = end + 1;
        }
        return new AnimationData { Frames = output.ToString(), Duration = duration, Loop = loop, Flip = flip };
    }

    private static bool TryParseRange(string text, out int first, out int last)
    {
        first = last = 0;
        string[] parts = text.Split('-');
        if (parts.Length > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out first))
            return false;
        if (parts.Length == 1)
        {
            last = first;
            return true;
        }
        return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out last);
    }
}
