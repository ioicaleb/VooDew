namespace VooDew.Objects.CustomEventContexts;

public class NPCVisible: CustomEventContext
{
    public override string Description {get {return "Specified villager has been set to be visible";}}
    public override List<string> RequiredContext {get {return new() {"Villager"};}}
    public string Villager = "";
    public override List<string> Options { get{ return Dictionaries.Actors;}}

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Villager = "";
    }
}
