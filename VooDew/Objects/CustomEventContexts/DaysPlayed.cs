namespace VooDew.Objects.CustomEventContexts;

public class DaysPlayed: CustomEventContext
{
    public override string Description {get {return "Farmer has played for at least the specified number of in-game days (applies only to host in multiplayer)";}}
    public override List<string> RequiredContext {get {return new() {"Required Days Played"};}}
    public int Days;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Days = 0;
    }

}
