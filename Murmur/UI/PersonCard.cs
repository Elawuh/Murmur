using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;

namespace Murmur.UI;

// The top of someone's menu, and what shows when you point at their name.
public sealed class PersonCard(Plugin plugin)
{
    private float width;

    private Theme T => plugin.Theme;

    private static float Indent => UI.Draw.Px(20);

    public void Top(string name, string world, Acquaintance who, float wide)
    {
        var shown = Names.Mask.Name(name);
        var from = world.Length == 0 || Names.Mask.On ? "" : world;
        var (size, small) = (UI.Draw.Size(shown), UI.Draw.Size(from, true));
        var gap = from.Length > 0 ? UI.Draw.Px(12) : 0;
        width = Math.Max(wide, size.X + gap + small.X);
        var at = Line(size.Y);
        NameArt.Text(at, T.NamePaint(name, T.Accent), shown);
        UI.Draw.Text(at + new Vector2(width - small.X, (size.Y - small.Y) / 2), T.Dim, from, true);
        Tags(who);
    }

    public void Past(Acquaintance who)
    {
        if (who.Nickname.Length > 0)
            UI.Draw.Wrapped("Nickname: " + who.Nickname, T.Dim, width);
        foreach (var other in who.Also)
            UI.Draw.Wrapped("Also " + other, T.Dim, width);
        if (who.Before.Length > 0)
            UI.Draw.Wrapped("Before: " + who.Before, T.Dim, width);
    }

    // In a menu the syncshells only show when you point at the line.
    public void Syncs(Acquaintance who, bool names)
    {
        if (who.PairedIn.Length > 0)
            Sync(who.PairedIn, who.PairedIn, "");
        foreach (var s in who.Syncs)
        {
            Sync(s.Plugin, s.Plugin, s.Paused ? "Paused" : s.KindText);
            var details = new List<(string Text, uint Colour)>();
            if (!Names.Mask.On)
                details.Add((string.Join(" · ", new[] { s.NoteOn(who.Name), s.Id }.Where(x => x.Length > 0)), T.Ink));
            if (s.Paused && plugin.PreferredSync.Has(s))
                details.Add(($"You prefer {plugin.Config.PreferSync}", T.Dim));
            if (s.OffText.Length > 0)
                details.Add((s.OffText, T.Accent));
            if (!Names.Mask.On && s.ShellText.Length > 0)
                details.Add((s.ShellText, T.Dim));
            if (names)
                Details(details, width - Indent, Indent);
            else if (details.Count > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip("", () => Details(details, UI.Draw.Px(220), 0));
        }
    }

    public void Cost(ModCost cost)
    {
        if (cost.Memory + cost.Triangles + cost.OnDisk == 0)
        {
            UI.Draw.Words("No mods loaded", T.Dim);
            return;
        }

        (string Value, string Label)[] all =
        [
            (ModCost.Size(cost.Memory), "GPU memory"),
            (ModCost.Count(cost.Triangles), "triangles"),
            cost.Files == 0 ? (ModCost.Size(cost.OnDisk), "on disk") : (ModCost.Count(cost.Files), cost.Files == 1 ? "file" : "files"),
        ];
        var (value, label) = (ImGui.GetTextLineHeight(), UI.Draw.Size("0", true).Y);
        var at = Line(value + label);
        foreach (var (text, what) in all)
        {
            UI.Draw.Text(at, T.Ink, text);
            UI.Draw.Text(at + new Vector2(0, value), T.Dim, what, true);
            at.X += width / all.Length;
        }
    }

    public void Activity(PairParts part, Heard? heard)
    {
        if (heard is not { } h)
            return;
        var height = ImGui.GetTextLineHeight();
        var at = Line(height);
        var colour = h.Playing ? T.Good : T.Dim;
        SyncLook.Part(part, false, at + new Vector2(UI.Draw.Px(7), height / 2), UI.Draw.Px(11), colour);
        var what = SyncPair.NameOf(part);
        UI.Draw.Text(
            at + new Vector2(Indent, 0),
            h.Playing ? T.Ink : T.Dim,
            $"Modded {(part == PairParts.Vfx ? what : what.TrimEnd('s'))}"
        );
        Right(at, height, h.Playing ? "playing" : h.Ago(DateTime.UtcNow) + " ago", colour);
    }

    public void Divide()
    {
        var at = Line(UI.Draw.Px(9)) + new Vector2(0, UI.Draw.Px(4));
        ImGui.GetWindowDrawList().AddLine(at, at + new Vector2(width, 0), T.Line, Math.Max(1, UI.Draw.Px(1)));
    }

    private Vector2 Line(float height)
    {
        var at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, height));
        return at;
    }

    private void Right(Vector2 at, float height, string text, uint colour)
    {
        var size = UI.Draw.Size(text, true);
        UI.Draw.Text(new Vector2(at.X + width - size.X, UI.Draw.Top(at.Y + (height / 2), true)), colour, text, true);
    }

    private void Sync(string by, string name, string kind)
    {
        var height = ImGui.GetTextLineHeight();
        var at = Line(height);
        SyncLook.Draw(by, at + new Vector2(UI.Draw.Px(7), height / 2), UI.Draw.Px(11), T.Lightless, T.Link);
        UI.Draw.Text(at + new Vector2(Indent, 0), T.Ink, name);
        Right(at, height, kind, T.Dim);
    }

    private static void Details(List<(string Text, uint Colour)> all, float width, float indent)
    {
        foreach (var (text, colour) in all)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + indent);
            UI.Draw.Wrapped(text, colour, width, true);
        }
    }

    private void Tags(Acquaintance who)
    {
        var all = new List<(FontAwesomeIcon Icon, uint Colour, string Text)>();
        if (who.Friend)
            all.Add((FontAwesomeIcon.UserFriends, T.Colour(Convs.Party), "Friend"));
        // The game writes tags like this too.
        if (who.Company || who.Tag.Length > 0)
            all.Add(
                (FontAwesomeIcon.Flag, who.Company ? T.Colour(Convs.Company) : T.Dim, who.Tag.Length > 0 ? $"«{who.Tag}»" : "Free Company")
            );
        if (who.Finder)
            all.Add((SyncLook.Finder, T.Lightless, "Lightfinder"));
        if (who.Away && Names.Mask.On)
            all.Add((FontAwesomeIcon.Globe, T.Dim, "Another world"));
        var pills = all.Select(p => (p.Text, Art: (Action<Vector2>)(at => UI.Draw.Icon(p.Icon, at, p.Colour, UI.Draw.Px(10)))))
            .Concat(
                who.Doing.Select(s =>
                    (StatusLook.Called(s), (Action<Vector2>)(at => StatusLook.Draw(plugin.EmojiArt, s, at, UI.Draw.Px(14), 1)))
                )
            )
            .ToList();
        if (pills.Count == 0)
            return;
        var (tall, pad, above) = (UI.Draw.Px(20), UI.Draw.Px(7), UI.Draw.Px(3));
        var at = Line(tall + above) + new Vector2(0, above);
        var left = at.X;
        foreach (var (text, art) in pills)
        {
            var wide = UI.Draw.Size(text, true).X + (pad * 2) + UI.Draw.Px(17);
            if (at.X > left && at.X + wide > left + width)
                at = Line(tall);
            var end = at + new Vector2(wide, tall);
            ImGui.GetWindowDrawList().AddRectFilled(at, end, T.Raise, tall / 2);
            art(at + new Vector2(pad + UI.Draw.Px(6), tall / 2));
            UI.Draw.Text(new Vector2(at.X + pad + UI.Draw.Px(17), UI.Draw.Top(at.Y + (tall / 2), true)), T.Ink, text, true);
            at.X = end.X + UI.Draw.Px(5);
        }
    }
}
