using System.Text.RegularExpressions;

namespace VooDew.Objects;

public abstract class CustomEventContext
{
    private static readonly Regex NameRegex = new Regex("([a-z])([A-Z])", RegexOptions.Compiled);
    /// <summary>
    /// ID required for Content Patcher
    /// </summary>
    public string ID {get {return this.GetType().Name.ToLower();}}
    /// <summary>
    /// Display name
    /// </summary>
    public string Name {get {return NameRegex.Replace(this.GetType().Name, "$1 $2"); }}
    /// <summary>
    /// Description of command
    /// </summary>
    public virtual string Description {get {return "";}}
    /// <summary>
    /// If user must provide additional parameters
    /// </summary>
    public virtual bool PromptRequired {get {return true;}}
    /// <summary>
    /// Additional parameters required
    /// </summary>
    public virtual List<string> RequiredContext {get {return new();}}
    /// <summary>
    /// Parse and store user input
    /// </summary>
    public virtual void HandleRequiredContext(string[] args) {}
    /// <summary>
    /// Selectable options for additional parameter
    /// </summary>
    public virtual List<string> Options {get {return new();}}
    /// <summary>
    /// Selectable options for when context requires multiple different parameters
    /// </summary>
    public virtual List<List<string>> MultiOptions {get {return new();}}
    private static readonly Regex NameRegex = new Regex(@"/([a-z])([A-Z])/g");
}