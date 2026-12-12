using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;
using VooDew.Core;

namespace VooDew.Editor;

// The fill-in form for one command or trigger: a labeled box per argument, or the whole line as text.
// Triggers start with a list of preconditions to choose from.
internal sealed class Form
{
    private const int FieldRow = 56;

    private sealed class Field
    {
        // The English label, which the form's logic reads (like "tile x"). Not shown.
        public string Label = "";

        // The label in the player's language.
        public string Display = "";
        public EditBox Box = new();
        public bool Quote;

        // Which set of a repeating command's boxes this is (move's second actor is 2). 0 for other boxes.
        public int Group;
    }

    private readonly Action<string> OnOk;
    private readonly Catalog? TriggerCatalog;
    private string Name = "";
    private string Description = "";
    private List<Field> Fields = new();
    private readonly EditBox RawBox = new();
    private bool RawMode;
    private bool Choosing;

    // quickQuestion gets its own boxes: the question, then each answer with the commands it runs.
    private bool QuickQuestion;
    private const string QuestionLabel = "question";
    private const string AnswerLabel = "answer";
    private const string AnswerCommandsLabel = "answer commands";

    // A speak whose dialogue asks a question ($q and $r, see DialogueQuestion.cs) gets a box per part.
    private bool DialogQ;
    private List<Field> SpeakFields = new();

    // A command whose arguments repeat in groups, like move's actor, x, y, facing: the size of a group. Each extra
    // group gets its own boxes (Move another actor), before the values that come once at the end (move's continue).
    // 0 if none.
    private int RepeatGroup;

    // Labels of a last box that holds the rest of the line, several words in one box.
    private static readonly HashSet<string> RestLabels = new() { "frames" };

    private int Groups => Fields.Count == 0 ? 0 : Fields.Max(f => f.Group);
    private const string DqBefore = "dq before", DqIds = "dq ids", DqIfAnswered = "dq if answered", DqQuestion = "dq question",
        DqAnswer = "dq answer", DqAnswerId = "dq answer id", DqFriendship = "dq friendship", DqReply = "dq reply";
    private int Scroll;

    private Form(Action<string> onOk, Catalog? triggerCatalog)
    {
        OnOk = onOk;
        TriggerCatalog = triggerCatalog;
    }

    // note: shown instead of the usual description when the command isn't in the catalog.
    public static Form ForCommand(CommandInfo? command, string? existing, string? note, Action<string> onOk)
    {
        var form = new Form(onOk, null);
        if (command == null)
        {
            // Not in the catalog: edit the line as text.
            form.Name = existing != null ? EditorMenu.FirstWord(existing) : "";
            form.Description = note ?? I18n.Get("form.command_not_in_catalog");
            form.RawMode = true;
            form.RawBox.Text = existing ?? "";
            return form;
        }
        form.Name = command.Name;
        form.Description = command.Description;
        if (command.Name.Equals("quickQuestion", StringComparison.OrdinalIgnoreCase))
        {
            form.QuickQuestion = true;
            form.Fill(existing);
            return form;
        }
        int typed = (command.Args?.Count ?? 0) + command.Optional.Count;
        form.RepeatGroup = command.Repeat && command.Args != null ? command.Args.Count : 0;
        for (int i = 0; i < command.ArgNames.Count; i++)
        {
            string? type = i < (command.Args?.Count ?? 0) ? command.Args![i] : i < typed ? command.Optional[i - (command.Args?.Count ?? 0)] : null;
            form.Fields.Add(new Field
            {
                Label = command.ArgNames[i], Display = I18n.Arg(command.ArgNames[i]), Quote = type == "text" && !command.Rest,
                Group = i < form.RepeatGroup ? 1 : 0
            });
        }
        // A last box that takes the rest of the line (animate's frames) needs no "more" after it.
        bool restBox = command.ArgNames.Count > 0 && RestLabels.Contains(command.ArgNames[^1]);
        if (form.RepeatGroup == 0 && !restBox && (command.Rest || command.Repeat || command.Args == null))
            form.Fields.Add(new Field { Label = "more", Display = I18n.Get("form.more_optional") });
        form.SpeakFields = form.Fields;
        form.Fill(existing);
        return form;
    }

    public static Form ForTrigger(Catalog catalog, string? existing, Action<string> onOk)
    {
        var form = new Form(onOk, catalog);
        string? name = existing?.Split(' ', 2)[0].TrimStart('!');
        if (name != null && catalog.FindPrecondition(name) is { } precondition)
        {
            form.Choose(precondition);
            form.Name = existing!.Split(' ', 2)[0];
            form.Fill(existing);
        }
        else if (existing != null)
        {
            form.Name = name ?? "";
            form.Description = I18n.Get("form.trigger_not_in_catalog");
            form.RawMode = true;
            form.RawBox.Text = existing;
        }
        else
        {
            form.Choosing = true;
        }
        return form;
    }

    private void Choose(PreconditionInfo precondition)
    {
        Choosing = false;
        Name = precondition.Name;
        Description = precondition.Description;
        Fields = precondition.ArgNames.Select(label => new Field { Label = label, Display = I18n.Arg(label) }).ToList();
        // A list box (seasons, days, event ids) already takes several values, so it needs no "more" after it.
        if (Fields.Count == 0 || !Choices.AddsTo(Fields[^1].Label))
            Fields.Add(new Field { Label = "more", Display = I18n.Get(Fields.Count == 0 ? "form.values_optional" : "form.more_optional") });
        Scroll = 0;
    }

    // Puts an existing line's arguments into the boxes.
    private void Fill(string? existing)
    {
        if (QuickQuestion)
        {
            FillQuickQuestion(existing);
            return;
        }
        if (Name == "speak" && existing != null)
        {
            IReadOnlyList<string> words = EventScript.Tokenize(existing);
            if (words.Count == 3 && DialogueQuestion.Parse(words[2]) is { } question)
            {
                RawBox.Text = existing;
                FillDialogueQuestion(words[1], question);
                return;
            }
            DialogQ = false;
            Fields = SpeakFields;
        }
        RawBox.Text = existing ?? Name;
        foreach (Field field in Fields)
            field.Box.Text = "";
        if (existing == null || Fields.Count == 0)
            return;
        List<string> tokens = EventScript.Tokenize(existing).Skip(1).ToList();
        if (RepeatGroup > 0)
        {
            FillRepeated(tokens);
            return;
        }
        for (int i = 0; i < tokens.Count; i++)
        {
            string token = tokens[i].Any(char.IsWhiteSpace) ? $"\"{tokens[i]}\"" : tokens[i];
            if (i < Fields.Count - 1 || (i == Fields.Count - 1 && i == tokens.Count - 1))
                Fields[i].Box.Text = Fields[i].Quote ? tokens[i] : token;
            else
                Fields[^1].Box.Text = (Fields[^1].Box.Text + " " + token).Trim();
        }
    }

    // Each whole group gets its own boxes, then the values that come once at the end get what's left over (the way
    // the game reads it: move farmer 1 0 1 Abigail 2 0 1 true is two actors, then continue).
    private void FillRepeated(List<string> tokens)
    {
        Fields.RemoveAll(f => f.Group > 1);
        int trailingBoxes = Fields.Count(f => f.Group == 0);
        int trailing = Math.Min(tokens.Count % RepeatGroup, trailingBoxes);
        int groups = Math.Max(1, (tokens.Count - trailing) / RepeatGroup);
        for (int g = 2; g <= groups; g++)
            AddGroup();
        string Word(string t) => t.Any(char.IsWhiteSpace) ? $"\"{t}\"" : t;
        List<Field> grouped = Fields.Where(f => f.Group > 0).ToList();
        for (int i = 0; i < grouped.Count && i < tokens.Count - trailing; i++)
            grouped[i].Box.Text = grouped[i].Quote ? tokens[i] : Word(tokens[i]);
        List<Field> once = Fields.Where(f => f.Group == 0).ToList();
        for (int i = 0; i < trailing; i++)
            once[i].Box.Text = Word(tokens[tokens.Count - trailing + i]);
    }

    // Another set of boxes like the first group's, after the last group and before the values that come once.
    private void AddGroup()
    {
        int group = Groups + 1;
        int at = Fields.FindLastIndex(f => f.Group > 0) + 1;
        Fields.InsertRange(at, Fields.Where(f => f.Group == 1).ToList().Select(f => new Field
        {
            Label = f.Label, Quote = f.Quote, Group = group,
            Display = I18n.Get("form.group_field", new { field = I18n.Arg(f.Label), n = group })
        }));
    }

    private string Build()
    {
        if (RawMode)
            return RawBox.Text.Trim();
        if (QuickQuestion)
            return BuildQuickQuestion();
        if (DialogQ)
            return BuildDialogueQuestion();
        var parts = new List<string> { Name };
        int lastFilled = Fields.FindLastIndex(f => f.Box.Text.Trim().Length > 0);
        for (int i = 0; i < Fields.Count; i++)
        {
            Field field = Fields[i];
            string value = field.Box.Text.Trim();
            // The boxes hold words as the game reads them, so backslashes are written back as \\ (like LooseSprites\\Cursors).
            if (!field.Quote)
                value = value.Replace("\\", "\\\\");
            // A yes/no left at its default is written only when the game needs it there.
            if (value.Length == 0 && Flags.For(Name, field.Label) is { } flag && (flag.Required || i < lastFilled))
                value = flag.Default ? "true" : "false";
            if (value.Length == 0)
                continue;
            if (field.Quote && !value.StartsWith('"'))
            {
                value = value.Replace("\\", "\\\\").Replace("\"", "\\\"");
                if (value.Any(char.IsWhiteSpace))
                    value = $"\"{value}\"";
            }
            parts.Add(value);
        }
        return string.Join(" ", parts);
    }

    // The game reads a quickQuestion as: quickQuestion question#answer 1#answer 2(break)commands for answer 1(break)...
    // Each answer's commands are separated by \ instead of /. The question can be blank, and so can an answer's
    // commands, as in the game's own events. The words aren't split at spaces, unlike other commands.
    private void FillQuickQuestion(string? line)
    {
        RawBox.Text = line ?? Name;
        string rest = line != null && line.IndexOf(' ') is int space and >= 0 ? line[(space + 1)..] : "";
        string[] parts = rest.Split("(break)");
        string[] question = parts[0].Split('#');
        Fields = new List<Field> { new() { Label = QuestionLabel, Display = I18n.Get("form.quick_question") } };
        Fields[0].Box.Text = question[0].Trim();
        int answers = Math.Max(2, question.Length - 1);
        for (int i = 0; i < answers; i++)
        {
            AddAnswer();
            Fields[^2].Box.Text = i + 1 < question.Length ? question[i + 1].Trim() : "";
            Fields[^1].Box.Text = i + 1 < parts.Length ? string.Join(" \\ ", parts[i + 1].Split('\\').Select(c => c.Trim()).Where(c => c.Length > 0)) : "";
        }
    }

    private void FillDialogueQuestion(string actor, DialogueQuestion question)
    {
        DialogQ = true;
        Fields = new List<Field> { new() { Label = "actor name", Display = I18n.Arg("actor name") } };
        Fields[0].Box.Text = actor;
        void Add(string label, string key, string value, object? tokens = null)
        {
            Fields.Add(new Field { Label = label, Display = I18n.Get(key, tokens) });
            Fields[^1].Box.Text = value;
        }
        Add(DqBefore, "form.dq_before", question.Before);
        Add(DqQuestion, "form.dq_question", question.Question);
        Add(DqIds, "form.dq_ids", question.Ids);
        Add(DqIfAnswered, "form.dq_if_answered", question.IfAnswered);
        foreach (DialogueQuestion.Answer answer in question.Answers.DefaultIfEmpty(new DialogueQuestion.Answer()))
            AddDialogueAnswer(answer);
    }

    private void AddDialogueAnswer(DialogueQuestion.Answer answer)
    {
        int number = Fields.Count(f => f.Label == DqAnswer) + 1;
        void Add(string label, string key, string value)
        {
            Fields.Add(new Field { Label = label, Display = I18n.Get(key, new { number }) });
            Fields[^1].Box.Text = value;
        }
        Add(DqAnswer, "form.dq_answer", answer.Text);
        Add(DqFriendship, "form.dq_friendship", answer.Friendship);
        Add(DqReply, "form.dq_reply", answer.ReplyKey);
        Add(DqAnswerId, "form.dq_answer_id", answer.Id);
    }

    private string BuildDialogueQuestion()
    {
        string Get(string label) => Fields.First(f => f.Label == label).Box.Text.Trim();
        var question = new DialogueQuestion
        {
            Before = Get(DqBefore), Ids = Get(DqIds), IfAnswered = Get(DqIfAnswered), Question = Get(DqQuestion)
        };
        for (int i = 0; i < Fields.Count; i++)
        {
            if (Fields[i].Label != DqAnswer)
                continue;
            question.Answers.Add(new DialogueQuestion.Answer
            {
                Text = Fields[i].Box.Text.Trim(), Friendship = Fields[i + 1].Box.Text.Trim(),
                ReplyKey = Fields[i + 2].Box.Text.Trim(), Id = Fields[i + 3].Box.Text.Trim()
            });
        }
        string text = question.Build().Replace("\"", "\\\"");
        return $"speak {Fields[0].Box.Text.Trim()} \"{text}\"";
    }

    private void AddAnswer()
    {
        int number = Fields.Count(f => f.Label == AnswerLabel) + 1;
        Fields.Add(new Field { Label = AnswerLabel, Display = I18n.Get("form.quick_answer", new { number }) });
        Fields.Add(new Field { Label = AnswerCommandsLabel, Display = I18n.Get("form.quick_answer_commands", new { number }) });
    }

    private string BuildQuickQuestion()
    {
        var answers = new List<(string Text, string Commands)>();
        for (int i = 1; i + 1 < Fields.Count; i += 2)
        {
            string text = Fields[i].Box.Text.Trim();
            string commands = string.Join("\\", Fields[i + 1].Box.Text.Split('\\').Select(c => c.Trim()).Where(c => c.Length > 0));
            if (text.Length > 0 || commands.Length > 0)
                answers.Add((text, commands));
        }
        return $"{Name} {Fields[0].Box.Text.Trim()}#{string.Join("#", answers.Select(a => a.Text))}"
            + string.Concat(answers.Select(a => "(break)" + a.Commands));
    }

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;

        if (Choosing)
        {
            menu.Label(I18n.Get("form.choose_trigger"), x, y + 8);
            List<PreconditionInfo> all = TriggerCatalog!.Preconditions.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            int columnWidth = (width - 16) / 2;
            int rows = (all.Count + 1) / 2;
            menu.AddList(new Rectangle(x, y + 56, width, bottom - y - 56), rows, () => Scroll, v => Scroll = v, (i, row) =>
            {
                for (int column = 0; column < 2; column++)
                {
                    int index = i + column * rows;
                    if (index >= all.Count)
                        continue;
                    PreconditionInfo p = all[index];
                    menu.AddRow(new Rectangle(row.X + column * (columnWidth + 16), row.Y, columnWidth, row.Height), EditorMenu.Fit(p.Name, columnWidth - 16),
                        () => { Choose(p); RawBox.Text = p.Name; menu.CloseFormLayout(); }, hover: p.Description);
                }
            });
            menu.AddButton(x, bottom + 16, I18n.Get("button.cancel"), menu.CloseForm);
            return;
        }

        menu.Label(Name, x, y + 8, Color.DarkSlateBlue);
        if (RawMode || Fields.Count == 0)
        {
            // Text-only forms have room, so their description wraps (other mods' commands explain themselves here).
            string[] lines = Game1.parseText(Description, EditorFont.Small, width).Split('\n').Take(4).ToArray();
            for (int l = 0; l < lines.Length; l++)
                menu.Label(lines[l], x, y + 44 + l * 34);
            y += 96 + (lines.Length - 1) * 34;
        }
        else
        {
            menu.Label(EditorMenu.Fit(Description, width), x, y + 44);
            y += 96;
        }

        if (RawMode || Fields.Count == 0)
        {
            if (RawMode)
            {
                string label = I18n.Get("form.whole_line");
                int boxX = EditorMenu.TextWidth(label) + 16;
                menu.Label(label, x, y + 10);
                menu.PlaceBox(RawBox, x + boxX, y, width - boxX);
            }
            else
            {
                menu.Label(I18n.Get("form.nothing_to_fill"), x, y + 10);
            }
        }
        else
        {
            // As wide as the longest label, within limits, so translated labels line up without crowding the boxes.
            int labelWidth = Math.Clamp(Fields.Max(f => EditorMenu.TextWidth(f.Display)) + 24, 160, width / 2);
            string pick = I18n.Get("button.pick"), choose = I18n.Get("button.choose"), faceLabel = I18n.Get("button.face");
            // One face per dialogue box, and what shows when there's none.
            int listBottom = bottom;
            if ((Name == "speak" && !DialogQ) || QuickQuestion)
            {
                listBottom -= 48;
                menu.Label(EditorMenu.Fit(I18n.Get(QuickQuestion ? "form.quick_hint" : "form.speak_faces"), width), x, listBottom + 8, Color.DimGray);
            }
            // What the less obvious arguments do, under the boxes, a few lines at most.
            else if (I18n.Has(DialogQ ? "form.dq_hint" : "hint." + Name))
            {
                string[] lines = Game1.parseText(I18n.Get(DialogQ ? "form.dq_hint" : "hint." + Name), EditorFont.Small, width).Split('\n').Take(4).ToArray();
                listBottom -= lines.Length * 34 + 16;
                for (int l = 0; l < lines.Length; l++)
                    menu.Label(lines[l], x, listBottom + 12 + l * 34, Color.DimGray);
            }
            menu.AddList(new Rectangle(x, y, width, listBottom - y), Fields.Count, () => Scroll, v => Scroll = v, (i, row) =>
            {
                Field field = Fields[i];
                menu.Label(EditorMenu.Fit(field.Display, labelWidth - 16), row.X, row.Y + 10);
                bool tilePair = field.Label.EndsWith(" x") && i + 1 < Fields.Count && Fields[i + 1].Label.EndsWith(" y") && field.Label.Contains("tile");
                bool song = Name == "playMusic" && field.Label == "music id";
                bool face = Name == "speak" && field.Label == "text or translation key";
                bool emote = Name == "emote" && field.Label == "emote id";
                bool namedEmote = Name == "playEmote" && field.Label == "emote";
                bool listed = !song && !emote && !namedEmote && Choices.Has(field.Label, Name);
                // A yes/no is a button that flips it, unless the box holds something else (then it stays a box).
                if (Flags.For(Name, field.Label) is { } flag && Flags.Read(field.Box.Text, flag) is bool on)
                {
                    string shown = I18n.Get(on ? "flag.yes" : "flag.no") + (on == flag.Default ? " " + I18n.Get("flag.default") : "");
                    menu.AddButton(row.X + labelWidth, row.Y, shown, () =>
                    {
                        field.Box.Text = !on == flag.Default && !flag.Required ? "" : (!on ? "true" : "false");
                        menu.CloseFormLayout();
                    }, small: true, hover: I18n.Get("flag.hover"));
                    return;
                }
                int boxWidth = row.Width - labelWidth - (tilePair ? EditorMenu.ButtonWidth(pick, small: true) + 12
                    : song || emote || namedEmote || listed ? EditorMenu.ButtonWidth(choose, small: true) + 12
                    : face ? EditorMenu.ButtonWidth(faceLabel, small: true) + 12 : 0);
                menu.PlaceBox(field.Box, row.X + labelWidth, row.Y, boxWidth);
                if (song)
                {
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, choose,
                        () => menu.PickSong(field.Box.Text.Trim(), forCommand: true, id => field.Box.Text = id), small: true);
                }
                if (listed)
                {
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, choose, () => menu.PickChoice(field.Label, Name, field.Box.Text.Trim(),
                        id => field.Box.Text = Choices.AddsTo(field.Label) && field.Box.Text.Trim().Length > 0 ? $"{field.Box.Text.Trim()} {id}" : id), small: true);
                }
                if (emote)
                {
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, choose,
                        () => menu.PickEmote(field.Box.Text, id => field.Box.Text = id), small: true);
                }
                if (namedEmote)
                {
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, choose,
                        () => menu.PickNamedEmote(field.Box.Text, id => field.Box.Text = id), small: true);
                }
                if (face)
                {
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, faceLabel,
                        () => menu.PickPortrait(Fields[0].Box.Text.Trim(), field.Box.Text, text => field.Box.Text = text), small: true);
                }
                if (tilePair)
                {
                    Field yField = Fields[i + 1];
                    menu.AddButton(row.X + labelWidth + boxWidth + 12, row.Y, pick, () => menu.HidePick(null, (tx, ty, _) =>
                    {
                        field.Box.Text = tx.ToString();
                        yField.Box.Text = ty.ToString();
                    }), small: true);
                }
            }, FieldRow);
        }

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("button.ok"), () =>
        {
            string text = Build();
            if (text.Length > 0)
                OnOk(text);
            menu.CloseForm();
        }) + 8;
        bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.cancel"), menu.CloseForm) + 8;
        // The camera: pick it while seeing the view, or send it off screen.
        if (Name.Equals("viewport", StringComparison.OrdinalIgnoreCase))
        {
            bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.pick_camera"), () => menu.PickCamera(RawMode ? RawBox.Text : Build(), (x, y) => SetCamera($"{x} {y}"))) + 8;
            bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.off_screen"), () => { SetCamera(EditorMenu.OffScreen); menu.CloseFormLayout(); },
                hover: I18n.Get("button.off_screen_hover")) + 8;
        }
        if (Name == "speak" && !RawMode)
        {
            if (DialogQ)
            {
                bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.add_answer"), () =>
                {
                    AddDialogueAnswer(new DialogueQuestion.Answer { Id = Fields.First(f => f.Label == DqIds).Box.Text.Trim().Split('/')[0] });
                    Scroll = Math.Max(0, Fields.Count - 4);
                    menu.CloseFormLayout();
                }) + 8;
            }
            else
            {
                // Turns this speak into one that asks a question; what's already typed is said first.
                bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.ask_question"), () =>
                {
                    string actor = Fields[0].Box.Text.Trim();
                    string before = Fields.Count > 1 ? Fields[1].Box.Text.Trim().Trim('"') : "";
                    FillDialogueQuestion(actor, new DialogueQuestion { Before = before });
                    Scroll = 0;
                    menu.CloseFormLayout();
                }, hover: I18n.Get("button.ask_question_hover")) + 8;
            }
        }
        // move: each other actor gets their own boxes.
        if (RepeatGroup > 0 && !RawMode)
        {
            bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.add_group"), () =>
            {
                AddGroup();
                Scroll = Math.Max(0, Fields.Count - RepeatGroup - 2);
                menu.CloseFormLayout();
            }) + 8;
            if (Groups > 1)
            {
                bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.remove_group"), () =>
                {
                    int last = Groups;
                    Fields.RemoveAll(f => f.Group == last);
                    menu.CloseFormLayout();
                }) + 8;
            }
        }
        if (QuickQuestion && !RawMode)
        {
            bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.add_answer"), () =>
            {
                AddAnswer();
                Scroll = Math.Max(0, Fields.Count - 2);
                menu.CloseFormLayout();
            }) + 8;
        }
        if (Fields.Count > 0)
        {
            menu.AddButton(bx, bottom + 16, I18n.Get(RawMode ? "button.as_fields" : "button.as_text"), () =>
            {
                if (RawMode)
                    Fill(RawBox.Text);
                else
                    RawBox.Text = Build();
                RawMode = !RawMode;
                menu.CloseFormLayout();
            });
        }
    }

    // Sets a viewport line to a spot, keeping options after it like clamp or true. A "viewport move" or "viewport
    // <actor>" line is replaced, since a spot was asked for.
    private void SetCamera(string spot)
    {
        string line = RawMode ? RawBox.Text : Build();
        IReadOnlyList<string> tokens = Core.EventScript.Tokenize(line);
        bool atSpot = tokens.Count >= 3 && int.TryParse(tokens[1], out _) && int.TryParse(tokens[2], out _);
        string options = atSpot && tokens.Count > 3 ? " " + string.Join(" ", tokens.Skip(3)) : "";
        string text = $"viewport {spot}{options}";
        RawBox.Text = text;
        Fill(text);
    }
}
