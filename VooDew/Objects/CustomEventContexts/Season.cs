namespace VooDew.Objects.CustomEventContexts;

public class Season: CustomEventContext
{
    public override string Description {get {return "Specified season is the current season";}}
    public override List<string> RequiredContext {get {return new() {"Season"};}}
    public int Month;
    public override List<string> Options
    {
        get
        {
            return new()
            {
                "Spring",
                "Summer",
                "Fall",
                "Winter"
            };
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Month = 0;
    }

}
