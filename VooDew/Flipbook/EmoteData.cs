namespace Flipbook;

// A named emote defined by a content pack: a bubble, an animation for the farmer, or both.
public sealed class EmoteData
{
    // The name players see.
    public string DisplayName { get; set; } = "";

    // The sheet holding the bubble: rows of four 16x16 frames, like the game's TileSheets/emotes. Leave it out for an
    // emote that's only an animation.
    public string? Texture { get; set; }

    // The bubble's row in the sheet, counting from 0.
    public int Row { get; set; }

    // The Flipbook animation the farmer plays with it. Villagers only show the bubble, since their sheets differ.
    public string? Animation { get; set; }
}
