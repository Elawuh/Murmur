using System.Numerics;

namespace Murmur.Core;

[Serializable]
public sealed class Dock
{
    public string Id = "";
    public DockPart Root = new();
    public bool Tells;
    public bool Folded;
    public bool Locked;
    public float Tall;

    // Minimised to a bubble. Its size is kept for when it comes back.
    public bool Small;
    public float Wide;
    public Vector2? BubbleAt;
    public Vector2? FullAt;

    public Dock Copy()
    {
        var d = (Dock)MemberwiseClone();
        d.Root = Root.Copy();
        return d;
    }

    public IEnumerable<string> Tabs() => Root.Leaves().SelectMany(l => l.Tabs);

    public DockPart? Find(string conv) => Root.Leaves().FirstOrDefault(l => l.Tabs.Contains(conv));

    public bool Alone() => Tabs().Take(2).Count() < 2;
}
