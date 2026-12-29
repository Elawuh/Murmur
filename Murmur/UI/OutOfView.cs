using Murmur.Core;

namespace Murmur.UI;

// What waits in tabs that are scrolled out of view, for the arrow that points to them.
public struct OutOfView
{
    private int waiting;

    private bool unread,
        flash;

    private (string? First, string? Last) any,
        urgent;

    public void Add(Plugin plugin, string conv)
    {
        var n = plugin.Unseen(conv);
        unread |= n > 0;
        flash |= plugin.Flashes(conv);
        if (n > 0)
            any = (any.First ?? conv, conv);
        if (plugin.Waits(conv))
            urgent = (urgent.First ?? conv, conv);
        // The number of a busy channel would say little.
        if (Convs.IsTell(conv) || plugin.Waits(conv))
            waiting += n;
    }

    // The nearest one to go to, those that flash before others.
    public readonly string? Next(bool after) => after ? urgent.First ?? any.First : urgent.Last ?? any.Last;

    public readonly string Count => waiting > 0 ? Math.Min(99, waiting).ToString() : "";

    public readonly string Tip(bool after) => Next(after) is { } next ? "Go to " + Names.Of(next) : "Scroll";

    public readonly (uint Back, uint Ink) Colours(Theme t) =>
        flash ? (t.Lit(Theme.Pulse()), t.On)
        : unread ? (t.Accent, t.On)
        : (Theme.Alpha(t.Side, 0.92f), t.Ink);
}
