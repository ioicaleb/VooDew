using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using VooDew.Core;

namespace VooDew.Tools;

/// <summary>
/// A tile grid over the map. Left-click copies the tile's coordinates; with an actor chosen, it places them there and
/// copies their header line instead. Right-click turns the actor.
/// </summary>
internal sealed class PickMode
{
    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;

    public bool IsOn { get; private set; }
    private string? Actor;
    private int Facing = 2;

    /// <summary>Set when the editor menu asked for a tile. The next left-click goes to it, then pick mode turns off.</summary>
    private Action<int, int, int>? OnPicked;
    private Action? OnCancel;

    /// <summary>The messages on screen, removed once a tile is picked. They'd stay behind the menu, since the game only
    /// fades messages while no menu is open.</summary>
    private readonly List<HUDMessage> Prompts = new();

    public PickMode(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
        helper.Events.Display.RenderedWorld += OnRenderedWorld;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Turn(false, null);
    }

    /// <summary>Turns pick mode on or off. An actor name makes clicks place that actor.</summary>
    public void Turn(bool on, string? actor)
    {
        IsOn = on;
        Actor = on ? actor : null;
        Facing = 2;
        OnPicked = null;
        OnCancel = null;
        foreach (HUDMessage prompt in Prompts)
            Game1.hudMessages.Remove(prompt);
        Prompts.Clear();
    }

    /// <summary>Picks one tile for the editor menu, then calls back with the tile and facing.</summary>
    public void PickFor(string? actor, int facing, Action<int, int, int> onPicked, Action onCancel, string? warning = null)
    {
        Turn(true, actor);
        Facing = facing;
        OnPicked = onPicked;
        OnCancel = onCancel;
        // No type or icon, or the game merges repeats into an older message that couldn't be removed here.
        if (warning != null)
            Prompts.Add(new HUDMessage(warning) { noIcon = true });
        Prompts.Add(new HUDMessage(actor == null ? I18n.Get("pick.click_tile") : I18n.Get("pick.click_actor", new { actor })) { noIcon = true });
        foreach (HUDMessage prompt in Prompts)
            Game1.addHUDMessage(prompt);
    }

    public string Describe() => !IsOn ? I18n.Get("pick.off")
        : Actor == null ? I18n.Get("pick.on")
        : I18n.Get("pick.on_actor", new { actor = Actor });

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!IsOn || !Context.IsWorldReady || Game1.activeClickableMenu != null)
            return;
        if (e.Button == SButton.Escape && OnCancel is { } cancel)
        {
            Helper.Input.Suppress(e.Button);
            Turn(false, null);
            cancel();
            return;
        }
        if (e.Button == SButton.MouseRight && Actor != null)
        {
            Helper.Input.Suppress(e.Button);
            Facing = (Facing + 1) % 4;
            return;
        }
        if (e.Button != SButton.MouseLeft)
            return;

        // While the screen fades in, the camera can still move under the cursor.
        if (EventPlayer.IsChangingScreens)
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        Helper.Input.Suppress(e.Button);
        int x = (int)e.Cursor.Tile.X, y = (int)e.Cursor.Tile.Y;
        string text = Actor == null ? $"{x} {y}" : $"{Actor} {x} {y} {Facing}";
        if (Actor != null)
            Place(x, y);
        if (OnPicked is { } callback)
        {
            int facing = Facing;
            Turn(false, null);
            callback(x, y, facing);
            return;
        }
        DesktopClipboard.SetText(text);
        Game1.addHUDMessage(new HUDMessage(I18n.Get("pick.copied", new { text })) { noIcon = true });
        Monitor.Log($"{Game1.currentLocation.Name}: {text}", LogLevel.Info);
    }

    /// <summary>Moves the actor to the tile so the scene can be seen. Only in the sandbox, where nothing is saved.</summary>
    private void Place(int x, int y)
    {
        if (!Sandbox.IsActive || Game1.eventUp)
            return;
        if (Actor!.Equals("farmer", StringComparison.OrdinalIgnoreCase))
        {
            Game1.player.setTileLocation(new Vector2(x, y));
            Game1.player.faceDirection(Facing);
        }
        else if (Game1.getCharacterFromName(Actor) is { } npc)
        {
            npc.Halt();
            npc.controller = null;
            Game1.warpCharacter(npc, Game1.currentLocation, new Vector2(x, y));
            npc.faceDirection(Facing);
        }
    }

    private void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
    {
        if (!IsOn || !Context.IsWorldReady)
            return;

        SpriteBatch b = e.SpriteBatch;
        xTile.Dimensions.Rectangle view = Game1.viewport;
        int firstX = view.X / Game1.tileSize, firstY = view.Y / Game1.tileSize;
        int lastX = (view.X + view.Width) / Game1.tileSize + 1, lastY = (view.Y + view.Height) / Game1.tileSize + 1;
        Color line = Color.Black * 0.3f;
        for (int x = firstX; x <= lastX; x++)
            b.Draw(Game1.staminaRect, new Rectangle(x * Game1.tileSize - view.X, 0, 1, view.Height), line);
        for (int y = firstY; y <= lastY; y++)
            b.Draw(Game1.staminaRect, new Rectangle(0, y * Game1.tileSize - view.Y, view.Width, 1), line);

        Vector2 tile = Game1.currentCursorTile;
        Vector2 pixel = Game1.GlobalToLocal(view, tile * Game1.tileSize);
        b.Draw(Game1.staminaRect, new Rectangle((int)pixel.X, (int)pixel.Y, Game1.tileSize, Game1.tileSize), Color.Yellow * 0.35f);
        string label = Actor == null ? $"{tile.X} {tile.Y}" : $"{Actor} {tile.X} {tile.Y} ({I18n.Facing(Facing)})";
        Utility.drawTextWithShadow(b, label, Editor.EditorFont.Small, pixel + new Vector2(Game1.tileSize + 4, 0), Color.White);
    }
}
