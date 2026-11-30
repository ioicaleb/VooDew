using System.Text.Json;
using Flipbook;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using VooDew.Core;

namespace VooDew.Editor;

/// <summary>
/// Named animations for the editor. With Flipbook installed, Flipbook plays them and VooDew hands it the tool's unsaved
/// animations. Without it, VooDew stands in: it registers playAnimation and loads Flipbook's asset itself, from the same
/// code (see tools/sync_flipbook.py), so creators only need VooDew. Players of the finished mod need Flipbook, which
/// 'voodew export' adds to the pack's manifest.
/// </summary>
internal sealed class AnimationLibrary
{
    public const string FlipbookId = "ioicaleb.flipbook";

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private IFlipbookApi? Flipbook;

    /// <summary>Unsaved animations from the tool, by short name.</summary>
    private Dictionary<string, AnimationData> Drafts = new();

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public AnimationLibrary(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.Content.AssetRequested += OnAssetRequested;
    }

    /// <summary>Where the tool saves animations. Outside the mod folder, so updating VooDew can't delete them.</summary>
    private static string DraftPath => Path.Combine(Constants.DataPath, "VooDew", "animations.json");

    /// <summary>Where Flipbook 0.1 (then named Animator) saved them, before the tool moved to VooDew.</summary>
    private static string OldDraftPath => Path.Combine(Constants.DataPath, "Animator", "animations.json");

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        if (!File.Exists(DraftPath) && File.Exists(OldDraftPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DraftPath)!);
            File.Copy(OldDraftPath, DraftPath);
        }
        Drafts = ReadDrafts();

        Flipbook = Helper.ModRegistry.GetApi<IFlipbookApi>(FlipbookId);
        if (Flipbook != null)
            Flipbook.SetDrafts(JsonSerializer.Serialize(Drafts));
        else
            Event.RegisterCommand("playAnimation", (@event, args, context) => AnimationPlayer.Play(@event, args, context, Load()));
    }

    /// <summary>Stands in for Flipbook's asset when Flipbook isn't installed.</summary>
    private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        if (Flipbook != null || Helper.ModRegistry.IsLoaded(FlipbookId) || !e.NameWithoutLocale.IsEquivalentTo(AnimationPlayer.AssetName))
            return;
        e.LoadFrom(() => new Dictionary<string, AnimationData>(), AssetLoadPriority.Exclusive);
        e.Edit(asset =>
        {
            var data = asset.AsDictionary<string, AnimationData>().Data;
            foreach ((string name, AnimationData animation) in Drafts)
                data.TryAdd(AnimationParser.DraftPrefix + name, animation);
        }, AssetEditPriority.Early);
    }

    private Dictionary<string, AnimationData> Load() => Helper.GameContent.Load<Dictionary<string, AnimationData>>(AnimationPlayer.AssetName);

    /// <summary>Every animation that can be played, by ID.</summary>
    public IEnumerable<string> Ids() => Flipbook?.GetAnimationIds() ?? Load().Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Finds an animation the way playAnimation does.</summary>
    public bool TryGet(string name, out string id, out AnimationData? data, out string error)
    {
        if (Flipbook != null)
        {
            string? json = Flipbook.GetAnimation(name, out string found);
            data = json == null ? null : JsonSerializer.Deserialize<AnimationData>(json);
            id = data == null ? name : found;
            error = data == null ? found : "";
            return data != null;
        }
        return AnimationParser.TryFind(Load(), name, out id, out data, out error);
    }

    /// <summary>Whether an animation ID is an unsaved one from the tool.</summary>
    public static bool IsDraft(string id) => id.StartsWith(AnimationParser.DraftPrefix, StringComparison.Ordinal);

    /// <summary>The short name players type after playAnimation.</summary>
    public static string ShortName(string id) => id[(id.LastIndexOf('_') + 1)..];

    // ---------- the tool ----------

    /// <summary>Opens the animation tool on a villager's sprite sheet, optionally editing an existing animation.</summary>
    public bool TryOpenTool(string actorName, string? animation, Action? onClosed, out string error)
    {
        if (!Context.IsWorldReady)
        {
            error = I18n.Get("tool.need_world");
            return false;
        }
        string? name = null;
        AnimationData? start = null;
        if (animation != null)
        {
            // A name that isn't taken starts a new animation.
            name = TryGet(animation, out string id, out start, out _) ? ShortName(id) : animation;
        }

        // The farmer is drawn in layers, so the tool draws each frame through the game's farmer renderer.
        if (actorName.StartsWith("farmer", StringComparison.OrdinalIgnoreCase))
        {
            Game1.activeClickableMenu = new AnimationTool("farmer", null, 16, 32, name, start, SaveDraft)
            {
                exitFunction = onClosed == null ? null : () => onClosed()
            };
            error = "";
            return true;
        }

        // A villager in the world gives the right frame size; otherwise assume the usual 16x32 sheet.
        string actor = Game1.characterData.Keys.FirstOrDefault(k => k.Equals(actorName, StringComparison.OrdinalIgnoreCase)) ?? actorName;
        NPC? npc = Game1.getCharacterFromName(actor);
        Texture2D texture;
        int frameWidth = npc?.Sprite.SpriteWidth ?? 16, frameHeight = npc?.Sprite.SpriteHeight ?? 32;
        try
        {
            texture = npc?.Sprite.Texture ?? Game1.content.Load<Texture2D>($"Characters\\{actor}");
        }
        catch (Exception)
        {
            error = I18n.Get("tool.no_sheet", new { name = actorName });
            return false;
        }

        Game1.activeClickableMenu = new AnimationTool(actor, texture, frameWidth, frameHeight, name, start, SaveDraft)
        {
            exitFunction = onClosed == null ? null : () => onClosed()
        };
        error = "";
        return true;
    }

    private Dictionary<string, AnimationData> ReadDrafts()
    {
        if (!File.Exists(DraftPath))
            return new();
        try
        {
            // Flipbook 0.1 saved full IDs ("{{ModId}}_Name"); keep only the short name.
            return (JsonSerializer.Deserialize<Dictionary<string, AnimationData>>(File.ReadAllText(DraftPath)) ?? new())
                .GroupBy(p => ShortName(p.Key)).ToDictionary(g => g.Key, g => g.Last().Value);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            Monitor.Log(I18n.Get("log.tool_file_unreadable", new { path = DraftPath, error = ex.Message }), LogLevel.Warn);
            return new();
        }
    }

    /// <summary>Saves an animation from the tool, makes it playable right away, and copies its entry for pasting.</summary>
    private void SaveDraft(string name, AnimationData data)
    {
        if (File.Exists(DraftPath) && ReadDrafts().Count == 0 && new FileInfo(DraftPath).Length > 2)
        {
            Monitor.Log(I18n.Get("log.tool_file_bad", new { path = DraftPath }), LogLevel.Warn);
            File.Copy(DraftPath, DraftPath + ".bak", overwrite: true);
        }
        Drafts = ReadDrafts();
        Drafts[name] = data;
        Directory.CreateDirectory(Path.GetDirectoryName(DraftPath)!);
        File.WriteAllText(DraftPath, JsonSerializer.Serialize(Drafts, WriteOptions));

        if (Flipbook != null)
            Flipbook.SetDrafts(JsonSerializer.Serialize(Drafts));
        else
            Helper.GameContent.InvalidateCache(AnimationPlayer.AssetName);

        string id = "{{ModId}}_" + name;
        string entry = $"\"{id}\": {JsonSerializer.Serialize(data)}";
        DesktopClipboard.SetText(entry);
        Monitor.Log(I18n.Get("log.tool_saved", new { id, path = DraftPath, entry }), LogLevel.Info);
    }
}
