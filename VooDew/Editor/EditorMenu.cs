using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using VooDew.Core;
using VooDew.Tools;

namespace VooDew.Editor;

// What the editor needs from the rest of the mod.
internal interface IEditorHost
{
    Catalog Catalog { get; }
    // Event commands other mods add.
    ModCommands ModCommands { get; }
    PickMode Pick { get; }

    // Named animations and the animation tool.
    AnimationLibrary Animations { get; }
    // The key that runs the next command in step mode.
    SButton StepKey { get; }
    IEnumerable<string> DraftNames();
    Draft LoadDraft(string name);
    void SaveDraft(Draft draft);
    // Moves a draft into the drafts/deleted folder and returns that folder.
    string DeleteDraft(string name);
    Draft ImportEvent(string target);
    List<ValidationIssue> CheckDraft(string name);

    // Every event in the game, with the location and the mod that added it.
    List<FoundEvent> FindEvents();
    List<FoundEvent> BrowseEvents();

    // World states events use, each with the first event that uses it.
    IReadOnlyDictionary<string, string> FindWorldStates();

    // Checks a draft as it is now, without saving it or writing to the console.
    List<ValidationIssue> CheckQuietly(Draft draft);
    // onFinished runs when the test ends, whether it finished, was skipped, or couldn't start.
    void PlayDraft(string name, int fromCommand, Action? onFinished = null);
    ExportResult ExportDraft(string name);
}

// The event editor: pick or create a draft, set up the header and triggers, and build the command list from the
// catalog's five categories. It reads and writes the same draft files as the console tools.
internal sealed class EditorMenu : IClickableMenu
{
    private enum Tab { Drafts, Setup, Commands }

    private static readonly string[] Categories = { "Actor", "Item", "World", "Speech", "Event" };

    // The Animation category: the animation tool, playAnimation, and loaded animations.
    private const string AnimationCategory = "Animation";
    // Commands added by other mods, which VooDew's catalog doesn't describe.
    private const string CustomCategory = "Custom";
    private const int RowHeight = 40;

    // Dark enough to read on the menu's cream, and apart from the red of an error.
    private static readonly Color WarningColor = new(168, 84, 0);

    // Multiplies the button's orange texture down to a dark brown.
    private static readonly Color SelectedButton = new(150, 95, 60);

    private readonly IEditorHost Host;
    private readonly List<Button> Buttons = new();
    private readonly List<(string Text, Vector2 Position, Color Color)> Labels = new();
    private readonly List<ScrollList> Lists = new();
    private readonly List<EditBox> VisibleBoxes = new();

    // Persistent text fields, so typing survives a layout rebuild.
    private readonly EditBox NewDraftBox, ImportBox, LocationBox, IdBox, MusicBox, ViewportBox, CommandSearchBox;

    private Tab CurrentTab = Tab.Drafts;

    // Undo: copies of the draft before each change, newest last. Changes are spotted by comparing the draft with how
    // it looked at the last layout, so every kind of edit is covered without each one recording itself.
    private const int UndoLimit = 100;
    private readonly List<string> UndoSteps = new();
    private string? LastState;
    private Draft? Draft;
    private bool Dirty;
    private string Status = "";
    private Color StatusColor = Game1.textColor;

    // Shown when pointing at the status line, for messages too long to fit there.
    private string? StatusDetails;

    // The draft whose Delete was clicked once. A second click deletes it.
    private string? ConfirmDelete;

    // The category shown, or empty for every command.
    private string Category = "";
    private bool ChoosingCategory;
    private string CommandSearched = "";
    private int SelectedRow = -1;
    private int VisibleCommands = 1;
    private int ActorScroll, DraftScroll, CatalogScroll, CommandScroll, TriggerScroll;
    private readonly Dictionary<int, ValidationIssue> RowIssues = new();
    private Form? OpenForm;
    private SongPicker? Songs;
    private PortraitPicker? Portraits;
    private EmotePicker? Emotes;
    private ChoicePicker? Picker;
    private EventBrowser? Browser;

    public EditorMenu(IEditorHost host, Draft? draft = null)
        : base(0, 0, 0, 0, showUpperRightCloseButton: true)
    {
        Host = host;
        NewDraftBox = new EditBox();
        ImportBox = new EditBox();
        LocationBox = new EditBox();
        IdBox = new EditBox();
        MusicBox = new EditBox();
        ViewportBox = new EditBox();
        CommandSearchBox = new EditBox { Placeholder = I18n.Get("commands.search") };
        if (draft != null)
            Open(draft);
        Layout();
    }

    // ---------- state changes ----------

    private void Open(Draft draft)
    {
        LastOpened = new WeakReference<EditorMenu>(this);
        Draft = draft;
        Dirty = false;
        UndoSteps.Clear();
        LastState = Snapshot(draft);
        SelectedRow = draft.Commands.Count > 0 ? 0 : -1;
        CommandScroll = TriggerScroll = ActorScroll = 0;
        RowIssues.Clear();
        LocationBox.Text = draft.Location;
        IdBox.Text = draft.Id;
        MusicBox.Text = draft.Music;
        ViewportBox.Text = draft.Viewport;
        CurrentTab = Tab.Setup;
        SetStatus(I18n.Get("menu.opened", new { name = draft.Name }));
    }

    private static string Snapshot(Draft draft) => System.Text.Json.JsonSerializer.Serialize(draft);

    // Records how the draft looked before a change, if it changed since the last layout.
    private void TrackChanges()
    {
        if (Draft == null)
        {
            UndoSteps.Clear();
            LastState = null;
            return;
        }
        string now = Snapshot(Draft);
        if (LastState != null && now != LastState)
        {
            UndoSteps.Add(LastState);
            if (UndoSteps.Count > UndoLimit)
                UndoSteps.RemoveAt(0);
        }
        LastState = now;
    }

    private void Undo()
    {
        ReadFields();
        TrackChanges(); // typing in a setup box counts as a step of its own
        if (Draft == null || UndoSteps.Count == 0)
            return;
        string before = UndoSteps[^1];
        UndoSteps.RemoveAt(UndoSteps.Count - 1);
        Draft? restored = System.Text.Json.JsonSerializer.Deserialize<Draft>(before);
        if (restored == null)
            return;
        Draft = restored;
        LastState = before;
        Dirty = true;
        LocationBox.Text = restored.Location;
        IdBox.Text = restored.Id;
        MusicBox.Text = restored.Music;
        ViewportBox.Text = restored.Viewport;
        SelectedRow = Math.Min(SelectedRow, restored.Commands.Count - 1);
        Recheck();
        SetStatus(I18n.Get("menu.undone", new { count = UndoSteps.Count }));
        Layout();
    }

    // Copies the setup fields into the draft.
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

    // The editor used last, which may be hidden while a tile is picked or an animation is made.
    private static WeakReference<EditorMenu>? LastOpened;

    // Saves any changes when the game closes, since menus aren't told about that.
    internal static void SaveBeforeClosing()
    {
        if (LastOpened?.TryGetTarget(out EditorMenu? menu) == true)
            menu.SaveChanges();
    }

    // Saves if there's anything to save. Returns false if it couldn't be.
    private bool SaveChanges()
    {
        ReadFields();
        return !Dirty || Draft == null || Save();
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
            SetStatus(I18n.Get("menu.saved", new { name = Draft.Name }));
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
        MarkRows(issues);
        int errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        SetStatus(issues.Count == 0 ? I18n.Get("menu.no_problems") : I18n.Get("menu.check_result", new { errors, warnings = issues.Count - errors }),
            error: errors > 0);
    }

    private void MarkRows(List<ValidationIssue> issues)
    {
        RowIssues.Clear();
        foreach (ValidationIssue issue in issues.Where(i => i.Command >= EventScript.HeaderLength))
        {
            int row = issue.Command - EventScript.HeaderLength;
            if (!RowIssues.TryGetValue(row, out ValidationIssue? existing) || issue.Severity > existing.Severity)
                RowIssues[row] = issue;
        }
    }

    // Updates the marked commands after a change, and says what's wrong with one that was just added or edited.
    private void Recheck(int changedRow = -1)
    {
        MarkRows(Host.CheckQuietly(Draft!));
        SetStatus(""); // the last check's result no longer applies
        if (RowIssues.TryGetValue(changedRow, out ValidationIssue? issue))
        {
            SetStatus(issue.Message, error: true);
            if (issue.Severity == IssueSeverity.Warning)
                StatusColor = WarningColor;
        }
    }

    // Saves, then goes to the first error if there is one. Returns whether the draft is ready to play or export.
    private bool SaveWithoutErrors(string statusKey)
    {
        if (Draft == null || !Save())
            return false;
        List<ValidationIssue> issues = Host.CheckQuietly(Draft);
        if (issues.FirstOrDefault(i => i.Severity == IssueSeverity.Error) is { } error)
        {
            MarkRows(issues);
            if (error.Command >= EventScript.HeaderLength)
            {
                CurrentTab = Tab.Commands;
                SelectedRow = error.Command - EventScript.HeaderLength;
                KeepSelectionVisible();
            }
            SetStatus(I18n.Get(statusKey, new { error = error.Message }), error: true);
            Layout();
            return false;
        }
        return true;
    }

    private void Play(int fromRow)
    {
        // An event with errors doesn't play, so stay here and go to the first one.
        if (!SaveWithoutErrors("menu.fix_before_play"))
            return;
        string name = Draft!.Name;
        int from = fromRow <= 0 ? 0 : fromRow + EventScript.HeaderLength;
        exitThisMenu();
        // Comes back on the same draft, tab, and row afterward.
        Host.PlayDraft(name, from, ReturnAfterTest);
    }

    // Comes back after a test. The draft file may have been changed in a text editor meanwhile (auto-replay).
    internal void ReturnAfterTest()
    {
        Game1.activeClickableMenu = this;
        ReloadFromDisk();
        Layout();
    }

    internal bool IsShowing(string? name) => Draft != null && name != null && Draft.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    // Takes the draft's file as it is now, if it changed outside the editor, so the editor never saves an old copy
    // over it. Keeps the tab and row. Returns false if the editor has unsaved changes of its own (nothing is lost).
    internal bool ReloadFromDisk()
    {
        if (Draft == null)
            return true;
        if (Dirty)
            return false;
        Draft fresh;
        try
        {
            fresh = Host.LoadDraft(Draft.Name);
        }
        catch (Exception)
        {
            return true;
        }
        if (fresh.ToText() == Draft.ToText())
            return true;
        Tab tab = CurrentTab;
        int row = SelectedRow, scroll = CommandScroll;
        Open(fresh);
        CurrentTab = tab;
        SelectedRow = Math.Min(row, fresh.Commands.Count - 1);
        CommandScroll = scroll;
        SetStatus(I18n.Get("menu.reloaded", new { name = fresh.Name }));
        return true;
    }

    // Writes the Content Patcher pack and says where, since not everyone can see the SMAPI console.
    private void Export()
    {
        if (!SaveWithoutErrors("menu.fix_before_export"))
            return;
        try
        {
            ExportResult result = Host.ExportDraft(Draft!.Name);
            DesktopClipboard.SetText(result.Folder);
            SetStatus(I18n.Get(result.Notes.Count == 0 ? "menu.exported" : "menu.exported_notes", new { path = result.Folder, count = result.Notes.Count }));
            if (result.Notes.Count > 0)
                StatusDetails = string.Join("\n\n", result.Notes);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
        }
        Layout();
    }

    // Hides the menu while the player clicks on the map, then brings it back.
    private void PickTile(string? actor, int facing, Action<int, int, int> done, bool camera = false, Point? cameraStart = null)
    {
        // If it can't be saved, the reason is in the status line when the editor comes back.
        SaveChanges();
        Game1.activeClickableMenu = null;
        // Tiles are only right on the scene's own map. The sandbox goes there first, but a real save isn't moved around.
        string? location = SceneLocation();
        bool elsewhere = location != null && !location.Equals(Game1.currentLocation.Name, StringComparison.OrdinalIgnoreCase);
        if (elsewhere && Sandbox.IsActive && !Game1.eventUp && Game1.getLocationFromName(location) != null)
        {
            GoTo(location!, () => StartPick(actor, facing, done, null, camera, cameraStart));
            return;
        }
        StartPick(actor, facing, done, elsewhere ? I18n.Get("pick.other_map", new { location, here = Game1.currentLocation.Name }) : null, camera, cameraStart);
    }

    // The map the scene is on at the command being filled in, or at the start for the Setup tab. Null when it's
    // on a temporary map, which can't be visited.
    private string? SceneLocation()
    {
        string? location = Draft?.Location;
        if (Draft == null || OpenForm == null || CurrentTab != Tab.Commands)
            return location;
        // With nothing selected, the new command goes at the end.
        foreach (string command in SelectedRow >= 0 ? Draft.Commands.Take(SelectedRow + 1) : Draft.Commands)
        {
            IReadOnlyList<string> tokens = EventScript.Tokenize(command);
            if (tokens.Count < 2)
                continue;
            if (tokens[0].Equals("changeLocation", StringComparison.OrdinalIgnoreCase))
                location = tokens[1];
            else if (tokens[0].Equals("changeToTemporaryMap", StringComparison.OrdinalIgnoreCase))
                location = null;
        }
        return location;
    }

    private void GoTo(string location, Action? arrived)
    {
        Point tile = ArrivalTile(location);
        LocationRequest request = Game1.getLocationRequest(location);
        if (arrived != null)
            request.OnWarp += () => arrived();
        Game1.warpFarmer(request, tile.X, tile.Y, 2);
    }

    // Every map the event visits, in order, leaving out any that don't exist.
    private List<string> SceneMaps() => Draft == null ? new() : Draft.Commands
        .Select(c => EventScript.Tokenize(c))
        .Where(t => t.Count > 1 && t[0].Equals("changeLocation", StringComparison.OrdinalIgnoreCase))
        .Select(t => t[1])
        .Prepend(Draft.Location)
        .Select(name => Game1.getLocationFromName(name)?.Name)
        .OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    // Where the player arrives to pick a tile: the camera's starting spot, or the map's usual entrance.
    private Point ArrivalTile(string location)
    {
        GameLocation map = Game1.getLocationFromName(location);
        string[] camera = Draft!.Viewport.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (location.Equals(Draft.Location, StringComparison.OrdinalIgnoreCase) && camera.Length >= 2
            && int.TryParse(camera[0], out int cx) && int.TryParse(camera[1], out int cy) && cx > 0 && cy > 0)
        {
            // The player needs somewhere to stand, and the camera may be over a wall, or off this map.
            if (MapTiles.State(map, cx, cy) != TileState.OffMap)
                return MapTiles.NearestOpen(map, new Point(cx, cy));
        }
        return MapTiles.Entrance(map);
    }

    private void StartPick(string? actor, int facing, Action<int, int, int> done, string? warning, bool camera = false, Point? cameraStart = null)
    {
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
        }, warning, camera, cameraStart);
        // Moving between maps is only for the sandbox, like going to the scene's map. Setup has one map: everything
        // there is where the event starts, and a spot picked on a later map would replace it.
        if (Sandbox.IsActive && !Game1.eventUp && OpenForm != null && CurrentTab == Tab.Commands)
            Host.Pick.OfferMaps(SceneMaps(), SceneLocation(), map => GoTo(map, null));
    }

    private void SetStatus(string text, bool error = false)
    {
        Status = text;
        StatusColor = error ? Color.DarkRed : Game1.textColor;
        StatusDetails = null;
        ConfirmDelete = null;
    }

    // ---------- layout ----------

    private void Layout()
    {
        width = Math.Min(1600, Game1.uiViewport.Width - 64);
        height = Math.Min(920, Game1.uiViewport.Height - 64);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        TrackChanges();
        upperRightCloseButton = new ClickableTextureComponent(new Rectangle(xPositionOnScreen + width - 36, yPositionOnScreen - 8, 48, 48),
            Game1.mouseCursors, new Rectangle(337, 494, 12, 12), 4f);

        // A box that scrolls away or leaves the screen mustn't keep taking key presses.
        foreach (EditBox box in VisibleBoxes)
            box.Selected = false;
        Buttons.Clear();
        Labels.Clear();
        Lists.Clear();
        VisibleBoxes.Clear();

        if (Songs != null)
        {
            Songs.Layout(this);
            return;
        }
        if (Portraits != null)
        {
            Portraits.Layout(this);
            return;
        }
        if (Emotes != null)
        {
            Emotes.Layout(this);
            return;
        }
        if (Picker != null)
        {
            Picker.Layout(this);
            return;
        }
        if (Browser != null)
        {
            Browser.Layout(this);
            return;
        }
        if (OpenForm != null)
        {
            OpenForm.Layout(this);
            return;
        }

        int x = xPositionOnScreen + 32, y = yPositionOnScreen + 24;
        x = AddButton(x, y, I18n.Get("tab.drafts"), () => SwitchTab(Tab.Drafts), selected: CurrentTab == Tab.Drafts) + 8;
        x = AddButton(x, y, I18n.Get("tab.setup"), () => SwitchTab(Tab.Setup), enabled: Draft != null, selected: CurrentTab == Tab.Setup) + 8;
        x = AddButton(x, y, I18n.Get("tab.commands"), () => SwitchTab(Tab.Commands), enabled: Draft != null, selected: CurrentTab == Tab.Commands);
        if (Draft != null)
        {
            // Right-aligned in whatever room the tabs leave, clear of the close button.
            int right = xPositionOnScreen + width - 56;
            string title = Fit($"{Draft.Name}{(Dirty ? " " + I18n.Get("menu.unsaved") : "")}  ({Draft.Location})", right - x - 24);
            Label(title, right - TextWidth(title), y + 10);
        }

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
            bx = AddButton(bx, by, I18n.Get("button.save"), () => { Save(); Layout(); }) + 8;
            bx = AddButton(bx, by, I18n.Get("button.check"), () => { Check(); Layout(); }) + 8;
            bx = AddButton(bx, by, I18n.Get("button.play"), () => Play(0)) + 8;
            // Step mode, for players without the console: tests pause before each command until the step key.
            bx = AddButton(bx, by, I18n.Get("button.step"), () =>
            {
                StepMode.IsOn = !StepMode.IsOn;
                SetStatus(StepMode.IsOn ? I18n.Get("menu.step_on", new { key = Host.StepKey }) : I18n.Get("log.step_off"));
                Layout();
            }, selected: StepMode.IsOn, hover: I18n.Get("button.step_hover", new { key = Host.StepKey })) + 8;
            bx = AddButton(bx, by, I18n.Get("button.export"), Export) + 8;
            bx = AddButton(bx, by, I18n.Get("button.undo"), Undo, enabled: UndoSteps.Count > 0) + 8;
        }
        AddButton(bx, by, I18n.Get("button.close"), () => exitThisMenu());
    }

    private void SwitchTab(Tab tab)
    {
        ReadFields();
        CurrentTab = tab;
        Layout();
    }

    // Opens a game event as a draft, or the draft with that name.
    private void ImportTarget(string target)
    {
        if (!SaveChanges())
            return;
        try
        {
            // A draft's name works here too, even written like a game event (Town/Test3).
            string afterSlash = target[(target.IndexOf('/') + 1)..];
            string? draft = Host.DraftNames().FirstOrDefault(n => n.Equals(target, StringComparison.OrdinalIgnoreCase));
            if (draft != null)
                Open(Host.LoadDraft(draft));
            else
            {
                try
                {
                    Open(Host.ImportEvent(target));
                }
                catch (Exception) when (Host.DraftNames().FirstOrDefault(n => n.Equals(afterSlash, StringComparison.OrdinalIgnoreCase)) is { } named)
                {
                    Open(Host.LoadDraft(named));
                }
            }
            ImportBox.Text = "";
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
        }
        Layout();
    }

    // Lists every event in the game, so one can be imported without knowing its ID.
    private void BrowseEvents()
    {
        ReadFields();
        try
        {
            Browser = new EventBrowser(Host.BrowseEvents(), target => ImportTarget(target));
            SetStatus("");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
        }
        Layout();
    }

    private void LayoutDrafts(Rectangle area)
    {
        int y = area.Y;
        string newLabel = I18n.Get("drafts.new"), importLabel = I18n.Get("drafts.import");
        int fieldX = area.X + Math.Max(TextWidth(newLabel), TextWidth(importLabel)) + 16;
        int boxWidth = Math.Min(360, area.Right - fieldX - 200);
        Label(newLabel, area.X, y + 10);
        PlaceBox(NewDraftBox, fieldX, y, boxWidth);
        AddButton(fieldX + boxWidth + 16, y, I18n.Get("button.create"), () =>
        {
            string name = NewDraftBox.Text.Trim();
            if (name.Length == 0)
            {
                SetStatus(I18n.Get("drafts.need_name"), error: true);
                return;
            }
            if (Host.DraftNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                SetStatus(I18n.Get("drafts.name_taken", new { name }), error: true);
                return;
            }
            // Opening a draft replaces the one that's open, so its changes are saved first.
            if (!SaveChanges())
                return;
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
        Label(importLabel, area.X, y + 10);
        PlaceBox(ImportBox, fieldX, y, boxWidth);
        int importX = AddButton(fieldX + boxWidth + 16, y, I18n.Get("button.import"), () => ImportTarget(ImportBox.Text.Trim())) + 8;
        AddButton(importX, y, I18n.Get("button.browse"), BrowseEvents);
        y += 72;
        Label(I18n.Get("drafts.yours"), area.X, y);
        y += 36;
        var names = Host.DraftNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        string delete = I18n.Get("button.delete"), sure = I18n.Get("drafts.sure");
        int deleteWidth = Math.Max(ButtonWidth(delete, small: true), ButtonWidth(sure, small: true));
        AddList(new Rectangle(area.X, y, area.Width, area.Bottom - y), names.Count, () => DraftScroll, v => DraftScroll = v,
            (i, row) =>
            {
                // Added before the row, since a click goes to the first button under it.
                string name = names[i];
                bool confirming = name.Equals(ConfirmDelete, StringComparison.OrdinalIgnoreCase);
                AddButton(row.Right - deleteWidth - 8, row.Y, confirming ? sure : delete, () => DeleteDraft(name), small: true);
                AddRow(new Rectangle(row.X, row.Y, row.Width - deleteWidth - 16, row.Height), Fit(name, row.Width - deleteWidth - 32), () =>
                {
                    // Before loading, in case it's the draft that's already open.
                    if (!SaveChanges())
                        return;
                    try
                    {
                        Open(Host.LoadDraft(name));
                    }
                    catch (Exception ex)
                    {
                        SetStatus(ex.Message, error: true);
                    }
                    Layout();
                });
            });
    }

    // The first click asks, the second moves the draft to drafts/deleted, where it can be brought back.
    private void DeleteDraft(string name)
    {
        if (!name.Equals(ConfirmDelete, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(I18n.Get("drafts.confirm_delete", new { name }));
            StatusColor = WarningColor;
            ConfirmDelete = name;
            Layout();
            return;
        }
        try
        {
            // The open draft goes too, without saving its changes: throwing them away is the point.
            if (Draft != null && Draft.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                Draft = null;
                Dirty = false;
                RowIssues.Clear();
            }
            string folder = Host.DeleteDraft(name);
            SetStatus(I18n.Get("drafts.deleted", new { name, folder }));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
        }
        Layout();
    }

    private void LayoutSetup(Rectangle area)
    {
        Draft d = Draft!;
        // Columns follow the translated labels' widths: label, box and buttons, then a second label and box.
        string location = I18n.Get("setup.location"), music = I18n.Get("setup.music");
        string eventId = I18n.Get("setup.event_id"), camera = I18n.Get("setup.camera");
        string here = I18n.Get("button.here"), choose = I18n.Get("button.choose"), pick = I18n.Get("button.pick");
        int y = area.Y, labelX = area.X;
        int fieldX = labelX + Math.Max(TextWidth(location), TextWidth(music)) + 16;
        int boxWidth = 300;
        int buttonsX = fieldX + boxWidth + 16;
        int locationButtons = ButtonWidth(here) + 8 + ButtonWidth(choose);
        int rightLabelX = buttonsX + Math.Max(locationButtons, ButtonWidth(choose)) + 32;
        int rightFieldX = rightLabelX + Math.Max(TextWidth(eventId), TextWidth(camera)) + 16;

        // The first column's boxes shrink a little if the camera's buttons wouldn't fit otherwise.
        string offScreen = I18n.Get("button.off_screen");
        int over = rightFieldX + 100 + 16 + ButtonWidth(pick) + 8 + ButtonWidth(offScreen) - area.Right;
        if (over is > 0 and <= 100)
        {
            boxWidth -= over;
            buttonsX -= over;
            rightLabelX -= over;
            rightFieldX -= over;
        }

        // On small screens (or with a large UI scale) the second column goes below the first.
        bool stacked = rightFieldX + 180 + 16 + ButtonWidth(pick) > area.Right;
        if (stacked)
        {
            rightLabelX = labelX;
            fieldX = rightFieldX = labelX + new[] { location, music, eventId, camera }.Max(TextWidth) + 16;
            boxWidth = 300;
            buttonsX = fieldX + boxWidth + 16;
        }
        Label(location, labelX, y + 10);
        PlaceBox(LocationBox, fieldX, y, boxWidth);
        int chooseX = AddButton(buttonsX, y, here, () => { LocationBox.Text = Game1.currentLocation.Name; ReadFields(); Layout(); }) + 8;
        AddButton(chooseX, y, choose, () => PickChoice("location name", "", LocationBox.Text.Trim(), name => { LocationBox.Text = name; ReadFields(); }));
        int idY = stacked ? y + 112 : y;
        Label(eventId, rightLabelX, idY + 10);
        PlaceBox(IdBox, rightFieldX, idY, Math.Max(160, area.Right - rightFieldX));
        y += 56;
        Label(music, labelX, y + 10);
        PlaceBox(MusicBox, fieldX, y, boxWidth);
        AddButton(buttonsX, y, choose, () => PickSong(MusicBox.Text.Trim(), forCommand: false, song => { MusicBox.Text = song; ReadFields(); }));
        if (stacked)
            y += 112;
        Label(camera, rightLabelX, y + 10);
        int cameraWidth = Math.Clamp(area.Right - rightFieldX - ButtonWidth(pick) - ButtonWidth(offScreen) - 24, 100, 180);
        PlaceBox(ViewportBox, rightFieldX, y, cameraWidth);
        int offX = AddButton(rightFieldX + cameraWidth + 16, y, pick, () => PickCamera(ViewportBox.Text, (x, ty) => ViewportBox.Text = $"{x} {ty}")) + 8;
        AddButton(offX, y, offScreen, () => { ViewportBox.Text = OffScreen; ReadFields(); Layout(); }, hover: I18n.Get("button.off_screen_hover"));
        y += 72;

        // Actors and triggers side by side.
        int half = (area.Width - 32) / 2;
        Label(I18n.Get("setup.actors"), area.X, y);
        Label(I18n.Get("setup.triggers"), area.X + half + 32, y);
        y += 36;
        int listBottom = area.Bottom - 56;
        Rectangle actorArea = new(area.X, y, half, listBottom - y);
        string turn = I18n.Get("button.turn"), remove = I18n.Get("button.remove"), edit = I18n.Get("button.edit");
        int actorButtons = ButtonWidth(pick, small: true) + ButtonWidth(turn, small: true) + ButtonWidth(remove, small: true) + 8;
        AddList(actorArea, d.Actors.Count, () => ActorScroll, v => ActorScroll = v, (i, row) =>
        {
            ActorPlacement actor = d.Actors[i];
            int ry = row.Y;
            Label(Fit($"{Choices.ShownName(actor.Name)} {actor.X} {actor.Y} ({I18n.Facing(actor.Facing)})", half - actorButtons - 16), area.X, ry + 8);
            int ax = AddButton(area.X + half - actorButtons, ry, pick, () => PickTile(actor.Name, actor.Facing, (x, ty, f) =>
            {
                actor.X = x;
                actor.Y = ty;
                actor.Facing = f;
            }), small: true) + 4;
            ax = AddButton(ax, ry, turn, () => { actor.Facing = (actor.Facing + 1) % 4; Dirty = true; Layout(); }, small: true) + 4;
            if (i > 0)
                AddButton(ax, ry, remove, () => { d.Actors.Remove(actor); Dirty = true; Layout(); }, small: true);
        });
        // Chosen from a list, so only real villagers (the game's and mods') can be added, each once.
        AddButton(area.X, listBottom + 8, I18n.Get("button.add_actor"), () =>
        {
            ReadFields();
            SetStatus("");
            var inCast = d.Actors.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Picker = new ChoicePicker(I18n.Get("setup.choose_actor"), Choices.Villagers().Where(c => !inCast.Contains(c.Id)).ToList(), "",
                name => PickTile(name, 2, (x, ty, f) => d.Actors.Add(new ActorPlacement { Name = name, X = x, Y = ty, Facing = f })));
            Layout();
        });

        Rectangle triggerArea = new(area.X + half + 32, y, half, listBottom - y);
        AddList(triggerArea, d.Conditions.Count, () => TriggerScroll, v => TriggerScroll = v, (i, row) =>
        {
            int buttons = ButtonWidth(edit, small: true) + 4 + ButtonWidth(remove, small: true);
            Label(Fit(d.Conditions[i], row.Width - buttons - 16), row.X, row.Y + 8);
            int tx = AddButton(row.Right - buttons, row.Y, edit, () => OpenTriggerForm(i), small: true) + 4;
            AddButton(tx, row.Y, remove, () => { d.Conditions.RemoveAt(i); Dirty = true; Layout(); }, small: true);
        });
        AddButton(triggerArea.X, listBottom + 8, I18n.Get("button.add_trigger"), () => OpenTriggerForm(-1));
    }

    private void LayoutCommands(Rectangle area)
    {
        Draft d = Draft!;
        int y = area.Y;
        int leftWidth = Math.Min(480, area.Width * 2 / 5);

        // Left: the catalog. Searching looks through every category.
        string term = CommandSearchBox.Text.Trim();
        string categoryLabel = CategoryName(Category);
        int categoryWidth = ButtonWidth(categoryLabel, small: true);
        PlaceBox(CommandSearchBox, area.X, y, leftWidth - categoryWidth - 8);
        AddButton(area.X + leftWidth - categoryWidth, y + 4, categoryLabel, () =>
        {
            ChoosingCategory = !ChoosingCategory;
            CommandSearchBox.Text = CommandSearched = "";
            CatalogScroll = 0;
            Layout();
        }, selected: ChoosingCategory, small: true);

        Rectangle catalogArea = new(area.X, y + 56, leftWidth, area.Bottom - y - 56);
        if (ChoosingCategory && term.Length == 0)
        {
            List<string> choices = Categories.Append(AnimationCategory).Prepend("").ToList();
            if (ModRows().Any())
                choices.Add(CustomCategory);
            AddList(catalogArea, choices.Count, () => CatalogScroll, v => CatalogScroll = v, (i, row) =>
                AddRow(row, Fit(CategoryName(choices[i]), row.Width - 16), () =>
                {
                    Category = choices[i];
                    ChoosingCategory = false;
                    CatalogScroll = 0;
                    Layout();
                }, selected: choices[i] == Category));
        }
        else
        {
            List<CatalogRow> rows = CatalogRows(term);
            if (rows.Count == 0)
                Label(I18n.Get("commands.none_found"), catalogArea.X + 8, catalogArea.Y + 6);
            bool mixed = term.Length > 0 || Category.Length == 0;
            AddList(catalogArea, rows.Count, () => CatalogScroll, v => CatalogScroll = v, (i, row) =>
            {
                // With several categories in one list, each command says which it's from.
                string category = mixed ? CategoryName(rows[i].Category) : "";
                int room = row.Width - 16 - (mixed ? TextWidth(category) + 16 : 0);
                AddRow(row, Fit(rows[i].Label, room), rows[i].OnClick, hover: rows[i].Hover);
                if (mixed)
                    Label(category, row.Right - 8 - TextWidth(category), row.Y + 6, Game1.textColor * 0.5f);
            });
        }

        // Right: the event's commands.
        int rx = area.X + leftWidth + 32;
        int rightWidth = area.Right - rx;
        bool hasRow = SelectedRow >= 0 && SelectedRow < d.Commands.Count;
        var actions = new List<FlowButton>
        {
            new(I18n.Get("button.edit"), () => OpenCommandForm(FindCommand(FirstWord(d.Commands[SelectedRow])), SelectedRow), hasRow),
            new(I18n.Get("button.delete"), () => { d.Commands.RemoveAt(SelectedRow); SelectedRow = Math.Min(SelectedRow, d.Commands.Count - 1); Dirty = true; Recheck(); Layout(); }, hasRow),
            new(I18n.Get("button.up"), () => Swap(SelectedRow, SelectedRow - 1), hasRow && SelectedRow > 0),
            new(I18n.Get("button.down"), () => Swap(SelectedRow, SelectedRow + 1), hasRow && SelectedRow < d.Commands.Count - 1),
            new(I18n.Get("button.prev"), () => MoveSelection(-1), hasRow && SelectedRow > 0),
            new(I18n.Get("button.next"), () => MoveSelection(1), hasRow && SelectedRow < d.Commands.Count - 1),
            new(I18n.Get("button.play_from_here"), () => Play(SelectedRow), hasRow),
        };
        // A warning with a known fix, like a closed door: adds the line that fixes it just before the row.
        if (hasRow && RowIssues.TryGetValue(SelectedRow, out ValidationIssue? fixable) && fixable.Fix is { } fix)
        {
            actions.Insert(0, new(I18n.Get("button.fix"), () =>
            {
                d.Commands.Insert(SelectedRow, fix);
                SelectedRow++;
                Dirty = true;
                Recheck();
                SetStatus(I18n.Get("status.fixed", new { line = fix }));
                Layout();
            }));
        }
        int actionsHeight = FlowHeight(actions, rightWidth);
        Rectangle listArea = new(rx, y, rightWidth, area.Bottom - y - actionsHeight - 8);
        VisibleCommands = Math.Max(1, listArea.Height / RowHeight);
        // AddList gives up a row to say more are hidden.
        if (d.Commands.Count > VisibleCommands && VisibleCommands > 1)
            VisibleCommands--;
        AddList(listArea, d.Commands.Count, () => CommandScroll, v => CommandScroll = v, (i, row) =>
        {
            Color color = RowIssues.TryGetValue(i, out ValidationIssue? issue) ? (issue.Severity == IssueSeverity.Error ? Color.DarkRed : WarningColor) : Game1.textColor;
            string number = (i + EventScript.HeaderLength).ToString().PadLeft(3);
            AddRow(row, Fit($"{number}  {Readable(d.Commands[i])}", row.Width - 16), () => { SelectedRow = i; Layout(); }, selected: i == SelectedRow, color: color,
                hover: issue?.Message ?? FindCommand(FirstWord(d.Commands[i]))?.Description);
        });

        AddFlow(actions, rx, area.Bottom - actionsHeight, rightWidth);
    }

    private void Swap(int a, int b)
    {
        List<string> commands = Draft!.Commands;
        (commands[a], commands[b]) = (commands[b], commands[a]);
        SelectedRow = b;
        Dirty = true;
        Recheck();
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
        int visible = VisibleCommands;
        if (SelectedRow < CommandScroll)
            CommandScroll = SelectedRow;
        else if (SelectedRow >= CommandScroll + visible)
            CommandScroll = SelectedRow - visible + 1;
    }

    // ---------- animations ----------

    // The animation commands, which aren't in VooDew's catalog of game commands.
    private static readonly CommandInfo PlayAnimation = new()
    {
        Name = "playAnimation", Category = AnimationCategory, ArgNames = { "actor name", "animation" }, Args = new() { "actor", "text" }, Rest = true
    };

    private static readonly CommandInfo PlayEmote = new()
    {
        Name = "playEmote", Category = AnimationCategory, ArgNames = { "actor name", "emote" }, Args = new() { "actor", "text" }, Rest = true
    };

    // The line a branch starts with (see EventScript). Renaming one means changing the switchEvent or fork that goes there.
    private static readonly CommandInfo Branch = new()
    {
        Name = EventScript.BranchCommand, Category = "", ArgNames = { "branch name" }, Args = new() { "text" }
    };

    private static readonly CommandInfo StopAnimation = new()
    {
        Name = "stopAnimation", Category = AnimationCategory, ArgNames = { "actor name" }, Args = new() { "actor" }
    };

    // A catalog command, or one of the animation commands.
    private CommandInfo? FindCommand(string name)
    {
        if (Host.Catalog.FindCommand(name) is { } command)
            return command;
        return name.Equals(PlayAnimation.Name, StringComparison.OrdinalIgnoreCase) ? PlayAnimation
            : name.Equals(StopAnimation.Name, StringComparison.OrdinalIgnoreCase) ? StopAnimation
            : name.Equals(PlayEmote.Name, StringComparison.OrdinalIgnoreCase) ? PlayEmote
            : name.Equals(Branch.Name, StringComparison.OrdinalIgnoreCase) ? Branch
            : null;
    }

    private sealed record CatalogRow(string Label, string Category, Action OnClick, string? Hover);

    private static string CategoryName(string category) => I18n.Get(category.Length == 0 ? "category.all" : "category." + category);

    // The commands that can be added: everything matching the search, or else the chosen category. Commands
    // with the search in their name come before ones with it only in their description.
    private List<CatalogRow> CatalogRows(string term)
    {
        List<CatalogRow> rows = Host.Catalog.Commands
            .Select(c => new CatalogRow(c.Name, c.Category, () => OpenCommandForm(c, -1), c.Description))
            .Concat(AnimationRows())
            .Concat(ModRows())
            .ToList();
        if (term.Length == 0)
        {
            // The Animation category keeps its own order, with the tool first.
            return Category == AnimationCategory ? rows.Where(r => r.Category == Category).ToList()
                : rows.Where(r => Category.Length == 0 || r.Category == Category).DistinctBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase).ToList();
        }
        bool InName(CatalogRow r) => r.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase);
        // stopAnimation is in both the catalog and the Animation category, so the list shows it once.
        return rows
            .Where(r => InName(r) || r.Hover?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true)
            .DistinctBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r.Label.StartsWith(term, StringComparison.CurrentCultureIgnoreCase) ? 0 : InName(r) ? 1 : 2)
            .ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // The Custom category: commands other mods add that aren't in the catalog. VooDew doesn't know their arguments, so
    // they open as text, with the command's name filled in.
    private IEnumerable<CatalogRow> ModRows() =>
        Host.ModCommands.All()
            .Where(c => FindCommand(c.Name) == null)
            .Select(c => new CatalogRow(c.Name, CustomCategory, () => OpenCommandForm(null, -1, c.Name + " "),
                I18n.Get("commands.from_mod", new { mod = c.ModName })));

    // The Animation category: make a new animation, stop one, or play any loaded animation or emote.
    private IEnumerable<CatalogRow> AnimationRows()
    {
        // Opens on the likeliest actor. Change in the tool switches to any other actor or the farmer.
        yield return new(I18n.Get("anim.new"), AnimationCategory, () => NewAnimation(AnimatableActors().First()), I18n.Get("anim.new_hover"));
        yield return new(StopAnimation.Name, AnimationCategory,
            () => OpenCommandForm(StopAnimation, -1, $"stopAnimation {SelectedActor() ?? "farmer"}"), StopAnimation.Description);
        foreach (string id in Host.Animations.Ids())
        {
            string name = id[(id.LastIndexOf('_') + 1)..];
            yield return new($"{PlayAnimation.Name} {name}", AnimationCategory,
                () => OpenCommandForm(PlayAnimation, -1, $"playAnimation {SelectedActor() ?? "farmer"} {name}"),
                AnimationLibrary.IsDraft(id) ? I18n.Get("anim.draft_hover") : id);
        }
        foreach (string id in Host.Animations.EmoteIds())
        {
            string name = AnimationLibrary.ShortName(id);
            yield return new($"{PlayEmote.Name} {name}", AnimationCategory,
                () => OpenCommandForm(PlayEmote, -1, $"playEmote {SelectedActor() ?? "farmer"} {name}"), id);
        }
    }


    // The villager the selected command is about, if any.
    private string? SelectedActor()
    {
        if (Draft == null || SelectedRow < 0 || SelectedRow >= Draft.Commands.Count)
            return null;
        IReadOnlyList<string> tokens = EventScript.Tokenize(Draft.Commands[SelectedRow]);
        return tokens.Skip(1).FirstOrDefault(t => !t.StartsWith("farmer", StringComparison.OrdinalIgnoreCase)
            && Draft.Actors.Any(a => a.Name.Equals(t, StringComparison.OrdinalIgnoreCase)));
    }

    private IEnumerable<string> AnimatableActors()
    {
        var names = new List<string>();
        if (SelectedActor() is { } selected)
            names.Add(selected);
        if (Draft != null)
            names.AddRange(Draft.Actors.Select(a => a.Name).Where(n => !n.StartsWith("farmer", StringComparison.OrdinalIgnoreCase)));
        names.Add("farmer");
        return names.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // Hands over to the animation tool, then comes back to the editor.
    private void NewAnimation(string actor)
    {
        SaveChanges();
        if (!Host.Animations.TryOpenTool(actor, null, () =>
            {
                Game1.activeClickableMenu = this;
                Layout();
            }, out string error))
        {
            SetStatus(error, error: true);
        }
        // The tool can switch to the event's other actors without coming back here.
        else if (Game1.activeClickableMenu is AnimationTool tool)
        {
            tool.Choices = AnimatableActors().ToList();
            tool.SwitchTo = NewAnimation;
            tool.RefreshLayout();
        }
    }

    // ---------- forms ----------

    private void OpenCommandForm(CommandInfo? command, int editRow, string? prefill = null)
    {
        SetStatus("");
        string? existing = editRow >= 0 ? Draft!.Commands[editRow] : prefill;
        // A command from another mod says which one, so its page can be found for how to use it.
        string? note = command == null && Host.ModCommands.Find(FirstWord(existing ?? "")) is { } added
            ? I18n.Get("form.command_from_mod", new { mod = added.ModName })
            : null;
        OpenForm = Form.ForCommand(command, existing, note, text =>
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
            Recheck(SelectedRow);
        });
        Layout();
    }

    private void OpenTriggerForm(int editIndex)
    {
        SetStatus("");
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

    // Shows the song list in place of the editor until one is chosen.
    internal void PickSong(string current, bool forCommand, Action<string> picked)
    {
        ReadFields();
        SetStatus("");
        Songs = new SongPicker(current, forCommand, picked);
        Layout();
    }

    // Shows a villager's faces in place of the editor until one is chosen.
    internal void PickPortrait(string actor, string text, Action<string> picked)
    {
        ReadFields();
        var picker = new PortraitPicker(actor, text, picked);
        if (!picker.Loaded)
        {
            SetStatus(I18n.Get(actor.Length == 0 ? "portrait.need_actor" : "portrait.not_found", new { actor }), error: true);
            return;
        }
        SetStatus("");
        Portraits = picker;
        Layout();
    }

    // Shows the game's emotes in place of the editor until one is chosen.
    internal void PickEmote(string current, Action<string> picked)
    {
        ReadFields();
        SetStatus("");
        Emotes = new EmotePicker(current, picked);
        Layout();
    }

    // Shows the emotes content packs add, for playEmote.
    internal void PickNamedEmote(string current, Action<string> picked)
    {
        ReadFields();
        SetStatus("");
        Emotes = new EmotePicker(Host.Animations, current, picked);
        Layout();
    }

    // Shows the values an argument can take (Choices.cs), in place of the editor until one is chosen.
    internal void PickChoice(string label, string command, string current, Action<string> picked)
    {
        ReadFields();
        SetStatus("");
        var cast = Draft?.Actors.Select(a => a.Name) ?? Enumerable.Empty<string>();
        Picker = new ChoicePicker(Choices.Heading(label), Choices.For(label, command, Host, cast), current, picked);
        Layout();
    }

    internal void ClosePicker()
    {
        Songs = null;
        Picker = null;
        Portraits = null;
        Emotes = null;
        Browser = null;
    }

    public override void update(GameTime time)
    {
        base.update(time);
        foreach (EditBox box in VisibleBoxes)
            box.Tick();
        Songs?.Update(this);
        Picker?.Update(this);
        Browser?.Update(this);
        if (CommandSearchBox.Text != CommandSearched && CurrentTab == Tab.Commands && OpenForm == null && Songs == null && Portraits == null && Emotes == null && Picker == null && Browser == null)
        {
            CommandSearched = CommandSearchBox.Text;
            CatalogScroll = 0;
            bool typing = CommandSearchBox.Selected;
            Layout();
            CommandSearchBox.Selected = typing; // a new layout deselects every box
        }
    }

    internal void HidePick(string? actor, Action<int, int, int> done) => PickTile(actor, 2, done);

    // Picks where the camera goes, showing the view before it's used.
    // current: the camera's spot now, as "x y" or a whole viewport line, which the pick starts from.
    internal void PickCamera(string current, Action<int, int> done) =>
        PickTile(null, 2, (x, y, _) => done(x, y), camera: true, cameraStart: CameraSpot(current));

    private static Point? CameraSpot(string text)
    {
        List<string> tokens = EventScript.Tokenize(text).ToList();
        if (tokens.Count > 0 && tokens[0].Equals("viewport", StringComparison.OrdinalIgnoreCase))
            tokens.RemoveAt(0);
        return tokens.Count >= 2 && int.TryParse(tokens[0], out int x) && int.TryParse(tokens[1], out int y) ? new Point(x, y) : null;
    }

    // Where a camera goes to show nothing, such as before a fade in. Any spot far off every map works.
    internal const string OffScreen = "-1000 -1000";

    // ---------- widgets ----------

    internal int AddButton(int x, int y, string label, Action onClick, bool enabled = true, bool selected = false, bool small = false, string? hover = null)
    {
        var bounds = new Rectangle(x, y, ButtonWidth(label, small), small ? 40 : 48);
        Buttons.Add(new Button(bounds, label, onClick, enabled, selected, Flat: false, Game1.textColor, hover));
        return bounds.Right;
    }

    private sealed record FlowButton(string Label, Action OnClick, bool Enabled = true, bool Selected = false);

    // Where each small button goes when a row wraps at a width.
    private static IEnumerable<(FlowButton Button, int X, int Y)> Flow(List<FlowButton> buttons, int maxWidth)
    {
        int x = 0, y = 0;
        foreach (FlowButton button in buttons)
        {
            int w = ButtonWidth(button.Label, small: true);
            if (x > 0 && x + w > maxWidth)
            {
                x = 0;
                y += 44;
            }
            yield return (button, x, y);
            x += w + 4;
        }
    }

    private static int FlowHeight(List<FlowButton> buttons, int maxWidth) => Flow(buttons, maxWidth).Max(b => b.Y) + 40;

    private void AddFlow(List<FlowButton> buttons, int x, int y, int maxWidth)
    {
        foreach ((FlowButton button, int bx, int by) in Flow(buttons, maxWidth))
            AddButton(x + bx, y + by, button.Label, button.OnClick, button.Enabled, button.Selected, small: true);
    }

    internal void AddRow(Rectangle row, string label, Action onClick, bool selected = false, Color? color = null, string? hover = null) =>
        Buttons.Add(new Button(row, label, onClick, true, selected, Flat: true, color ?? Game1.textColor, hover));

    internal void Label(string text, int x, int y, Color? color = null) =>
        Labels.Add((text, new Vector2(x, y), color ?? Game1.textColor));

    internal void PlaceBox(EditBox box, int x, int y, int boxWidth)
    {
        box.X = x;
        box.Y = y;
        box.Width = boxWidth;
        VisibleBoxes.Add(box);
    }

    internal void AddList(Rectangle area, int count, Func<int> getScroll, Action<int> setScroll, Action<int, Rectangle> addRow, int rowHeight = RowHeight)
    {
        int visible = Math.Max(1, area.Height / rowHeight);
        // When it doesn't all fit, the last row says how many are hidden, so nobody misses that it scrolls.
        if (count > visible && visible > 1)
            visible--;
        int max = Math.Max(0, count - visible);
        int scroll = Math.Clamp(getScroll(), 0, max);
        setScroll(scroll);
        for (int i = scroll; i < count && i < scroll + visible; i++)
            addRow(i, new Rectangle(area.X, area.Y + (i - scroll) * rowHeight, area.Width, rowHeight - 4));
        if (max > 0)
        {
            int below = count - scroll - visible;
            string key = below > 0 && scroll > 0 ? "list.more_both" : below > 0 ? "list.more_below" : "list.more_above";
            string more = I18n.Get(key, new { above = scroll, below });
            // Narrow lists get the short form instead of a cut-off sentence.
            if (TextWidth(more) > area.Width - 8)
                more = I18n.Get(key + "_short", new { above = scroll, below });
            Label(Fit(more, area.Width - 8), area.X + 8, area.Y + visible * rowHeight + 8, Color.DimGray);
        }
        Lists.Add(new ScrollList(area, max, getScroll, setScroll));
    }

    internal static string FirstWord(string command)
    {
        string trimmed = command.TrimStart();
        int space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }

    internal static int TextWidth(string text) => (int)EditorFont.Small.MeasureString(text).X;

    internal static int ButtonWidth(string label, bool small = false) => TextWidth(label) + (small ? 24 : 40);

    // Cuts text to fit a width in pixels, so longer translations don't run over the next column.
    // A command as shown in the list. A speak that asks a question is summed up, since its raw text is hard to read.
    private static string Readable(string line)
    {
        if (line.StartsWith(EventScript.BranchCommand + " ", StringComparison.OrdinalIgnoreCase))
            return I18n.Get("list.branch", new { key = line[(EventScript.BranchCommand.Length + 1)..].Trim() });
        if (!line.StartsWith("speak ", StringComparison.Ordinal))
            return line;
        IReadOnlyList<string> words = EventScript.Tokenize(line);
        if (words.Count != 3 || DialogueQuestion.Parse(words[2]) is not { } question)
            return line;
        return I18n.Get("list.dialogue_question", new { actor = words[1], question = question.Question, count = question.Answers.Count });
    }

    internal static string Fit(string text, int maxWidth)
    {
        if (TextWidth(text) <= maxWidth)
            return text;
        int low = 0, high = text.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (TextWidth(text[..mid] + "...") <= maxWidth)
                low = mid;
            else
                high = mid - 1;
        }
        return text[..low] + "...";
    }

    // ---------- input and drawing ----------

    private bool Typing => VisibleBoxes.Any(b => b.Selected);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        foreach (EditBox box in VisibleBoxes)
            box.Click(x, y);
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
        // Esc leaves a list or form even while typing in it. On the main tabs, it first leaves the box being typed in.
        if (Typing && (key != Keys.Escape || (Songs == null && Portraits == null && Emotes == null && Picker == null && Browser == null && OpenForm == null)))
        {
            if (key == Keys.Escape)
            {
                foreach (EditBox box in VisibleBoxes)
                    box.Selected = false;
            }
            return;
        }
        if (key == Keys.Escape)
        {
            if (Songs != null)
                Songs.Cancel(this);
            else if (Portraits != null)
                Portraits.Cancel(this);
            else if (Emotes != null)
                Emotes.Cancel(this);
            else if (Picker != null)
                Picker.Cancel(this);
            else if (Browser != null)
                Browser.Cancel(this);
            else if (OpenForm != null)
                CloseForm();
            else
                exitThisMenu();
        }
        else if (key == Keys.Z && Draft != null && OpenForm == null && Songs == null && Portraits == null && Emotes == null && Picker == null && Browser == null
            && (Game1.GetKeyboardState().IsKeyDown(Keys.LeftControl) || Game1.GetKeyboardState().IsKeyDown(Keys.RightControl)))
        {
            Undo();
        }
        else if (CurrentTab == Tab.Commands && OpenForm == null && Songs == null && Portraits == null && Emotes == null && Picker == null && Browser == null && key is Keys.Up or Keys.Down)
        {
            MoveSelection(key == Keys.Up ? -1 : 1);
        }
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

    protected override void cleanupBeforeExit()
    {
        foreach (EditBox box in VisibleBoxes)
            box.Selected = false;
        Songs?.Finish();
        Songs = null;
        Portraits = null;
        Emotes = null;
        Picker = null;
        SaveChanges();
        Host.Pick.RestoreMoved();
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
                b.DrawString(EditorFont.Small, button.Label, new Vector2(button.Bounds.X + 8, button.Bounds.Y + 6), button.Color);
                continue;
            }
            // The chosen tab or option is darker with light text, so it stands out from the orange buttons around it.
            // A button that can't be used is faded instead of darkened, so it isn't mistaken for a chosen one.
            Color tint = !button.Enabled ? Color.White * 0.4f : button.Selected ? SelectedButton : hovered ? Color.LightGoldenrodYellow : Color.White;
            drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), button.Bounds.X, button.Bounds.Y, button.Bounds.Width, button.Bounds.Height, tint, 4f, drawShadow: false);
            Vector2 size = EditorFont.Small.MeasureString(button.Label);
            b.DrawString(EditorFont.Small, button.Label, new Vector2(button.Bounds.Center.X - size.X / 2, button.Bounds.Center.Y - size.Y / 2 + 2),
                !button.Enabled ? Game1.textColor * 0.5f : button.Selected ? Color.Cornsilk : Game1.textColor);
        }
        foreach ((string text, Vector2 position, Color color) in Labels)
            b.DrawString(EditorFont.Small, text, position, color);
        Portraits?.Draw(b);
        Emotes?.Draw(b);
        foreach (EditBox box in VisibleBoxes)
            box.Draw(b, drawShadow: false);

        if (Status.Length > 0)
        {
            Vector2 at = new(xPositionOnScreen + 32, yPositionOnScreen + height - 44);
            string shown = Fit(Status, width - 64);
            b.DrawString(EditorFont.Small, shown, at, StatusColor);
            Vector2 size = EditorFont.Small.MeasureString(shown);
            if (StatusDetails != null && new Rectangle((int)at.X, (int)at.Y, (int)size.X, (int)size.Y).Contains(mx, my))
                hover = StatusDetails;
        }

        upperRightCloseButton.draw(b);
        if (hover != null)
            drawHoverText(b, Game1.parseText(hover, EditorFont.Small, Math.Min(480, width / 2)), EditorFont.Small);
        drawMouse(b);
    }

    private sealed record Button(Rectangle Bounds, string Label, Action OnClick, bool Enabled, bool Selected, bool Flat, Color Color, string? Hover);

    private sealed record ScrollList(Rectangle Area, int Max, Func<int> Get, Action<int> Set);
}
