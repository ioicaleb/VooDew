namespace VooDew.Objects.CustomEventContexts;

public class FreeInventorySlots: CustomEventContext
{
    public override string Description {get {return "Farmer has at least specified number of empty inventory slots";}}
    public override List<string> RequiredContext {get {return new() {"Number of Empty Slots"};}}
    public int EmptySlots;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        EmptySlots = 0;
    }

}
