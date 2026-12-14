using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace VooDew.Core;

// Warps to an event's location, plays it, and returns the player afterward.
public sealed class EventPlayer
{
    public const string TestEventId = "ioicaleb.voodew_TestEvent";

    // The game finishes its header setup by moving to this command.
    private const int FirstCommandAfterSetup = 3;

    // How long a test may wait to start, in ticks (about ten seconds), before it's cancelled.
    private const int StartTimeout = 600;

    // The game leaves isWarping on after a warp to a location that doesn't exist, so a request must be pending too.
    private static bool IsWarping => Game1.isWarping && Game1.locationRequest != null;

    // Whether the screen is fading or the player is still warping.
    public static bool IsChangingScreens => IsWarping || Game1.fadeToBlack || Game1.globalFade;

    private readonly IMonitor Monitor;
    private readonly IModHelper Helper;

    // The draft's branches by event asset (Data/Events/<location>), added while a test runs so switchEvent and fork find them.
    private Dictionary<string, Dictionary<string, string>> Branches = new(StringComparer.OrdinalIgnoreCase);
    private int WaitedTicks;
    private PendingPlay? Pending;
    private ReturnPoint? Return;
    private Event? Active;
    private bool ExitLocationSet;

    // Runs once the test is over and the player is back, such as reopening the editor it was started from.
    private Action? OnFinished;
    private bool Returning;

    // Locations whose map tiles a test changes (changeMapTile, removeTile). The sandbox's day never ends, so the game
    // never reloads them: each is reloaded when the test is over, or the change would show in every later test.
    private static readonly string[] MapChangingCommands = { "changeMapTile", "removeTile" };
    private readonly HashSet<string> ChangedMaps = new(StringComparer.OrdinalIgnoreCase);

    public EventPlayer(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
        helper.Events.Content.AssetRequested += OnAssetRequested;
    }

    private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        foreach ((string name, Dictionary<string, string> entries) in Branches)
        {
            if (!e.NameWithoutLocale.IsEquivalentTo(name))
                continue;
            e.Edit(asset =>
            {
                IDictionary<string, string> data = asset.AsDictionary<string, string>().Data;
                foreach ((string key, string script) in entries)
                    data[key] = script;
            }, AssetEditPriority.Late);
        }
    }

    // Swaps the branches in the game's events, reloading the events they leave and the ones they go into.
    private void SetBranches(EventScript? script)
    {
        List<string> old = Branches.Keys.ToList();
        Branches = new(StringComparer.OrdinalIgnoreCase);
        foreach (EventScript.Branch branch in script?.Branches() ?? new())
        {
            string asset = $"Data/Events/{branch.Location}";
            if (!Branches.TryGetValue(asset, out Dictionary<string, string>? entries))
                Branches[asset] = entries = new();
            entries[branch.Key] = branch.Script;
        }
        foreach (string asset in old.Concat(Branches.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            Helper.GameContent.InvalidateCache(a => a.NameWithoutLocale.IsEquivalentTo(asset));
    }

    public bool IsBusy => Pending != null || Active != null || Returning;

    public void Play(EventScript script, int fromCommand, Action? onFinished = null)
    {
        // A new test replaces one that's still on its way back, along with what it would have reopened.
        OnFinished = onFinished;
        Returning = false;
        Return ??= new ReturnPoint(Game1.currentLocation.NameOrUniqueName, Game1.player.TilePoint, Game1.player.FacingDirection);
        Pending = new PendingPlay(script.Location, script.ToGameScript(fromCommand));
        SetBranches(script);
        WaitedTicks = 0;
        foreach (ScriptCommand command in script.Commands.Where(c => MapChangingCommands.Any(m => m.Equals(c.Name, StringComparison.OrdinalIgnoreCase))))
            ChangedMaps.Add(script.LocationAt(command.Index));

        if (!Game1.currentLocation.Name.Equals(script.Location, StringComparison.OrdinalIgnoreCase))
        {
            Point tile = StartTile(script);
            Game1.warpFarmer(script.Location, tile.X, tile.Y, false);
        }
    }

    // Ends the test through the game's skip path, without applying the event's skip rewards.
    // Takes back what the running test would do when it ends (like reopening the editor), so a replay can do it instead.
    public Action? TakeOnFinished()
    {
        Action? done = OnFinished;
        OnFinished = null;
        return done;
    }

    public void Stop()
    {
        Pending = null;
        if (Active != null && Game1.CurrentEvent == Active)
        {
            // A cutscene minigame (the board game, the plane ride...) holds the event until it ends, and most can't be
            // quit, so close it first or the skip waits behind it.
            if (Game1.currentMinigame != null)
            {
                Game1.currentMinigame.unload();
                Game1.currentMinigame = null;
            }
            Active.actionsOnSkip = null;
            Active.skipped = true;
            Active.skipEvent();
        }
        else if (Return != null)
        {
            Finish();
        }
    }

    public void Reset()
    {
        if (Branches.Count > 0)
            SetBranches(null);
        Pending = null;
        Return = null;
        Active = null;
        ExitLocationSet = false;
        OnFinished = null;
        Returning = false;
    }

    public void Update()
    {
        // Opens as soon as the warp back is done. The fade-in carries on behind the menu, since the game keeps
        // updating fades and warps while a menu is open.
        if (Returning)
        {
            if (Game1.CurrentEvent == null && !Game1.eventUp && !IsWarping && Game1.activeClickableMenu == null)
            {
                Returning = false;
                Action? done = OnFinished;
                OnFinished = null;
                done?.Invoke();
            }
            return;
        }

        if (Active != null)
        {
            // The game records the return position during setup, so it must be replaced afterward.
            if (!ExitLocationSet && Return is { } back && Game1.CurrentEvent == Active && Active.CurrentCommand >= FirstCommandAfterSetup)
            {
                Active.setExitLocation(back.Location, back.Tile.X, back.Tile.Y);
                Game1.player.orientationBeforeEvent = back.Facing;
                ExitLocationSet = true;
            }
            // When the editor is coming back, there's no need to wait for the player to be able to move again.
            if (Game1.CurrentEvent == null && (Context.IsPlayerFree || (OnFinished != null && !Game1.eventUp)))
                Finish();
            return;
        }

        if (Pending == null)
            return;
        bool arrived = Game1.currentLocation?.Name.Equals(Pending.Location, StringComparison.OrdinalIgnoreCase) == true;
        if (!arrived || !Context.IsPlayerFree || IsWarping || Game1.eventUp || Game1.eventOver)
        {
            // Never wait forever: a stuck test would block every later one.
            // The game stands still while its window isn't active, so that time doesn't count.
            if (Game1.game1.IsActiveNoOverlay && ++WaitedTicks > StartTimeout)
            {
                Monitor.Log(I18n.Get(arrived ? "error.start_timeout" : "error.never_arrived", new { location = Pending.Location }), LogLevel.Error);
                Stop();
            }
            return;
        }

        string script = Pending.Script;
        string asset = $"Data/Events/{Pending.Location}";
        Pending = null;
        try
        {
            Active = new Event(script, asset, TestEventId, Game1.player) { markEventSeen = false };
            Game1.currentLocation!.startEvent(Active);
        }
        catch (Exception ex)
        {
            Monitor.Log(I18n.Get("log.start_failed", new { error = ex.Message }), LogLevel.Error);
            Monitor.Log(ex.ToString(), LogLevel.Trace);
            Finish();
        }
    }

    private void Finish()
    {
        // If the game never took over the exit, return the player directly.
        if (!ExitLocationSet && Return is { } back
            && (!Game1.currentLocation.NameOrUniqueName.Equals(back.Location, StringComparison.OrdinalIgnoreCase) || Game1.player.TilePoint != back.Tile))
        {
            Game1.warpFarmer(back.Location, back.Tile.X, back.Tile.Y, back.Facing);
        }
        Return = null;
        Active = null;
        ExitLocationSet = false;
        if (Branches.Count > 0)
            SetBranches(null);
        foreach (string name in ChangedMaps)
        {
            if (Game1.getLocationFromName(name)?.mapPath.Value is { } map)
                Helper.GameContent.InvalidateCache(map);
        }
        ChangedMaps.Clear();
        Returning = OnFinished != null;
        Monitor.Log(I18n.Get("log.test_finished"), LogLevel.Info);
    }

    private static Point StartTile(EventScript script)
    {
        if (script.Commands.Count > 1)
        {
            IReadOnlyList<string> tokens = script.Commands[1].Tokens;
            if (tokens.Count >= 2 && int.TryParse(tokens[0], out int x) && int.TryParse(tokens[1], out int y) && x >= 0 && y >= 0)
                return new Point(x, y);
        }
        return Point.Zero;
    }

    private sealed record PendingPlay(string Location, string Script);

    private sealed record ReturnPoint(string Location, Point Tile, int Facing);
}
