using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using VooDew.Core;

namespace VooDew.Tools;

/// <summary>Holds a test event before each command until the player asks for the next one.</summary>
internal sealed class StepMode
{
    public static bool IsOn { get; set; }

    /// <summary>The last command index allowed to run in <see cref="Tracked"/>.</summary>
    private static int AllowedUpTo;
    private static Event? Tracked;

    private readonly SButton Key;

    public StepMode(IModHelper helper, Harmony harmony, SButton key)
    {
        Key = key;
        harmony.Patch(AccessTools.Method(typeof(Event), "CheckForNextCommand"), prefix: new HarmonyMethod(typeof(StepMode), nameof(BeforeNextCommand)));
        helper.Events.Display.Rendered += OnRendered;
    }

    /// <summary>Lets the next command run. Returns false if no test event is waiting.</summary>
    public static bool Next()
    {
        if (!IsOn || Tracked == null || Game1.CurrentEvent != Tracked)
            return false;
        AllowedUpTo = Tracked.CurrentCommand;
        return true;
    }

    private static bool BeforeNextCommand(Event __instance)
    {
        if (!IsOn || __instance.id != EventPlayer.TestEventId)
            return true;
        if (Tracked != __instance)
        {
            // Setup ends on the first command after the header, so the first pause comes before it runs.
            Tracked = __instance;
            AllowedUpTo = EventScript.HeaderLength - 1;
        }
        return __instance.CurrentCommand <= AllowedUpTo;
    }

    private void OnRendered(object? sender, RenderedEventArgs e)
    {
        if (!IsOn || Tracked == null || Game1.CurrentEvent != Tracked || Tracked.CurrentCommand <= AllowedUpTo)
            return;

        string next = Tracked.GetCurrentCommand() ?? "";
        if (next.Length > 80)
            next = next[..77] + "...";
        string text = I18n.Get("step.overlay", new { command = next, key = Key });
        Vector2 size = Editor.EditorFont.Small.MeasureString(text);
        IClickableMenu.drawTextureBox(e.SpriteBatch, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
            16, 16, (int)size.X + 40, (int)size.Y + 36, Color.White, drawShadow: false);
        Utility.drawTextWithShadow(e.SpriteBatch, text, Editor.EditorFont.Small, new Vector2(36, 34), Game1.textColor);
    }
}
