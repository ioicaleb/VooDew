namespace VooDew.Objects.CustomEventContexts;

public class HasMoney: CustomEventContext
{
    public override string Description {get {return "Farmer has specified amount of money in pocket (does not include spent money)";}}
    public override List<string> RequiredContext {get {return new() {"Money Required"};}}
    public int Money;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Money = 0;
    }

}
