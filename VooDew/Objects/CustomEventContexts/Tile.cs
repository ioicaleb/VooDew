namespace VooDew.Objects.CustomEventContexts;

public class Tile: CustomEventContext
{
    public override string Description {get {return "Farmer is standing in specified coordinates (x,y) (can have multiple coordinates)";}}
    public override List<string> RequiredContext {get {return new() {"Coordinates"};}}
    public List<int[]> Coordinates = new();
    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Coordinates = new();
    }

}
