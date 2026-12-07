namespace VooDew.Editor;

// A question asked inside a villager's dialogue, as in: speak Kent "$q 215 null#(Say something)#$r 215 -25 key#Answer"
//   $q <answer IDs to check> <dialogue key if one was already chosen, or null>#<question>
//   $r <answer ID> <friendship change> <reply dialogue key>#<answer text>   (one per answer)
// The reply key is a line in the villager's dialogue file (Characters/Dialogue/<name>) that they say after the answer.
// Anything said before the question, in the same speak, is kept as Before.
internal sealed class DialogueQuestion
{
    public sealed class Answer
    {
        public string Id = "", Friendship = "0", ReplyKey = "", Text = "";
    }

    public string Before = "";
    public string Ids = "";
    public string IfAnswered = "";
    public string Question = "";
    public List<Answer> Answers = new();

    // null if the text isn't a dialogue question this form can show field by field.
    public static DialogueQuestion? Parse(string text)
    {
        string[] parts = text.Split('#');
        int q = Array.FindIndex(parts, p => p.TrimStart().StartsWith("$q ", StringComparison.Ordinal));
        if (q < 0 || q + 1 >= parts.Length)
            return null;
        string[] head = parts[q].TrimStart()[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (head.Length < 1 || head.Length > 2)
            return null;
        var result = new DialogueQuestion
        {
            Before = string.Join("#", parts.Take(q)),
            Ids = head[0],
            IfAnswered = head.Length > 1 && head[1] != "null" ? head[1] : "",
            Question = parts[q + 1]
        };
        for (int i = q + 2; i < parts.Length; i += 2)
        {
            string[] r = parts[i].TrimStart().StartsWith("$r ", StringComparison.Ordinal)
                ? parts[i].TrimStart()[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
            if (r.Length != 3 || i + 1 >= parts.Length)
                return null;
            result.Answers.Add(new Answer { Id = r[0], Friendship = r[1], ReplyKey = r[2], Text = parts[i + 1] });
        }
        return result;
    }

    public string Build()
    {
        string text = (Before.Length > 0 ? Before + "#" : "")
            + $"$q {Blank(Ids, "0")} {Blank(IfAnswered, "null")}#{Question}";
        foreach (Answer a in Answers.Where(a => a.Text.Length > 0 || a.ReplyKey.Length > 0))
            text += $"#$r {Blank(a.Id, Blank(Ids.Split(' ')[0], "0"))} {Blank(a.Friendship, "0")} {Blank(a.ReplyKey, "null")}#{a.Text}";
        return text;
    }

    private static string Blank(string value, string fallback) => value.Trim().Length > 0 ? value.Trim() : fallback;
}
