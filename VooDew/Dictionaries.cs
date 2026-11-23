using StardewValley;
using VooDew.Objects;
using VooDew.Objects.CustomEventContexts;
using VooDew.Objects.CustomEventCommands;

namespace VooDew;

public static class Dictionaries
{
    public static List<CustomEventCommand> ActorCommands {get {return new()
    {
        new AddTemporaryActor(),
        new AdvancedMove(),
        new Animate(),
        new AttachCharacterToTempSprite(),
        new ChangeName(),
        new ChangePortrait(),
        new ChangeSprite(),
        new ChangeYSourceRectOffset(),
        new CharacterSelect(),
        new DoAction(),
        new Dump(),
        new ExtendSourceRect(),
        new FaceDirection(),
        new Emote(),
        new Eyes(),
        new FarmerAnimation(),
        new FarmerEat(),
        new Objects.CustomEventCommands.Friendship(),
        new HideShadow(),
        new IgnoreCollision(),
        new ItemAboveHead(),
        new Jump(),
        new LoadActors(),
        new MakeInvisible(),
        new Money(),
        new Move(),
        new PlayerControl(),
        new PositionOffset(),
        new ProceedPosition(),
        new RemoveItem(),
        new RemoveSprite(),
        new RemoveTemporarySprites(),
        new ReplaceWithClone(),
        new SetSkipActions(),
        new SetRunning(),
        new Shake(),
        new ShowFrame(),
        new Speak(),
        new SpecificTemporarySprite(),
        new Speed(),
        new SplitSpeak(),
        new StartJittering(),
        new StopAdvancedMove(),
        new StopAnimation(),
        new StopJittering(),
        new StopRunning(),
        new StopSwimming(),
        new Swimming(),
        new Objects.CustomEventCommands.TemporaryAnimatedSprite(),
        new TemporarySprite(),
        new TextAboveHead(),
        new TossConcession(),
        new TranslateName(),
        new Objects.CustomEventCommands.Warp(),
        new WarpFarmers()
    };}}
    public static List<CustomEventCommand> EventCommands {get {return new()
    {
        new AddQuest(),        
        new AddSpecialOrder(),
        new BeginSimultaneousCommand(),
        new AwardFestivalPrize(),
        new AwardFestivalPrizeId(),
        new BroadcastEvent(),
        new Cutscene(),
        new Elliotbooktalk(),
        new End(),
        new EndSimultaneousCommand(),
        new EventSeen(),
        new Fade(),
        new GlobalFade(),
        new GlobalFadeToClear(),
        new Glow(),
        new Halt(),
        new HospitalDeath(),
        new IgnoreEventTileOffset(),
        new IgnoreMovementAnimation(),
        new Minedeath(),
        new PlayMusic(),
        new PlaySound(),
        new RemoveQuest(),
        new RemoveSpecialOrder(),
        new RustyKey(),
        new ScreenFlash(),
        new Skippable(),
        new StopGlowing(),
        new StopMusic(),
        new StopSound(),
        new SwitchEvent(),
        new TutorialMenu(),
        new UpdateMinigame(),
        new Viewport(),
        new ViewportMove(),
        new WaitForAllStationary(),
        new WaitForOtherPlayers(),
    };}}
    public static List<CustomEventCommand> ItemCommands {get {return new()
    {
        new AddBigProp(),
        new AddFloorProp(),
        new AddItem(),
        new AddLantern(),
        new AddObject(),
        new AddProp(),
    };}}
    public static List<CustomEventCommand> SpeechCommands {get {return new()
    {
        new AddConversationTopic(),
        new AnimalNaming(),
        new CatQuestion(),
        new Cave(),
        new Fork(),
        new Message(),
        new Question(),
        new QuestionAnswered(),
        new QuickQuestion(),
    };}}
    public static List<CustomEventCommand> WorldCommands {get {return new()
    {
        new Objects.CustomEventCommands.Action(),
        new AddCookingRecipe(),
        new AddCraftingRecipe(),
        new AmbientLight(),
        new ChangeLocation(),
        new ChangeMapTile(),
        new ChangeToTemporaryMap(),
        new GrandpaCandles(),
        new GrandpaEvaluation(),
        new GrandpaEvaluation2(),
        new Mail(),
        new MailReceived(),
        new MailToday(),
        new Pause(),
        new RemoveObject(),
        new RemoveTile(),
        new ResetVariable(),
    };}}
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