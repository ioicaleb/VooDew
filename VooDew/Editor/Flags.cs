namespace VooDew.Editor;

// The true/false arguments, which the form shows as a button that flips between yes and no instead of a text box.
// Defaults are the game's (1.6.15): a box left blank means the default, and it's only written out when the game
// needs it (it's required, or a later argument is filled in).
internal static class Flags
{
    public readonly record struct Flag(bool Default, bool Required);

    private static readonly Dictionary<(string Command, string Label), Flag> All = new(new KeyComparer())
    {
        [("move", "continue")] = new(false, false),
        [("advancedMove", "loop")] = new(false, true),
        [("animate", "flip")] = new(false, true),
        [("animate", "loop")] = new(false, true),
        [("faceDirection", "continue immediate")] = new(false, false),
        [("warp", "continue immediate")] = new(false, false),
        [("positionOffset", "continue immediately")] = new(false, false),
        [("globalFade", "continue event during fade")] = new(false, false),
        [("globalFadeToClear", "continue event during fade")] = new(false, false),
        [("changeToTemporaryMap", "should pan")] = new(true, false),
        [("addTemporaryActor", "is breather")] = new(true, false),
        [("showKissFrame", "flip")] = new(false, false),
        [("ignoreMovementAnimation", "ignore")] = new(true, false),
        [("hideShadow", "hide shadow")] = new(false, true),
        [("fork", "is translation key")] = new(false, false),
        [("broadcastEvent", "use local farmer")] = new(false, false),
        [("temporarySprite", "flipped")] = new(false, false),
        [("emote", "next command immediate")] = new(false, false),
        [("jump", "silent")] = new(false, false),
        [("stopSound", "immediate")] = new(true, false),
        [("addMailReceived", "add")] = new(true, false),
        [("eventSeen", "seen")] = new(true, false),
        [("questionAnswered", "seen")] = new(true, false),
        [("glow", "hold")] = new(false, false),
        [("itemAboveHead", "show message")] = new(true, false),
        [("SendMail", "in mailbox today")] = new(false, false),
        [("showFrame", "flip")] = new(false, false),
        [("extendSourceRect", "keep size when frames change")] = new(false, false),
        [("temporaryAnimatedSprite", "flicker")] = new(false, true),
        [("temporaryAnimatedSprite", "flip")] = new(false, true),
    };

    public static Flag? For(string command, string label) => All.TryGetValue((command, label), out Flag flag) ? flag : null;

    // What a box's text means: blank is the default. null if it's something other than true or false.
    public static bool? Read(string text, Flag flag) =>
        text.Trim().Length == 0 ? flag.Default : bool.TryParse(text.Trim(), out bool value) ? value : null;

    private sealed class KeyComparer : IEqualityComparer<(string Command, string Label)>
    {
        public bool Equals((string Command, string Label) a, (string Command, string Label) b) =>
            a.Command.Equals(b.Command, StringComparison.OrdinalIgnoreCase) && a.Label == b.Label;

        public int GetHashCode((string Command, string Label) key) =>
            HashCode.Combine(key.Command.ToLowerInvariant(), key.Label);
    }
}
