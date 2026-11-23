namespace VooDew.Objects.CustomEventContexts;

public class Roommate: CustomEventContext
{
    public override string Description {get {return "Farmer is living with another NPC";}}
    public override bool PromptRequired {get {return false;}}
}
