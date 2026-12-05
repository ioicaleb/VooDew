namespace VooDew.Core;

// All text a player sees, read from i18n/<language>/*.json. Core code doesn't reference SMAPI, so the mod connects
// SMAPI's translations at startup. Outside the game (in tests) the key itself is returned.
public static class I18n
{
    public static Func<string, object?, string> Translator { get; set; } = (key, _) => key;

    // Gets a translation. Tokens fill in {{name}} placeholders, like new { name = "Lewis" }.
    public static string Get(string key, object? tokens = null) => Translator(key, tokens);

    // A command or trigger argument label. Labels are keyed by their English text, which the editor also uses internally.
    // Whether the key has a translation; SMAPI shows "(no translation:key)" for a missing one.
    public static bool Has(string key) => !Get(key).StartsWith("(no translation", StringComparison.Ordinal);

    public static string Arg(string label) => Get("arg." + label);

    // The name of a facing direction: 0 up, 1 right, 2 down, 3 left.
    public static string Facing(int facing) => Get("facing." + (facing & 3));
}
