using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using VooDew.Core;

namespace VooDew.Editor;

// Shows the game's emotes so one can be picked for the emote command, instead of remembering that 20 is a heart, or
// the emotes content packs add, for the playEmote command.
// Each emote plays its little animation, the way it looks over a villager's head.
internal sealed class EmotePicker
{
    private const int Frame = 16;
    private const int Scale = 4;

    // The emote IDs: each is the first of four frames in the game's emote sheet.
    private static readonly int[] Ids = { 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60 };

    // The names the game gives them, by ID. 44 and 48 have none.
    private static readonly Dictionary<int, string> Names = new()
    {
        [4] = "empty_can", [8] = "question", [12] = "angry", [16] = "exclamation", [20] = "heart", [24] = "sleep",
        [28] = "sad", [32] = "happy", [36] = "x", [40] = "pause", [52] = "video_game", [56] = "music", [60] = "blush"
    };

    // Value: what goes in the command. Bubble: its first frame in the game's emote sheet, or null if it has none.
    private sealed record Choice(string Value, string Name, string Hover, int? Bubble);

    private readonly Action<string> OnPicked;
    private readonly List<Choice> Choices;
    private string Selected;
    private int Scroll;
    private readonly List<(Rectangle Area, int Bubble)> Cells = new();

    // The game's emotes, for the emote command.
    public EmotePicker(string current, Action<string> onPicked)
        : this(Ids.Select(id => new Choice(id.ToString(), $"{NameOf(id)} {id}", $"{NameOf(id)}  ({id})", id)).ToList(), current, onPicked) { }

    // The emotes content packs add, for the playEmote command. One that can't play is left out; Check says why.
    public EmotePicker(AnimationLibrary library, string current, Action<string> onPicked)
        : this(NamedEmotes(library).ToList(), current, onPicked) { }

    private EmotePicker(List<Choice> choices, string current, Action<string> onPicked)
    {
        Choices = choices;
        OnPicked = onPicked;
        Selected = choices.FirstOrDefault(c => c.Value.Equals(current.Trim(), StringComparison.OrdinalIgnoreCase)
            || c.Hover.EndsWith($"({current.Trim()})", StringComparison.OrdinalIgnoreCase))?.Value ?? "";
    }

    private static IEnumerable<Choice> NamedEmotes(AnimationLibrary library)
    {
        List<string> ids = library.EmoteIds().ToList();
        foreach (string id in ids)
        {
            if (!library.TryGetEmote(id, out _, out Flipbook.EmoteData? data, out int? bubble, out _) || data == null)
                continue;
            // The short name, unless another pack uses it too.
            string name = AnimationLibrary.ShortName(id);
            if (!library.TryGetEmote(name, out string found, out _, out _, out _) || found != id)
                name = id;
            yield return new Choice(name, data.DisplayName.Length > 0 ? data.DisplayName : name, $"{name}  ({id})", bubble);
        }
    }

    private static string NameOf(int id) => Names.TryGetValue(id, out string? key)
        ? I18n.Get("emote." + key)
        : I18n.Get("emote.number", new { number = id });

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;
        menu.Label(I18n.Get(Choices.Count > 0 ? "emote.heading" : "emote.none"), x, y + 8, Color.DarkSlateBlue);

        Cells.Clear();
        int top = y + 56;
        // Wide enough for the longest name, so none are cut off.
        int widest = Choices.Count == 0 ? 0 : Choices.Max(c => EditorMenu.TextWidth(c.Name));
        int cellWidth = Math.Clamp(widest + 24, 150, width), cellHeight = Frame * Scale + 56;
        int columns = Math.Max(1, width / (cellWidth + 16));
        int rows = (Choices.Count + columns - 1) / columns;
        menu.AddList(new Rectangle(x, top, width, bottom - top), rows, () => Scroll, v => Scroll = v, (r, row) =>
        {
            for (int i = r * columns; i < Math.Min(Choices.Count, (r + 1) * columns); i++)
            {
                Choice choice = Choices[i];
                int cx = x + i % columns * (cellWidth + 16);
                var area = new Rectangle(cx, row.Y, cellWidth, cellHeight);
                menu.AddRow(area, "", () => { Selected = choice.Value; menu.CloseFormLayout(); }, selected: choice.Value == Selected, hover: choice.Hover);
                if (choice.Bubble is { } bubble)
                    Cells.Add((area, bubble));
                else
                {
                    string only = EditorMenu.Fit(I18n.Get("emote.animation_only"), cellWidth - 8);
                    menu.Label(only, cx + (cellWidth - EditorMenu.TextWidth(only)) / 2, row.Y + 28, Color.DimGray);
                }
                string label = EditorMenu.Fit(choice.Name, cellWidth - 8);
                menu.Label(label, cx + (cellWidth - EditorMenu.TextWidth(label)) / 2, row.Y + Frame * Scale + 18);
            }
        }, rowHeight: cellHeight + 12);

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("emote.use"), () =>
        {
            if (Selected.Length == 0)
                return;
            menu.ClosePicker();
            OnPicked(Selected);
            menu.CloseFormLayout();
        }, enabled: Selected.Length > 0) + 8;
        menu.AddButton(bx, bottom + 16, I18n.Get("button.cancel"), () => Cancel(menu));
    }

    public void Cancel(EditorMenu menu)
    {
        menu.ClosePicker();
        menu.CloseFormLayout();
    }

    // Drawn over the rows laid out for each emote, cycling its four frames like the game does.
    public void Draw(SpriteBatch b)
    {
        Texture2D sheet = Game1.emoteSpriteSheet;
        if (sheet == null)
            return;
        int step = (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250) % 4;
        foreach ((Rectangle area, int id) in Cells)
        {
            int frame = id + step;
            var source = new Rectangle(frame * Frame % sheet.Width, frame * Frame / sheet.Width * Frame, Frame, Frame);
            int size = Frame * Scale;
            b.Draw(sheet, new Rectangle(area.Center.X - size / 2, area.Y + 8, size, size), source, Color.White);
        }
    }
}
