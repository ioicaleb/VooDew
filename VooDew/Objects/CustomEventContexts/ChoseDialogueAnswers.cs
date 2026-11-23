namespace VooDew.Objects.CustomEventContexts;

public class ChoseDialogueAnswers: CustomEventContext
{
    public override string Description {get {return "Farmer has chosen specified dialogue ID(s) (Can include multiple ids)";}}
    public override List<string> RequiredContext {get {return new() {"Dialogue Choice ID(s)"};}}
    public List<string> ChoiceIDs = new();

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for IDs
    }

}
