using System.Numerics;

namespace Murmur.Core;

[Serializable]
public sealed class DockPart
{
    public List<string> Tabs = [];
    public string Open = "";
    public bool Down;
    public float Share = 0.5f;
    public DockPart? A,
        B;

    [NonSerialized]
    public Vector2 At,
        Size;

    [NonSerialized]
    public TabStyle Style;

    // How tall the tabs are above the chat, or how wide beside it.
    [NonSerialized]
    public float Head,
        List;

    [NonSerialized]
    public float Scroll;

    [NonSerialized]
    public string Sighted = "";

    public DockPart Copy()
    {
        var p = (DockPart)MemberwiseClone();
        (p.Tabs, p.A, p.B) = ([.. Tabs], A?.Copy(), B?.Copy());
        return p;
    }

    // Whether the tabs are next to the chat, below each other.
    public bool IsBeside() => Style is TabStyle.Side or TabStyle.Icons;

    public bool IsSplit() => A is not null && B is not null;

    public IEnumerable<DockPart> Leaves() => IsSplit() ? A!.Leaves().Concat(B!.Leaves()) : [this];

    public IEnumerable<DockPart> Splits() => IsSplit() ? A!.Splits().Concat(B!.Splits()).Prepend(this) : [];
}
