using Microsoft.Xna.Framework;
using VooDew.Core;

namespace VooDew.Editor;

// A searchable list to choose an argument from, for arguments with a known set of values: actors in the event,
// villagers, items, locations, world states and so on. Choices.cs builds each list.
internal sealed class ChoicePicker
{
    // Id: what goes in the event. Note: what it is, shown beside it. Marked: shown first in the label, like "(on)".
    // Shown: a friendlier name to list it by, when the ID isn't one. Hover: shown on hover instead of the note.
    public sealed record Choice(string Id, string Note = "", string Marked = "", string Shown = "", string Hover = "")
    {
        public string Label => string.Join("  ", new[] { Shown.Length > 0 ? Shown : Id, Marked, Note }.Where(p => p.Length > 0));
    }

    private readonly string Heading;
    private readonly List<Choice> Choices;
    private readonly Action<string> OnPicked;
    private readonly EditBox SearchBox = new();
    private string Searched = "";
    private string Selected;
    private int Scroll;

    public ChoicePicker(string heading, List<Choice> choices, string current, Action<string> onPicked)
    {
        Heading = heading;
        Choices = choices;
        OnPicked = onPicked;
        Selected = Choices.FirstOrDefault(c => c.Id.Equals(current, StringComparison.OrdinalIgnoreCase))?.Id ?? "";
        Scroll = Math.Max(0, Choices.FindIndex(c => c.Id == Selected) - 3);
    }

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;

        menu.Label(EditorMenu.Fit(Heading, width), x, y + 8, Color.DarkSlateBlue);
        string search = I18n.Get("songs.search");
        int boxX = EditorMenu.TextWidth(search) + 16;
        menu.Label(search, x, y + 54);
        menu.PlaceBox(SearchBox, x + boxX, y + 44, Math.Min(420, width - boxX));

        string term = SearchBox.Text.Trim();
        List<Choice> shown = Choices.Where(c => c.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || c.Id.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        Rectangle area = new(x, y + 104, width, bottom - y - 104);
        if (shown.Count == 0)
            menu.Label(I18n.Get("choices.none_found"), x, area.Y + 6);
        menu.AddList(area, shown.Count, () => Scroll, v => Scroll = v, (i, row) =>
        {
            Choice choice = shown[i];
            menu.AddRow(row, EditorMenu.Fit(choice.Label, row.Width - 16), () =>
            {
                Selected = choice.Id;
                menu.CloseFormLayout();
            }, selected: choice.Id == Selected, hover: choice.Hover.Length > 0 ? choice.Hover : choice.Note.Length > 0 ? choice.Note : null);
        });

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("choices.use"), () =>
        {
            menu.ClosePicker();
            OnPicked(Selected);
            menu.CloseFormLayout();
        }, enabled: Selected.Length > 0) + 8;
        menu.AddButton(bx, bottom + 16, I18n.Get("button.cancel"), () => Cancel(menu));
    }

    // Filters the list as the player types.
    public void Update(EditorMenu menu)
    {
        if (SearchBox.Text == Searched)
            return;
        Searched = SearchBox.Text;
        Scroll = 0;
        bool typing = SearchBox.Selected;
        menu.CloseFormLayout();
        SearchBox.Selected = typing; // a new layout deselects every box
    }

    public void Cancel(EditorMenu menu)
    {
        menu.ClosePicker();
        menu.CloseFormLayout();
    }
}
