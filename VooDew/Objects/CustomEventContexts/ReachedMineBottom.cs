namespace VooDew.Objects.CustomEventContexts;

public class ReachedMineBottom: CustomEventContext
{
    public override string Description {get {return "Farmer has reached the bottom floor of the mine at least specified number of times";}}
    public override List<string> RequiredContext {get {return new() {"Times bottom floor reached"};}}
    public int TimesBottom;
    public override List<string> Options {get
        {
            return new ()
            {
                "1",
                "2"
            };
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        TimesBottom = 0;
    }

}
