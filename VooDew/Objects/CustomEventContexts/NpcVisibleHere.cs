

namespace VooDew.Objects.CustomEventContexts;

public class NpcVisibleHere: CustomEventContext
{
    public override string Description {get {return "Specified villager has been met by player and is in event location";}}
    public override List<string> RequiredContext {get {return new() {"Villager"};}}
    public string Villager = "";
    public override List<string> Options { get
        {
            return Dictionaries.Actors;
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Villager = "";
    }
}
