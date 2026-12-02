using StardewModdingAPI;

namespace VooDew;

internal sealed class ModConfig
{
    // Opens the event editor.
    public SButton EditorKey { get; set; } = SButton.F7;

    // Turns pick mode (the tile grid) on and off.
    public SButton PickKey { get; set; } = SButton.F8;

    // In step mode, runs the next event command.
    public SButton StepKey { get; set; } = SButton.F9;

    // Replays the last draft whenever its file is saved.
    public bool AutoReplay { get; set; } = true;
}
