namespace VooDew.Objects.CustomEventContexts;

public class InUpgradedHouse: CustomEventContext
{
    public override string Description {get {return "[FARMHOUSE LOCATION ONLY]Farmer has upgraded house to specified level";}}
    public override List<string> RequiredContext {get {return new() {"Level Required"};}}
    public int HouseLevel;
    public override List<string> Options {get
        {
            return new()
            {
                "Kitchen Added",
                "Child's Room Added",
                "Cellar Added"
            }; 
        }
    }
    public override void HandleRequiredContext(string[] args)
    {
        //House Level = index + 2
        HouseLevel = 0;
    }

}
