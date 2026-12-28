namespace Murmur.Core;

[Serializable]
public sealed class CustomTab
{
    public string Id = "";
    public string Name = "";
    public int Icon = 0xf005;
    public List<string> From = [];
    public string Reply = "";

    public Target? Target =>
        Sources.Target(From.Contains(Reply) ? Reply : "")
        ?? Sources.All.Where(From.Contains).Select(Sources.Target).FirstOrDefault(t => t is not null);

    public bool Has(string source) => Kind.Has(From, source);

    public static CustomTab New(IEnumerable<CustomTab> others)
    {
        var n = 1;
        while (others.Any(t => t.Id == "tab:" + n))
            n++;
        return new CustomTab { Id = "tab:" + n, Name = "New tab" };
    }
}
