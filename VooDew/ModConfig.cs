using StardewModdingAPI;

namespace VooDew;

internal sealed class ModConfig
{
    /// <summary>Opens the event editor.</summary>
    public SButton EditorKey { get; set; } = SButton.F7;

    /// <summary>Turns pick mode (the tile grid) on and off.</summary>
    public SButton PickKey { get; set; } = SButton.F8;

    /// <summary>In step mode, runs the next event command.</summary>
    public SButton StepKey { get; set; } = SButton.F9;

    /// <summary>Replays the last draft whenever its file is saved.</summary>
    public bool AutoReplay { get; set; } = true;
}
