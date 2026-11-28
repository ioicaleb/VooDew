using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;
using VooDew.Core;
using VooDew.Tools;

namespace VooDew.Editor;

/// <summary>What the editor needs from the rest of the mod.</summary>
internal interface IEditorHost
{
    Catalog Catalog { get; }
    PickMode Pick { get; }
    IEnumerable<string> DraftNames();
    Draft LoadDraft(string name);
    void SaveDraft(Draft draft);
    Draft ImportEvent(string target);
    List<ValidationIssue> CheckDraft(string name);
    void PlayDraft(string name, int fromCommand);
}

/// <summary>
/// The event editor: pick or create a draft, set up the header and triggers, and build the command list from the
/// catalog's five categories. It reads and writes the same draft files as the console tools.
/// </summary>
internal sealed class EditorMenu : IClickableMenu
{
    private enum Tab { Drafts, Setup, Commands }

    private static readonly string[] Categories = { "Actor", "Item", "World", "Speech", "Event" };
    private static readonly string[] FacingNames = { "up", "right", "down", "left" };
    private const int RowHeight = 40;

    private readonly IEditorHost Host;
    private readonly List<Button> Buttons = new();
    private readonly List<(string Text, Vector2 Position, Color Color)> Labels = new();
    private readonly List<ScrollList> Lists = new();
    private readonly List<TextBox> VisibleBoxes = new();

    // Persistent text fields, so typing survives a layout rebuild.
    private readonly TextBox NewDraftBox, ImportBox, LocationBox, IdBox, MusicBox, ViewportBox, ActorBox;

    private Tab CurrentTab = Tab.Drafts;
    private Draft? Draft;
    private bool Dirty;
    private string Status = "";
    private Color StatusColor = Game1.textColor;
    private string Category = "Actor";
    private int SelectedRow = -1;
    private int DraftScroll, CatalogScroll, CommandScroll, TriggerScroll;
    private Dictionary<int, IssueSeverity> RowIssues = new();
    private Form? OpenForm;

    public EditorMenu(IEditorHost host, Draft? draft = null)
        : base(0, 0, 0, 0, showUpperRightCloseButton: true)
    {
        Host = host;
        NewDraftBox = MakeBox();
        ImportBox = MakeBox();
        LocationBox = MakeBox();
        IdBox = MakeBox();
        MusicBox = MakeBox();
        ViewportBox = MakeBox();
        ActorBox = MakeBox();
        if (draft != null)
            Open(draft);
        Layout();
    }

    // ---------- state changes ----------

    private void Open(Draft draft)
    {
        Draft = draft;
        Dirty = false;
        SelectedRow = draft.Commands.Count > 0 ? 0 : -1;
        CommandScroll = TriggerScroll = 0;
        RowIssues.Clear();
        LocationBox.Text = draft.Location;
        IdBox.Text = draft.Id;
        MusicBox.Text = draft.Music;
        ViewportBox.Text = draft.Viewport;
        CurrentTab = Tab.Setup;
        SetStatus($"Opened {draft.Name}.");
    }

    /// <summary>Copies the setup fields into the draft.</summary>
    private void ReadFields()
    {
        if (Draft == null)
            return;
        void Apply(string value, string current, Action<string> set)
        {
            if (value != current)
            {
                set(value);
                Dirty = true;
            }
        }
        Apply(LocationBox.Text.Trim(), Draft.Location, v => Draft.Location = v);
        Apply(IdBox.Text.Trim(), Draft.Id, v => Draft.Id = v);
        Apply(MusicBox.Text.Trim().Length == 0 ? "none" : MusicBox.Text.Trim(), Draft.Music, v => Draft.Music = v);
        Apply(ViewportBox.Text.Trim(), Draft.Viewport, v => Draft.Viewport = v);
    }

    private bool Save()
    {
        if (Draft == null)
            return false;
        ReadFields();
        try
        {
            Host.SaveDraft(Draft);
            Dirty = false;
            SetStatus($"Saved {Draft.Name}.");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
            return false;
        }
    }

    private void Check()
    {
        if (Draft == null || !Save())
            return;
        List<ValidationIssue> issues = Host.CheckDraft(Draft.Name);
        RowIssues = new Dictionary<int, IssueSeverity>();
        foreach (ValidationIssue issue in issues)
        {
            Match m = Regex.Match(issue.Where, @"^command (\d+)");
            if (m.Success)
            {
                int row = int.Parse(m.Groups[1].Value) - EventScript.HeaderLength;
                if (!RowIssues.TryGetValue(row, out IssueSeverity existing) || issue.Severity > existing)
                    RowIssues[row] = issue.Severity;
            }
        }
        int errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        SetStatus(issues.Count == 0 ? "No problems found." : $"{errors} error(s), {issues.Count - errors} warning(s). Details are in the SMAPI console.",
            error: errors > 0);
    }

    private void Play(int fromRow)
    {
        if (Draft == null || !Save())
            return;
        string name = Draft.Name;
        int from = fromRow <= 0 ? 0 : fromRow + EventScript.HeaderLength;
        exitThisMenu();
        Host.PlayDraft(name, from);
    }

    /// <summary>Hides the menu while the player clicks on the map, then brings it back.</summary>
    private void PickTile(string? actor, int facing, Action<int, int, int> done)
    {
        ReadFields();
        Game1.activeClickableMenu = null;
        Host.Pick.PickFor(actor, facing, (x, y, f) =>
        {
            done(x, y, f);
            Dirty = true;
            Game1.activeClickableMenu = this;
            Layout();
        }, () =>
        {
            Game1.activeClickableMenu = this;
            Layout();
        });
    }

    private void SetStatus(string text, bool error = false)
    {
        Status = text;
        StatusColor = error ? Color.DarkRed : Game1.textColor;
    }

    // ---------- layout ----------

    private void Layout()
    {
        width = Math.Min(1280, Game1.uiViewport.Width - 64);
        height = Math.Min(780, Game1.uiViewport.Height - 64);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        upperRightCloseButton = new ClickableTextureComponent(new Rectangle(xPositionOnScreen + width - 36, yPositionOnScreen - 8, 48, 48),
            Game1.mouseCursors, new Rectangle(337, 494, 12, 12), 4f);

        // A box that scrolls away or leaves the screen mustn't keep taking key presses.
        foreach (TextBox box in VisibleBoxes)
            box.Selected = false;
        Buttons.Clear();
        Labels.Clear();
        Lists.Clear();
        VisibleBoxes.Clear();

        if (OpenForm != null)
        {
            OpenForm.Layout(this);
            return;
        }

        int x = xPositionOnScreen + 32, y = yPositionOnScreen + 24;
        x = AddButton(x, y, "Drafts", () => SwitchTab(Tab.Drafts), selected: CurrentTab == Tab.Drafts) + 8;
        x = AddButton(x, y, "Setup", () => SwitchTab(Tab.Setup), enabled: Draft != null, selected: CurrentTab == Tab.Setup) + 8;
        AddButton(x, y, "Commands", () => SwitchTab(Tab.Commands), enabled: Draft != null, selected: CurrentTab == Tab.Commands);
        if (Draft != null)
            Label($"{Draft.Name}{(Dirty ? " *" : "")}  ({Draft.Location})", xPositionOnScreen + width - 420, y + 10);

        Rectangle content = new(xPositionOnScreen + 32, yPositionOnScreen + 96, width - 64, height - 200);
        switch (CurrentTab)
        {
            case Tab.Drafts: LayoutDrafts(content); break;
            case Tab.Setup: LayoutSetup(content); break;
            case Tab.Commands: LayoutCommands(content); break;
        }

        int by = yPositionOnScreen + height - 92;
        int bx = xPositionOnScreen + 32;
        if (Draft != null)
        {
            bx = AddButton(bx, by, "Save", () => Save()) + 8;
            bx = AddButton(bx, by, "Check", Check) + 8;
            bx = AddButton(bx, by, "Play", () => Play(0)) + 8;
        }
        AddButton(bx, by, "Close", () => exitThisMenu());
    }

    private void SwitchTab(Tab tab)
    {
        ReadFields();
        CurrentTab = tab;
        Layout();
    }

    private void LayoutDrafts(Rectangle area)
    {
        int y = area.Y;
        Label("New draft here (name):", area.X, y + 10);
        PlaceBox(NewDraftBox, area.X + 300, y, 360);
        AddButton(area.X + 680, y, "Create", () =>
        {
            string name = NewDraftBox.Text.Trim();
            if (name.Length == 0)
            {
                SetStatus("Type a name for the draft first.", error: true);
                return;
            }
            Point tile = Game1.player.TilePoint;
            Draft draft = Core.Draft.New(name, Game1.currentLocation.Name, tile.X, tile.Y);
            try
            {
                Host.SaveDraft(draft);
                NewDraftBox.Text = "";
                Open(draft);
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, error: true);
            }
            Layout();
        });
        y += 56;
        Label("Open a game event (Location/EventId):", area.X, y + 10);
        PlaceBox(ImportBox, area.X + 460, y, 300);
        AddButton(area.X + 780, y, "Import", () =>
        {
            try
            {
                Open(Host.ImportEvent(ImportBox.Text.Trim()));
                ImportBox.Text = "";
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, error: true);
            }
            Layout();
        });
        y += 72;
        Label("Your drafts:", area.X, y);
        y += 36;
        var names = Host.DraftNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        AddList(new Rectangle(area.X, y, area.Width, area.Bottom - y), names.Count, () => DraftScroll, v => DraftScroll = v,
            (i, row) => AddRow(row, names[i], () =>
            {
                try
                {
                    Open(Host.LoadDraft(names[i]));
                }
                catch (Exception ex)
                {
                    SetStatus(ex.Message, error: true);
                }
                Layout();
            }));
    }

    private void LayoutSetup(Rectangle area)
    {
        Draft d = Draft!;
        int y = area.Y, labelX = area.X, fieldX = area.X + 160;
        Label("Location", labelX, y + 10);
        PlaceBox(LocationBox, fieldX, y, 300);
        AddButton(fieldX + 320, y, "Here", () => { LocationBox.Text = Game1.currentLocation.Name; ReadFields(); Layout(); });
        Label("Event ID", fieldX + 480, y + 10);
        PlaceBox(IdBox, fieldX + 620, y, Math.Max(200, area.Right - fieldX - 620));
        y += 56;
        Label("Music", labelX, y + 10);
        PlaceBox(MusicBox, fieldX, y, 300);
        int bx = AddButton(fieldX + 320, y, "Listen", () =>
        {
            string track = MusicBox.Text.Trim();
            if (track is "" or "none" or "continue")
                SetStatus("'none' and 'continue' have nothing to play.");
            else
                Game1.changeMusicTrack(track);
        }) + 8;
        AddButton(bx, y, "Stop", () => Game1.changeMusicTrack("none"));
        Label("Camera", fieldX + 480, y + 10);
        PlaceBox(ViewportBox, fieldX + 620, y, 180);
        AddButton(fieldX + 820, y, "Pick", () => PickTile(null, 2, (x, ty, _) => ViewportBox.Text = $"{x} {ty}"));
        y += 72;

        // Actors and triggers side by side.
        int half = (area.Width - 32) / 2;
        Label("Actors at the start", area.X, y);
        Label("Triggers (all must be true)", area.X + half + 32, y);
        y += 36;
        int listBottom = area.Bottom - 56;
        Rectangle actorArea = new(area.X, y, half, listBottom - y);
        int rowsFit = actorArea.Height / RowHeight;
        for (int i = 0; i < d.Actors.Count && i < rowsFit; i++)
        {
            ActorPlacement actor = d.Actors[i];
            int ry = y + i * RowHeight;
            Label($"{actor.Name} {actor.X} {actor.Y} ({FacingNames[actor.Facing & 3]})", area.X, ry + 8);
            int ax = AddButton(area.X + half - 300, ry, "Pick", () => PickTile(actor.Name, actor.Facing, (x, ty, f) =>
            {
                actor.X = x;
                actor.Y = ty;
                actor.Facing = f;
            }), small: true) + 4;
            ax = AddButton(ax, ry, "Turn", () => { actor.Facing = (actor.Facing + 1) % 4; Dirty = true; Layout(); }, small: true) + 4;
            if (i > 0)
                AddButton(ax, ry, "Remove", () => { d.Actors.Remove(actor); Dirty = true; Layout(); }, small: true);
        }
        PlaceBox(ActorBox, area.X, listBottom + 8, 240);
        AddButton(area.X + 256, listBottom + 8, "Add actor", () =>
        {
            string name = ActorBox.Text.Trim();
            if (name.Length == 0)
            {
                SetStatus("Type the actor's name first, like Lewis.", error: true);
                return;
            }
            ActorBox.Text = "";
            PickTile(name, 2, (x, ty, f) => d.Actors.Add(new ActorPlacement { Name = name, X = x, Y = ty, Facing = f }));
        });

        Rectangle triggerArea = new(area.X + half + 32, y, half, listBottom - y);
        AddList(triggerArea, d.Conditions.Count, () => TriggerScroll, v => TriggerScroll = v, (i, row) =>
        {
            Label(Shorten(d.Conditions[i], 34), row.X, row.Y + 8);
            int tx = AddButton(row.Right - 196, row.Y, "Edit", () => OpenTriggerForm(i), small: true) + 4;
            AddButton(tx, row.Y, "Remove", () => { d.Conditions.RemoveAt(i); Dirty = true; Layout(); }, small: true);
        });
        AddButton(triggerArea.X, listBottom + 8, "Add trigger", () => OpenTriggerForm(-1));
    }

    private void LayoutCommands(Rectangle area)
    {
        Draft d = Draft!;
        int y = area.Y;
        int leftWidth = 480;

        // Left: the catalog by category.
        int cx = area.X;
        foreach (string category in Categories)
            cx = AddButton(cx, y, category, () => { Category = category; CatalogScroll = 0; Layout(); }, small: true, selected: Category == category) + 4;
        var commands = Host.Catalog.Commands.Where(c => c.Category == Category).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        Rectangle catalogArea = new(area.X, y + 52, leftWidth, area.Bottom - y - 52);
        AddList(catalogArea, commands.Count, () => CatalogScroll, v => CatalogScroll = v,
            (i, row) => AddRow(row, commands[i].Name, () => OpenCommandForm(commands[i], -1), hover: commands[i].Description));

        // Right: the event's commands.
        int rx = area.X + leftWidth + 32;
        int rightWidth = area.Right - rx;
        Rectangle listArea = new(rx, y, rightWidth, area.Bottom - y - 56);
        AddList(listArea, d.Commands.Count, () => CommandScroll, v => CommandScroll = v, (i, row) =>
        {
            Color color = RowIssues.TryGetValue(i, out IssueSeverity s) ? (s == IssueSeverity.Error ? Color.DarkRed : Color.DarkOrange) : Game1.textColor;
            string number = (i + EventScript.HeaderLength).ToString().PadLeft(3);
            AddRow(row, $"{number}  {Shorten(d.Commands[i], 70)}", () => { SelectedRow = i; Layout(); }, selected: i == SelectedRow, color: color,
                hover: Host.Catalog.FindCommand(FirstWord(d.Commands[i]))?.Description);
        });

        int by = area.Bottom - 48;
        int bx = rx;
        bool hasRow = SelectedRow >= 0 && SelectedRow < d.Commands.Count;
        bx = AddButton(bx, by, "Edit", () => OpenCommandForm(Host.Catalog.FindCommand(FirstWord(d.Commands[SelectedRow])), SelectedRow), enabled: hasRow, small: true) + 4;
        bx = AddButton(bx, by, "Delete", () => { d.Commands.RemoveAt(SelectedRow); SelectedRow = Math.Min(SelectedRow, d.Commands.Count - 1); Dirty = true; Layout(); }, enabled: hasRow, small: true) + 4;
        bx = AddButton(bx, by, "Up", () => Swap(SelectedRow, SelectedRow - 1), enabled: hasRow && SelectedRow > 0, small: true) + 4;
        bx = AddButton(bx, by, "Down", () => Swap(SelectedRow, SelectedRow + 1), enabled: hasRow && SelectedRow < d.Commands.Count - 1, small: true) + 4;
        bx = AddButton(bx, by, "Prev", () => MoveSelection(-1), enabled: hasRow && SelectedRow > 0, small: true) + 4;
        bx = AddButton(bx, by, "Next", () => MoveSelection(1), enabled: hasRow && SelectedRow < d.Commands.Count - 1, small: true) + 4;
        AddButton(bx, by, "Play from here", () => Play(SelectedRow), enabled: hasRow, small: true);
    }

    private void Swap(int a, int b)
    {
        List<string> commands = Draft!.Commands;
        (commands[a], commands[b]) = (commands[b], commands[a]);
        SelectedRow = b;
        Dirty = true;
        KeepSelectionVisible();
        Layout();
    }

    private void MoveSelection(int delta)
    {
        if (Draft == null || Draft.Commands.Count == 0)
            return;
        SelectedRow = Math.Clamp(SelectedRow + delta, 0, Draft.Commands.Count - 1);
        KeepSelectionVisible();
        Layout();
    }

    private void KeepSelectionVisible()
    {
        int visible = Math.Max(1, (height - 200 - 56) / RowHeight);
        if (SelectedRow < CommandScroll)
            CommandScroll = SelectedRow;
        else if (SelectedRow >= CommandScroll + visible)
            CommandScroll = SelectedRow - visible + 1;
    }

    // ---------- forms ----------

    private void OpenCommandForm(CommandInfo? command, int editRow)
    {
        string? existing = editRow >= 0 ? Draft!.Commands[editRow] : null;
        OpenForm = Form.ForCommand(command, existing, text =>
        {
            if (editRow >= 0)
            {
                Draft!.Commands[editRow] = text;
                SelectedRow = editRow;
            }
            else
            {
                List<string> commands = Draft!.Commands;
                int at = SelectedRow >= 0 ? SelectedRow + 1 : commands.Count;
                // Keep 'end' last when adding to the bottom.
                if (at == commands.Count && at > 0 && FirstWord(commands[at - 1]).Equals("end", StringComparison.OrdinalIgnoreCase))
                    at--;
                commands.Insert(at, text);
                SelectedRow = at;
                KeepSelectionVisible();
            }
            Dirty = true;
        });
        Layout();
    }

    private void OpenTriggerForm(int editIndex)
    {
        string? existing = editIndex >= 0 ? Draft!.Conditions[editIndex] : null;
        OpenForm = Form.ForTrigger(Host.Catalog, existing, text =>
        {
            if (editIndex >= 0)
                Draft!.Conditions[editIndex] = text;
            else
                Draft!.Conditions.Add(text);
            Dirty = true;
        });
        Layout();
    }

    internal void CloseForm()
    {
        OpenForm = null;
        Layout();
    }

    internal void CloseFormLayout() => Layout();

    internal void HidePick(string? actor, Action<int, int, int> done) => PickTile(actor, 2, done);

    // ---------- widgets ----------

    internal int AddButton(int x, int y, string label, Action onClick, bool enabled = true, bool selected = false, bool small = false)
    {
        Vector2 size = Game1.smallFont.MeasureString(label);
        var bounds = new Rectangle(x, y, (int)size.X + (small ? 24 : 40), small ? 40 : 48);
        Buttons.Add(new Button(bounds, label, onClick, enabled, selected, Flat: false, Game1.textColor, null));
        return bounds.Right;
    }

    internal void AddRow(Rectangle row, string label, Action onClick, bool selected = false, Color? color = null, string? hover = null) =>
        Buttons.Add(new Button(row, label, onClick, true, selected, Flat: true, color ?? Game1.textColor, hover));

    internal void Label(string text, int x, int y, Color? color = null) =>
        Labels.Add((text, new Vector2(x, y), color ?? Game1.textColor));

    internal void PlaceBox(TextBox box, int x, int y, int boxWidth)
    {
        box.X = x;
        box.Y = y;
        box.Width = boxWidth;
        VisibleBoxes.Add(box);
    }

    internal void AddList(Rectangle area, int count, Func<int> getScroll, Action<int> setScroll, Action<int, Rectangle> addRow, int rowHeight = RowHeight)
    {
        int visible = Math.Max(1, area.Height / rowHeight);
        int max = Math.Max(0, count - visible);
        int scroll = Math.Clamp(getScroll(), 0, max);
        setScroll(scroll);
        for (int i = scroll; i < count && i < scroll + visible; i++)
            addRow(i, new Rectangle(area.X, area.Y + (i - scroll) * rowHeight, area.Width, rowHeight - 4));
        Lists.Add(new ScrollList(area, max, getScroll, setScroll));
    }

    internal static TextBox MakeBox() =>
        new(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Game1.textColor) { limitWidth = false };

    internal static string FirstWord(string command)
    {
        string trimmed = command.TrimStart();
        int space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }

    internal static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 3)] + "...";

    // ---------- input and drawing ----------

    private bool Typing => VisibleBoxes.Any(b => b.Selected);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        foreach (TextBox box in VisibleBoxes)
            box.Update();
        if (upperRightCloseButton.containsPoint(x, y))
        {
            exitThisMenu();
            return;
        }
        foreach (Button button in Buttons.ToList())
        {
            if (button.Enabled && button.Bounds.Contains(x, y))
            {
                Game1.playSound("smallSelect");
                button.OnClick();
                return;
            }
        }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        foreach (ScrollList list in Lists)
        {
            if (list.Area.Contains(Game1.getMouseX(), Game1.getMouseY()))
            {
                list.Set(Math.Clamp(list.Get() + (direction > 0 ? -1 : 1), 0, list.Max));
                Layout();
                return;
            }
        }
    }

    public override void receiveKeyPress(Keys key)
    {
        if (Typing)
            return;
        if (key == Keys.Escape)
        {
            if (OpenForm != null)
                CloseForm();
            else
                exitThisMenu();
        }
        else if (CurrentTab == Tab.Commands && OpenForm == null && key is Keys.Up or Keys.Down)
        {
            MoveSelection(key == Keys.Up ? -1 : 1);
        }
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

    protected override void cleanupBeforeExit()
    {
        foreach (TextBox box in VisibleBoxes)
            box.Selected = false;
        ReadFields();
        if (Dirty && Draft != null)
            Save();
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.5f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

        string? hover = null;
        int mx = Game1.getMouseX(), my = Game1.getMouseY();
        foreach (Button button in Buttons)
        {
            bool hovered = button.Enabled && button.Bounds.Contains(mx, my);
            if (hovered && button.Hover is { Length: > 0 })
                hover = button.Hover;
            if (button.Flat)
            {
                if (button.Selected || hovered)
                    b.Draw(Game1.staminaRect, button.Bounds, (button.Selected ? Color.Wheat : Color.Wheat * 0.5f));
                b.DrawString(Game1.smallFont, button.Label, new Vector2(button.Bounds.X + 8, button.Bounds.Y + 6), button.Color);
                continue;
            }
            Color tint = !button.Enabled ? Color.Gray : button.Selected ? Color.Wheat : hovered ? Color.LightGoldenrodYellow : Color.White;
            drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), button.Bounds.X, button.Bounds.Y, button.Bounds.Width, button.Bounds.Height, tint, 4f, drawShadow: false);
            Vector2 size = Game1.smallFont.MeasureString(button.Label);
            b.DrawString(Game1.smallFont, button.Label, new Vector2(button.Bounds.Center.X - size.X / 2, button.Bounds.Center.Y - size.Y / 2 + 2),
                button.Enabled ? Game1.textColor : Game1.textColor * 0.5f);
        }
        foreach ((string text, Vector2 position, Color color) in Labels)
            b.DrawString(Game1.smallFont, text, position, color);
        foreach (TextBox box in VisibleBoxes)
            box.Draw(b, drawShadow: false);

        // The hovered command's description, or the status line.
        int footerY = yPositionOnScreen + height - 40;
        if (hover != null)
            b.DrawString(Game1.smallFont, Shorten(hover, 110), new Vector2(xPositionOnScreen + 32, footerY - 4), Color.DarkSlateBlue);
        else if (Status.Length > 0)
            b.DrawString(Game1.smallFont, Shorten(Status, 110), new Vector2(xPositionOnScreen + 32, footerY - 4), StatusColor);

        upperRightCloseButton.draw(b);
        drawMouse(b);
    }

    private sealed record Button(Rectangle Bounds, string Label, Action OnClick, bool Enabled, bool Selected, bool Flat, Color Color, string? Hover);

    private sealed record ScrollList(Rectangle Area, int Max, Func<int> Get, Action<int> Set);
}
