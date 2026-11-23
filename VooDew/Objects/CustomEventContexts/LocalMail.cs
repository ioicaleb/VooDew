namespace VooDew.Objects.CustomEventContexts;

public class LocalMail: CustomEventContext
{
    public override string Description {get {return "Farmer has received specified letter ID (if multiplayer, does not require host to get letter)";}}
    public override List<string> RequiredContext {get {return new() {"Letter ID"};}}
    public int LetterID;
    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        LetterID = 0;
    }
}
