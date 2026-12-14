using HarmonyLib;
using Microsoft.Xna.Framework;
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
    // The console help. Commands stay in English because that's what gets typed; the explanations are translated.
    private string Usage() => string.Join("\n",
        I18n.Get("help.intro"),
        "",
        $"voodew new <draft> <location>   {I18n.Get("help.new")}",
        $"voodew list [location]          {I18n.Get("help.list")}",
        $"voodew show <target>            {I18n.Get("help.show")}",
        $"voodew check <target>           {I18n.Get("help.check")}",
        $"voodew play <target> [command]  {I18n.Get("help.play")}",
        $"voodew replay                   {I18n.Get("help.replay")}",
        $"voodew stop                     {I18n.Get("help.stop")}",
        $"voodew export <draft>           {I18n.Get("help.export")}",
        $"voodew animate <npc> [name]     {I18n.Get("help.animate")}",
        "",
        $"voodew edit [draft|target]      {I18n.Get("help.edit", new { key = Config.EditorKey })}",
        $"voodew sandbox                  {I18n.Get("help.sandbox")}",
        $"voodew set <setting> <value>    {I18n.Get("help.set")}",
        $"voodew pick [actor|off]         {I18n.Get("help.pick")}",
        $"voodew step [on|off]            {I18n.Get("help.step")}",
        $"voodew next                     {I18n.Get("help.next")}");

    private Catalog Catalog = new();
    private ModCommands ModCommands = null!;
    private EventValidator Validator = null!;
    private EventPlayer Player = null!;
    private EventFinder Events = null!;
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
    // What the last test does when it ends (the editor's return), so a replay brings the editor back too.
    private Action? LastOnFinished;

    // Saves from the editor menu shouldn't trigger auto-replay; it has its own Play button.
    private DateTime IgnoreDraftChangesUntil;

    // SMAPI disposes each mod as the game closes. The game's own Exiting event isn't raised.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            EditorMenu.SaveBeforeClosing();
        base.Dispose(disposing);
    }

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.GameLaunched += (_, _) => Flipbook.FarmerFrames.Connect(helper.ModRegistry);
        // Which mod a villager comes from, for the villager lists. "[CP] " is dropped so packs read by their mod's name.
        helper.Events.GameLoop.GameLaunched += (_, _) => Editor.Choices.Mods = helper.ModRegistry.GetAll()
            .Select(m => (m.Manifest.UniqueID, System.Text.RegularExpressions.Regex.Replace(m.Manifest.Name, @"^\[CP\]\s*", "")))
            .OrderByDescending(m => m.UniqueID.Length).ToList();
        I18n.Translator = (key, tokens) => helper.Translation.Get(key, tokens).ToString();
        // The animation code shared with Flipbook has its own text, under "flipbook." in i18n/default/flipbook.json.
        global::Flipbook.Text.Translator = (key, tokens) => helper.Translation.Get("flipbook." + key, tokens) is { } t && t.HasValue() ? t.ToString() : null;
        Config = helper.ReadConfig<ModConfig>();
        Catalog = helper.Data.ReadJsonFile<Catalog>("assets/catalog.json") ?? new Catalog();
        if (Catalog.Commands.Count == 0)
            Monitor.Log(I18n.Get("log.catalog_missing"), LogLevel.Error);

        // Stored outside the mod folder so updating VooDew can't delete a creator's work.
        string root = Path.Combine(Constants.DataPath, "VooDew");
        DraftFolder = Path.Combine(root, "drafts");
        ExportFolder = Path.Combine(root, "exports");
        ModCommands = new ModCommands(helper);
        Validator = new EventValidator(Catalog, this);
        Player = new EventPlayer(helper, Monitor);

        var harmony = new Harmony(ModManifest.UniqueID);
        ContentRefresh.Init(helper, Monitor);
        Sandbox = new Sandbox(helper, Monitor, harmony, Config.EditorKey);
        Pick = new PickMode(helper, Monitor);
        _ = new StepMode(helper, harmony, Config.StepKey);

        helper.ConsoleCommands.Add("voodew", Usage(), OnCommand);
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            Player.Reset();
            Events.Forget();
            StepMode.IsOn = false;
            ReplayQueued = false;
            Waiting.Clear();
        };
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        Animations = new AnimationLibrary(helper, Monitor);
        Events = new EventFinder(helper, Monitor);
        if (Config.AutoReplay)
            WatchDrafts();
    }

    // Commands entered while the sandbox was still loading.
    private readonly Queue<string[]> Waiting = new();
    private bool RunningWaiting;

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady)
            return;
        Player.Update();
        EditorFont.Prepare(Monitor);

        if (Waiting.Count > 0 && Context.IsPlayerFree && !EventPlayer.IsChangingScreens)
        {
            RunningWaiting = true;
            OnCommand("voodew", Waiting.Dequeue());
            RunningWaiting = false;
        }

        // Auto-replay: wait until the editor has finished writing, stop the running test, then play again.
        if (DraftChanged && DateTime.UtcNow - DraftChangedAt > TimeSpan.FromMilliseconds(300))
        {
            DraftChanged = false;
            ReplayQueued = true;
            if (Player.IsBusy)
            {
                // The editor comes back after the replay, not now: while it's open the replay can't start.
                Player.TakeOnFinished();
                Player.Stop();
            }
            else if (Game1.activeClickableMenu is EditorMenu editor && editor.IsShowing(LastTarget))
            {
                // The editor open on this draft takes the new text, steps aside for the replay, and comes back after.
                if (editor.ReloadFromDisk())
                {
                    editor.exitThisMenu();
                    LastOnFinished = editor.ReturnAfterTest;
                }
                else
                {
                    ReplayQueued = false;
                    Monitor.Log(I18n.Get("log.replay_unsaved"), LogLevel.Warn);
                }
            }
            else if (!Context.IsPlayerFree || Pick.IsOn)
            {
                // Busy with something else (another menu, picking a tile): a replay saved for later would go off in
                // the middle of whatever comes next, so skip it.
                ReplayQueued = false;
                Monitor.Log(I18n.Get("log.replay_busy"), LogLevel.Info);
            }
        }
        // The last test's exit warp has to finish first, or the new test's warp gets lost.
        if (ReplayQueued && !Player.IsBusy && Context.IsPlayerFree && !Pick.IsOn && !EventPlayer.IsChangingScreens)
        {
            ReplayQueued = false;
            Monitor.Log(I18n.Get("log.replaying"), LogLevel.Info);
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
            Game1.addHUDMessage(new HUDMessage(I18n.Get(Pick.IsOn ? "pick.hud_on" : "pick.hud_off")) { noIcon = true });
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
            Monitor.Log(I18n.Get("log.watch_failed", new { error = ex.Message }), LogLevel.Warn);
        }
    }

    public bool IsCommand(string name) => Event.TryGetEventCommandHandler(name, out _);

    public bool IsNpc(string name) => Game1.characterData?.ContainsKey(name) == true;

    public bool IsLocation(string name) => !Context.IsWorldReady || (name.Length > 0 && Game1.getLocationFromName(name) != null);

    public bool HasEvent(string location, string key)
    {
        if (!Context.IsWorldReady)
            return true;
        try
        {
            return LoadEvents(location).ContainsKey(key);
        }
        catch (VooDewException)
        {
            return false;
        }
    }

    public Func<int, int, TileState>? TilesFor(string location)
    {
        if (!Context.IsWorldReady || Game1.getLocationFromName(location) is not { Map: not null } loc)
            return null;
        return (x, y) => MapTiles.State(loc, x, y);
    }

    private void OnCommand(string command, string[] args)
    {
        try
        {
            string action = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            // The sandbox takes a few seconds to load. Commands pasted along with it wait for its maps and villagers.
            if (Sandbox.IsActive && (!Context.IsWorldReady || Waiting.Count > 0) && action is not ("sandbox" or "help") && !RunningWaiting)
            {
                Waiting.Enqueue(args);
                return;
            }
            switch (action)
            {
                case "new" when args.Length == 3: CreateDraft(args[1], args[2]); break;
                case "list": List(args.Length > 1 ? args[1] : null); break;
                case "show" when args.Length == 2: Show(args[1]); break;
                case "check" when args.Length == 2: Report(Resolve(args[1])); break;
                case "play" when args.Length is 2 or 3: Play(args[1], args.Length == 3 ? args[2] : null); break;
                case "replay": Replay(); break;
                case "stop": Player.Stop(); break;
                case "export" when args.Length == 2: _ = Export(args[1]); break;
                case "animate" when args.Length is 2 or 3:
                    if (!Animations.TryOpenTool(args[1], args.Length == 3 ? args[2] : null, null, out string toolError))
                        throw new VooDewException(toolError);
                    break;
                case "edit":
                    RequireWorld();
                    Game1.activeClickableMenu = new EditorMenu(this, args.Length < 2 ? null
                        : File.Exists(DraftPath(args[1])) ? LoadDraft(args[1]) : ImportEvent(args[1]));
                    break;
                case "sandbox":
                    if (!Sandbox.TryStart(out string error))
                        throw new VooDewException(Sandbox.IsActive ? I18n.Get("error.sandbox_running") : error);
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
                    Monitor.Log(StepMode.IsOn ? I18n.Get("log.step_on", new { key = Config.StepKey }) : I18n.Get("log.step_off"), LogLevel.Info);
                    break;
                case "next":
                    if (!StepMode.Next())
                        throw new VooDewException(I18n.Get("error.no_step"));
                    break;
                default: Monitor.Log(Usage(), LogLevel.Info); break;
            }
        }
        catch (VooDewException ex)
        {
            Monitor.Log(ex.Message, LogLevel.Error);
        }
        catch (Exception ex)
        {
            Monitor.Log(I18n.Get("error.command_failed", new { error = ex.Message }), LogLevel.Error);
            Monitor.Log(ex.ToString(), LogLevel.Trace);
        }
    }

    private void CreateDraft(string name, string location)
    {
        string path = DraftPath(name);
        if (File.Exists(path))
            throw new VooDewException(I18n.Get("error.draft_exists", new { name, path }));
        if (!IsLocation(location))
            throw new VooDewException(I18n.Get("check.unknown_location", new { name = location }));
        // Town's bench, unless the event is somewhere else, where that spot may not even exist.
        Point farmer = new(64, 16), lewis = new(64, 18), camera = new(64, 15);
        if (!location.Equals("Town", StringComparison.OrdinalIgnoreCase) && Context.IsWorldReady
            && Game1.getLocationFromName(location) is { Map: not null } map)
        {
            camera = farmer = MapTiles.Entrance(map);
            lewis = MapTiles.NearestOpen(map, new Point(farmer.X, farmer.Y + 2));
            if (lewis == farmer)
                lewis = MapTiles.NearestOpen(map, new Point(farmer.X, farmer.Y - 2));
        }
        Directory.CreateDirectory(DraftFolder);
        File.WriteAllText(path,
            Draft.Comment() + $"location: {location}\nid: {{{{ModId}}}}_{name}\nconditions:\n---\n"
            + $"continue\n{camera.X} {camera.Y}\nfarmer {farmer.X} {farmer.Y} 2 Lewis {lewis.X} {lewis.Y} 0\nskippable\npause 1000\nspeak Lewis \"Hello, @!\"\npause 500\nend\n");
        Monitor.Log(I18n.Get("log.created", new { path }), LogLevel.Info);
    }

    private void List(string? location)
    {
        if (location != null)
        {
            Dictionary<string, string> events = LoadEvents(location);
            Monitor.Log(I18n.Get("log.events_in", new { count = events.Count, location }) + "\n" + string.Join("\n", events.Keys), LogLevel.Info);
            Monitor.Log(I18n.Get("log.list_drafts_hint"), LogLevel.Info);
            return;
        }
        IEnumerable<string> drafts = Directory.Exists(DraftFolder)
            ? Directory.GetFiles(DraftFolder, "*.event").Select(p => Path.GetFileNameWithoutExtension(p)!)
            : Enumerable.Empty<string>();
        Monitor.Log(I18n.Get("log.drafts_in", new { folder = DraftFolder }) + "\n" + string.Join("\n", drafts), LogLevel.Info);
    }

    private void Show(string target)
    {
        EventScript script = Resolve(target);
        Monitor.Log(string.Join("\n", script.Commands.Select(c => $"{c.Index,3}: {c.Raw}")), LogLevel.Info);
    }

    private void Play(string target, string? fromText, Action? onFinished = null)
    {
        RequireFreePlayer();
        int from = 0;
        if (fromText != null && !int.TryParse(fromText, out from))
            throw new VooDewException(I18n.Get("error.not_a_number", new { value = fromText }));

        EventScript script = Resolve(target);
        if (script.IsFragment)
            throw new VooDewException(I18n.Get("error.fragment", new { target }));
        if (from < 0 || (from > 0 && from >= script.Commands.Count))
            throw new VooDewException(I18n.Get("error.command_range", new { max = script.Commands.Count - 1 }));
        if (!Report(script))
            throw new VooDewException(I18n.Get("error.fix_before_play"));

        LastTarget = target;
        LastFrom = from;
        LastOnFinished = onFinished;
        if (from > EventScript.HeaderLength)
            Monitor.Log(I18n.Get("warn.skipped_commands"), LogLevel.Warn);
        if (Sandbox.IsActive && script.Conditions.Length > 0)
        {
            (List<string> done, List<string> skipped) = TriggerSetup.Apply(script.Location, script.Id, script.Conditions);
            if (done.Count > 0)
                Monitor.Log(I18n.Get("log.triggers_set", new { list = string.Join("; ", done) }), LogLevel.Info);
            if (skipped.Count > 0)
                Monitor.Log(I18n.Get("log.triggers_skipped", new { list = string.Join(" / ", skipped) }), LogLevel.Info);
        }
        Player.Play(script, from, onFinished);
    }

    // Other mods' access to VooDew; see IVooDewApi.
    public override object GetApi() => new VooDewApi();

    private void Replay()
    {
        if (LastTarget == null)
            throw new VooDewException(I18n.Get("error.nothing_to_replay"));
        int slash = LastTarget.IndexOf('/');
        if (slash > 0 && Context.IsWorldReady)
            Helper.GameContent.InvalidateCache($"Data/Events/{LastTarget[..slash]}");
        Play(LastTarget, LastFrom > 0 ? LastFrom.ToString() : null, LastOnFinished);
    }

    // Writes the pack and logs everything. Returns the folder and the messages worth showing in the editor too.
    private ExportResult Export(string name)
    {
        var notes = new List<string>();
        void Note(string text, LogLevel level)
        {
            Monitor.Log(text, level);
            notes.Add(text);
        }

        EventScript script = ReadDraft(name);
        if (!Report(script))
            throw new VooDewException(I18n.Get("error.fix_before_export"));
        string folder = Path.Combine(ExportFolder, name);
        Directory.CreateDirectory(folder);
        string manifestPath = Path.Combine(folder, "manifest.json");
        string? oldManifest = File.Exists(manifestPath) ? File.ReadAllText(manifestPath) : null;
        string? packId = ContentPatcherExporter.ReadUniqueId(oldManifest);

        // Animations from the tool (or from this pack's own earlier export) go into the pack. Ones from other mods
        // stay there, and those mods become requirements.
        var copied = new Dictionary<string, Flipbook.AnimationData>(StringComparer.OrdinalIgnoreCase);
        var otherMods = new List<string>();
        List<string> used = ContentPatcherExporter.AnimationsUsed(script);

        // Emotes the creator added to the exported pack stay in it, along with the animations they play.
        string path = Path.Combine(folder, "content.json");
        var keptEmotes = ContentPatcherExporter.ReadEmotes(File.Exists(path) ? File.ReadAllText(path) : null, out Dictionary<string, Flipbook.AnimationData?> emoteAnimations);
        List<string> usedEmotes = ContentPatcherExporter.EmotesUsed(script);
        var ownEmotes = new List<string>();
        foreach (string emote in usedEmotes)
        {
            if (!Animations.TryGetEmote(emote, out string id, out _, out _, out _))
                continue;
            int underscore = id.LastIndexOf('_');
            string owner = underscore > 0 ? id[..underscore] : "";
            if (owner.Equals(packId, StringComparison.OrdinalIgnoreCase))
                ownEmotes.Add(AnimationLibrary.ShortName(id));
            else if (owner.Length > 0 && Helper.ModRegistry.IsLoaded(owner))
            {
                otherMods.Add(owner);
                Note(I18n.Get("warn.export_other_emote", new { name = emote, mod = owner }), LogLevel.Warn);
            }
            else
                Note(I18n.Get("warn.export_unknown_emote", new { name = emote, id }), LogLevel.Warn);
        }

        foreach (string animation in used.Concat(emoteAnimations.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool found = Animations.TryGet(animation, out string id, out Flipbook.AnimationData? data, out _) && data != null;
            int underscore = id.LastIndexOf('_');
            string owner = underscore > 0 ? id[..underscore] : "";
            if (found && (AnimationLibrary.IsDraft(id) || owner.Equals(packId, StringComparison.OrdinalIgnoreCase)))
                copied[AnimationLibrary.ShortName(id)] = data!;
            // An emote's animation that only the exported pack has, since the pack isn't installed.
            else if (emoteAnimations.GetValueOrDefault(animation) is { } exported)
                copied[animation] = exported;
            else if (!found)
                continue;
            else if (owner.Length > 0 && Helper.ModRegistry.IsLoaded(owner) && !owner.Equals(AnimationLibrary.FlipbookId, StringComparison.OrdinalIgnoreCase))
            {
                otherMods.Add(owner);
                Note(I18n.Get("warn.export_other_pack", new { name = animation, mod = owner }), LogLevel.Warn);
            }
            else
                Note(I18n.Get("warn.export_unknown_owner", new { name = animation, id }), LogLevel.Warn);
        }

        // So do the mods that add the event's villagers, locations, music, sounds, and items.
        if (Context.IsWorldReady)
        {
            ModFinder.Result needed = new ModFinder(Helper, Monitor, ModCommands).Find(script, packId);
            foreach ((string mod, string thing) in needed.Mods)
            {
                otherMods.Add(mod);
                Monitor.Log(I18n.Get("log.export_needs_mod", new { mod, thing }), LogLevel.Info);
            }
            foreach (string thing in needed.Unknown)
                Note(I18n.Get("warn.export_unknown_mod", new { thing }), LogLevel.Warn);
        }
        else
            Note(I18n.Get("warn.export_no_world"), LogLevel.Warn);

        // Branches that still match the game's are left out, so the game's translations of them keep working.
        var unchanged = new List<(string Location, string Key)>();
        if (Context.IsWorldReady)
        {
            Func<string, Dictionary<string, string>?> eventsFor = EventsCache();
            foreach (EventScript.Branch branch in script.Branches())
            {
                if (eventsFor(branch.Location)?.TryGetValue(branch.Key, out string? game) == true && string.Join("/", SplitScript(game)) == branch.Script)
                    unchanged.Add((branch.Location, branch.Key));
            }
        }
        if (unchanged.Count > 0)
            Note(I18n.Get("log.export_branches_unchanged", new { keys = string.Join(", ", unchanged.Select(u => u.Key)) }), LogLevel.Info);

        bool usesEmotes = usedEmotes.Count > 0 || keptEmotes.Count > 0;
        File.WriteAllText(path, ContentPatcherExporter.ToJson(script, copied, unchanged, keptEmotes, ownEmotes));
        File.WriteAllText(manifestPath, ContentPatcherExporter.ToManifest(oldManifest, name, used.Count > 0 || usesEmotes, usesEmotes, otherMods.Distinct(StringComparer.OrdinalIgnoreCase)));
        Monitor.Log(I18n.Get("log.exported", new { path }), LogLevel.Info);
        if (oldManifest == null)
            Note(I18n.Get("log.manifest_created", new { path = manifestPath }), LogLevel.Info);
        if (copied.Count > 0)
            Monitor.Log(I18n.Get("log.export_animations", new { count = copied.Count, names = string.Join(", ", copied.Keys) }), LogLevel.Info);
        if (used.Count > 0 || usesEmotes)
            Note(I18n.Get("log.export_needs_flipbook"), LogLevel.Info);
        if (string.IsNullOrWhiteSpace(script.Conditions))
            Note(I18n.Get("warn.export_no_triggers", new { location = script.Location }), LogLevel.Warn);
        return new ExportResult(folder, notes);
    }

    // Logs validation results and returns whether the event has no errors.
    private bool Report(EventScript script) => Log(Validator.Validate(script), script).All(i => i.Severity != IssueSeverity.Error);

    private List<ValidationIssue> Log(List<ValidationIssue> issues, EventScript script)
    {
        foreach (ValidationIssue issue in issues)
            Monitor.Log($"{issue.Where}: {issue.Message}", issue.Severity == IssueSeverity.Error ? LogLevel.Error : LogLevel.Warn);
        int errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        Monitor.Log(I18n.Get("log.checked", new { count = script.Commands.Count, errors, warnings = issues.Count - errors }), LogLevel.Info);
        return issues;
    }

    // ---------- editor host ----------

    Catalog IEditorHost.Catalog => Catalog;
    ModCommands IEditorHost.ModCommands => ModCommands;

    PickMode IEditorHost.Pick => Pick;

    AnimationLibrary IEditorHost.Animations => Animations;

    SButton IEditorHost.StepKey => Config.StepKey;

    // Named animations and the animation tool. Uses Flipbook when it's installed, or stands in for it.
    private AnimationLibrary Animations = null!;

    public string? AnimationError(string name) => Animations.TryGet(name, out _, out _, out string error) ? null : error;

    public string? EmoteError(string name) => Animations.TryGetEmote(name, out _, out _, out _, out string error) ? null : error;

    public IEnumerable<string> DraftNames() => Directory.Exists(DraftFolder)
        ? Directory.GetFiles(DraftFolder, "*.event").Select(p => Path.GetFileNameWithoutExtension(p)!)
        : Enumerable.Empty<string>();

    public Draft LoadDraft(string name) => Draft.FromScript(name, ReadDraft(name));

    private Draft? SafeLoad(string name)
    {
        try { return LoadDraft(name); }
        catch { return null; }
    }

    public string DeleteDraft(string name)
    {
        string path = DraftPath(name);
        if (!File.Exists(path))
            throw new VooDewException(I18n.Get("error.no_draft", new { name }));
        string trash = Path.Combine(DraftFolder, "deleted");
        Directory.CreateDirectory(trash);
        // An older deleted copy with the same name is kept too.
        string target = Path.Combine(trash, Path.GetFileName(path));
        if (File.Exists(target))
            target = Path.Combine(trash, $"{Path.GetFileNameWithoutExtension(path)} {DateTime.Now:yyyy-MM-dd HHmmss}.event");
        IgnoreDraftChangesUntil = DateTime.UtcNow.AddSeconds(1);
        File.Move(path, target);
        if (name.Equals(LastTarget, StringComparison.OrdinalIgnoreCase))
        {
            LastTarget = null;
            ReplayQueued = false;
        }
        Monitor.Log(I18n.Get("log.draft_deleted", new { name, path = target }), LogLevel.Info);
        return trash;
    }

    public void SaveDraft(Draft draft)
    {
        string path = DraftPath(draft.Name);
        if (Path.GetFileName(path) == "_invalid_.event")
            throw new VooDewException(I18n.Get("error.bad_file_name", new { name = draft.Name }));
        Directory.CreateDirectory(DraftFolder);
        IgnoreDraftChangesUntil = DateTime.UtcNow.AddSeconds(1);
        // Written beside it first, so a crash partway can't leave half a draft.
        File.WriteAllText(path + ".tmp", draft.ToText());
        File.Move(path + ".tmp", path, overwrite: true);
    }

    // Copies a game event into a new draft so it can be edited.
    public Draft ImportEvent(string target)
    {
        if (target.IndexOf('/') <= 0)
            throw new VooDewException(I18n.Get("error.import_format"));
        EventScript script = Resolve(target);
        Func<string, Dictionary<string, string>?> eventsFor = EventsCache();
        // A branch is imported with the event that leads to it, since it can't play alone. That's usually an event in
        // the same location, but it can be one that moves there with changeLocation (CommunityCenter's Punch is
        // reached from Town 191393).
        if (script.IsFragment)
        {
            string branch = script.Id, location = script.Location;
            IEnumerable<(string Location, string Key)> candidates = (eventsFor(location) ?? new())
                .Where(p => p.Key != branch).Select(p => (location, p.Key))
                .Concat(Events.All().Where(e => !e.Location.Equals(location, StringComparison.OrdinalIgnoreCase)).Select(e => (e.Location, e.Key)));
            EventScript? parent = null;
            foreach ((string candidateLocation, string key) in candidates)
            {
                if (eventsFor(candidateLocation)?.TryGetValue(key, out string? value) != true)
                    continue;
                if (candidateLocation != location && !value!.Contains("changeLocation " + location, StringComparison.OrdinalIgnoreCase))
                    continue;
                EventScript candidate = EventScript.FromCommands(candidateLocation, key, SplitScript(value!));
                if (!candidate.IsFragment && BranchesOf(candidate, eventsFor).Any(b => b.Key == branch && b.Location.Equals(location, StringComparison.OrdinalIgnoreCase)))
                {
                    parent = candidate;
                    break;
                }
            }
            script = parent ?? throw new VooDewException(I18n.Get("error.import_fragment", new { key = branch }));
            Monitor.Log(I18n.Get("log.import_parent", new { key = branch, @event = $"{script.Location}/{script.Id}" }), LogLevel.Info);
        }
        string baseName = new string($"{script.Location}_{script.Id}".Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_').ToArray());
        string name = baseName;
        for (int i = 2; File.Exists(DraftPath(name)); i++)
            name = $"{baseName}_{i}";
        Draft draft = Draft.FromScript(name, script);
        // The entries its switchEvent and fork commands go to come along after it, so they can be edited too.
        List<(string Location, string Key, string Value)> branches = BranchesOf(script, eventsFor);
        foreach ((_, string key, string value) in branches)
        {
            draft.Commands.Add($"{EventScript.BranchCommand} {key}");
            draft.Commands.AddRange(SplitScript(value));
        }
        SaveDraft(draft);
        Monitor.Log(I18n.Get("log.imported", new { target, name }), LogLevel.Info);
        if (branches.Count > 0)
            Monitor.Log(I18n.Get("log.imported_branches", new { keys = string.Join(", ", branches.Select(b => b.Location.Equals(script.Location, StringComparison.OrdinalIgnoreCase) ? b.Key : $"{b.Key} ({b.Location})")) }), LogLevel.Info);
        return draft;
    }

    public List<ValidationIssue> CheckDraft(string name)
    {
        EventScript script = ReadDraft(name);
        return Log(Validator.Validate(script), script);
    }

    public ExportResult ExportDraft(string name) => Export(name);

    public List<FoundEvent> FindEvents()
    {
        RequireWorld();
        return Events.All();
    }

    // For the event browser: in the sandbox, content packs recheck their conditions first and the list is rebuilt,
    // so events a pack adds only under some condition (an age, a season, hearts) show once that's set.
    public List<FoundEvent> BrowseEvents()
    {
        RequireWorld();
        if (Sandbox.IsActive)
        {
            ContentRefresh.Run();
            Events.Forget();
        }
        return Events.All();
    }

    public IReadOnlyDictionary<string, string> FindWorldStates()
    {
        RequireWorld();
        return Events.WorldStates;
    }

    public List<ValidationIssue> CheckQuietly(Draft draft) => Validator.Validate(EventScript.FromDraft(draft.ToText()));

    public void PlayDraft(string name, int fromCommand, Action? onFinished = null)
    {
        try
        {
            Play(name, fromCommand > 0 ? fromCommand.ToString() : null, onFinished);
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
            throw new VooDewException(I18n.Get("error.no_draft_or_event", new { target }));

        string location = target[..slash];
        string id = target[(slash + 1)..];
        Dictionary<string, string> events = LoadEvents(location);
        foreach ((string key, string value) in events)
        {
            if (key == id || key.Split('/')[0] == id)
                // Split only, as the game does, keeping quotes and escapes. Event.ParseCommands would also fill in
                // gender switches (${a^b}$) and text tokens for this farmer, losing them from the draft.
                return EventScript.FromCommands(location, key, SplitScript(value));
        }
        // Drafts aren't part of the game's events, so a draft's name needs no location.
        throw new VooDewException(I18n.Get(File.Exists(DraftPath(id)) ? "error.draft_not_event" : "error.no_event", new { id, location }));
    }

    // Splits an entry into commands as the game does, keeping quotes and escapes.
    private static string[] SplitScript(string value) => ArgUtility.SplitQuoteAware(value, '/',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries, keepQuotesAndEscapes: true);

    // The entries an event's switchEvent and fork commands go to, and the ones those go to, in the order they're
    // first reached. Each comes from the events of the location the scene is in at that command, since that's where
    // the game looks. Only entries that aren't events themselves (no "/" in the key).
    private static List<(string Location, string Key, string Value)> BranchesOf(EventScript script, Func<string, Dictionary<string, string>?> eventsFor)
    {
        var found = new List<(string Location, string Key, string Value)>();
        var queue = new Queue<(IReadOnlyList<ScriptCommand> Commands, string Location)>();
        queue.Enqueue((script.Commands, script.Location));
        while (queue.Count > 0)
        {
            (IReadOnlyList<ScriptCommand> commands, string location) = queue.Dequeue();
            foreach (ScriptCommand command in commands)
            {
                if (command.Name.Equals("changeLocation", StringComparison.OrdinalIgnoreCase) && command.Tokens.Count > 1)
                    location = command.Tokens[1];
                foreach (string key in EventScript.Targets(command))
                {
                    if (found.Any(f => f.Key == key) || key.Contains('/') || eventsFor(location)?.TryGetValue(key, out string? value) != true)
                        continue;
                    found.Add((location, key, value!));
                    queue.Enqueue((EventScript.FromCommands(location, key, SplitScript(value!)).Commands, location));
                }
            }
        }
        return found;
    }

    // Loads locations' events once each, or null for a location without any.
    private Func<string, Dictionary<string, string>?> EventsCache()
    {
        var cache = new Dictionary<string, Dictionary<string, string>?>(StringComparer.OrdinalIgnoreCase);
        return location =>
        {
            if (!cache.TryGetValue(location, out Dictionary<string, string>? events))
            {
                try { events = LoadEvents(location); }
                catch (VooDewException) { events = null; }
                cache[location] = events;
            }
            return events;
        };
    }

    private EventScript ReadDraft(string name)
    {
        string path = DraftPath(name);
        if (!File.Exists(path))
            throw new VooDewException(I18n.Get("error.no_draft", new { name }));
        return EventScript.FromDraft(File.ReadAllText(path));
    }

    private Dictionary<string, string> LoadEvents(string location)
    {
        if (!Context.IsWorldReady)
            throw new VooDewException(I18n.Get("error.need_world"));
        try
        {
            return Helper.GameContent.Load<Dictionary<string, string>>($"Data/Events/{location}");
        }
        catch (Exception ex) when (ex is Microsoft.Xna.Framework.Content.ContentLoadException)
        {
            throw new VooDewException(I18n.Get("error.no_event_data", new { location }));
        }
    }

    private static void RequireWorld()
    {
        if (!Context.IsWorldReady)
            throw new VooDewException(I18n.Get("error.need_world"));
    }

    private void RequireFreePlayer()
    {
        if (!Sandbox.IsActive)
            throw new VooDewException(I18n.Get("error.sandbox_only", new { button = I18n.Get("sandbox.button") }));
        RequireWorld();
        if (!Context.IsMainPlayer || Game1.IsMultiplayer)
            throw new VooDewException(I18n.Get("error.single_player"));
        if (Player.IsBusy)
            throw new VooDewException(I18n.Get("error.test_running"));
        if (!Context.IsPlayerFree)
            throw new VooDewException(I18n.Get("error.player_busy"));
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
