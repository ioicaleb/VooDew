using System.Reflection;

namespace Flipbook;

// Translatable text for Flipbook's shared code. Each call carries its English text, so the shared files work in any
// mod that copies them (VooDew does): a mod plugs in its translations with Translator, and anything it
// doesn't translate stays English. Flipbook's own translations are in i18n/default.json.
public static class Text
{
    // Returns the translation of a key with its tokens filled in, or null to use the English text.
    public static Func<string, object?, string?> Translator { get; set; } = (_, _) => null;

    // key: The translation key.
    // english: The English text, with {{token}} placeholders.
    // tokens: An object whose properties fill in the placeholders.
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
