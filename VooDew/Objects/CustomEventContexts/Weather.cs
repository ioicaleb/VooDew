namespace VooDew.Objects.CustomEventContexts;

public class Weather: CustomEventContext
{
    public override string Description {get {return "Weather currently matches specified state at current location";}}
    public override List<string> RequiredContext {get {return new() {"Current Weather"};}}
    public string CurrentWeather = "";
    public override List<string> Options {get
        {
            List<string> options = new()
            {
                "Sunny",
                "Rain",
                "Green Rain",
                "Windy",
                "Lightning",
                "Festival",
                "Snow",
                "Wedding",
            };
            return options;
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        CurrentWeather = "";
    }

}
