using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed partial class StreamView
{
    private const double GlowFor = 2.5;
    private const int MostAsks = 10;

    private ChatMessage? goal,
        glowing;
    private int asks,
        waits;
    private double glowAt;

    // Scrolls to a message, which may have to be read from the saved chat first.
    public void GoTo(ChatMessage m) => (goal, asks, waits) = (m, 0, 0);

    private static bool Same(ChatMessage a, ChatMessage b) =>
        ReferenceEquals(a, b) || (a.Time == b.Time && a.Name == b.Name && a.World == b.World && a.Text == b.Text);

    // Makes sure that the message is among the ones that are drawn.
    private void Seek(string conv, IReadOnlyList<ChatMessage> messages)
    {
        if (goal is not { } m)
            return;
        // Someone who is muted has no messages to scroll to.
        if (m.Conv != conv || waits > 5)
        {
            goal = null;
            return;
        }

        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (!Same(messages[i], m))
                continue;
            (goal, page) = (messages[i], Math.Max(page, ((messages.Count - i) / PageSize) + 1));
            waits++;
            return;
        }

        if (plugin.Older.Reading(conv))
            return;
        if (asks++ < MostAsks && plugin.Older.Can(conv) && (messages.Count == 0 || messages[0].Time >= m.Time))
        {
            plugin.Older.Ask(conv);
            return;
        }

        goal = null;
        Mention("That's too far back. It's still in the chat logs");
    }

    // Where to scroll to, once the block with the message has been placed.
    private void Reach(Block b, float y)
    {
        if (goal is null || !b.Lines.Exists(l => l.All.Contains(goal)))
            return;
        pull = Math.Max(0, y - Math.Max(0, (seen - b.Size.Y) / 2));
        (glowing, glowAt, goal, toBottom, keepFromBottom) = (goal, ImGui.GetTime(), null, false, -1);
    }

    private void Glow(Block b, Vector2 at)
    {
        if (glowing is null || !b.Lines.Exists(l => l.All.Contains(glowing)))
            return;
        var left = 1 - ((ImGui.GetTime() - glowAt) / GlowFor);
        if (left <= 0)
        {
            glowing = null;
            return;
        }

        var room = new Vector2(UI.Draw.Px(b.Flat ? 4 : 2), UI.Draw.Px(b.Flat ? 1 : 2));
        ImGui
            .GetWindowDrawList()
            .AddRect(
                at - room,
                at + b.Size + room,
                Theme.Alpha(plugin.Theme.Accent, (float)Math.Min(1, left * 3)),
                UI.Draw.Px(9),
                ImDrawFlags.None,
                UI.Draw.Px(2)
            );
    }

    // On the Mentions tab the corner of a message leads to where it was said.
    private bool OverMention(Block b, Vector2 at, float width)
    {
        var mouse = ImGui.GetMousePos();
        return key.Conv == Convs.Mentions
            && chosen is null
            && mouse.Y >= at.Y
            && mouse.Y < at.Y + b.Size.Y
            && mouse.X >= at.X
            && mouse.X < at.X + width + UI.Draw.Px(3)
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
    }

    private bool GoButton(ChatMessage m, Vector2 middle)
    {
        var (hit, hover) = CornerButton("go", middle, "Show it in " + Names.Of(m.Conv));
        if (hit)
            Svc.Framework.RunOnTick(() => plugin.Window.GoTo(m));
        return hover;
    }
}
