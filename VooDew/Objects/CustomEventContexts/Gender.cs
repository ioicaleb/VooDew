namespace VooDew.Objects.CustomEventContexts;

public class Gender: CustomEventContext
{
    public override string Description {get {return "Farmer is specified gender";}}
    public override List<string> Options {get
        {
            return new()
            {
                "Male",
                "Female"
            };
        }
    }
    public override List<string> RequiredContext {get {return new() {"Dialogue Event ID"};}}
    public string PlayerGender = "";

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        PlayerGender = "";
    }

}
