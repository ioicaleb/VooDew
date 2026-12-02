using StardewValley;
using StardewValley.Delegates;

namespace Flipbook;

// Runs the playAnimation event command. VooDew keeps an identical copy of this file (and of AnimationData.cs and
// AnimationParser.cs) so it can play animations without Flipbook installed; VooDew's tools/sync_flipbook.py copies them.
public static class AnimationPlayer
{
    // The asset content packs add animations to.
    public const string AssetName = "Mods/ioicaleb.flipbook/Animations";

    // Event command: playAnimation <actor> <name> [loop] [once] [flip] [speed <number>].
    public static void Play(Event @event, string[] args, EventContext context, IReadOnlyDictionary<string, AnimationData> animations)
    {
        if (!ArgUtility.TryGet(args, 1, out string actor, out string error, allowBlank: false, "string actorName")
            || !ArgUtility.TryGet(args, 2, out string name, out error, allowBlank: false, "string animationName"))
        {
            context.LogErrorAndSkip(error);
            return;
        }
        if (!TryBuild(animations, name, args, 3, out _, out List<PlayableFrame> frames, out bool loop, out error))
        {
            context.LogErrorAndSkip(error);
            return;
        }

        // Matches the game's animate command, but each frame keeps its own timing and flip.
        List<FarmerSprite.AnimationFrame> animation = frames
            .Select(f => new FarmerSprite.AnimationFrame(f.Frame, f.Duration, secondaryArm: false, flip: f.Flip))
            .ToList();

        if (@event.IsFarmerActorId(actor, out int farmerNumber))
        {
            Farmer? farmer = @event.GetFarmerActor(farmerNumber);
            if (farmer != null)
            {
                // The game's own sheet also needs the hair and arms that fit each frame.
                if (FarmerFrames.UsesGameSheet(farmer))
                    animation = frames.Select(f => FarmerFrames.CreateTurning(f.Frame, f.Duration, f.Flip)).ToList();
                farmer.FarmerSprite.setCurrentAnimation(animation.ToArray());
                // The game only runs the first frame's action once the animation comes back around.
                animation[0].frameStartBehavior?.Invoke(farmer);
                farmer.FarmerSprite.loop = true;
                farmer.FarmerSprite.loopThisAnimation = loop;
                farmer.FarmerSprite.PauseForSingleAnimation = true;
            }
        }
        else
        {
            NPC? npc = @event.getActorByName(actor, out bool isOptionalNpc, legacyReplaceUnderscores: true);
            if (npc == null)
            {
                context.LogErrorAndSkip(Text.Get("play.no_npc", "no NPC found with name '{{actor}}'", new { actor }), isOptionalNpc);
                return;
            }
            npc.Sprite.setCurrentAnimation(animation);
            npc.Sprite.loop = loop;
        }

        @event.CurrentCommand++;
        @event.Update(context.Location, context.Time);
    }

    // Finds an animation and applies a command's options to it.
    public static bool TryBuild(IReadOnlyDictionary<string, AnimationData> animations, string name, IReadOnlyList<string> args, int optionStart,
        out string id, out List<PlayableFrame> frames, out bool loop, out string error)
    {
        frames = new List<PlayableFrame>();
        loop = false;
        if (!AnimationParser.TryFind(animations, name, out id, out AnimationData? data, out error)
            || !PlayOptions.TryParse(args, optionStart, out PlayOptions options, out error))
        {
            return false;
        }
        if (!AnimationParser.TryParseFrames(data!, out List<PlayableFrame> parsed, out error))
        {
            error = Text.Get("play.invalid", "animation '{{id}}' is invalid: {{error}}", new { id, error });
            return false;
        }

        frames = AnimationParser.ApplyOptions(parsed, options);
        loop = options.Loop ?? data!.Loop;
        return true;
    }
}
