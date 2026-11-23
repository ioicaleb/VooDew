namespace VooDew.Objects.CustomEventContexts;

public class IsHost: CustomEventContext
{
    public override string Description {get {return "[MULTIPLAYER ONLY] Current farmer is session host";}}
    public override bool PromptRequired {get {return false;}}
}
