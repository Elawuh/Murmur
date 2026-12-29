using Murmur.Core;

namespace Murmur.UI;

// What waits in tabs that are scrolled out of view, for the arrow that points to them.
public struct OutOfView
{
    public int Tells { get; private set; }

    private bool unread,
        flash;

    public void Add(Plugin plugin, string conv)
    {
        var n = plugin.Unseen(conv);
        unread |= n > 0;
        flash |= plugin.Flashes(conv);
        if (Convs.IsTell(conv))
            Tells += n;
    }

    public readonly string Count => Tells > 0 ? Math.Min(99, Tells).ToString() : "";

    public readonly (uint Back, uint Ink) Colours(Theme t) =>
        flash ? (t.Lit(Theme.Pulse()), t.On)
        : unread ? (t.Accent, t.On)
        : (Theme.Alpha(t.Side, 0.92f), t.Ink);
}
