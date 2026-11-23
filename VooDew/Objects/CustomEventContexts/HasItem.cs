namespace VooDew.Objects.CustomEventContexts;

public class HasItem: CustomEventContext
{
    public override string Description {get {return "Farmer has specified item in inventory";}}
    public override List<string> RequiredContext {get {return new() {"Item Name"};}}
    public int ItemID = 0;
    public string ItemName = "";

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        ItemName = "";
        ItemID = 0;
    }

}
