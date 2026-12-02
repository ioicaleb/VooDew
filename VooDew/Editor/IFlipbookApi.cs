namespace VooDew.Editor;

// Flipbook's API (a copy of its interface), available when Flipbook is installed. Animations are JSON.
public interface IFlipbookApi
{
    // The IDs of every loaded animation.
    IEnumerable<string> GetAnimationIds();

    // Finds an animation by full ID or short name. Returns its JSON, or null with the error in id.
    string? GetAnimation(string name, out string id);

    // Sets the tool's unsaved animations: a JSON object of short name to animation.
    void SetDrafts(string json);
}
