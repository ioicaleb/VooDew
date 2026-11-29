namespace VooDew.Editor;

/// <summary>Flipbook's API (a copy of its interface), available when Flipbook is installed. Animations are JSON.</summary>
public interface IFlipbookApi
{
    /// <summary>The IDs of every loaded animation.</summary>
    IEnumerable<string> GetAnimationIds();

    /// <summary>Finds an animation by full ID or short name. Returns its JSON, or null with the error in <paramref name="id"/>.</summary>
    string? GetAnimation(string name, out string id);

    /// <summary>Sets the tool's unsaved animations: a JSON object of short name to animation.</summary>
    void SetDrafts(string json);
}
