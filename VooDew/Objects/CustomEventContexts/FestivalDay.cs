namespace VooDew.Objects.CustomEventContexts;

public class FestivalDay: CustomEventContext
{
    public override string Description {get {return "Current day is a festival";}}
    public override bool PromptRequired {get {return false;}}
}
