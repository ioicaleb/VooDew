using System.Reflection;
using StardewModdingAPI;

namespace VooDew.Tools;

// Makes Content Patcher recheck its conditions now. It normally does that when a day starts, and the sandbox's day
// never ends, so without this a change made in the sandbox (a season, hearts, a mail flag, another mod's saved value)
// never reaches content packs. Does what Content Patcher's 'patch update' command does; SMAPI has no way for one mod
// to run another's command, so this reaches it by reflection and gives up quietly if Content Patcher changes.
internal static class ContentRefresh
{
    private static IModHelper? Helper;
    private static IMonitor? Monitor;
    private static bool Failed;

    public static void Init(IModHelper helper, IMonitor monitor)
    {
        Helper = helper;
        Monitor = monitor;
    }

    public static void Run()
    {
        if (Failed || Helper?.ModRegistry.Get("Pathoschild.ContentPatcher") is not { } info)
            return;
        try
        {
            object mod = info.GetType().GetProperty("Mod", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(info)
                ?? throw new InvalidOperationException("no Mod property");
            object perScreen = mod.GetType().GetField("ScreenManager", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(mod)
                ?? throw new InvalidOperationException("no ScreenManager field");
            object screen = perScreen.GetType().GetProperty("Value")?.GetValue(perScreen)
                ?? throw new InvalidOperationException("no ScreenManager value");
            MethodInfo update = screen.GetType().GetMethod("UpdateContext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("no UpdateContext method");
            Type updateType = update.GetParameters().Single().ParameterType;
            update.Invoke(screen, new[] { Enum.ToObject(updateType, -1) }); // ContextUpdateType.All
        }
        catch (Exception ex)
        {
            Failed = true;
            Monitor?.Log($"Couldn't make Content Patcher recheck its conditions in the sandbox, so changes made there may not show until 'patch update' is typed: {ex.GetBaseException().Message}", LogLevel.Warn);
        }
    }
}
