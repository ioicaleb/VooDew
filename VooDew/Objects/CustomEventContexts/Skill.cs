namespace VooDew.Objects.CustomEventContexts;

public class Skill: CustomEventContext
{
    public override string Description {get {return "Farmer has reached specified level of specified skill";}}
    public override List<string> RequiredContext {get {return new() {"Skill", "Level Required"};}}
    public int SkillLevel = 0;
    public string SkillRequired = "";
    public override List<List<string>> MultiOptions { get
        {
            List<string> levels = new();
            for(int i = 1; i <= 10; i++)
            {
                levels.Add(i.ToString());
            }
            return new()
            {
                new()
                {
                    "Combat", "Farming", "Fishing", "Foraging", "Luck", "Mining"
                },
                levels
            };
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        SkillLevel = 0;
        SkillRequired = "";
    }

}
