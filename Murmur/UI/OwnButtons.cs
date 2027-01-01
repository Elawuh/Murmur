using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

// The player's own buttons: how they look and what they do, on the bar and in its folders.
public sealed partial class OwnButtons(Plugin plugin)
{
    // Murmur's own commands, by what they do.
    private static readonly (string Line, string Name, FontAwesomeIcon Icon)[] ours =
    [
        ("/murmur config", "Settings", FontAwesomeIcon.SlidersH),
        ("/murmur actions", "Actions", FontAwesomeIcon.Bolt),
        ("/murmur logs", "Chat logs", FontAwesomeIcon.Book),
        ("/murmur note", "Write a note", FontAwesomeIcon.StickyNote),
        ("/murmur roll", "Death roll", FontAwesomeIcon.Dice),
        ("/murmur names", "Hide names", FontAwesomeIcon.UserSecret),
        ("/murmur through", "Click through", FontAwesomeIcon.MousePointer),
        ("/murmur reset", "Windows back in place", FontAwesomeIcon.WindowRestore),
    ];
    private const string Layout = "/murmur layout ";

    private readonly LineFaces faces = new(plugin);

    public IEnumerable<(string Line, string Name, FontAwesomeIcon Icon)> Ours =>
        ours.Concat(plugin.Config.Layouts.Select(l => (Layout + l.Name, l.Name, FontAwesomeIcon.Columns)));

    private static (string Line, string Name, FontAwesomeIcon Icon) OurOwn(string line) =>
        line.StartsWith(Layout, StringComparison.Ordinal)
            ? (line, line[Layout.Length..], FontAwesomeIcon.Columns)
            : ours.FirstOrDefault(o => o.Line == line, (Line: "", Name: "", Icon: FontAwesomeIcon.None));

    public string Title(BarButton b)
    {
        if (b.Name.Length > 0)
            return b.Name;
        if (b.Tool.Length > 0)
            return ToolRow.Buttons.FirstOrDefault(t => t.Id == b.Tool).Name ?? b.Tool;
        if (BarButtons.OnlyOpens(b))
            return "Folder";
        if (OurOwn(b.Line).Name is { Length: > 0 } our)
            return our;
        if (b.Line.StartsWith('/') && plugin.Commands.Find(b.Line) is { } c && c.Label.Trim().Length > 0)
            return c.Label;
        return faces.Of(b.Line).Name is { Length: > 0 } name ? name
            : b.Line.Length > 0 ? b.Line
            : "Nothing yet";
    }

    public IReadOnlyList<BarButton> Showing(List<BarButton> items) =>
        BarButtons.Showing(items, Alts.Split(plugin.Character).Name, plugin.Config.HideOthersButtons);

    public static FontAwesomeIcon Icon(BarButton b) =>
        b.Icon != 0 ? (FontAwesomeIcon)b.Icon
        : b.Id == BarButtons.Others ? FontAwesomeIcon.UserFriends
        : BarButtons.OnlyOpens(b) ? FontAwesomeIcon.Folder
        : b.Tool.Length > 0 ? ToolRow.Buttons.FirstOrDefault(t => t.Id == b.Tool, (Id: "", Name: "", Icon: FontAwesomeIcon.Bolt)).Icon
        : OurOwn(b.Line).Icon is not FontAwesomeIcon.None and var our ? our
        : b.Line.Length > 0 && !b.Line.StartsWith('/') ? FontAwesomeIcon.Comment
        : FontAwesomeIcon.Bolt;

    // A picture, where it has one and no other icon was picked.
    public System.Action<Vector2, float, float>? Picture(BarButton b)
    {
        if (b.Letters.Length > 0)
            return (at, size, alpha) =>
            {
                var colour = Theme.Alpha(b.Colour != 0 ? b.Colour : plugin.Theme.Ink, alpha);
                UI.Draw.Centred(at, new Vector2(size), colour, b.Letters, b.Letters.Length > 1 && size < UI.Draw.Px(24));
            };
        if (b.Face.Length > 0)
            return Of(b.Face);
        if (b.Icon != 0 || BarButtons.OnlyOpens(b) || b.Tool.Length > 0 || OurOwn(b.Line).Name.Length > 0)
            return null;
        return Of(b.Line);
    }

    private System.Action<Vector2, float, float>? Of(string line)
    {
        if (Path.IsPathRooted(line) && !line.StartsWith('/'))
            return (at, size, alpha) => Pictured(line, at, size, alpha);
        var face = faces.Of(line);
        if (face.Icon > 0)
            return (at, size, alpha) => UI.Draw.GameIcon(face.Icon, at, new Vector2(size), alpha);
        if (face.From is { } from)
            return (at, size, alpha) => PluginFace.Draw(plugin, from, at, size, alpha);
        return null;
    }

    // The middle of it, as a square.
    private static void Pictured(string file, Vector2 at, float size, float alpha)
    {
        if (Svc.Textures.GetFromFile(file).GetWrapOrDefault() is not { } tex)
            return;
        var cut = new Vector2(Math.Max(0, 1 - ((float)tex.Height / tex.Width)), Math.Max(0, 1 - ((float)tex.Width / tex.Height))) / 2;
        UI.Draw.List.AddImageRounded(
            tex.Handle,
            at,
            at + new Vector2(size),
            cut,
            Vector2.One - cut,
            Theme.Alpha(0xFFFFFFFF, alpha),
            size * 0.25f
        );
    }

    public void Press(BarButton b, ChatInput input) => Press(b.Line.Trim(), input);

    private void Press(string line, ChatInput input)
    {
        var problem =
            line.Length == 0 ? "That button does nothing yet."
            : plugin.Commands.Find(line, out var after) is { } c ? plugin.Commands.Run(c, input.Target, after)
            : plugin.Outbox.Send(line, input.Target);
        if (problem is not null)
            input.Fail(problem);
    }

    public Tool Tool(BarButton b, ChatInput input, Action<BarButton> open)
    {
        var (title, opens, gone) = (Title(b), BarButtons.OnlyOpens(b), plugin.Commands.Missing(b.Line));
        var tip =
            gone ? $"{title}\n{CustomCommands.Gone(b.Line)}"
            : opens || title == b.Line || b.Line.Length == 0 ? title
            : $"{title}\n{b.Line}";
        var colour = b.Colour != 0 ? b.Colour : plugin.Theme.Dim;
        return new(b.Id, Icon(b), tip, () =>
        {
            if (opens)
                open(b);
            else
                Press(b, input);
        })
        {
            Colour = gone ? Theme.Alpha(colour, 0.4f) : colour,
            Picture = Picture(b),
            More = HasMore(b) ? () => open(b) : null,
        };
    }

    // What a folder holds. Murmur's own are left out where the window has no use for them.
    public void List(BarButton folder, IReadOnlyList<Tool> tools, ChatInput input)
    {
        var any = false;
        foreach (var b in Showing(folder.Items).ToList())
        {
            using var id = ImRaii.PushId(b.Id);
            if (BarButtons.OnlyOpens(b))
            {
                any = true;
                var at = ImGui.GetCursorScreenPos();
                Limit();
                using (var menu = ImRaii.Menu(Pad + Title(b)))
                    if (menu)
                        Inside(b, tools, input);
                Mark(b, at);
                continue;
            }

            if (HasMore(b))
            {
                any = true;
                WithMore(b, tools, input);
            }
            else if (b.Tool.Length == 0)
            {
                any = true;
                var at = ImGui.GetCursorScreenPos();
                if (ImGui.MenuItem(Pad + Title(b)))
                    Press(b, input);
                if (ImGui.IsItemHovered() && Title(b) != b.Line)
                    UI.Draw.Tip(b.Line);
                Edits(b);
                Mark(b, at);
            }
            else if (tools.FirstOrDefault(t => t.Id == b.Tool) is { } tool)
            {
                any = true;
                var at = ImGui.GetCursorScreenPos();
                if (ImGui.MenuItem(Pad + Title(b)))
                    tool.Do();
                Edits(b);
                UI.Draw.Icon(tool.Icon, Middle(at), tool.Colour ?? plugin.Theme.Dim, UI.Draw.Px(tool.Px));
            }
        }

        if (!any)
            ImGui.TextDisabled(folder.Items.Count > 0 ? "Nothing for this character" : "Nothing in here yet");
    }

    private void Edits(BarButton b)
    {
        // On letting go: before that, the chat underneath would still get the rest of the click.
        if (!ImGui.IsItemHovered() || !ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            return;
        plugin.ActionEditor.Open(b);
        ImGui.CloseCurrentPopup();
    }

    private void Mark(BarButton b, Vector2 at) => Face(b, Middle(at), UI.Draw.Px(16));

    public void Face(BarButton b, Vector2 middle, float size)
    {
        if (Picture(b) is { } picture)
            picture(UI.Draw.Round(middle - new Vector2(size / 2)), size, 1);
        else
            UI.Draw.Icon(Icon(b), middle, b.Colour != 0 ? b.Colour : plugin.Theme.Dim, size * 0.75f);
    }

    public bool Line(string name, string id, FontAwesomeIcon icon)
    {
        var at = ImGui.GetCursorScreenPos();
        var hit = ImGui.Selectable($"{Pad}{name}##{id}", false, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(190), 0));
        UI.Draw.Icon(icon, Middle(at), plugin.Theme.Dim, UI.Draw.Px(12));
        return hit;
    }

    private static Vector2 Middle(Vector2 at) => at + new Vector2(UI.Draw.Px(9), UI.Draw.Halfway("H"));

    // Spaces, as wide as an icon.
    private static string Pad => new(' ', (int)MathF.Ceiling(UI.Draw.Px(24) / Math.Max(1, ImGui.CalcTextSize(" ").X)));
}
