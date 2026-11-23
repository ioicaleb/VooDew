namespace VooDew.Objects.CustomEventContexts;

public class MissingPet: CustomEventContext
{
    public override string Description {get {return "Farmer does not have specified type of pet";}}
    public override List<string> RequiredContext {get {return new() {"Pet Type"};}}
    public string? PetType;
    public override List<string> Options { get
        {
            return new()
            {
                "Any",
                "Cat",
                "Dog",
                "Turtle"
            };
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        PetType = null;
    }

}
