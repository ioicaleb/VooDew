namespace VooDew.Objects.CustomEventContexts;

public class Year: CustomEventContext
{
    public override string Description {get {return "If set to 1, must be first year. Otherwise, farmer has at least reached specified year.";}}
    public override List<string> RequiredContext {get {return new() {"Year"};}}
    public int YearRequired;

    public override void HandleRequiredContext(string[] args)
    {
        YearRequired = 0;
    }

}
