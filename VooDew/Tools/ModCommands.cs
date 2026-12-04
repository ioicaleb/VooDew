using System.Reflection;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Delegates;

namespace VooDew.Tools;

// Event commands that other mods add, like Farmer Yoga's changeFarmerSprite. The game keeps every command, its own and
// mods', in one list. Each command points at the code that runs it, and that code is in a mod's DLL, so its owner can
// be found without the mod saying anything.
internal sealed class ModCommands
{
    public sealed record Command(string Name, string ModId, string ModName);

    private readonly IModHelper Helper;

    // Which mod each loaded DLL belongs to. Filled the first time it's needed, once every mod has loaded.
    private Dictionary<Assembly, IModInfo>? Owners;

    public ModCommands(IModHelper helper)
    {
        Helper = helper;
    }

    // Every command added by another mod, by name. VooDew's own and Flipbook's (playAnimation) are left out: the editor
    // already lists them, and export already adds Flipbook.
    public IReadOnlyList<Command> All()
    {
        var found = new List<Command>();
        Dictionary<string, EventCommandDelegate> commands;
        try
        {
            commands = Helper.Reflection.GetField<Dictionary<string, EventCommandDelegate>>(typeof(Event), "Commands").GetValue();
        }
        catch (Exception)
        {
            // The game renamed its list. Mods' commands still play and pass the checker; they just aren't listed.
            return found;
        }
        foreach ((string name, EventCommandDelegate handler) in commands)
        {
            if (OwnerOf(handler) is { } mod)
                found.Add(new Command(name, mod.Manifest.UniqueID, mod.Manifest.Name));
        }
        return found.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // The mod that added a command (or an alias of one), or null for the game's own and unknown commands.
    public Command? Find(string name)
    {
        if (!Event.TryGetEventCommandHandler(name, out EventCommandDelegate handler) || OwnerOf(handler) is not { } mod)
            return null;
        return new Command(name, mod.Manifest.UniqueID, mod.Manifest.Name);
    }

    private IModInfo? OwnerOf(EventCommandDelegate handler)
    {
        Assembly? assembly = handler.Method.DeclaringType?.Assembly;
        if (assembly == null || assembly == typeof(Event).Assembly)
            return null;
        Owners ??= MapOwners();
        if (!Owners.TryGetValue(assembly, out IModInfo? mod))
            return null;
        string id = mod.Manifest.UniqueID;
        return id.Equals(Helper.ModRegistry.ModID, StringComparison.OrdinalIgnoreCase)
            || id.Equals(Editor.AnimationLibrary.FlipbookId, StringComparison.OrdinalIgnoreCase)
            ? null
            : mod;
    }

    private Dictionary<Assembly, IModInfo> MapOwners()
    {
        var owners = new Dictionary<Assembly, IModInfo>();
        Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
        foreach (IModInfo mod in Helper.ModRegistry.GetAll())
        {
            if (mod.IsContentPack)
                continue;
            // SMAPI keeps each mod's instance on its record, but doesn't offer it to other mods. If that changes,
            // fall back to the DLL named in the mod's manifest.
            Assembly? assembly = (mod.GetType().GetProperty("Mod")?.GetValue(mod) as IMod)?.GetType().Assembly
                ?? loaded.FirstOrDefault(a => !a.IsDynamic && mod.Manifest.EntryDll != null
                    && Path.GetFileName(a.Location).Equals(mod.Manifest.EntryDll, StringComparison.OrdinalIgnoreCase));
            if (assembly != null)
                owners.TryAdd(assembly, mod);
        }
        return owners;
    }
}
