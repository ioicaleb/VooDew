using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using VooDew.Core;

namespace VooDew.Editor;

// Shows a villager's portrait sheet so a face can be picked for a line, instead of remembering $h or $7.
// Clicking a face puts its code at the end of the line, replacing one that's already there.
internal sealed class PortraitPicker
{
    private const int Cell = 64;

    // A portrait code at the end of a line: $h, $s, $u, $l, $a, or a number.
    private static readonly Regex EndCode = new(@"\$(h|s|u|l|a|\d+)\s*$", RegexOptions.IgnoreCase);
    private static readonly string[] Letters = { "", "h", "s", "u", "l", "a" };

    private readonly string Actor;
    private readonly string Text;
    private readonly Action<string> OnPicked;
    private readonly Texture2D? Sheet;
    private readonly int Count;
    private int Selected;
    private readonly List<(Rectangle Area, int Index)> Faces = new();

    public PortraitPicker(string actor, string text, Action<string> onPicked)
    {
        Actor = actor;
        Text = text;
        OnPicked = onPicked;
        Sheet = LoadSheet(actor);
        if (Sheet != null)
            Count = Math.Max(1, Sheet.Width / Cell) * Math.Max(1, Sheet.Height / Cell);
        Selected = CurrentIndex(text);
    }

    public bool Loaded => Sheet != null;

    private static Texture2D? LoadSheet(string actor)
    {
        if (actor.Length == 0)
            return null;
        try
        {
            if (Game1.getCharacterFromName(actor) is { Portrait: { } portrait })
                return portrait;
            return Game1.content.Load<Texture2D>("Portraits\\" + NPC.getTextureNameForCharacter(actor));
        }
        catch
        {
            return null;
        }
    }

    // The face a line already uses: 0 for none, 1 to 5 for the letters, or its number.
    private static int CurrentIndex(string text)
    {
        Match match = EndCode.Match(text);
        if (!match.Success)
            return 0;
        string code = match.Groups[1].Value.ToLowerInvariant();
        int letter = Array.IndexOf(Letters, code);
        return letter > 0 ? letter : int.TryParse(code, out int number) ? number : 0;
    }

    // The game's letter codes for the first six faces, which read more easily than numbers.
    public static string CodeFor(int index) => index == 0 ? "" : index < Letters.Length ? "$" + Letters[index] : "$" + index;

    public static string WithFace(string text, int index) => EndCode.Replace(text, "").TrimEnd() + CodeFor(index);

    private static string FaceName(int index) => index < Letters.Length
        ? I18n.Get("portrait." + (index == 0 ? "neutral" : Letters[index]))
        : I18n.Get("portrait.number", new { number = index });

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;
        menu.Label(I18n.Get("portrait.heading", new { actor = Actor }), x, y + 8, Color.DarkSlateBlue);

        // As large as fits: twice the sheet's size, or the same size when the villager has many faces.
        Faces.Clear();
        int top = y + 56;
        int scale = 2;
        int columns = 0, rows = 0;
        for (; scale >= 1; scale--)
        {
            int step = Cell * scale + 24;
            columns = Math.Max(1, width / step);
            rows = (Count + columns - 1) / columns;
            if (rows * (Cell * scale + 40) <= bottom - top || scale == 1)
                break;
        }
        int size = Cell * scale;
        for (int i = 0; i < Count; i++)
        {
            int cx = x + i % columns * (size + 24), cy = top + i / columns * (size + 40);
            var area = new Rectangle(cx, cy, size + 16, size + 36);
            int index = i;
            menu.AddRow(area, "", () => { Selected = index; menu.CloseFormLayout(); }, selected: i == Selected,
                hover: $"{FaceName(i)}  {(i == 0 ? I18n.Get("portrait.no_code") : CodeFor(i))}");
            Faces.Add((area, i));
            string label = EditorMenu.Fit(FaceName(i), size + 16);
            menu.Label(label, cx + (size + 16 - EditorMenu.TextWidth(label)) / 2, cy + size + 10);
        }

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("portrait.use"), () =>
        {
            menu.ClosePicker();
            OnPicked(WithFace(Text, Selected));
            menu.CloseFormLayout();
        }) + 8;
        menu.AddButton(bx, bottom + 16, I18n.Get("button.cancel"), () => Cancel(menu));
    }

    public void Cancel(EditorMenu menu)
    {
        menu.ClosePicker();
        menu.CloseFormLayout();
    }

    // Drawn over the rows laid out for each face.
    public void Draw(SpriteBatch b)
    {
        if (Sheet == null)
            return;
        int perRow = Math.Max(1, Sheet.Width / Cell);
        foreach ((Rectangle area, int index) in Faces)
        {
            var source = new Rectangle(index % perRow * Cell, index / perRow * Cell, Cell, Cell);
            b.Draw(Sheet, new Rectangle(area.X + 8, area.Y + 4, area.Width - 16, area.Width - 16), source, Color.White);
        }
    }
}
