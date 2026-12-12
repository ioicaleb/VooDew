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

// The emote part of Flipbook's API, from 0.2. It's separate because an interface asking for more than the installed
// Flipbook has can't be used at all.
public interface IFlipbookEmotesApi
{
    // The IDs of every loaded emote.
    IEnumerable<string> GetEmoteIds();

    // Finds an emote by full ID or short name. Returns its JSON, or null with the error in id. bubble is its first frame
    // in the game's emote sheet, or null if it's only an animation.
    string? GetEmote(string name, out string id, out int? bubble);
}
