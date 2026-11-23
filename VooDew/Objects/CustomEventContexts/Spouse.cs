namespace VooDew.Objects.CustomEventContexts;

public class Spouse : CustomEventContext
{
    public override string Description { get { return "Farmer is married or engaged to specified villager"; } }

    public override List<string> RequiredContext { get { return new() { "Villager" }; } }
    public string SpouseName = "";
    public override List<string> Options { get { return Dictionaries.MarriageCandidates; } }

    public override void HandleRequiredContext(string[] args)
    {
        SpouseName = "";
    }

}
