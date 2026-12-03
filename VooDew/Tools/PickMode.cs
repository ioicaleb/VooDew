using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using VooDew.Core;

namespace VooDew.Tools;

// A tile grid over the map. Left-click copies the tile's coordinates; with an actor chosen, it places them there and
// copies their header line instead. Right-click turns the actor.
internal sealed class PickMode
{
    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;

    public bool IsOn { get; private set; }
    private string? Actor;
    private int Facing = 2;

    // Set when the editor menu asked for a tile. The next left-click goes to it, then pick mode turns off.
    private Action<int, int, int>? OnPicked;
    private Action? OnCancel;

    // Picking where an event's camera goes. The first click moves the camera there to show what the event will
    // show; clicking that same tile again uses it.
    private bool CameraPick;
    private Point? CameraPreview;

    // The event's maps, when there are several to move between, and which one the scene is on.
    private List<string> Maps = new();
    private string? SceneMap;
    private Action<string>? GoTo;
    private Rectangle PreviousArrow, NextArrow;

    // The messages on screen, removed once a tile is picked. They'd stay behind the menu, since the game only
    // fades messages while no menu is open.
    private readonly List<HUDMessage> Prompts = new();

    // Where each villager moved by Place stood before, so they can be put back. Sandbox time is frozen, so their
    // schedules would never move them back on their own.
    private readonly Dictionary<NPC, (GameLocation Location, Vector2 Tile, int Facing)> Moved = new();

    public PickMode(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
        helper.Events.Display.RenderedWorld += OnRenderedWorld;
        helper.Events.Display.RenderedHud += OnRenderedHud;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            Moved.Clear();
            Turn(false, null);
        };
    }

    // Puts every villager moved by Place back where they were.
    public void RestoreMoved()
    {
        if (Game1.eventUp || !Context.IsWorldReady)
            return;
        foreach ((NPC npc, (GameLocation location, Vector2 tile, int facing)) in Moved)
        {
            npc.Halt();
            Game1.warpCharacter(npc, location, tile);
            npc.faceDirection(facing);
        }
        Moved.Clear();
    }

    // Turns pick mode on or off. An actor name makes clicks place that actor.
    public void Turn(bool on, string? actor)
    {
        // Turned off by hand rather than by the editor finishing a pick: the scene is done with.
        if (!on && IsOn && OnPicked == null && OnCancel == null)
            RestoreMoved();
        if (CameraPreview != null)
            Game1.viewportFreeze = false;
        CameraPick = false;
        CameraPreview = null;
        IsOn = on;
        Actor = on ? actor : null;
        Facing = 2;
        OnPicked = null;
        OnCancel = null;
        Maps = new();
        GoTo = null;
        PreviousArrow = NextArrow = Rectangle.Empty;
        foreach (HUDMessage prompt in Prompts)
            Game1.hudMessages.Remove(prompt);
        Prompts.Clear();
    }

    // Picks one tile for the editor menu, then calls back with the tile and facing.
    // cameraStart: for a camera pick, the spot it's set to now, which is shown first.
    public void PickFor(string? actor, int facing, Action<int, int, int> onPicked, Action onCancel, string? warning = null, bool camera = false,
        Point? cameraStart = null)
    {
        Turn(true, actor);
        CameraPick = camera;
        Facing = facing;
        OnPicked = onPicked;
        OnCancel = onCancel;
        // No type or icon, or the game merges repeats into an older message that couldn't be removed here.
        if (warning != null)
            Prompts.Add(new HUDMessage(warning) { noIcon = true });
        Prompts.Add(new HUDMessage(camera ? I18n.Get("pick.click_camera") : actor == null ? I18n.Get("pick.click_tile") : I18n.Get("pick.click_actor", new { actor })) { noIcon = true });
        foreach (HUDMessage prompt in Prompts)
            Game1.addHUDMessage(prompt);
        // Starts from the view the camera has now, when that's a spot on this map rather than off screen.
        if (camera && cameraStart is { } start && start.X >= 0 && start.Y >= 0
            && start.X * Game1.tileSize < Game1.currentLocation.Map.DisplayWidth && start.Y * Game1.tileSize < Game1.currentLocation.Map.DisplayHeight)
            ShowCamera(start.X, start.Y, sound: false);
    }

    // Adds arrows for moving between the event's maps, if it has more than one.
    public void OfferMaps(List<string> maps, string? sceneMap, Action<string> goTo)
    {
        if (maps.Count < 2)
            return;
        Maps = maps;
        SceneMap = sceneMap;
        GoTo = goTo;
    }

    private int MapIndex => Maps.FindIndex(m => m.Equals(Game1.currentLocation.Name, StringComparison.OrdinalIgnoreCase));

    private void ChangeMap(int by)
    {
        if (EventPlayer.IsChangingScreens)
            return;
        int at = MapIndex;
        Game1.playSound("shwip");
        GoTo?.Invoke(Maps[at < 0 ? 0 : (at + by + Maps.Count) % Maps.Count]);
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
        if (Maps.Count > 1)
        {
            Point mouse = new(Game1.getMouseX(true), Game1.getMouseY(true));
            bool click = e.Button == SButton.MouseLeft;
            int by = e.Button == SButton.Left || (click && PreviousArrow.Contains(mouse)) ? -1
                : e.Button == SButton.Right || (click && NextArrow.Contains(mouse)) ? 1 : 0;
            if (by != 0)
            {
                Helper.Input.Suppress(e.Button);
                ChangeMap(by);
                return;
            }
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
        if (CameraPick && CameraPreview != new Point(x, y))
        {
            ShowCamera(x, y);
            return;
        }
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

    // Puts the camera where an event's "viewport x y" would, so the view can be checked before it's used.
    private void ShowCamera(int x, int y, bool sound = true)
    {
        CameraPreview = new Point(x, y);
        Game1.viewportFreeze = true;
        Game1.viewport.X = x * 64 + 32 - Game1.viewport.Width / 2;
        Game1.viewport.Y = y * 64 + 32 - Game1.viewport.Height / 2;
        // A map smaller than the screen is centered, as the game does.
        var map = Game1.currentLocation.Map;
        if (Game1.viewport.X > 0 && Game1.viewport.Width > map.DisplayWidth)
            Game1.viewport.X = (map.DisplayWidth - Game1.viewport.Width) / 2;
        if (Game1.viewport.Y > 0 && Game1.viewport.Height > map.DisplayHeight)
            Game1.viewport.Y = (map.DisplayHeight - Game1.viewport.Height) / 2;
        if (sound)
            Game1.playSound("shwip");
        foreach (HUDMessage prompt in Prompts)
            Game1.hudMessages.Remove(prompt);
        Prompts.Clear();
        Prompts.Add(new HUDMessage(I18n.Get("pick.camera_again", new { x, y })) { noIcon = true });
        Game1.addHUDMessage(Prompts[0]);
    }

    // Moves the actor to the tile so the scene can be seen. Only in the sandbox, where nothing is saved.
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
            if (!Moved.ContainsKey(npc) && npc.currentLocation != null)
                Moved[npc] = (npc.currentLocation, npc.Tile, npc.FacingDirection);
            npc.Halt();
            npc.controller = null;
            Game1.warpCharacter(npc, Game1.currentLocation, new Vector2(x, y));
            npc.faceDirection(Facing);
        }
    }

    // The map's name between two arrows, at the top of the screen. It's red on a map other than the scene's.
    private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
    {
        if (!IsOn || Maps.Count < 2 || Game1.activeClickableMenu != null)
            return;
        SpriteBatch b = e.SpriteBatch;
        string here = Game1.currentLocation.Name;
        bool elsewhere = SceneMap != null && !SceneMap.Equals(here, StringComparison.OrdinalIgnoreCase);
        int at = MapIndex;
        string label = at < 0 ? here : $"{here} ({at + 1}/{Maps.Count})";
        string note = elsewhere ? I18n.Get("pick.other_map", new { location = SceneMap, here }) : "";
        Vector2 size = Editor.EditorFont.Small.MeasureString(label);
        int width = Math.Max((int)size.X + 160, (int)Editor.EditorFont.Small.MeasureString(note).X + 48);
        int height = elsewhere ? 112 : 76;
        Rectangle box = new((Game1.uiViewport.Width - width) / 2, 112, width, height);
        IClickableMenu.drawTextureBox(b, box.X, box.Y, box.Width, box.Height, Color.White);
        Color color = elsewhere ? Color.DarkRed : Game1.textColor;
        b.DrawString(Editor.EditorFont.Small, label, new Vector2(box.Center.X - size.X / 2, box.Y + 22), color);
        if (elsewhere)
            b.DrawString(Editor.EditorFont.Small, note, new Vector2(box.X + 24, box.Y + 62), color);
        PreviousArrow = new Rectangle(box.X + 16, box.Y + 16, 48, 44);
        NextArrow = new Rectangle(box.Right - 64, box.Y + 16, 48, 44);
        b.Draw(Game1.mouseCursors, PreviousArrow, new Rectangle(352, 495, 12, 11), Color.White);
        b.Draw(Game1.mouseCursors, NextArrow, new Rectangle(365, 495, 12, 11), Color.White);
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

        // The camera's center, once a spot has been tried.
        if (CameraPreview is { } center)
        {
            Vector2 at = Game1.GlobalToLocal(view, new Vector2(center.X, center.Y) * Game1.tileSize);
            b.Draw(Game1.staminaRect, new Rectangle((int)at.X, (int)at.Y, Game1.tileSize, Game1.tileSize), Color.DeepSkyBlue * 0.45f);
        }

        Vector2 tile = Game1.currentCursorTile;
        Vector2 pixel = Game1.GlobalToLocal(view, tile * Game1.tileSize);
        b.Draw(Game1.staminaRect, new Rectangle((int)pixel.X, (int)pixel.Y, Game1.tileSize, Game1.tileSize), Color.Yellow * 0.35f);
        string label = Actor == null ? $"{tile.X} {tile.Y}" : $"{Actor} {tile.X} {tile.Y} ({I18n.Facing(Facing)})";
        Utility.drawTextWithShadow(b, label, Editor.EditorFont.Small, pixel + new Vector2(Game1.tileSize + 4, 0), Color.White);
    }
}
