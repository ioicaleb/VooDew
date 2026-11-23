namespace VooDew.Objects.CustomEventContexts;

public class Random: CustomEventContext
{
    public override string Description {get {return "Specified percent chance that event will occur (out of 100) (e.g. 30 means 30% chance that event happens)";}}
    public override List<string> RequiredContext {get {return new() {"Chance Event Occurs"};}}
    public int EventChance;

    public override void HandleRequiredContext(string[] args)
    {
        EventChance = 0/100;
    }

}
