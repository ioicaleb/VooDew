namespace VooDew.Objects.CustomEventContexts;

public class UpcomingFestival: CustomEventContext
{
    public override string Description {get {return "Specified number of days before the next festival occurs";}}
    public override List<string> RequiredContext {get {return new() {"Days Before Festival"};}}
    public int Days;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Days = 0;
    }

}
