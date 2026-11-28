namespace VooDew.Editor;

/// <summary>Animator's API (a copy of its interface), available when Animator is installed.</summary>
public interface IAnimatorApi
{
    /// <summary>The IDs of every loaded animation.</summary>
    IEnumerable<string> GetAnimationIds();

    /// <summary>Opens the animation tool on a villager's sprite sheet. Returns null if it opened, or why it couldn't.</summary>
    string? OpenTool(string actor, string? animation, Action? onClosed);
}
