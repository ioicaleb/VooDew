using Microsoft.Xna.Framework;
using VooDew.Core;
using VooDew.Tools;

namespace VooDew.Editor;

// A searchable list of every event in the game, grouped by location or by the mod that added it.
// Clicking one and choosing Import opens it as a draft, so nobody has to know its ID.
internal sealed class EventBrowser
{
    private readonly List<FoundEvent> Events;
    private readonly Action<string> OnPicked;
    private readonly EditBox SearchBox = new();
    private string Searched = "";
    private bool ByMod;
    private FoundEvent? Selected;
    private int Scroll;

    // A row is a group heading (Event is null) or an event.
    private sealed record Row(string Heading, FoundEvent? Event);

    public EventBrowser(List<FoundEvent> events, Action<string> onPicked)
    {
        Events = events;
        OnPicked = onPicked;
    }

    private List<Row> Rows()
    {
        string term = SearchBox.Text.Trim();
        // Location/ID, the way events are written elsewhere (Town/4): that location's events whose ID starts with it,
        // the exact one first.
        int slash = term.IndexOf('/');
        string? atLocation = slash > 0 ? term[..slash].Trim() : null;
        string idStart = slash > 0 ? term[(slash + 1)..].Trim() : "";
        bool IsExact(FoundEvent e) => atLocation != null && e.Id.Equals(idStart, StringComparison.OrdinalIgnoreCase);
        IEnumerable<FoundEvent> shown = Events.Where(e => term.Length == 0
            || (atLocation != null && e.Location.Equals(atLocation, StringComparison.OrdinalIgnoreCase)
                && e.Id.StartsWith(idStart, StringComparison.OrdinalIgnoreCase))
            || e.Id.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || e.Location.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || e.Source.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || e.Cast.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        var rows = new List<Row>();
        foreach (var group in shown.GroupBy(e => ByMod ? e.Source : e.Location, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => ByMod && g.Key == I18n.Get("browse.vanilla") ? 0 : 1)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            rows.Add(new Row(I18n.Get("browse.group", new { name = group.Key, count = group.Count() }), null));
            foreach (FoundEvent e in group.OrderBy(e => IsExact(e) ? 0 : 1).ThenBy(e => ByMod ? e.Location : "", StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Id, StringComparer.OrdinalIgnoreCase))
                rows.Add(new Row("", e));
        }
        return rows;
    }

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;

        menu.Label(I18n.Get("browse.heading", new { count = Events.Count }), x, y + 8, Color.DarkSlateBlue);
        string search = I18n.Get("browse.search");
        int boxX = EditorMenu.TextWidth(search) + 16;
        menu.Label(search, x, y + 54);
        int boxWidth = Math.Min(420, width - boxX - 360);
        menu.PlaceBox(SearchBox, x + boxX, y + 44, boxWidth);
        int gx = x + boxX + boxWidth + 24;
        menu.Label(I18n.Get("browse.group_by"), gx, y + 54);
        gx += EditorMenu.TextWidth(I18n.Get("browse.group_by")) + 12;
        gx = menu.AddButton(gx, y + 44, I18n.Get("browse.by_location"), () => { ByMod = false; Scroll = 0; menu.CloseFormLayout(); }, selected: !ByMod, small: true) + 4;
        menu.AddButton(gx, y + 44, I18n.Get("browse.by_mod"), () => { ByMod = true; Scroll = 0; menu.CloseFormLayout(); }, selected: ByMod, small: true);

        List<Row> rows = Rows();
        // A search that hides the chosen event also unchooses it, so Import never brings in one that isn't shown.
        if (Selected != null && !rows.Any(r => r.Event == Selected))
            Selected = null;
        Rectangle area = new(x, y + 104, width, bottom - y - 104);
        if (rows.Count == 0)
            menu.Label(I18n.Get(Events.Count == 0 ? "browse.no_events" : "browse.none_found"), x, area.Y + 6);
        menu.AddList(area, rows.Count, () => Scroll, v => Scroll = v, (i, row) =>
        {
            Row r = rows[i];
            if (r.Event is not { } e)
            {
                menu.Label(EditorMenu.Fit(r.Heading, row.Width), row.X, row.Y + 10, Color.DarkSlateBlue);
                return;
            }
            // The ID and who's in it, with the location or mod it isn't grouped by on the right.
            string other = ByMod ? e.Location : e.Source;
            int otherWidth = Math.Min(EditorMenu.TextWidth(other), row.Width / 3);
            string id = e.Version.Length > 0 ? $"{e.Id} ({e.Version})" : e.Id;
            string left = e.Cast.Length > 0 ? $"{id}   {e.Cast}" : id;
            menu.AddRow(row, "    " + EditorMenu.Fit(left, row.Width - otherWidth - 64), () =>
            {
                Selected = e;
                menu.CloseFormLayout();
            }, selected: e == Selected, hover: I18n.Get("browse.hover", new { target = $"{e.Location}/{e.Id}", source = e.Source, cast = e.Cast.Length > 0 ? e.Cast : "-" })
                + (e.Triggers.Length > 0 ? "\n" + I18n.Get("browse.triggers", new { triggers = EditorMenu.Fit(e.Triggers, 900) }) : ""));
            string fitted = EditorMenu.Fit(other, otherWidth);
            menu.Label(fitted, row.Right - EditorMenu.TextWidth(fitted) - 8, row.Y + 10, Color.DimGray);
        });

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("browse.import"), () =>
        {
            if (Selected == null)
                return;
            menu.ClosePicker();
            OnPicked(Selected.Target);
        }, enabled: Selected != null) + 16;
        bx = menu.AddButton(bx - 8, bottom + 16, I18n.Get("button.cancel"), () => Cancel(menu)) + 16;
        if (Selected != null)
            menu.Label(EditorMenu.Fit($"{Selected.Location}/{Selected.Id} {Selected.Version}", x + width - bx), bx, bottom + 26);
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
