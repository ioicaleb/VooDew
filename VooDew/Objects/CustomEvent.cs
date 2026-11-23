namespace VooDew.Objects;


public class CustomEvent
{
    public readonly string Action = "EditData";
    public string Target { get; set; } = "";
    public List<string> Entries { get; set; } = new();
}