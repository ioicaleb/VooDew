using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace Flipbook;

// Adds content packs' emote bubbles below the game's own in TileSheets/emotes. The game then draws them like any
// emote, over anyone's head, by the number of their first frame. VooDew keeps a copy (see AnimationPlayer.cs).
public static class EmoteSheet
{
    // The asset content packs add emotes to.
    public const string AssetName = "Mods/ioicaleb.flipbook/Emotes";

    private const string GameSheet = "TileSheets/emotes";
    private const int FrameSize = 16;
    private const int FramesPerEmote = 4;

    private static IModHelper? helper;

    // Each emote's first frame in the game's sheet, and the textures they came from.
    private static readonly Dictionary<string, int> Bubbles = new();
    private static readonly Dictionary<string, string> Errors = new();
    private static readonly HashSet<string> Textures = new(StringComparer.OrdinalIgnoreCase);

    // Whether emotes or their art changed since the sheet was built.
    private static bool stale;

    // Call once, when the mod loads.
    public static void Connect(IModHelper modHelper)
    {
        helper = modHelper;
        helper.Events.Content.AssetRequested += OnAssetRequested;
        helper.Events.Content.AssetsInvalidated += OnAssetsInvalidated;
        helper.Events.GameLoop.GameLaunched += (_, _) => stale = true;
        helper.Events.GameLoop.UpdateTicked += (_, _) => Refresh();
    }

    public static Dictionary<string, EmoteData> Load() =>
        helper?.GameContent.Load<Dictionary<string, EmoteData>>(AssetName) ?? new();

    // Finds an emote by full ID, or by its short name after the last underscore if that's unique.
    public static bool TryFind(string name, out string id, out EmoteData? data, out string error)
    {
        Dictionary<string, EmoteData> emotes = Load();
        List<string> matches = AnimationParser.Match(emotes, name);
        bool found = matches.Count == 1;
        id = found ? matches[0] : name;
        data = found ? emotes[id] : null;
        error = matches.Count switch
        {
            0 => Text.Get("emotes.none", "no emote named '{{name}}'", new { name }),
            1 => "",
            _ => Text.Get("emotes.many", "'{{name}}' matches more than one emote, so use its full ID: {{matches}}", new { name, matches = string.Join(", ", matches) })
        };
        return found;
    }

    // The number to pass to the game's doEmote, or null if the emote is only an animation.
    public static bool TryGetBubble(string id, EmoteData data, out int? bubble, out string error)
    {
        Refresh();
        bubble = null;
        error = "";
        if (string.IsNullOrWhiteSpace(data.Texture))
        {
            if (!string.IsNullOrWhiteSpace(data.Animation))
                return true;
            error = Text.Get("emotes.empty", "it needs a Texture, an Animation, or both");
            return false;
        }
        if (Bubbles.TryGetValue(id, out int index))
        {
            bubble = index;
            return true;
        }
        error = Errors.TryGetValue(id, out string? reason) ? reason
            : Text.Get("emotes.not_loaded", "its bubble isn't loaded yet");
        return false;
    }

    private static void Refresh()
    {
        if (!stale || helper == null)
            return;
        stale = false;
        helper.GameContent.InvalidateCache(GameSheet);
    }

    private static void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(AssetName))
            e.LoadFrom(() => new Dictionary<string, EmoteData>(), AssetLoadPriority.Exclusive);
        // Added after other mods' edits, so it goes below anything they add and their numbers don't move.
        else if (e.NameWithoutLocale.IsEquivalentTo(GameSheet))
            e.Edit(asset => AddBubbles(asset.AsImage()), AssetEditPriority.Late + 1000);
    }

    private static void OnAssetsInvalidated(object? sender, AssetsInvalidatedEventArgs e)
    {
        if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo(AssetName) || Textures.Any(t => name.IsEquivalentTo(t))))
            stale = true;
    }

    private static void AddBubbles(IAssetDataForImage sheet)
    {
        Bubbles.Clear();
        Errors.Clear();
        Textures.Clear();

        int columns = sheet.Data.Width / FrameSize;
        int gameRows = sheet.Data.Height / FrameSize;
        int nextRow = gameRows;
        var placed = new Dictionary<(string Texture, int Row), int>();
        var toAdd = new List<(Texture2D Texture, int Row, int Index)>();

        // In a fixed order, so the numbers don't depend on which pack loaded first.
        foreach ((string id, EmoteData data) in Load().OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(data.Texture))
                continue;

            string name = helper!.GameContent.ParseAssetName(data.Texture).Name;
            // One of the game's own bubbles. Row 0 is the bubble opening.
            if (name.Equals(helper.GameContent.ParseAssetName(GameSheet).Name, StringComparison.OrdinalIgnoreCase))
            {
                if (data.Row >= 1 && data.Row * FramesPerEmote < gameRows * columns)
                    Bubbles[id] = data.Row * FramesPerEmote;
                else
                    Errors[id] = NoRow(data);
                continue;
            }

            Textures.Add(name);
            if (placed.TryGetValue((name.ToLowerInvariant(), data.Row), out int existing))
            {
                Bubbles[id] = existing;
                continue;
            }

            Texture2D texture;
            try
            {
                texture = helper.GameContent.Load<Texture2D>(name);
            }
            catch (Exception)
            {
                Errors[id] = Text.Get("emotes.no_texture", "its texture '{{texture}}' couldn't be loaded", new { texture = data.Texture });
                continue;
            }
            if (data.Row < 0 || texture.Width < FrameSize * FramesPerEmote || (data.Row + 1) * FrameSize > texture.Height)
            {
                Errors[id] = NoRow(data);
                continue;
            }

            int index = nextRow * columns;
            nextRow += (FramesPerEmote + columns - 1) / columns;
            Bubbles[id] = placed[(name.ToLowerInvariant(), data.Row)] = index;
            toAdd.Add((texture, data.Row, index));
        }

        if (toAdd.Count == 0)
            return;
        sheet.ExtendImage(sheet.Data.Width, nextRow * FrameSize);
        foreach ((Texture2D texture, int row, int index) in toAdd)
        {
            for (int i = 0; i < FramesPerEmote; i++)
            {
                sheet.PatchImage(texture,
                    new Rectangle(i * FrameSize, row * FrameSize, FrameSize, FrameSize),
                    new Rectangle((index + i) % columns * FrameSize, (index + i) / columns * FrameSize, FrameSize, FrameSize));
            }
        }
    }

    private static string NoRow(EmoteData data) => Text.Get("emotes.no_row",
        "'{{texture}}' has no row {{row}} of four 16x16 frames", new { texture = data.Texture, row = data.Row });
}
