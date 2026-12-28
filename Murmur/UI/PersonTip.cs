using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed class PersonTip(Plugin plugin)
{
    private const float Wide = 256;
    private float tall;

    public void Show(string name, string world, string note = "", (float Edge, bool Left, float Y)? beside = null)
    {
        var who = plugin.About(name, world);
        var pair = plugin.Side.HasPairs ? plugin.PairStats.Want(name, world) : null;
        var moodles = plugin.MoodlesOf(name, world);
        if (!who.Known && note.Length + moodles.Count == 0 && pair is null)
            return;
        if (beside is { } b)
            Beside(b.Edge, b.Left, b.Y);
        UI.Draw.Tip("", () =>
        {
            Draw(name, world, who, pair, note);
            Written(moodles);
            tall = ImGui.GetWindowHeight();
        });
    }

    private void Draw(string name, string world, Acquaintance who, PairStats.Pair? pair, string note)
    {
        var card = plugin.PersonCard;
        card.Top(name, world, who, UI.Draw.Px(Wide));
        card.Past(who);
        if (note.Length > 0)
            UI.Draw.Wrapped(note, plugin.Theme.Dim, UI.Draw.Px(Wide));
        if (who.PairedIn.Length + who.Syncs.Count > 0)
        {
            card.Divide();
            card.Syncs(who, true);
        }

        if (pair?.Cost is { } cost)
        {
            card.Divide();
            card.Cost(cost);
        }

        if (pair is null || (pair.Animation ?? pair.Vfx ?? pair.Sound) is null)
            return;
        card.Divide();
        card.Activity(PairParts.Animations, pair.Animation);
        card.Activity(PairParts.Vfx, pair.Vfx);
        card.Activity(PairParts.Sounds, pair.Sound);
    }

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
        var wide = UI.Draw.Px(Wide - 28);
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
