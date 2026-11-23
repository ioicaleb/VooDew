namespace VooDew.Objects.CustomEventContexts;

public class HostOrLocalMail: CustomEventContext
{
    public override string Description {get {return "[MULTIPLAYER ONLY] Host farmer OR current farmer has received specified letter ID";}}
    public override List<string> RequiredContext {get {return new() {"Letter ID"};}}
    public int LetterID;

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        LetterID = 0;
    }
}
