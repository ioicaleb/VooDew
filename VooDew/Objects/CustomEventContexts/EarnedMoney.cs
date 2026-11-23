namespace VooDew.Objects.CustomEventContexts;

public class EarnedMoney: CustomEventContext
{
    public override string Description {get {return "Farmer has earned at least the specified amount of money (includes already spent money)";}}
    public override List<string> RequiredContext {get {return new() {"Minimum Money Earned"};}}
    public int Money;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Money = 0;
    }

}
