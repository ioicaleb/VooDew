using System.Text.RegularExpressions;

namespace VooDew.Objects;

public abstract partial class CustomEventCommand
{
    private static readonly Regex NameRegex = new Regex("([a-z])([A-Z])", RegexOptions.Compiled);
    public string ID {get {return this.GetType().Name.ToLower();}}
    public string Name {get {return NameRegex.Replace(this.GetType().Name, "$1 $2"); }}
    public virtual string Description {get {return "";}}
    public virtual bool PromptRequired {get {return true;}} 
    public virtual List<string> RequiredContext {get {return new();}} 
    public virtual void HandleRequiredContext(string[] args) {}
    public virtual List<string> Options {get {return new();}}
    public virtual List<List<string>> MultiOptions {get {return new();}}

}