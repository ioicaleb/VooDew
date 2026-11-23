using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using VooDew.Core;

namespace VooDew;

internal class ModEntry : Mod, IGameInfo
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
        + "voodew export <draft>           Write a Content Patcher content.json";

    private Catalog Catalog = new();
    private EventValidator Validator = null!;
    private EventPlayer Player = null!;
    private string DraftFolder = "";
    private string ExportFolder = "";
    private string? LastTarget;
    private int LastFrom;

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

        helper.ConsoleCommands.Add("voodew", Usage, OnCommand);
        helper.Events.GameLoop.UpdateTicked += (_, _) => { if (Context.IsWorldReady) Player.Update(); };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Player.Reset();
    }

    public bool IsCommand(string name) => Event.TryGetEventCommandHandler(name, out _);

    public bool IsNpc(string name) => Game1.characterData?.ContainsKey(name) == true;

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
    private bool Report(EventScript script)
    {
        List<ValidationIssue> issues = Validator.Validate(script);
        foreach (ValidationIssue issue in issues)
            Monitor.Log($"{issue.Where}: {issue.Message}", issue.Severity == IssueSeverity.Error ? LogLevel.Error : LogLevel.Warn);
        int errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        Monitor.Log($"Checked {script.Commands.Count} commands: {errors} error(s), {issues.Count - errors} warning(s).", LogLevel.Info);
        return errors == 0;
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
            throw new VooDewException("Load a save first.");
        try
        {
            return Helper.GameContent.Load<Dictionary<string, string>>($"Data/Events/{location}");
        }
        catch (Exception ex) when (ex is Microsoft.Xna.Framework.Content.ContentLoadException)
        {
            throw new VooDewException($"No event data found for '{location}'.");
        }
    }

    private void RequireFreePlayer()
    {
        if (!Context.IsWorldReady)
            throw new VooDewException("Load a save first.");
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

    private sealed class VooDewException : Exception
    {
        public VooDewException(string message) : base(message) { }
    }
}
