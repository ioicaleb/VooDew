namespace VooDew.Objects.CustomEventContexts;

public class SawEvent: CustomEventContext
{
    public override string Description {get {return "Farmer has seen the specified event ID";}}
    public override List<string> RequiredContext {get {return new() {"Event ID"};}}
    public int EventID;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        EventID = 0;
    }
}
