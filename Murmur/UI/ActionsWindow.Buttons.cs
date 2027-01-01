using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class ActionsWindow
{
    private readonly FileDialogManager files = new();

    private void Branch(List<BarButton> of, int depth)
    {
        foreach (var b in of.ToList())
        {
            var corner = ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(14 * depth), 0);
            if (b.Items.Count > 0)
                Folds(b.Id, () => b.Closed = !b.Closed);
            if (
                Entry(b.Id, plugin.Buttons.Title(b), About(b), b == button, UI.Draw.Px(14 * depth), (at, size) => Look(b, at, size), b.Line)
                && moving is null
            )
                (button, sure, said) = (b, false, "");
            Drag(b, of, corner);
            if (b.Items.Count > 0)
                FoldMark(b.Id, b.Closed, corner);
            if (!b.Closed)
                Branch(b.Items, depth + 1);
        }
    }

    private void Look(BarButton b, Vector2 middle, float size) =>
        plugin.Buttons.Face(
            b.Colour != 0 || b.Face.Length > 0 || b.Letters.Length > 0
                ? b
                : new BarButton
                {
                    Icon = b.Icon,
                    Folder = b.Folder,
                    Line = b.Line,
                    Tool = b.Tool,
                    Colour = plugin.Theme.Ink,
                },
            middle,
            size
        );

    private string About(BarButton b)
    {
        if (b.Tool.Length > 0)
            return "Murmur's own";
        if (b.Folder && (b.Items.Count > 0 || BarButtons.OnlyOpens(b)))
            return b.Items.Count switch
            {
                0 => "Empty folder",
                1 => "1 button",
                var n => $"{n} buttons",
            };
        if (plugin.Commands.Find(b.Line) is { } c && (c.About.Trim().Length > 0 || plugin.Buttons.Title(b) == b.Line))
            return Does(c);
        return b.Line.Length == 0 ? "Pick what it does"
            : plugin.Buttons.Title(b) != b.Line ? b.Line
            : b.Line.StartsWith('/') ? "Command"
            : "Text";
    }

    private void Edit(BarButton b)
    {
        Head(
            (at, size) => Look(b, at, size),
            b.Tool.Length > 0 ? null : () => Looks(b),
            () =>
            {
                if (b.Tool.Length > 0)
                    UI.Draw.Words(plugin.Buttons.Title(b));
                else
                    ImGui.InputTextWithHint("##name", plugin.Buttons.Title(b), ref b.Name, 24);
                Saved();
            },
            false,
            About(b),
            false
        );

        using (var middle = ImRaii.Child("page", new Vector2(0, -UI.Draw.Px(36)), false, ImGuiWindowFlags.NoBackground))
            if (middle)
            {
                if (b.Tool.Length == 0)
                {
                    Does(b);
                    Holds(b);
                }

                Where(b);
                if (b.Tool.Length == 0)
                    Whose(b);
            }

        ImGui.SetCursorPosY(ImGui.GetWindowHeight() - UI.Draw.Px(28));
        Strip(b);
        if (!Delete(b.Items.Count > 0 ? "Delete with what's in it?" : "Really delete?"))
            return;
        BarButtons.Remove(Bar, b);
        button = Bar.FirstOrDefault();
        plugin.SaveQuietly();
    }

    private void Title(string text)
    {
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(6));
        UI.Draw.Words(text, plugin.Theme.Dim);
        used = 0;
    }

    private void Does(BarButton b)
    {
        Title("On click");
        var (t, at) = (plugin.Theme, ImGui.GetCursorScreenPos());
        var size = new Vector2(ImGui.GetContentRegionAvail().X, UI.Draw.Px(34));
        UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, 0.6f), UI.Draw.Px(9));
        Face(b.Line, at + new Vector2(UI.Draw.Px(18), size.Y / 2), UI.Draw.Px(18));
        ImGui.SetCursorScreenPos(at + new Vector2(UI.Draw.Px(32), (size.Y - ImGui.GetFrameHeight()) / 2));
        ImGui.SetNextItemWidth(size.X - UI.Draw.Px(62));
        using (ImRaii.PushColor(ImGuiCol.FrameBg, 0).Push(ImGuiCol.FrameBgHovered, 0).Push(ImGuiCol.FrameBgActive, 0))
        {
            if (lineTo >= 0)
                ImGui.SetKeyboardFocusHere();
            ImGui.InputTextWithHint(
                $"##line{b.Id}{round}",
                b.Folder ? "Opens what's in it, or a message or /command" : "A message or a /command",
                ref b.Line,
                400,
                ImGuiInputTextFlags.CallbackAlways | Offering,
                lineCallback
            );
        }

        Saved();
        if (Offer("button" + b.Id, b.Line, lineAt, ImGui.IsItemActive(), at, size) is { } picked)
        {
            // Another box, or the one still open would put back what it had.
            round++;
            (b.Line, lineTo) = picked;
            plugin.SaveQuietly();
        }

        Warn(b.Line, at + new Vector2(size.X - UI.Draw.Px(16), size.Y / 2));
        ImGui.SetCursorScreenPos(at + new Vector2(0, size.Y + ImGui.GetStyle().ItemSpacing.Y));

        Drop("Action", FontAwesomeIcon.Bolt, 0, () =>
        {
            foreach (var c in plugin.Commands.Actions.ToList())
                if (ImGui.Selectable($"{c.Title}###do{c.Name}", false, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(160), 0)))
                    Set("/" + c.Name);
            if (ImGui.Selectable("New action…"))
                New();
        });
        Drop("Command", FontAwesomeIcon.Terminal, 300, () => Search(false, Set));
        Drop("Emote", FontAwesomeIcon.Smile, 300, () => Search(true, Set));
        Drop("Ability", FontAwesomeIcon.Fire, 340, () =>
            PickAbility(s =>
            {
                Set(s);
                ImGui.CloseCurrentPopup();
            })
        );
        Drop("Murmur", FontAwesomeIcon.CommentDots, 0, () =>
        {
            foreach (var (line, name, icon) in plugin.Buttons.Ours.ToList())
                if (plugin.Buttons.Line(name, line, icon))
                    Set(line);
        });

        void Set(string line)
        {
            b.Line = line.Trim();
            plugin.SaveQuietly();
        }
    }

    private void Holds(BarButton folder)
    {
        Title(BarButtons.OnlyOpens(folder) ? "What's in it" : "Behind an arrow");
        if (folder.Items.Count > 0)
            Held(folder);

        // Murmur's own buttons can move into a folder too.
        Drop("Murmur's own", FontAwesomeIcon.CommentDots, 0, () =>
        {
            foreach (var (id, name, _) in ToolRow.Buttons)
            {
                var had = BarButtons.HasTool(Bar, id);
                var here = had is not null && folder.Items.Contains(had);
                if (!ImGui.Checkbox(name, ref here))
                    continue;
                if (had is not null)
                    BarButtons.Remove(Bar, had);
                if (here)
                {
                    folder.Folder = true;
                    BarButtons.Add(Bar, new BarButton { Tool = id }, folder);
                }

                plugin.SaveQuietly();
            }
        });
        Flow(PillWidth("Add a button", true));
        if (Pill("Add a button", FontAwesomeIcon.Plus, small: true))
        {
            AddInside(folder);
            return;
        }

        ArgumentPill(folder);
        if (folder.Line.Trim().Length == 0)
            return;
        Flow(PillWidth("Make it a folder", true));
        if (Pill("Make it a folder", FontAwesomeIcon.Folder, small: true))
            MakeFolder(folder);
    }

    // Dragged into another order, or taken out.
    private void Held(BarButton folder)
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, UI.Draw.Px(4)));
        var (t, height, top) = (plugin.Theme, UI.Draw.Px(30), ImGui.GetCursorScreenPos().Y);
        for (var i = 0; i < folder.Items.Count; i++)
        {
            var b = folder.Items[i];
            using var id = ImRaii.PushId(b.Id);
            var at = ImGui.GetCursorScreenPos();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, height);
            ImGui.InvisibleButton("held", size);
            var hover = ImGui.IsItemHovered();
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                (carried, holder) = (i, folder);
            else if (ImGui.IsItemDeactivated() && hover && holder is null)
                Open(b);
            UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, hover ? 0.95f : 0.6f), UI.Draw.Px(9));
            var grip = at + new Vector2(UI.Draw.Px(11), height / 2);
            UI.Draw.Icon(FontAwesomeIcon.GripVertical, grip, Theme.Alpha(t.Dim, hover ? 0.9f : 0.35f), UI.Draw.Px(10));
            Look(b, at + new Vector2(UI.Draw.Px(31), height / 2), UI.Draw.Px(17));
            UI.Draw.Text(
                UI.Draw.Round(new Vector2(at.X + UI.Draw.Px(46), UI.Draw.Top(at.Y + (height / 2)))),
                t.Ink,
                UI.Draw.Fit(plugin.Buttons.Title(b), size.X - UI.Draw.Px(56))
            );
        }

        if (holder != folder)
            return;
        var to = (int)MathF.Floor((ImGui.GetMousePos().Y - top) / (height + UI.Draw.Px(4)));
        if (carried < folder.Items.Count)
            while (carried != Math.Clamp(to, 0, folder.Items.Count - 1))
            {
                var by = Math.Sign(Math.Clamp(to, 0, folder.Items.Count - 1) - carried);
                BarButtons.Shift(Bar, folder.Items[carried], by);
                carried += by;
            }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;
        (carried, holder) = (-1, null);
        plugin.SaveQuietly();
    }

    private BarButton? holder;

    private void Where(BarButton b)
    {
        var folders = BarButtons.All(Bar).Where(f => f.Folder && BarButtons.Fits(b, f)).ToList();
        if (folders.Count == 0)
            return;
        Title("Where it is");
        var now = BarButtons.FolderOf(Bar, b);
        Place("On the bar", FontAwesomeIcon.GripHorizontal, null);
        foreach (var f in folders)
        {
            using var id = ImRaii.PushId(f.Id);
            Place(plugin.Buttons.Title(f), OwnButtons.Icon(f), f);
        }

        void Place(string name, FontAwesomeIcon icon, BarButton? to)
        {
            Flow(PillWidth(name));
            if (!Pill(name, icon, now == to) || now == to)
                return;
            BarButtons.Put(Bar, b, to);
            if (b.Tool.Length > 0 && to is null)
                button = Bar.FirstOrDefault();
            plugin.SaveQuietly();
        }
    }

    // Those Murmur has seen, and those it was told about.
    private List<string> Mine()
    {
        var (c, (name, world)) = (plugin.Config, Alts.Split(plugin.Character));
        return
        [
            .. c
                .TellPopouts.Keys.Concat(c.ShellCharacters)
                .Select(k => Alts.Split(k).Name)
                .Concat(plugin.Alts.Others(name, world).Select(o => o.Name))
                .Concat(BarButtons.All(Bar).SelectMany(o => o.For))
                .Prepend(name)
                .Where(n => n.Length > 0)
                .Distinct(),
        ];
    }

    private void Whose(BarButton b)
    {
        var mine = Mine();
        if (mine.Count == 0)
            return;
        Title("Characters");
        Flow(PillWidth("All"));
        if (Pill("All", FontAwesomeIcon.Users, b.For.Count == 0) && b.For.Count > 0)
        {
            b.For.Clear();
            plugin.SaveQuietly();
        }

        foreach (var name in mine)
        {
            using var id = ImRaii.PushId(name);
            var (shown, has) = (Names.Person(name, ""), b.For.Contains(name));
            Flow(PillWidth(shown));
            if (!Pill(shown, FontAwesomeIcon.User, has))
                continue;
            if (!b.For.Remove(name))
                b.For.Add(name);
            plugin.SaveQuietly();
        }

        if (!BarButtons.All(Bar).Any(o => o.For.Count > 0))
            return;
        if (ImGui.Checkbox("Hide other characters", ref plugin.Config.HideOthersButtons))
            plugin.SaveQuietly();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("When off, they're in a folder of their own");
    }

    private void Looks(BarButton b)
    {
        Instead(b);
        ImGui.Separator();
        if (IconGrid.Draw(plugin.Theme, ref b.Icon, BarButtons.OnlyOpens(b) ? FontAwesomeIcon.Folder : FontAwesomeIcon.Bolt, "Its own"))
        {
            (b.Letters, b.Face) = ("", "");
            plugin.SaveQuietly();
        }

        // A picture keeps its colours.
        if (b.Letters.Length == 0 && plugin.Buttons.Picture(b) is not null)
            return;
        ImGui.Separator();
        if (Colours.Choose(plugin.Theme, b.Colour != 0 ? b.Colour : plugin.Theme.Dim, 8, out var now, out var done))
            b.Colour = now;
        if (b.Colour != 0 && ImGui.Selectable("No colour"))
            (b.Colour, done) = (0, true);
        if (done)
            plugin.SaveQuietly();
    }

    // Letters or a picture in place of an icon.
    private void Instead(BarButton b)
    {
        ImGui.SetNextItemWidth(UI.Draw.Px(64));
        var letters = b.Letters;
        if (ImGui.InputTextWithHint("##letters", "Letters", ref letters, 16))
        {
            b.Letters = new StringInfo(letters.Trim()) is { LengthInTextElements: > 2 } all
                ? all.SubstringByTextElements(0, 2)
                : letters.Trim();
            (b.Face, b.Icon) = ("", 0);
        }

        Saved();
        ImGui.SameLine();
        From("Emote", FontAwesomeIcon.Smile, true);
        ImGui.SameLine();
        From("Plugin", FontAwesomeIcon.Plug, false);
        ImGui.SameLine();
        if (Pill("Picture…", FontAwesomeIcon.Image, small: true))
            PickFile(b.Id);

        void From(string name, FontAwesomeIcon icon, bool emotes)
        {
            if (Pill(name, icon, small: true))
            {
                query = "";
                ImGui.OpenPopup("face" + name);
            }

            ImGui.SetNextWindowSize(new Vector2(UI.Draw.Px(300), UI.Draw.Px(260)));
            using var pad = Roomy();
            using var popup = ImRaii.Popup("face" + name);
            if (popup)
                Search(emotes, face => Wear(b, face), !emotes);
        }
    }

    private void Wear(BarButton b, string face)
    {
        (b.Face, b.Letters, b.Icon) = (face.Trim(), "", 0);
        plugin.SaveQuietly();
    }

    // Only where it is gets kept, not the picture.
    private void PickFile(string id) => files.OpenFileDialog("Pick a picture", "Pictures{.png,.jpg,.jpeg,.webp,.bmp}", (ok, file) =>
        {
            if (ok && BarButtons.All(Bar).FirstOrDefault(b => b.Id == id) is { } b)
                Wear(b, file);
        });

    // How the bar looks with it. One in a folder shows as that folder.
    private void Strip(BarButton b)
    {
        var (t, at, height) = (plugin.Theme, ImGui.GetCursorScreenPos(), UI.Draw.Px(28));
        var top = Bar.Find(o => o == b || BarButtons.All(o.Items).Contains(b));
        var step = UI.Draw.Px(24);
        var room = ImGui.GetWindowWidth() - PillWidth("Delete with what's in it?") - UI.Draw.Px(14);
        var own = Bar.Take(Math.Max(1, (int)((room - UI.Draw.Px(16)) / step) - 3)).ToList();
        if (top is not null && !own.Contains(top))
            own[^1] = top;
        var size = new Vector2(((own.Count + 3) * step) + UI.Draw.Px(16), height);
        UI.Draw.List.AddRectFilled(at, at + size, t.Side, height / 2);
        var x = at.X + UI.Draw.Px(8) + (step / 2);
        foreach (var o in own)
        {
            var middle = new Vector2(x, at.Y + (height / 2));
            if (o == top)
                UI.Draw.List.AddRectFilled(middle - new Vector2(step / 2), middle + new Vector2(step / 2), t.Line, UI.Draw.Px(7));
            plugin.Buttons.Face(o, middle, UI.Draw.Px(16));
            x += step;
        }

        foreach (var icon in new[] { FontAwesomeIcon.Dice, FontAwesomeIcon.Minus, FontAwesomeIcon.Search })
        {
            UI.Draw.Icon(icon, new Vector2(x, at.Y + (height / 2)), Theme.Alpha(t.Dim, 0.5f), UI.Draw.Px(12));
            x += step;
        }

        ImGui.Dummy(size);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("How it looks on the bar");
    }
}
