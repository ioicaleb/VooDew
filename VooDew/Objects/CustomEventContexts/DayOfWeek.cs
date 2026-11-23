namespace VooDew.Objects.CustomEventContexts;

public class DayOfWeek: CustomEventContext
{
    public override string Description {get {return "Farmer has specified conversation topic ID availible";}}
    public override List<string> RequiredContext {get {return new() {"Dialogue Event ID"};}}
    public string ChosenDay = "";
    public override List<string> Options {get
        {
            return new() {"Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"};
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        ChosenDay = "";
    }

}
