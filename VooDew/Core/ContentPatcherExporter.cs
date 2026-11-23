using System.Text.Encodings.Web;
using System.Text.Json;

namespace VooDew.Core;

/// <summary>Writes an event as a Content Patcher content.json.</summary>
public static class ContentPatcherExporter
{
    public const string Format = "2.0.0";

    public static string ToJson(EventScript script)
    {
        string key = string.IsNullOrWhiteSpace(script.Conditions) ? script.Id : $"{script.Id}/{script.Conditions}";
        var content = new
        {
            Format,
            Changes = new[]
            {
                new
                {
                    Action = "EditData",
                    Target = $"Data/Events/{script.Location}",
                    Entries = new Dictionary<string, string> { [key] = script.ToGameScript() }
                }
            }
        };
        return JsonSerializer.Serialize(content, new JsonSerializerOptions
        {
            WriteIndented = true,
            // Keeps quotes and apostrophes in dialogue readable in the exported file.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
