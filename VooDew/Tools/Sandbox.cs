using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Network;
using VooDew.Core;

namespace VooDew.Tools;

// A throwaway game started from the title screen. Time is frozen, and nothing is ever saved, so test events can't
// touch a real save.
internal sealed class Sandbox
{
    public static bool IsActive { get; private set; }

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private readonly SButton EditorKey;
    private Rectangle ButtonBounds;
    private bool ButtonVisible;

    // Whether the loading screen is up. Large mods make the game freeze while it builds their maps, so the
    // screen has to be drawn first, or it looks like a crash.
    private bool Loading;
    private bool Begun;
    private int FramesShown;

    // Loaded beforehand: the first day loads content on another thread, so drawing can't load any then.
    private Texture2D? LoadingArt;

    public Sandbox(IModHelper helper, IMonitor monitor, Harmony harmony, SButton editorKey)
    {
        Helper = helper;
        Monitor = monitor;
        EditorKey = editorKey;
        harmony.Patch(AccessTools.Method(typeof(SaveGame), nameof(SaveGame.Save)), prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeSave)));
        // The game checks this when the player enters a location, to start any event whose conditions match. Test
        // events start another way, so only the game's and other mods' events are kept out.
        harmony.Patch(AccessTools.Method(typeof(GameLocation), nameof(GameLocation.checkEventPrecondition), new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeEventCheck)));
        // Beds don't ask to sleep: a new day would only fade out and in (nothing is saved), even over the editor.
        harmony.Patch(AccessTools.Method(typeof(GameLocation), nameof(GameLocation.performTouchAction), new[] { typeof(string[]), typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeTouchAction)));
        // No achievements: what happens in the sandbox isn't real play, and Steam (or GOG) would keep them. Every
        // platform achievement goes through getPlatformAchievement; getAchievement is the game's own list.
        harmony.Patch(AccessTools.Method(typeof(Game1), nameof(Game1.getPlatformAchievement)),
            prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeAchievement)));
        harmony.Patch(AccessTools.Method(typeof(Game1), nameof(Game1.getAchievement)),
            prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeAchievement)));
        helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.GameLoop.UpdateTicking += (_, _) =>
        {
            if (IsActive && Context.IsWorldReady)
                Game1.gameTimeInterval = 0;
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
        {
            if (Loading && !Begun && FramesShown >= 2)
                Begin();
        };
        helper.Events.Display.Rendered += OnRendered;
        helper.Events.GameLoop.DayStarted += (_, _) =>
        {
            Loading = false;
            if (IsActive)
                Game1.addHUDMessage(new HUDMessage(I18n.Get("sandbox.reminder", new { key = EditorKey })) { noIcon = true });
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            IsActive = false;
            Loading = false;
        };
    }

    // Starts the sandbox. Only works from the title screen.
    public bool TryStart(out string error)
    {
        if (Loading || Game1.activeClickableMenu is not TitleMenu || TitleMenu.subMenu != null)
        {
            error = I18n.Get("error.sandbox_title");
            return false;
        }

        IsActive = true;
        Loading = true;
        Begun = false;
        FramesShown = 0;
        LoadingArt = Game1.content.Load<Texture2D>("Maps\\townInterior");
        error = "";
        return true;
    }

    // Starts the game itself, once the loading screen is showing.
    private void Begin()
    {
        Begun = true;
        try
        {
            StartGame();
        }
        catch
        {
            IsActive = false;
            Loading = false;
            throw;
        }
    }

    // Mirrors the game's new-game path with the intro skipped.
    private void StartGame()
    {
        Game1.resetPlayer();
        Game1.player.Name = I18n.Get("sandbox.player_name");
        Game1.player.displayName = Game1.player.Name;
        Game1.player.farmName.Value = "VooDew";
        Game1.player.favoriteThing.Value = "Events";
        Game1.multiplayerMode = 0;
        Game1.startingCabins = 0;
        Game1.whichFarm = 0;
        Game1.whichModFarm = null;
        Game1.game1.loadForNewGame();
        Game1.saveOnNewDay = false;
        Game1.player.eventsSeen.Add("60367");
        Game1.player.mailReceived.Add("button_tut_1");
        Game1.player.mailReceived.Add("button_tut_2");
        Game1.player.currentLocation = Utility.getHomeOfFarmer(Game1.player);
        Game1.player.Position = new Vector2(9f, 9f) * 64f;
        Game1.player.isInBed.Value = true;
        Game1.NewDay(0f);
        Game1.exitActiveMenu();
        Game1.setGameMode(Game1.playingGameMode);
        Monitor.Log(I18n.Get("log.sandbox_started"), LogLevel.Info);
    }

    // Draws the loading screen over everything, until the sandbox's first day starts.
    private void OnRendered(object? sender, RenderedEventArgs e)
    {
        if (!Loading)
            return;
        FramesShown++;
        SpriteBatch b = e.SpriteBatch;
        Rectangle screen = Game1.graphics.GraphicsDevice.Viewport.Bounds;
        b.Draw(Game1.staminaRect, screen, Color.Black);
        if (LoadingArt is { IsDisposed: false })
            DrawCauldron(b, LoadingArt, new Vector2(screen.Width / 2f, screen.Height / 2f - 110), 3f);
        string title = I18n.Get("sandbox.loading"), note = I18n.Get("sandbox.loading_note");
        Vector2 titleSize = Game1.dialogueFont.MeasureString(title), noteSize = Game1.smallFont.MeasureString(note);
        b.DrawString(Game1.dialogueFont, title, new Vector2((int)((screen.Width - titleSize.X) / 2), screen.Height / 2 + 10), Color.White);
        b.DrawString(Game1.smallFont, note, new Vector2((int)((screen.Width - noteSize.X) / 2), screen.Height / 2 + 70), Color.LightGray);

        // The game stands still while its window isn't in front, like after typing the command in the console.
        if (Begun && !Game1.game1.IsActive && Game1.options.pauseWhenOutOfFocus)
        {
            string click = I18n.Get("sandbox.loading_click");
            Vector2 clickSize = Game1.dialogueFont.MeasureString(click);
            b.DrawString(Game1.dialogueFont, click, new Vector2((int)((screen.Width - clickSize.X) / 2), screen.Height / 2 + 130), Color.Gold);
        }
    }

    // Changes the world state that events check. Returns a message for the console.
    public static string Set(string what, string[] values)
    {
        if (!IsActive || !Context.IsWorldReady)
            return I18n.Get("set.sandbox_only");
        string result = Change(what, values);
        // Content packs see the change right away, as they would after a new day.
        if (result != SetUsage)
            ContentRefresh.Run();
        return result;
    }

    internal static string Change(string what, string[] values)
    {

        switch (what.ToLowerInvariant())
        {
            case "time" when values.Length == 1 && int.TryParse(values[0], out int time) && time is >= 600 and <= 2600 && time % 100 < 60:
                Game1.timeOfDay = time;
                Game1.outdoorLight = Color.White;
                return I18n.Get("set.time_done", new { time });

            case "season" when values.Length == 1 && Enum.TryParse(values[0], ignoreCase: true, out Season season):
                Game1.season = season;
                Game1.setGraphicsForSeason();
                return I18n.Get("set.season_done", new { season = Utility.getSeasonNameFromNumber((int)season) });

            case "day" when values.Length == 1 && int.TryParse(values[0], out int day) && day is >= 1 and <= 28:
                Game1.dayOfMonth = day;
                Game1.stats.DaysPlayed = (uint)(Game1.seasonIndex * 28 + day + (Game1.year - 1) * 4 * 28);
                return I18n.Get("set.day_done", new { day, weekday = Game1.shortDayDisplayNameFromDayOfSeason(day) });

            case "weather" when values.Length == 1:
                return SetWeather(values[0].ToLowerInvariant());

            case "hearts" when values.Length == 2 && int.TryParse(values[1], out int hearts) && hearts is >= 0 and <= 14:
                if (Game1.getCharacterFromName(values[0]) is not { } npc)
                    return I18n.Get("set.no_villager", new { name = values[0] });
                if (!Game1.player.friendshipData.TryGetValue(npc.Name, out Friendship? friendship))
                    Game1.player.friendshipData[npc.Name] = friendship = new Friendship();
                friendship.Points = hearts * NPC.friendshipPointsPerHeartLevel;
                return I18n.Get("set.hearts_done", new { name = npc.displayName, hearts });

            case "mail" when values.Length is 1 or 2:
                bool add = values.Length == 1 || !values[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (add) Game1.player.mailReceived.Add(values[0]); else Game1.player.mailReceived.Remove(values[0]);
                return I18n.Get(add ? "set.mail_added" : "set.mail_removed", new { flag = values[0] });

            case "moddata" when values.Length == 2:
                bool remove = values[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (remove) Game1.player.modData.Remove(values[0]); else Game1.player.modData[values[0]] = values[1];
                return I18n.Get(remove ? "set.moddata_removed" : "set.moddata_done", new { key = values[0], value = values[1] });

            case "event" when values.Length is 1 or 2:
                bool seen = values.Length == 1 || !values[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (seen) Game1.player.eventsSeen.Add(values[0]); else Game1.player.eventsSeen.Remove(values[0]);
                return I18n.Get(seen ? "set.event_seen" : "set.event_unseen", new { id = values[0] });

            default:
                return SetUsage;
        }
    }

    // The commands stay in English because that's what gets typed; the explanations are translated.
    public static string SetUsage => string.Join("\n",
        $"voodew set time <600-2600>       {I18n.Get("set.time")}",
        $"voodew set season <season>       {I18n.Get("set.season")}",
        $"voodew set day <1-28>            {I18n.Get("set.day")}",
        $"voodew set weather <type>        {I18n.Get("set.weather")}",
        $"voodew set hearts <npc> <0-14>   {I18n.Get("set.hearts")}",
        $"voodew set mail <flag> [off]     {I18n.Get("set.mail")}",
        $"voodew set event <id> [off]      {I18n.Get("set.event")}",
        $"voodew set moddata <key> <value|off>  {I18n.Get("set.moddata")}");

    private static string SetWeather(string type)
    {
        LocationWeather weather = Game1.netWorldState.Value.GetWeatherForLocation("Default");
        if (type is not ("sun" or "rain" or "storm" or "snow" or "wind"))
            return I18n.Get("set.weather_bad");
        weather.IsRaining = Game1.isRaining = type is "rain" or "storm";
        weather.IsLightning = Game1.isLightning = type == "storm";
        weather.IsSnowing = Game1.isSnowing = type == "snow";
        weather.IsDebrisWeather = Game1.isDebrisWeather = type == "wind";
        weather.IsGreenRain = Game1.isGreenRain = false;
        if (Game1.isDebrisWeather)
            Game1.populateDebrisWeatherArray();
        Game1.updateWeatherIcon();
        return I18n.Get("set.weather_done", new { weather = type });
    }

    // A safety net in case anything tries to save the sandbox anyway.
    // In the sandbox, no event starts by itself: walking outside shouldn't play a heart event.
    private static bool BeforeEventCheck(ref string __result)
    {
        if (!IsActive)
            return true;
        __result = "-1";
        return false;
    }

    private static bool BeforeAchievement() => !IsActive;

    private static bool BeforeTouchAction(string[] action) =>
        !IsActive || action.Length == 0 || !action[0].Equals("Sleep", StringComparison.OrdinalIgnoreCase);

    private static bool BeforeSave(ref IEnumerator<int> __result)
    {
        if (!IsActive)
            return true;
        __result = SkipSave();
        return false;
    }

    private static IEnumerator<int> SkipSave()
    {
        while (true)
            yield return 100;
    }

    private void OnRenderedActiveMenu(object? sender, RenderedActiveMenuEventArgs e)
    {
        ButtonVisible = Game1.activeClickableMenu is TitleMenu menu
            && TitleMenu.subMenu == null && menu.titleInPosition && !menu.isTransitioningButtons
            && !Loading && !menu.transitioningCharacterCreationMenu && menu.showButtonsTimer <= 0
            && menu.logoFadeTimer <= 0 && menu.fadeFromWhiteTimer <= 0;
        if (!ButtonVisible)
            return;

        // Beside the title screen's music note. The button is the game's cauldron, and its name shows on hover.
        ButtonBounds = new Rectangle(72, 12, 120, 120);
        bool hovered = ButtonBounds.Contains(Game1.getMouseX(), Game1.getMouseY());
        IClickableMenu.drawTextureBox(e.SpriteBatch, Game1.mouseCursors, new Rectangle(384, 373, 18, 18),
            ButtonBounds.X, ButtonBounds.Y, ButtonBounds.Width, ButtonBounds.Height, hovered ? Color.Wheat : Color.White, 4f, drawShadow: true);
        DrawCauldron(e.SpriteBatch, Game1.content.Load<Texture2D>("Maps\\townInterior"), ButtonBounds.Center.ToVector2(), hovered ? 2.2f : 2f);
        if (hovered)
            IClickableMenu.drawHoverText(e.SpriteBatch, I18n.Get("sandbox.button"), Game1.smallFont);
        Game1.activeClickableMenu.drawMouse(e.SpriteBatch);
    }

    // Draws the Wizard's cauldron, from the town interior tiles. The brew is a separate row over the middle.
    private static void DrawCauldron(SpriteBatch b, Texture2D tiles, Vector2 center, float scale)
    {
        Vector2 corner = center - new Vector2(24f, 25f) * scale;
        b.Draw(tiles, corner, new Rectangle(416, 592, 48, 48), Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
        for (int i = 0; i < 3; i++)
            b.Draw(tiles, corner + new Vector2(i * 16, 16) * scale, new Rectangle(464, 592 + i * 16, 16, 16), Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!ButtonVisible || e.Button != SButton.MouseLeft || Game1.activeClickableMenu is not TitleMenu)
            return;
        Vector2 cursor = e.Cursor.GetScaledScreenPixels();
        if (!ButtonBounds.Contains((int)cursor.X, (int)cursor.Y))
            return;
        Helper.Input.Suppress(e.Button);
        Game1.playSound("bigSelect");
        if (!TryStart(out string error))
            Monitor.Log(error, LogLevel.Warn);
    }
}
