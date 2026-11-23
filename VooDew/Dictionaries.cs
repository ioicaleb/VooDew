using StardewValley;
using VooDew.Objects;
using VooDew.Objects.CustomEventContexts;

namespace VooDew;

public static class Dictionaries
{
    /// <summary>
    /// All conditions of event triggering
    /// </summary>
    public static List<CustomEventContext> Triggers {get {return new(){
        new ActiveDialogueEvent(),
        new ChoseDialogueAnswers(),
        new CommunityCenterOrWarehouseDone(),
        new Dating(),
        new DayOfMonth(),
        new Objects.CustomEventContexts.DayOfWeek(),
        new DaysPlayed(),
        new EarnedMoney(),
        new FestivalDay(),
        new FreeInventorySlots(),
        new Objects.CustomEventContexts.Friendship(),
        new Objects.CustomEventContexts.Gender(),
        new GoldenWalnuts(),
        new HasItem(),
        new HasMoney(),
        new HostMail(),
        new HostOrLocalMail(),
        new InUpgradedHouse(),
        new IsHost(),
        new JojaBundlesDone(),
        new LocalMail(),
        new MissingPet(),
        new NPCVisible(),
        new NpcVisibleHere(),
        new Objects.CustomEventContexts.Random(),
        new ReachedMineBottom(),
        new Roommate(),
        new SawEvent(),
        new SawSecretNote(),
        new Objects.CustomEventContexts.Season(),
        new Shipped(),
        new Skill(),
        new Spouse(),
        new SpouseBed(),
        new Tile(),
        new Time(),
        new UpcomingFestival(),
        new Weather(),
        new WorldState(),
        new Year()
    };}}
    /// <summary>
    /// All Locations and their in-game id 
    /// </summary>
    public static Dictionary<string,string> Locations {get {return new();}}
    /// <summary>
    /// All props for scenes
    /// </summary>
    public static Dictionary<string,string> Objects {get {return new();}}
    /// <summary>
    /// All NPCs
    /// </summary>
    public static List<string> Actors {get
        {
            List<string> actors = new();
            foreach(NPC npc in Utility.getAllCharacters())
            {
                actors.Add(npc.Name);
            }
            return actors;
        }
    }
    /// <summary>
    /// Datable NPCs
    /// </summary>
    public static List<string> MarriageCandidates {get
        {
            List<string> candidates = new();
            foreach(NPC npc in Utility.getAllCharacters())
            {
                if (npc.datable.Value)
                {
                    candidates.Add(npc.Name);
                }
            }
            return candidates;
        }
    }
    /// <summary>
    /// All song options for events
    /// </summary>
    public static List<string> Songs {get {return new();}}
    /// <summary>
    /// Display name of item and corresponding numerical ID
    /// </summary>
    public static Dictionary<string, int> ItemNameToId{ get{return new();}}
}