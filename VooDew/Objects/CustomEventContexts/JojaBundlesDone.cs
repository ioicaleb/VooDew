namespace VooDew.Objects.CustomEventContexts;

public class JojaBundlesDone: CustomEventContext
{
    public override string Description {get {return "Farmer has chosen Joja over Community Center and has completed all bundles";}}
    public override bool PromptRequired {get {return false;}}
}
