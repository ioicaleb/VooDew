using VooDew.Tools;

namespace VooDew;

// What other mods can ask of VooDew. Get it with helper.ModRegistry.GetApi<IVooDewApi>("ioicaleb.voodew") after the
// game launches, with a copy of this interface (only the methods you use) in your mod.
public interface IVooDewApi
{
    // Before a test plays in VooDew's sandbox, VooDew makes the event's triggers true where it can. For a G trigger
    // using your mod's game state query, tell it how: setUp gets the query's arguments after its name (like
    // ["Current", "Child"]), changes the sandbox's world or farmer so the query is true, and returns a few words saying
    // what it did (shown in the console), or null if it can't. Only runs in the sandbox, which is never saved.
    void RegisterQuerySetup(string queryName, Func<string[], string?> setUp);
}

public sealed class VooDewApi : IVooDewApi
{
    public void RegisterQuerySetup(string queryName, Func<string[], string?> setUp) => TriggerSetup.RegisterQuery(queryName, setUp);
}
