namespace Flipbook;

// A named animation defined by a content pack.
public sealed class AnimationData
{
    // The frames to play, like "16-19 18:900 17:flip".
    public string Frames { get; set; } = "";

    // The default milliseconds per frame.
    public int Duration { get; set; } = 100;

    // Whether the animation repeats until stopped.
    public bool Loop { get; set; }

    // Whether frames are mirrored by default.
    public bool Flip { get; set; }
}

// One frame ready to play.
public readonly record struct PlayableFrame(int Frame, int Duration, bool Flip);
