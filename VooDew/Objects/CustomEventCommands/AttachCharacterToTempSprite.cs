namespace VooDew.Objects.CustomEventCommands;

public class AttachCharacterToTempSprite : CustomEventCommand
{
    public override string Description {get {return "";}} 
    public override bool PromptRequired {get {return true;}} 
    public override List<string> RequiredContext {get {return new();}} 
    public override void HandleRequiredContext(string[] args) {}
    public override List<string> Options {get {return new();}}
    public override List<List<string>> MultiOptions {get {return new();}}
}