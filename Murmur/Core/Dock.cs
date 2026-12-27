namespace Murmur.Core;

[Serializable]
public sealed class Dock
{
    public string Id = "";
    public DockPart Root = new();
    public bool Tells;

    public IEnumerable<string> Tabs() => Root.Leaves().SelectMany(l => l.Tabs);

    public DockPart? Find(string conv) => Root.Leaves().FirstOrDefault(l => l.Tabs.Contains(conv));

    public bool Alone() => Tabs().Take(2).Count() < 2;
}
