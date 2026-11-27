using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Network;

namespace VooDew.Tools;

/// <summary>
/// A throwaway game started from the title screen. Time is frozen, and nothing is ever saved, so test events can't
/// touch a real save.
/// </summary>
internal sealed class Sandbox
{
    private const string ButtonText = "VooDew Sandbox";

    public static bool IsActive { get; private set; }

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private Rectangle ButtonBounds;
    private bool ButtonVisible;

    public Sandbox(IModHelper helper, IMonitor monitor, Harmony harmony)
    {
        Helper = helper;
        Monitor = monitor;
        harmony.Patch(AccessTools.Method(typeof(SaveGame), nameof(SaveGame.Save)), prefix: new HarmonyMethod(typeof(Sandbox), nameof(BeforeSave)));
        helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.GameLoop.UpdateTicking += (_, _) =>
        {
            if (IsActive && Context.IsWorldReady)
                Game1.gameTimeInterval = 0;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => IsActive = false;
    }

    /// <summary>Starts the sandbox. Only works from the title screen.</summary>
    public bool TryStart(out string error)
    {
        if (Game1.activeClickableMenu is not TitleMenu || TitleMenu.subMenu != null)
        {
            error = "The sandbox starts from the title screen. Return to the title first.";
            return false;
        }

        // Mirrors the game's new-game path with the intro skipped.
        IsActive = true;
        Game1.resetPlayer();
        Game1.player.Name = "Sandbox";
        Game1.player.displayName = "Sandbox";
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
        Monitor.Log("Sandbox started. Time is frozen and nothing will be saved.", LogLevel.Info);
        error = "";
        return true;
    }

    /// <summary>Changes the world state that events check. Returns a message for the console.</summary>
    public static string Set(string what, string[] values)
    {
        if (!IsActive || !Context.IsWorldReady)
            return "World settings only work in the sandbox.";

        switch (what.ToLowerInvariant())
        {
            case "time" when values.Length == 1 && int.TryParse(values[0], out int time) && time is >= 600 and <= 2600 && time % 100 < 60:
                Game1.timeOfDay = time;
                Game1.outdoorLight = Color.White;
                return $"Time set to {time}.";

            case "season" when values.Length == 1 && Enum.TryParse(values[0], ignoreCase: true, out Season season):
                Game1.season = season;
                Game1.setGraphicsForSeason();
                return $"Season set to {season}.";

            case "day" when values.Length == 1 && int.TryParse(values[0], out int day) && day is >= 1 and <= 28:
                Game1.dayOfMonth = day;
                Game1.stats.DaysPlayed = (uint)(Game1.seasonIndex * 28 + day + (Game1.year - 1) * 4 * 28);
                return $"Day set to {day} ({Game1.shortDayNameFromDayOfSeason(day)}).";

            case "weather" when values.Length == 1:
                return SetWeather(values[0].ToLowerInvariant());

            case "hearts" when values.Length == 2 && int.TryParse(values[1], out int hearts) && hearts is >= 0 and <= 14:
                if (Game1.getCharacterFromName(values[0]) is not { } npc)
                    return $"No villager named '{values[0]}'.";
                if (!Game1.player.friendshipData.TryGetValue(npc.Name, out Friendship? friendship))
                    Game1.player.friendshipData[npc.Name] = friendship = new Friendship();
                friendship.Points = hearts * NPC.friendshipPointsPerHeartLevel;
                return $"{npc.Name} set to {hearts} hearts.";

            case "mail" when values.Length is 1 or 2:
                bool add = values.Length == 1 || !values[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (add) Game1.player.mailReceived.Add(values[0]); else Game1.player.mailReceived.Remove(values[0]);
                return add ? $"Mail flag '{values[0]}' added." : $"Mail flag '{values[0]}' removed.";

            case "event" when values.Length is 1 or 2:
                bool seen = values.Length == 1 || !values[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (seen) Game1.player.eventsSeen.Add(values[0]); else Game1.player.eventsSeen.Remove(values[0]);
                return seen ? $"Event '{values[0]}' marked seen." : $"Event '{values[0]}' marked unseen.";

            default:
                return SetUsage;
        }
    }

    public const string SetUsage =
        "voodew set time <600-2600>       Clock time, like 1830\n"
        + "voodew set season <season>       spring, summer, fall, or winter\n"
        + "voodew set day <1-28>            Day of the month\n"
        + "voodew set weather <type>        sun, rain, storm, snow, or wind\n"
        + "voodew set hearts <npc> <0-14>   Friendship with a villager\n"
        + "voodew set mail <flag> [off]     Add or remove a mail flag\n"
        + "voodew set event <id> [off]      Mark an event seen or unseen";

    private static string SetWeather(string type)
    {
        LocationWeather weather = Game1.netWorldState.Value.GetWeatherForLocation("Default");
        if (type is not ("sun" or "rain" or "storm" or "snow" or "wind"))
            return "Weather must be sun, rain, storm, snow, or wind.";
        weather.IsRaining = Game1.isRaining = type is "rain" or "storm";
        weather.IsLightning = Game1.isLightning = type == "storm";
        weather.IsSnowing = Game1.isSnowing = type == "snow";
        weather.IsDebrisWeather = Game1.isDebrisWeather = type == "wind";
        weather.IsGreenRain = Game1.isGreenRain = false;
        if (Game1.isDebrisWeather)
            Game1.populateDebrisWeatherArray();
        Game1.updateWeatherIcon();
        return $"Weather set to {type}.";
    }

    /// <summary>A safety net in case anything tries to save the sandbox anyway.</summary>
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
            && !menu.transitioningCharacterCreationMenu && menu.showButtonsTimer <= 0
            && menu.logoFadeTimer <= 0 && menu.fadeFromWhiteTimer <= 0;
        if (!ButtonVisible)
            return;

        Vector2 size = Game1.dialogueFont.MeasureString(ButtonText);
        ButtonBounds = new Rectangle(32, 32, (int)size.X + 48, (int)size.Y + 40);
        bool hovered = ButtonBounds.Contains(Game1.getMouseX(), Game1.getMouseY());
        IClickableMenu.drawTextureBox(e.SpriteBatch, Game1.mouseCursors, new Rectangle(384, 373, 18, 18),
            ButtonBounds.X, ButtonBounds.Y, ButtonBounds.Width, ButtonBounds.Height, hovered ? Color.Wheat : Color.White, 4f, drawShadow: true);
        Utility.drawTextWithShadow(e.SpriteBatch, ButtonText, Game1.dialogueFont,
            new Vector2(ButtonBounds.X + 24, ButtonBounds.Y + 22), Game1.textColor);
        Game1.activeClickableMenu.drawMouse(e.SpriteBatch);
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
