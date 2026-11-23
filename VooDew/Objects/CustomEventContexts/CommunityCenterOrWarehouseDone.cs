namespace VooDew.Objects.CustomEventContexts;

public class CommunityCenterOrWarehouseDone: CustomEventContext
{
    public override string Description {get {return "Community Center has been rebuilt or converted to Joja Warehouse";}}
    public override bool PromptRequired {get {return false;}}
}
