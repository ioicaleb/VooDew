using System.Reflection;

namespace Flipbook;

/// <summary>
/// Translatable text for Flipbook's shared code. Each call carries its English text, so the shared files work in any
/// mod that copies them (VooDew does): a mod plugs in its translations with <see cref="Translator"/>, and anything it
/// doesn't translate stays English. Flipbook's own translations are in i18n/default.json.
/// </summary>
public static class Text
{
    /// <summary>Returns the translation of a key with its tokens filled in, or null to use the English text.</summary>
    public static Func<string, object?, string?> Translator { get; set; } = (_, _) => null;

    /// <param name="key">The translation key.</param>
    /// <param name="english">The English text, with {{token}} placeholders.</param>
    /// <param name="tokens">An object whose properties fill in the placeholders.</param>
    public static string Get(string key, string english, object? tokens = null)
    {
        string? translated = Translator(key, tokens);
        if (translated != null)
            return translated;
        if (tokens != null)
        {
            foreach (PropertyInfo property in tokens.GetType().GetProperties())
                english = english.Replace("{{" + property.Name + "}}", property.GetValue(tokens)?.ToString());
        }
        return english;
    }
}
