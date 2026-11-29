namespace Flipbook;

/// <summary>A named animation defined by a content pack.</summary>
public sealed class AnimationData
{
    /// <summary>The frames to play, like "16-19 18:900 17:flip".</summary>
    public string Frames { get; set; } = "";

    /// <summary>The default milliseconds per frame.</summary>
    public int Duration { get; set; } = 100;

    /// <summary>Whether the animation repeats until stopped.</summary>
    public bool Loop { get; set; }

    /// <summary>Whether frames are mirrored by default.</summary>
    public bool Flip { get; set; }
}

/// <summary>One frame ready to play.</summary>
public readonly record struct PlayableFrame(int Frame, int Duration, bool Flip);
