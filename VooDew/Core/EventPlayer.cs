using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;

namespace VooDew.Core;

/// <summary>Warps to an event's location, plays it, and returns the player afterward.</summary>
public sealed class EventPlayer
{
    public const string TestEventId = "ioicaleb.voodew_TestEvent";

    /// <summary>The game finishes its header setup by moving to this command.</summary>
    private const int FirstCommandAfterSetup = 3;

    /// <summary>How long a test may wait to start, in ticks (about ten seconds), before it's cancelled.</summary>
    private const int StartTimeout = 600;

    /// <summary>The game leaves isWarping on after a warp to a location that doesn't exist, so a request must be pending too.</summary>
    private static bool IsWarping => Game1.isWarping && Game1.locationRequest != null;

    /// <summary>Whether the screen is fading or the player is still warping.</summary>
    public static bool IsChangingScreens => IsWarping || Game1.fadeToBlack || Game1.globalFade;

    private readonly IMonitor Monitor;
    private int WaitedTicks;
    private PendingPlay? Pending;
    private ReturnPoint? Return;
    private Event? Active;
    private bool ExitLocationSet;

    public EventPlayer(IMonitor monitor)
    {
        Monitor = monitor;
    }

    public bool IsBusy => Pending != null || Active != null;

    public void Play(EventScript script, int fromCommand)
    {
        Return ??= new ReturnPoint(Game1.currentLocation.NameOrUniqueName, Game1.player.TilePoint, Game1.player.FacingDirection);
        Pending = new PendingPlay(script.Location, script.ToGameScript(fromCommand));
        WaitedTicks = 0;

        if (!Game1.currentLocation.Name.Equals(script.Location, StringComparison.OrdinalIgnoreCase))
        {
            Point tile = StartTile(script);
            Game1.warpFarmer(script.Location, tile.X, tile.Y, false);
        }
    }

    /// <summary>Ends the test through the game's skip path, without applying the event's skip rewards.</summary>
    public void Stop()
    {
        Pending = null;
        if (Active != null && Game1.CurrentEvent == Active)
        {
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
        Pending = null;
        Return = null;
        Active = null;
        ExitLocationSet = false;
    }

    public void Update()
    {
        if (Active != null)
        {
            // The game records the return position during setup, so it must be replaced afterward.
            if (!ExitLocationSet && Return is { } back && Game1.CurrentEvent == Active && Active.CurrentCommand >= FirstCommandAfterSetup)
            {
                Active.setExitLocation(back.Location, back.Tile.X, back.Tile.Y);
                Game1.player.orientationBeforeEvent = back.Facing;
                ExitLocationSet = true;
            }
            if (Game1.CurrentEvent == null && Context.IsPlayerFree)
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
