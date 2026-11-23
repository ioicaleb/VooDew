using VooDew.Objects;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace VooDew;

internal class ModEntry : Mod
{
    private CustomEntries NewEvents = new();
    private CustomLog? Log;
    private IContentPack? Target;

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.SaveLoaded += GameLoop_SaveLoaded;
    }

    private void GameLoop_SaveLoaded(object? sender, SaveLoadedEventArgs e)
    {
        NewEvents.EntryIDs = new string[1] {"TEST"};
        NewEvents.EntryTexts = new string[1] {"THIS IS A TEST"};
        Log = new()
        {
            Changes = new CustomEvent[1]
            {
                new()
                {
                    Target = $"Data/Events/{GetEventLocation()}"
                }
            }
        };

        for(int i = 0; i < NewEvents.EntryIDs.Length; i++)
        {
            Log.Changes[0].Entries.Add($"\"{NewEvents.EntryIDs[i]}\" : \"{NewEvents.EntryTexts[i]}\"");
        };
        SetTarget(GetTargetID(), Helper);
        WriteEventFile("TEST.json", Log);
    }

    public void SetTarget(string targetID, IModHelper Helper)
    {
        Target = null;
        while (Target == null)
        {
            
            foreach (IModInfo mod in Helper.ModRegistry.GetAll())
            {
                if (mod.IsContentPack && targetID == mod.Manifest.UniqueID)
                {
                    Target = (IContentPack)mod;
                }
            }
            if (Target == null)
            {
                Monitor.Log("Content pack not found", LogLevel.Error);
            }
        }
        Monitor.Log("Content pack found", LogLevel.Trace);
    }

    public CustomLog ReadEventFile(string path)
    {
        return Target?.ReadJsonFile<CustomLog>(path)!; 
    }

    public void WriteEventFile(string path, CustomLog log)
    {
        Target?.WriteJsonFile(path, log);
    }

    private string GetTargetID()
    {
        return "mooseybrutale.hotparsnipjuice";
    }

    private string GetEventLocation()
    {
        return "Town";
    }
}
