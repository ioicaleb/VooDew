namespace VooDew.Objects.CustomEventContexts;

public class GoldenWalnuts: CustomEventContext
{
    public override string Description {get {return "Farmer has found specified number of golden walnuts (includes spent walnuts)";}}
    public override List<string> RequiredContext {get {return new() {"Golden Walnuts Required"};}}
    public int Walnuts;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Walnuts = 0;
    }

}
