namespace VooDew.Core;

/// <summary>
/// All text a player sees, read from i18n/&lt;language&gt;/*.json. Core code doesn't reference SMAPI, so the mod connects
/// SMAPI's translations at startup. Outside the game (in tests) the key itself is returned.
/// </summary>
public static class I18n
{
    public static Func<string, object?, string> Translator { get; set; } = (key, _) => key;

    /// <summary>Gets a translation. Tokens fill in {{name}} placeholders, like <c>new { name = "Lewis" }</c>.</summary>
    public static string Get(string key, object? tokens = null) => Translator(key, tokens);

    /// <summary>A command or trigger argument label. Labels are keyed by their English text, which the editor also uses internally.</summary>
    public static string Arg(string label) => Get("arg." + label);

    /// <summary>The name of a facing direction: 0 up, 1 right, 2 down, 3 left.</summary>
    public static string Facing(int facing) => Get("facing." + (facing & 3));
}
