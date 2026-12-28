using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Store;

namespace Murmur.UI;

public sealed partial class StreamView
{
    // For a picture, or to pin them.
    private void Choose(Line first, bool pin)
    {
        toPin = pin;
        chosen = [.. first.All];
        lastPick = first;
        cover = Names.Mask.On;
    }

    private void StopChoosing() => (chosen, lastPick) = (null, null);

    private void ChooseLine(Line l, Vector2 local, Vector2 size)
    {
        var on = chosen!.Contains(l.Message);
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        var hit = ImGui.InvisibleButton("pick", size);
        var t = plugin.Theme;
        if (on || ImGui.IsItemHovered())
            ImGui.GetWindowDrawList().AddRectFilled(at, at + size, Theme.Alpha(on ? t.Accent : t.Ink, on ? 0.32f : 0.1f), UI.Draw.Px(4));
        if (!hit)
            return;
        var lines = blocks.SelectMany(b => b.Lines).ToList();
        var (a, b2) = (lastPick is null ? -1 : lines.IndexOf(lastPick), lines.IndexOf(l));
        if (ImGui.GetIO().KeyShift && a >= 0)
            foreach (var x in lines.Skip(Math.Min(a, b2)).Take(Math.Abs(a - b2) + 1))
                chosen.UnionWith(x.All);
        else if (on)
            chosen.ExceptWith(l.All);
        else
            chosen.UnionWith(l.All);
        lastPick = l;
    }

    private void ChooseBar(Vector2 local, Vector2 size, IReadOnlyList<ChatMessage> messages, bool mixed)
    {
        var t = plugin.Theme;
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(
                at + new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)),
                at + size - new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)),
                t.Raise,
                UI.Draw.Px(7)
            );
        var side = UI.Draw.Px(22);
        var y = local.Y + ((size.Y - side) / 2);
        var x = local.X + size.X - UI.Draw.Px(10) - side;
        ImGui.SetCursorPos(new Vector2(x, y));
        if (UI.Draw.IconButton("stop", FontAwesomeIcon.Times, "Never mind", side, UI.Draw.Px(12), t.Dim, t.Bg))
        {
            StopChoosing();
            return;
        }

        var label = toPin ? "Pin" : "Copy";
        var word = UI.Draw.Size(label);
        x -= word.X + UI.Draw.Px(18);
        ImGui.SetCursorPos(new Vector2(x, y));
        var from = ImGui.GetCursorScreenPos();
        var box = new Vector2(word.X + UI.Draw.Px(14), side);
        var done = ImGui.InvisibleButton("done", box) && Chosen > 0;
        var c = Chosen == 0 ? t.Dim : t.Accent;
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(from, from + box, ImGui.IsItemHovered() && Chosen > 0 ? Theme.Mix(c, t.On, 0.12f) : c, UI.Draw.Px(6));
        UI.Draw.Centred(from, box, t.On, label);

        if (!toPin)
        {
            x -= side + UI.Draw.Px(4);
            ImGui.SetCursorPos(new Vector2(x, y));
            if (
                UI.Draw.IconButton(
                    "cover",
                    FontAwesomeIcon.UserSecret,
                    cover ? "Names are covered in the picture" : "Names show in the picture",
                    side,
                    UI.Draw.Px(12),
                    cover ? t.Accent : t.Dim,
                    t.Bg
                )
            )
                cover = !cover;
        }

        var text = Chosen <= 1 ? "Click messages to add them" : $"{Chosen} messages";
        UI.Draw.Text(
            at + new Vector2(UI.Draw.Px(14), (size.Y - ImGui.GetTextLineHeight()) / 2),
            t.Ink,
            UI.Draw.Fit(text, x - local.X - UI.Draw.Px(20))
        );
        if (!done)
            return;
        var list = messages.Where(chosen!.Contains).ToList();
        StopChoosing();
        if (toPin)
        {
            plugin.Window.Pin(list);
            return;
        }

        plugin.Picture.Take(list, mixed, size.X, cover, line => (said, saidUntil) = (line, DateTime.UtcNow.AddSeconds(3)));
    }

    private void Say(Vector2 local, Vector2 size)
    {
        if (DateTime.UtcNow > saidUntil)
        {
            said = "";
            return;
        }
        var t = plugin.Theme;
        var word = UI.Draw.Size(said);
        var box = new Vector2(word.X + UI.Draw.Px(20), UI.Draw.Px(24));
        ImGui.SetCursorPos(local + new Vector2((size.X - box.X) / 2, size.Y - box.Y - UI.Draw.Px(6) - overButton));
        using var child = Dalamud.Interface.Utility.Raii.ImRaii.Child(
            "said" + id,
            box,
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoScrollbar
        );
        if (!child)
            return;
        var at = ImGui.GetWindowPos();
        ImGui.GetWindowDrawList().AddRectFilled(at, at + box, t.Raise, box.Y / 2);
        UI.Draw.Centred(at, box, t.Ink, said);
    }

    // Nothing when all of them were hidden or removed in the meantime.
    public unsafe (ImDrawListPtr List, Vector2 Size)? Paint(IReadOnlyList<ChatMessage> messages, bool mixed, float width)
    {
        blocks.Clear();
        fresh = false;
        key = default;
        lookup = true;
        foreach (var m in messages)
            AddSafely(m, mixed);
        if (blocks.Count == 0)
            return null;
        var pad = UI.Draw.Px(12);
        var gap = UI.Draw.Px(InRows ? 1 : 4);
        var inner = new Vector2(UI.Draw.Px(9), UI.Draw.Px(3));
        (measuredWidth, dirty) = (0, true);
        timeSpace = TimeSpace;
        Measure(width - (2 * pad) - timeSpace, inner);
        var wide = Math.Min(width - (2 * pad), blocks.Max(b => b.Size.X) + timeSpace + 2);
        var size = new Vector2(MathF.Ceiling(wide + (2 * pad)), MathF.Ceiling((2 * pad) - gap + blocks.Sum(b => b.Size.Y + gap)));

        var dl = ImGui.ImDrawList(ImGui.GetDrawListSharedData());
        dl._ResetForNewFrame();
        dl.PushTextureID(ImGui.GetWindowDrawList().Handle->CmdHeader.TextureId);
        dl.PushClipRect(Vector2.Zero, size);
        dl.AddRectFilled(Vector2.Zero, size, plugin.Theme.Bg | 0xFF000000);
        UI.Draw.Target = dl;
        try
        {
            var y = pad;
            foreach (var b in blocks)
            {
                DrawBlock(b, new Vector2(pad, y), wide, inner, true);
                y += b.Size.Y + gap;
            }
        }
        finally
        {
            UI.Draw.Target = null;
        }

        return (dl, size);
    }
}
