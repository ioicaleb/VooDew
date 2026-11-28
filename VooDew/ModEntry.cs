using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Extensions;
using VooDew.Core;
using VooDew.Editor;
using VooDew.Tools;

namespace VooDew;

internal class ModEntry : Mod, IGameInfo, IEditorHost
{
    private const string Usage =
        "VooDew event tools. A <target> is a draft name or Location/EventId.\n\n"
        + "voodew new <draft> <location>   Create a draft file\n"
        + "voodew list [location]          List drafts, or a location's events\n"
        + "voodew show <target>            Print numbered commands\n"
        + "voodew check <target>           Validate without playing\n"
        + "voodew play <target> [command]  Play, optionally starting at a command number\n"
        + "voodew replay                   Reload the last target from disk and play it again\n"
        + "voodew stop                     Stop the test event\n"
        + "voodew export <draft>           Write a Content Patcher content.json\n\n"
        + "voodew edit [draft|target]      Open the event editor (F7), optionally on a draft or game event\n"
        + "voodew sandbox                  Start the sandbox (from the title screen)\n"
        + "voodew set <setting> <value>    Change the sandbox world; 'voodew set' lists settings\n"
        + "voodew pick [actor|off]         Tile grid: click to copy coordinates, or to place an actor\n"
        + "voodew step [on|off]            Pause the test event before each command\n"
        + "voodew next                     In step mode, run the next command";

    private Catalog Catalog = new();
    private EventValidator Validator = null!;
    private EventPlayer Player = null!;
    private string DraftFolder = "";
    private string ExportFolder = "";
    private string? LastTarget;
    private int LastFrom;
    private ModConfig Config = new();
    private Sandbox Sandbox = null!;
    private PickMode Pick = null!;
    private FileSystemWatcher? Watcher;
    private volatile bool DraftChanged;
    private DateTime DraftChangedAt;
    private bool ReplayQueued;

    /// <summary>Saves from the editor menu shouldn't trigger auto-replay; it has its own Play button.</summary>
    private DateTime IgnoreDraftChangesUntil;

    public override void Entry(IModHelper helper)
    {
        Catalog = helper.Data.ReadJsonFile<Catalog>("assets/catalog.json") ?? new Catalog();
        if (Catalog.Commands.Count == 0)
            Monitor.Log("assets/catalog.json is missing or empty. Reinstall VooDew.", LogLevel.Error);

        // Stored outside the mod folder so updating VooDew can't delete a creator's work.
        string root = Path.Combine(Constants.DataPath, "VooDew");
        DraftFolder = Path.Combine(root, "drafts");
        ExportFolder = Path.Combine(root, "exports");
        Validator = new EventValidator(Catalog, this);
        Player = new EventPlayer(Monitor);
        Config = helper.ReadConfig<ModConfig>();

        var harmony = new Harmony(ModManifest.UniqueID);
        Sandbox = new Sandbox(helper, Monitor, harmony);
        Pick = new PickMode(helper, Monitor);
        _ = new StepMode(helper, harmony, Config.StepKey);

        helper.ConsoleCommands.Add("voodew", Usage, OnCommand);
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            Player.Reset();
            StepMode.IsOn = false;
            ReplayQueued = false;
        };
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        if (Config.AutoReplay)
            WatchDrafts();
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady)
            return;
        Player.Update();

        // Auto-replay: wait until the editor has finished writing, stop the running test, then play again.
        if (DraftChanged && DateTime.UtcNow - DraftChangedAt > TimeSpan.FromMilliseconds(300))
        {
            DraftChanged = false;
            ReplayQueued = true;
            if (Player.IsBusy)
                Player.Stop();
        }
        if (ReplayQueued && !Player.IsBusy && Context.IsPlayerFree)
        {
            ReplayQueued = false;
            Monitor.Log("Draft saved, replaying.", LogLevel.Info);
            OnCommand("voodew", new[] { "replay" });
        }
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!Context.IsWorldReady)
            return;
        if (e.Button == Config.EditorKey && Context.IsPlayerFree)
        {
            Game1.activeClickableMenu = new EditorMenu(this, LastTarget != null && File.Exists(DraftPath(LastTarget)) ? SafeLoad(LastTarget) : null);
        }
        else if (e.Button == Config.PickKey)
        {
            Pick.Turn(!Pick.IsOn, null);
            Game1.addHUDMessage(new HUDMessage(Pick.IsOn ? "Pick mode on" : "Pick mode off") { noIcon = true });
        }
        else if (e.Button == Config.StepKey && StepMode.Next())
        {
            Helper.Input.Suppress(e.Button);
        }
    }

    private void WatchDrafts()
    {
        try
        {
            Directory.CreateDirectory(DraftFolder);
            Watcher = new FileSystemWatcher(DraftFolder, "*.event") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            FileSystemEventHandler changed = (_, e) =>
            {
                // Only the draft being tested replays, and only inside the sandbox.
                if (Sandbox.IsActive && LastTarget != null && Path.GetFileNameWithoutExtension(e.Name) == LastTarget
                    && DateTime.UtcNow > IgnoreDraftChangesUntil)
                {
                    DraftChangedAt = DateTime.UtcNow;
                    DraftChanged = true;
                }
            };
            Watcher.Changed += changed;
            Watcher.Created += changed;
            Watcher.Renamed += (s, e) => changed(s, e);
            Watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Monitor.Log($"Auto-replay is off because the drafts folder can't be watched: {ex.Message}", LogLevel.Warn);
        }
    }

    public bool IsCommand(string name) => Event.TryGetEventCommandHandler(name, out _);

    public bool IsNpc(string name) => Game1.characterData?.ContainsKey(name) == true;

    public Func<int, int, TileState>? TilesFor(string location)
    {
        if (!Context.IsWorldReady || Game1.getLocationFromName(location) is not { Map: not null } loc)
            return null;
        xTile.Layers.Layer back = loc.Map.RequireLayer("Back");
        return (x, y) =>
            x < 0 || y < 0 || x >= back.LayerWidth || y >= back.LayerHeight || back.Tiles[x, y] == null ? TileState.OffMap
            : loc.isTilePassable(new Microsoft.Xna.Framework.Vector2(x, y)) ? TileState.Open
            : TileState.Blocked;
    }

    private void OnCommand(string command, string[] args)
    {
        try
        {
            string action = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            switch (action)
            {
                case "new" when args.Length == 3: CreateDraft(args[1], args[2]); break;
                case "list": List(args.Length > 1 ? args[1] : null); break;
                case "show" when args.Length == 2: Show(args[1]); break;
                case "check" when args.Length == 2: Report(Resolve(args[1])); break;
                case "play" when args.Length is 2 or 3: Play(args[1], args.Length == 3 ? args[2] : null); break;
                case "replay": Replay(); break;
                case "stop": Player.Stop(); break;
                case "export" when args.Length == 2: Export(args[1]); break;
                case "edit":
                    RequireWorld();
                    Game1.activeClickableMenu = new EditorMenu(this, args.Length < 2 ? null
                        : File.Exists(DraftPath(args[1])) ? LoadDraft(args[1]) : ImportEvent(args[1]));
                    break;
                case "sandbox":
                    if (!Sandbox.TryStart(out string error))
                        throw new VooDewException(Sandbox.IsActive ? "The sandbox is already running." : error);
                    break;
                case "set":
                    Monitor.Log(args.Length >= 2 ? Sandbox.Set(args[1], args[2..]) : Sandbox.SetUsage, LogLevel.Info);
                    break;
                case "pick":
                    RequireWorld();
                    Pick.Turn(!(args.Length > 1 && args[1].Equals("off", StringComparison.OrdinalIgnoreCase)), args.Length > 1 && !args[1].Equals("off", StringComparison.OrdinalIgnoreCase) ? args[1] : null);
                    Monitor.Log(Pick.Describe(), LogLevel.Info);
                    break;
                case "step":
                    StepMode.IsOn = args.Length > 1 ? !args[1].Equals("off", StringComparison.OrdinalIgnoreCase) : !StepMode.IsOn;
                    Monitor.Log(StepMode.IsOn ? $"Step mode on. Press {Config.StepKey} or type 'voodew next' to run each command." : "Step mode off.", LogLevel.Info);
                    break;
                case "next":
                    if (!StepMode.Next())
                        throw new VooDewException("No test event is waiting in step mode.");
                    break;
                default: Monitor.Log(Usage, LogLevel.Info); break;
            }
        }
        catch (VooDewException ex)
        {
            Monitor.Log(ex.Message, LogLevel.Error);
        }
        catch (Exception ex)
        {
            Monitor.Log($"Command failed: {ex.Message}", LogLevel.Error);
            Monitor.Log(ex.ToString(), LogLevel.Trace);
        }
    }

    private void CreateDraft(string name, string location)
    {
        string path = DraftPath(name);
        if (File.Exists(path))
            throw new VooDewException($"Draft '{name}' already exists at {path}.");
        Directory.CreateDirectory(DraftFolder);
        File.WriteAllText(path,
            $"# VooDew draft. Lines starting with # are ignored.\nlocation: {location}\nid: {{{{ModId}}}}_{name}\nconditions:\n---\n"
            + "continue\n64 15\nfarmer 64 16 2 Lewis 64 18 0\nskippable\nspeak Lewis \"Hello, @!\"\npause 500\nend\n");
        Monitor.Log($"Created {path}", LogLevel.Info);
    }

    private void List(string? location)
    {
        if (location != null)
        {
            Dictionary<string, string> events = LoadEvents(location);
            Monitor.Log($"{events.Count} event(s) in {location}:\n" + string.Join("\n", events.Keys), LogLevel.Info);
            return;
        }
        IEnumerable<string> drafts = Directory.Exists(DraftFolder)
            ? Directory.GetFiles(DraftFolder, "*.event").Select(p => Path.GetFileNameWithoutExtension(p)!)
            : Enumerable.Empty<string>();
        Monitor.Log($"Drafts in {DraftFolder}:\n" + string.Join("\n", drafts), LogLevel.Info);
    }

    private void Show(string target)
    {
        EventScript script = Resolve(target);
        Monitor.Log(string.Join("\n", script.Commands.Select(c => $"{c.Index,3}: {c.Raw}")), LogLevel.Info);
    }

    private void Play(string target, string? fromText)
    {
        RequireFreePlayer();
        int from = 0;
        if (fromText != null && !int.TryParse(fromText, out from))
            throw new VooDewException($"'{fromText}' isn't a command number.");

        EventScript script = Resolve(target);
        if (script.IsFragment)
            throw new VooDewException($"'{target}' is a fork branch, so it can only play from the event that leads to it.");
        if (from < 0 || (from > 0 && from >= script.Commands.Count))
            throw new VooDewException($"Command number must be between 0 and {script.Commands.Count - 1}.");
        if (!Report(script))
            throw new VooDewException("Fix the errors above before playing.");

        LastTarget = target;
        LastFrom = from;
        if (from > EventScript.HeaderLength)
            Monitor.Log("Skipped commands don't run, so actors start at their header positions.", LogLevel.Warn);
        Player.Play(script, from);
    }

    private void Replay()
    {
        if (LastTarget == null)
            throw new VooDewException("Nothing to replay yet. Use 'voodew play <target>' first.");
        int slash = LastTarget.IndexOf('/');
        if (slash > 0 && Context.IsWorldReady)
            Helper.GameContent.InvalidateCache($"Data/Events/{LastTarget[..slash]}");
        Play(LastTarget, LastFrom > 0 ? LastFrom.ToString() : null);
    }

    private void Export(string name)
    {
        EventScript script = ReadDraft(name);
        if (!Report(script))
            throw new VooDewException("Fix the errors above before exporting.");
        string folder = Path.Combine(ExportFolder, name);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "content.json");
        File.WriteAllText(path, ContentPatcherExporter.ToJson(script));
        Monitor.Log($"Exported {path}", LogLevel.Info);
    }

    /// <summary>Logs validation results and returns whether the event has no errors.</summary>
    private bool Report(EventScript script) => Log(Validator.Validate(script), script).All(i => i.Severity != IssueSeverity.Error);

    private List<ValidationIssue> Log(List<ValidationIssue> issues, EventScript script)
    {
        foreach (ValidationIssue issue in issues)
            Monitor.Log($"{issue.Where}: {issue.Message}", issue.Severity == IssueSeverity.Error ? LogLevel.Error : LogLevel.Warn);
        int errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        Monitor.Log($"Checked {script.Commands.Count} commands: {errors} error(s), {issues.Count - errors} warning(s).", LogLevel.Info);
        return issues;
    }

    // ---------- editor host ----------

    Catalog IEditorHost.Catalog => Catalog;

    PickMode IEditorHost.Pick => Pick;

    public IEnumerable<string> DraftNames() => Directory.Exists(DraftFolder)
        ? Directory.GetFiles(DraftFolder, "*.event").Select(p => Path.GetFileNameWithoutExtension(p)!)
        : Enumerable.Empty<string>();

    public Draft LoadDraft(string name) => Draft.FromScript(name, ReadDraft(name));

    private Draft? SafeLoad(string name)
    {
        try { return LoadDraft(name); }
        catch { return null; }
    }

    public void SaveDraft(Draft draft)
    {
        string path = DraftPath(draft.Name);
        if (Path.GetFileName(path) == "_invalid_.event")
            throw new VooDewException($"'{draft.Name}' can't be used as a file name.");
        Directory.CreateDirectory(DraftFolder);
        IgnoreDraftChangesUntil = DateTime.UtcNow.AddSeconds(1);
        File.WriteAllText(path, draft.ToText());
    }

    /// <summary>Copies a game event into a new draft so it can be edited.</summary>
    public Draft ImportEvent(string target)
    {
        if (target.IndexOf('/') <= 0)
            throw new VooDewException("Write the event as Location/EventId, like Town/191393.");
        EventScript script = Resolve(target);
        if (script.IsFragment)
            throw new VooDewException("That's a fork branch, which can't be edited on its own yet.");
        string baseName = new string($"{script.Location}_{script.Id}".Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_').ToArray());
        string name = baseName;
        for (int i = 2; File.Exists(DraftPath(name)); i++)
            name = $"{baseName}_{i}";
        Draft draft = Draft.FromScript(name, script);
        SaveDraft(draft);
        Monitor.Log($"Copied {target} into the draft '{name}'.", LogLevel.Info);
        return draft;
    }

    public List<ValidationIssue> CheckDraft(string name)
    {
        EventScript script = ReadDraft(name);
        return Log(Validator.Validate(script), script);
    }

    public void PlayDraft(string name, int fromCommand)
    {
        try
        {
            Play(name, fromCommand > 0 ? fromCommand.ToString() : null);
        }
        catch (VooDewException ex)
        {
            Monitor.Log(ex.Message, LogLevel.Error);
            Game1.addHUDMessage(new HUDMessage(ex.Message, HUDMessage.error_type));
        }
    }

    private EventScript Resolve(string target)
    {
        if (File.Exists(DraftPath(target)))
            return ReadDraft(target);
        int slash = target.IndexOf('/');
        if (slash <= 0)
            throw new VooDewException($"No draft named '{target}'. For game events, use Location/EventId.");

        string location = target[..slash];
        string id = target[(slash + 1)..];
        Dictionary<string, string> events = LoadEvents(location);
        foreach ((string key, string value) in events)
        {
            if (key == id || key.Split('/')[0] == id)
                return EventScript.FromCommands(location, key, Event.ParseCommands(value, Game1.player));
        }
        throw new VooDewException($"No event '{id}' in {location}. Try 'voodew list {location}'.");
    }

    private EventScript ReadDraft(string name)
    {
        string path = DraftPath(name);
        if (!File.Exists(path))
            throw new VooDewException($"No draft named '{name}'.");
        return EventScript.FromDraft(File.ReadAllText(path));
    }

    private Dictionary<string, string> LoadEvents(string location)
    {
        if (!Context.IsWorldReady)
            throw new VooDewException("Load a save or start the sandbox first.");
        try
        {
            return Helper.GameContent.Load<Dictionary<string, string>>($"Data/Events/{location}");
        }
        catch (Exception ex) when (ex is Microsoft.Xna.Framework.Content.ContentLoadException)
        {
            throw new VooDewException($"No event data found for '{location}'.");
        }
    }

    private static void RequireWorld()
    {
        if (!Context.IsWorldReady)
            throw new VooDewException("Load a save or start the sandbox first.");
    }

    private void RequireFreePlayer()
    {
        if (!Sandbox.IsActive)
            throw new VooDewException("Test events only play in the sandbox, so they can't change a real save. "
                + "Return to the title screen and click VooDew Sandbox (or type 'voodew sandbox' there).");
        RequireWorld();
        if (!Context.IsMainPlayer || Game1.IsMultiplayer)
            throw new VooDewException("Event testing only works in single-player.");
        if (Player.IsBusy)
            throw new VooDewException("A test event is already running. Use 'voodew stop' first.");
        if (!Context.IsPlayerFree)
            throw new VooDewException("Close menus and finish any cutscene first.");
    }

    private string DraftPath(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains(".."))
            return Path.Combine(DraftFolder, "_invalid_.event");
        return Path.Combine(DraftFolder, name + ".event");
    }

    internal sealed class VooDewException : Exception
    {
        public VooDewException(string message) : base(message) { }
    }
}
