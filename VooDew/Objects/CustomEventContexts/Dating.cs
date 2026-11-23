

namespace VooDew.Objects.CustomEventContexts;

public class Dating: CustomEventContext
{
    public override string Description {get {return "Farmer is dating specified villager";}}
    public override List<string> RequiredContext {get {return new() {"Name"};}}
    public string Actor = "";
    public override List<string> Options {get { return Dictionaries.MarriageCandidates;}}

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for Actor
        Actor = "";
    }

}
