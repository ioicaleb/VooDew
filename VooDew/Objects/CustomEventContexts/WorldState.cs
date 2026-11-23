namespace VooDew.Objects.CustomEventContexts;

public class WorldState: CustomEventContext
{
    public override string Description {get {return "CHANGE ME WHEN YOU FIGURE OUT WHAT THIS IS";}}
    public override List<string> RequiredContext {get {return new() {"World State ID"};}}
    public int StateID;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        StateID = 0;
    }

}
