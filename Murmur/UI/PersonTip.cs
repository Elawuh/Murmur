using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed class PersonTip(Plugin plugin)
{
    private float tall;

    public void Show(string name, string world, string note = "", (float Edge, bool Left, float Y)? beside = null)
    {
        var stats = Stats(name, world);
        var tip = string.Join("\n", new[] { plugin.About(name, world), note, stats }.Where(s => s.Length > 0));
        var moodles = plugin.MoodlesOf(name, world);
        if (tip.Length + moodles.Count == 0)
            return;
        if (beside is { } b)
            Beside(b.Edge, b.Left, b.Y);
        UI.Draw.Tip(tip, () =>
        {
            Written(moodles);
            tall = ImGui.GetWindowHeight();
        });
    }

    private string Stats(string name, string world)
    {
        if (!plugin.Side.HasPairs || plugin.PairStats.Want(name, world) is not { } pair)
            return "";
        return string.Join(
            "\n",
            new[]
            {
                pair.Cost?.Details ?? "",
                Last("animation", pair.Animation),
                Last("VFX", pair.Vfx, "Modded VFX running"),
                Last("sound", pair.Sound),
            }.Where(l => l.Length > 0)
        );
    }

    private static string Last(string what, Heard? heard, string now = "") =>
        heard is not { } h ? ""
        : h.Playing ? (now.Length > 0 ? now : $"Playing a modded {what}")
        : $"Last modded {what} {h.Ago(DateTime.UtcNow)} ago";

    private void Beside(float edge, bool left, float y)
    {
        var view = Screens.Of(new Vector2(edge, y), Vector2.Zero);
        var (gap, wide) = (UI.Draw.Px(6), UI.Draw.Px(290));
        edge += left ? -gap : gap;
        if (left ? edge - wide < view.Pos.X : edge + wide > view.Pos.X + view.Size.X)
            return;
        ImGui.SetNextWindowPos(
            new Vector2(edge, Math.Max(view.Pos.Y, Math.Min(y, view.Pos.Y + view.Size.Y - tall - gap))),
            ImGuiCond.Always,
            new Vector2(left ? 1 : 0, 0)
        );
    }

    private void Written(IReadOnlyList<Moodle> all)
    {
        const int Most = 8;
        var t = plugin.Theme;
        var icon = new Vector2(UI.Draw.Px(20), UI.Draw.Px(26));
        var wide = UI.Draw.Px(240);
        foreach (var m in all.Take(Most))
        {
            ImGui.Dummy(new Vector2(1, UI.Draw.Px(6)));
            UI.Draw.GameIcon(m.Icon, ImGui.GetCursorScreenPos(), icon);
            ImGui.Dummy(icon);
            ImGui.SameLine(0, UI.Draw.Px(8));
            using var group = ImRaii.Group();
            using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + wide);
            Words(m.Title, t.Ink);
            Words(all.Count > 3 ? Moodle.Clean(m.Text, 140) : m.Text, t.Dim);
        }

        if (all.Count > Most)
        {
            ImGui.Dummy(new Vector2(1, UI.Draw.Px(6)));
            Words($"And {all.Count - Most} more", t.Dim);
        }
    }

    private static void Words(string text, uint colour)
    {
        if (text.Length == 0)
            return;
        using var c = ImRaii.PushColor(ImGuiCol.Text, colour);
        var safe = Names.Mask.Text(text, Mask.Kind.Talk);
        ImGui.TextUnformatted(
            safe.Any(Names.Mask.IsBar) ? string.Concat(safe.Select(c => Names.Mask.IsBar(c) ? "(hidden)" : c.ToString())) : safe
        );
    }
}
