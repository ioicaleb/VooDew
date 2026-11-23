namespace VooDew.Objects.CustomEventContexts;

public class SpouseBed: CustomEventContext
{
    public override string Description {get {return "Farmer has a double bed in their house AND IS NOT ROOMMATES WITH KROBUS";}}
    public override bool PromptRequired {get {return false;}}
}
