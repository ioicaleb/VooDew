

namespace VooDew.Objects.CustomEventContexts;

public class Friendship: CustomEventContext
{
    public override string Description {get {return "Farmer has reached at least specified number(s) of hearts with specified villager(s)";}}
    public override List<string> RequiredContext {get {return new() {"Number of villagers", "Required numbers of hearts", "Villager"};}}
    public List<int> FriendshipLevels = new();
    public List<string> Actor = new();
    public int ActorListLength;
    public override List<string> Options {get
        {
            return Dictionaries.Actors;
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        ActorListLength = 0;
        Actor = new();
        //250 points per heart
        FriendshipLevels = new();
    }

}
