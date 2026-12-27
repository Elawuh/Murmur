using Dalamud.Bindings.ImGui;
using Murmur.Text;

public sealed class PretendSpeller : ISpeller
{
    public static readonly string[] Typos =
    [
        "recieve",
        "teh",
        "definately",
        "seperate",
        "wierd",
        "tommorow",
        "lalafell",
        "Kujata",
        "Farrow",
        "untill",
    ];
    public static readonly List<string> Asked = [];
    public static int Open;

    public IReadOnlyList<string> Languages => ["en-GB", "de-DE"];

    public PretendSpeller() => Open++;

    public string Use(string l) => l.Length > 0 ? l : "en-GB";

    public bool IsWrong(string w, out string fix)
    {
        lock (Asked)
            Asked.Add(w);
        fix =
            w == "teh" ? "the"
            : w == "recieve" ? "receive"
            : "";
        return Typos.Contains(w);
    }

    public IReadOnlyList<string> Suggest(string w) =>
        w == "recieve" ? ["receive", "relieve"]
        : w == "teh" ? ["the"]
        : [];

    public void Dispose() => Open--;
}
