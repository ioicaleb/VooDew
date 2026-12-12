using System.Runtime.CompilerServices;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Delegates;

namespace Flipbook;

// Runs the playEmote event command. VooDew keeps a copy (see AnimationPlayer.cs).
public static class EmotePlayer
{
    // How much longer than its animation an emote can hold up the event, in case the actor stops updating.
    private const double ExtraWait = 3000;

    // The emote an event is waiting on.
    private sealed class Wait
    {
        public int Command { get; init; }
        public double Until { get; init; }
    }

    // A farmer's emote animation. Marker is the first frame's action, which shows whether it's still playing.
    private sealed record Running(Event Event, Farmer Farmer, int Facing, Delegate Marker)
    {
        // Set by the last frame. The game clears a finished animation, so it can't be checked afterward.
        public bool Finished { get; set; }
    }

    private static readonly ConditionalWeakTable<Event, Wait> Waits = new();
    private static readonly List<Running> Animations = new();

    // Call once, when the mod loads.
    public static void Connect(IModHelper helper) => helper.Events.GameLoop.UpdateTicked += (_, _) => Animations.RemoveAll(IsDone);

    // Event command: playEmote <actor> <name> [nowait].
    public static void Play(Event @event, string[] args, EventContext context, IReadOnlyDictionary<string, AnimationData> animations)
    {
        if (!ArgUtility.TryGet(args, 1, out string actor, out string error, allowBlank: false, "string actorName")
            || !ArgUtility.TryGet(args, 2, out string name, out error, allowBlank: false, "string emoteName")
            || !ArgUtility.TryGetOptional(args, 3, out string? option, out error, name: "string option"))
        {
            context.LogErrorAndSkip(error);
            return;
        }
        if (option != null && !option.Equals("nowait", StringComparison.OrdinalIgnoreCase))
        {
            context.LogErrorAndSkip(Text.Get("emotes.option", "unknown option '{{option}}'. Use nowait or leave it out", new { option }));
            return;
        }

        Farmer? farmer = null;
        Character? character;
        if (@event.IsFarmerActorId(actor, out int farmerNumber))
            character = farmer = @event.GetFarmerActor(farmerNumber);
        else
        {
            character = @event.getActorByName(actor, out bool isOptionalNpc, legacyReplaceUnderscores: true);
            if (character == null)
            {
                context.LogErrorAndSkip(Text.Get("play.no_npc", "no NPC found with name '{{actor}}'", new { actor }), isOptionalNpc);
                return;
            }
        }

        // The game runs a command every tick until it moves on.
        double now = context.Time.TotalGameTime.TotalMilliseconds;
        if (Waits.TryGetValue(@event, out Wait? wait))
        {
            if (wait.Command == @event.CurrentCommand && now < wait.Until && character != null
                && (character.isEmoting || Animations.Any(r => r.Farmer == character)))
            {
                return;
            }
            Waits.Remove(@event);
            if (wait.Command == @event.CurrentCommand)
            {
                Next(@event, context);
                return;
            }
        }

        if (!TryBuild(name, animations, out int? bubble, out List<PlayableFrame> frames, out error))
        {
            context.LogErrorAndSkip(error);
            return;
        }
        if (character != null)
        {
            if (bubble != null)
            {
                // The game can't replace an emote that's still showing, so let it finish.
                if (character.isEmoting)
                    return;
                character.doEmote(bubble.Value, nextEventCommand: false);
            }
            if (farmer != null && frames.Count > 0 && FarmerFrames.UsesGameSheet(farmer))
                Animate(@event, farmer, frames);
        }

        if (option == null && character != null)
            Waits.Add(@event, new Wait { Command = @event.CurrentCommand, Until = now + frames.Sum(f => f.Duration) + ExtraWait });
        else
            Next(@event, context);
    }

    // Finds an emote and everything it plays. frames: the farmer's animation, or empty if it has none.
    public static bool TryBuild(string name, IReadOnlyDictionary<string, AnimationData> animations,
        out int? bubble, out List<PlayableFrame> frames, out string error)
    {
        bubble = null;
        frames = new List<PlayableFrame>();
        if (!EmoteSheet.TryFind(name, out string id, out EmoteData? data, out error))
            return false;
        if (TryBuild(id, data!, animations, out bubble, out frames, out error))
            return true;
        error = Text.Get("emotes.invalid", "emote '{{id}}' is invalid: {{error}}", new { id, error });
        return false;
    }

    // The same, for an emote that's already been found. error: what's wrong with it, without its ID.
    public static bool TryBuild(string id, EmoteData data, IReadOnlyDictionary<string, AnimationData> animations,
        out int? bubble, out List<PlayableFrame> frames, out string error)
    {
        frames = new List<PlayableFrame>();
        return EmoteSheet.TryGetBubble(id, data, out bubble, out error)
            && (string.IsNullOrWhiteSpace(data.Animation)
                || AnimationPlayer.TryBuild(animations, data.Animation, Array.Empty<string>(), 0, out _, out frames, out _, out error));
    }

    // Plays a farmer's animation once. IsDone stands them back up afterward.
    private static void Animate(Event @event, Farmer farmer, List<PlayableFrame> frames)
    {
        // A second emote over the first still returns to the way they faced before either.
        Running? previous = Animations.FirstOrDefault(r => r.Farmer == farmer && IsPlaying(r));
        Animations.RemoveAll(r => r.Farmer == farmer);

        FarmerSprite.AnimationFrame[] animation = frames.Select(f => FarmerFrames.CreateTurning(f.Frame, f.Duration, f.Flip)).ToArray();
        var run = new Running(@event, farmer, previous?.Facing ?? farmer.FacingDirection, animation[0].frameStartBehavior);
        Animations.Add(run);
        animation[^1] = animation[^1].AddFrameEndAction(_ => run.Finished = true);

        farmer.FarmerSprite.setCurrentAnimation(animation);
        // The game doesn't run the first frame's action by itself.
        animation[0].frameStartBehavior.Invoke(farmer);
        farmer.FarmerSprite.timer = 0f;
        farmer.FarmerSprite.loop = true;
        farmer.FarmerSprite.loopThisAnimation = false;
        farmer.FarmerSprite.PauseForSingleAnimation = true;
    }

    // Whether the farmer still has this animation, rather than one from a later command.
    private static bool IsPlaying(Running run) =>
        run.Farmer.FarmerSprite.CurrentAnimation is { Count: > 0 } current && ReferenceEquals(current[0].frameStartBehavior, run.Marker);

    private static bool IsDone(Running run)
    {
        FarmerSprite sprite = run.Farmer.FarmerSprite;
        if (run.Finished)
        {
            // A later command already started something else.
            if (sprite.PauseForSingleAnimation && !IsPlaying(run))
                return true;
        }
        else if (!IsPlaying(run))
            return true;
        else if (Game1.CurrentEvent == run.Event)
            return false;

        // The same as the stopAnimation command, but facing the way they did before.
        run.Farmer.completelyStopAnimatingOrDoingAction();
        run.Farmer.Halt();
        sprite.CurrentAnimation = null;
        run.Farmer.FacingDirection = run.Facing;
        int standing = run.Facing switch { Game1.up => 12, Game1.down => 0, _ => 6 };
        sprite.setCurrentSingleFrame(standing, 32000, secondaryArm: false, flip: run.Facing == Game1.left);
        return true;
    }

    private static void Next(Event @event, EventContext context)
    {
        @event.CurrentCommand++;
        @event.Update(context.Location, context.Time);
    }
}
