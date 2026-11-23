namespace VooDew.Objects.CustomEventContexts;

public class Time: CustomEventContext
{
    public override string Description {get {return "The current world time is between specified hours (does not include end time)";}}
    public override List<string> RequiredContext {get {return new() {"Start Hour", "Start Minutes", "End Hour", "End Minutes"};}}
    public int StartTime;
    public int EndTime;
    public override List<List<string>> MultiOptions {get
        {
            List<string> hours = new();
            List<string> minutes = new();
            for(int x = 6; x <= 26; x++)
            {
                if(x < 12)
                {
                    hours.Add(x.ToString() + " AM");
                } 
                else if (x > 24)
                {
                    hours.Add((x - 24).ToString() + " AM");
                }
                    else if (x == 12)
                {
                    hours.Add(x.ToString() + " PM");
                }
                else if (x == 24)
                {
                    hours.Add((x - 12).ToString() + " AM");
                }
                else
                {
                    hours.Add( (x - 12).ToString() + " PM");
                }
            };
            for (int x = 0; x < 6; x++)
            {
                minutes.Add((x * 10).ToString());
            }
            return new()
            {
                hours,
                minutes
            };
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        StartTime = 0;
        EndTime = 0;
    }

}
