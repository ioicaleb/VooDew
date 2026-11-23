namespace VooDew.Objects.CustomEventContexts;

public class ActiveDialogueEvent : CustomEventContext
{
    public override string Description {get {return "Farmer has specified conversation topic ID available";}}
    public override List<string> RequiredContext {get {return new() {"Dialogue Event ID"};}}
    public int EventID = 0;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        EventID = 0;
    }

}
