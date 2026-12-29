using Murmur.Core;

namespace Murmur.UI;

// What waits in tabs that are scrolled out of view, for the arrow that points to them.
public struct OutOfView
{
    private int waiting;

    private bool unread,
        flash;

    public void Add(Plugin plugin, string conv)
    {
        var n = plugin.Unseen(conv);
        unread |= n > 0;
        flash |= plugin.Flashes(conv);
        // The number of a busy channel would say little.
        if (Convs.IsTell(conv) || plugin.CanFlash(conv))
            waiting += n;
    }

    public readonly string Count => waiting > 0 ? Math.Min(99, waiting).ToString() : "";

    public readonly (uint Back, uint Ink) Colours(Theme t) =>
        flash ? (t.Lit(Theme.Pulse()), t.On)
        : unread ? (t.Accent, t.On)
        : (Theme.Alpha(t.Side, 0.92f), t.Ink);
}
