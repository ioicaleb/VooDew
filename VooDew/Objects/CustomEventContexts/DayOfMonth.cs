
namespace VooDew.Objects.CustomEventContexts;

public class DayOfMonth: CustomEventContext
{
    public override string Description {get {return "Day of the month is specified day number(s)(from 1-28) (can include multiple)";}}
    public override List<string> RequiredContext {get {return new() {"Day #"};}}
    public List<int> Days = new();
    public override List<string> Options {get
        {
            List<string> options = new();
            for(int i = 1; i <= 28; i++)
            {
                options.Add(i.ToString());
            }
            return options;
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        Days = new();
    }

}
