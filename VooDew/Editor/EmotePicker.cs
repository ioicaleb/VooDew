using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using VooDew.Core;

namespace VooDew.Editor;

// Shows the game's emotes so one can be picked for the emote command, instead of remembering that 20 is a heart.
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

    private readonly Action<string> OnPicked;
    private int Selected;
    private readonly List<(Rectangle Area, int Id)> Cells = new();

    public EmotePicker(string current, Action<string> onPicked)
    {
        OnPicked = onPicked;
        Selected = int.TryParse(current.Trim(), out int id) && Ids.Contains(id) ? id : 0;
    }

    private static string NameOf(int id) => Names.TryGetValue(id, out string? key)
        ? I18n.Get("emote." + key)
        : I18n.Get("emote.number", new { number = id });

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;
        menu.Label(I18n.Get("emote.heading"), x, y + 8, Color.DarkSlateBlue);

        Cells.Clear();
        int top = y + 56;
        // Wide enough for the longest name, so none are cut off.
        int cellWidth = Math.Max(150, Ids.Max(id => EditorMenu.TextWidth($"{NameOf(id)} {id}")) + 24), cellHeight = Frame * Scale + 56;
        int columns = Math.Max(1, width / (cellWidth + 16));
        for (int i = 0; i < Ids.Length; i++)
        {
            int id = Ids[i];
            int cx = x + i % columns * (cellWidth + 16), cy = top + i / columns * (cellHeight + 12);
            var area = new Rectangle(cx, cy, cellWidth, cellHeight);
            menu.AddRow(area, "", () => { Selected = id; menu.CloseFormLayout(); }, selected: id == Selected,
                hover: $"{NameOf(id)}  ({id})");
            Cells.Add((area, id));
            string label = EditorMenu.Fit($"{NameOf(id)} {id}", cellWidth - 8);
            menu.Label(label, cx + (cellWidth - EditorMenu.TextWidth(label)) / 2, cy + Frame * Scale + 18);
        }

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("emote.use"), () =>
        {
            if (Selected == 0)
                return;
            menu.ClosePicker();
            OnPicked(Selected.ToString());
            menu.CloseFormLayout();
        }, enabled: Selected != 0) + 8;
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
