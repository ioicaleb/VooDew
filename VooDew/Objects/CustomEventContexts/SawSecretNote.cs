namespace VooDew.Objects.CustomEventContexts;

public class SawSecretNote: CustomEventContext
{
    public override string Description {get {return "Farmer has found the specified secret note ID";}}
    public override List<string> RequiredContext {get {return new() {"Note ID"};}}
    public int NoteID;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        NoteID = 0;
    }
}
