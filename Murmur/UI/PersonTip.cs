using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed class PersonTip(Plugin plugin)
{
    private const float Wide = 256;
    private float tall;
    public readonly MoodleList Moodles = new(plugin);

    public void Show(string name, string world, string note = "", (float Edge, bool Left, float Y)? beside = null, List<uint>? doing = null)
    {
        // It would lie on top of the game's menu.
        if (GameActions.GameMenuOpen())
            return;
        var who = plugin.About(name, world);
        if (doing is not null)
            who = who with { Doing = doing };
        var pair = plugin.Side.HasPairs ? plugin.PairStats.Want(name, world) : null;
        var moodles = plugin.MoodlesOf(name, world);
        if (!who.Known && note.Length + moodles.Count == 0 && pair is null)
            return;
        if (beside is { } b)
            Beside(b.Edge, b.Left, b.Y);
        UI.Draw.Tip("", () =>
        {
            Draw(name, world, who, pair, note);
            Moodles.Draw(name, world, moodles, UI.Draw.Px(Wide));
            // The window itself still has the height of whoever was shown before.
            var style = ImGui.GetStyle();
            tall = ImGui.GetCursorPosY() - style.ItemSpacing.Y + style.WindowPadding.Y;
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
}
