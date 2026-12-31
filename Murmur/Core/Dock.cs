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
    public bool ClickThrough;

    // Its own, or like every other window.
    public float? Opacity;

    // Out of sight while nothing new is said.
    public bool Fades;

    // Over every other window.
    public bool OnTop;
    public float Tall;

    // Docked to this side of the main window, and how far it sticks out there. Middle is not docked.
    public DockSide Beside;
    public float Thick;

    // Which part of that side it takes up. Below 0 and above 1 it also covers what is docked around the corner.
    public float Start;
    public float End = 1;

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
