using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

// The Actions tab of the settings.
public sealed partial class ActionsWindow
{
    private enum Page
    {
        Actions,
        Macros,
        Buttons,
    }

    private readonly Plugin plugin;
    private readonly ImGui.ImGuiInputTextCallbackDelegate lineCallback,
        callback,
        next;
    private Page page;
    private CustomCommand? open;
    private BarButton? button;
    private int caret,
        goTo = -1;

    // The lines as one text, for whoever would rather write.
    private bool AsText => plugin.Config.ActionsAsText;

    private bool sure,
        nameIt,
        goDown,
        typeOn;
    private string said = "",
        was = "";

    private List<CustomCommand> All => plugin.Config.Commands;
    private List<BarButton> Bar => plugin.Config.Bar;
    private IEnumerable<CustomCommand> Listed => All.Where(c => c.Macro == (page == Page.Macros));

    public ActionsWindow(Plugin plugin)
    {
        this.plugin = plugin;
        // Kept in a field: ImGui calls it from native code, so it must never be collected.
        callback = Caret;
        lineCallback = LineCaret;
        // Tab in the name goes on to the lines, which it wouldn't find by itself.
        next = (ref ImGuiInputTextCallbackData _) =>
        {
            goDown = true;
            return 0;
        };
    }

    public (Vector2 At, Vector2 Size) Room { get; private set; }

    public void Open(CustomCommand? c = null)
    {
        page = c?.Macro == true ? Page.Macros : Page.Actions;
        Pick(c ?? Listed.FirstOrDefault());
        if (c is not null && Of(c) is { } f)
            f.Closed = false;
        Show();
    }

    public void Open(BarButton b)
    {
        (page, button, sure, said) = (Page.Buttons, b, false, "");
        for (var f = BarButtons.FolderOf(Bar, b); f is not null; f = BarButtons.FolderOf(Bar, f))
            f.Closed = false;
        Show();
    }

    public void OpenButtons()
    {
        if (Bar.Count > 0)
            Open(Bar[0]);
        else
            NewButton();
    }

    public bool IsOpen
    {
        get => plugin.Settings is { IsOpen: true, OnActions: true };
        set
        {
            if (value)
                Show();
            else if (IsOpen)
                plugin.Settings.IsOpen = false;
        }
    }

    private void Show() => plugin.Settings.OpenActions();

    public void New(bool macro = false, ActionFolder? into = null)
    {
        var c = All.Find(c => c.Macro == macro && c.Name.Length == 0 && c.Text.Length == 0);
        if (c is null)
            All.Add(c = new CustomCommand { Macro = macro });
        c.Folder = into?.Id ?? "";
        Open(c);
        nameIt = true;
    }

    public void NewButton(string line = "")
    {
        Open(BarButtons.All(Bar).FirstOrDefault(Empty) ?? BarButtons.Add(Bar, new BarButton()));
        button!.Line = line;
    }

    private static bool Empty(BarButton b) => b is { Folder: false, Tool: "", Line: "", Name: "" };

    private void Pick(CustomCommand? c) =>
        (insist, open, folder, caret, sure, said, was) = (
            false,
            c,
            null,
            c?.Text.Length ?? 0,
            false,
            "",
            c is { Macro: false } ? c.Name : ""
        );

    public void Leave()
    {
        All.RemoveAll(c => c.Name.Length == 0 && c.Text.Length == 0);
        AllFolders.RemoveAll(f => f.Name.Trim().Length == 0 && !All.Exists(c => Of(c) == f));
        foreach (var b in BarButtons.All(Bar).Where(Unfinished).ToList())
            BarButtons.Remove(Bar, b);
        Pick((CustomCommand?)null);
        button = null;
        plugin.SaveQuietly();
    }

    public void Draw()
    {
        using var close = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
        // In a small window it can be scrolled, as the editor needs some room.
        var size = Vector2.Max(ImGui.GetContentRegionAvail(), new Vector2(UI.Draw.Px(540), UI.Draw.Px(280)));
        using var whole = ImRaii.Child(
            "actions",
            Vector2.Zero,
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.HorizontalScrollbar
        );
        if (!whole)
            return;
        var at = ImGui.GetCursorScreenPos();
        Room = (at, size);
        var side = UI.Draw.Px(212);
        UI.Draw.List.AddRectFilled(at, at + new Vector2(side, size.Y), plugin.Theme.Side, UI.Draw.Px(10));

        var pad = UI.Draw.Px(10);
        ImGui.SetCursorPos(new Vector2(pad));
        using (var left = ImRaii.Child("left", new Vector2(side - (pad * 2), size.Y - (pad * 2)), false, Bare))
            if (left)
                Left();
        ImGui.SetCursorPos(new Vector2(side + (pad * 1.4f), pad));
        using (var right = ImRaii.Child("right", new Vector2(size.X - side - (pad * 1.4f), size.Y - (pad * 2)), false, Bare))
            if (right)
                Right();
        files.Draw();
    }

    private const ImGuiWindowFlags Bare = ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    private void Left()
    {
        Pages();
        var foot = UI.Draw.Px(28);
        var low = page == Page.Macros ? (foot * 3) + UI.Draw.Px(10) : (foot * 2) + UI.Draw.Px(5);
        way = (ImGui.GetWindowPos() + new Vector2(0, ImGui.GetWindowHeight() - low), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(6));
        using (var list = ImRaii.Child("all", new Vector2(0, -low - UI.Draw.Px(8)), false, ImGuiWindowFlags.NoBackground))
            if (list)
                using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, UI.Draw.Px(2))))
                    List();
        if (WayOut())
            return;
        ImGui.SetCursorPosY(ImGui.GetWindowHeight() - low);
        var (wide, side) = (ImGui.GetContentRegionAvail().X, UI.Draw.Px(28));
        switch (page)
        {
            case Page.Actions:
                FolderPill(wide);
                if (Pill("New action", FontAwesomeIcon.Plus, wide: wide - side - UI.Draw.Px(5)))
                    New(into: Here);
                break;
            case Page.Macros:
                FromGame(wide);
                FolderPill(wide);
                if (Pill("New macro", FontAwesomeIcon.Plus, wide: wide - side - UI.Draw.Px(5)))
                    New(true, Here);
                break;
            default:
                if (Pill("New folder", FontAwesomeIcon.FolderPlus, wide: wide))
                {
                    Open(BarButtons.Add(Bar, new BarButton { Folder = true }));
                    nameIt = true;
                }

                if (Pill("New button", FontAwesomeIcon.Plus, wide: wide - side - UI.Draw.Px(5)))
                    NewButton();
                break;
        }

        ImGui.SetCursorPos(ImGui.GetWindowSize() - new Vector2(side));
        AddShared(side);
    }

    // One pill with the three in it.
    private void Pages()
    {
        var (t, all) = (plugin.Theme, Enum.GetValues<Page>());
        var (at, height) = (ImGui.GetCursorScreenPos(), UI.Draw.Px(26));
        var each = MathF.Floor(ImGui.GetContentRegionAvail().X / all.Length);
        UI.Draw.List.AddRectFilled(at, at + new Vector2(each * all.Length, height), Theme.Alpha(t.Raise, 0.55f), height / 2);
        for (var i = 0; i < all.Length; i++)
        {
            var on = all[i] == page;
            var (corner, box) = (at + new Vector2(each * i, 0), new Vector2(each, height));
            ImGui.SetCursorScreenPos(corner);
            var hit = ImGui.InvisibleButton("page" + i, box);
            if (on || ImGui.IsItemHovered())
                UI.Draw.List.AddRectFilled(corner, corner + box, on ? t.Accent : t.Raise, height / 2);
            UI.Draw.Centred(corner, box, on ? t.On : t.Dim, all[i].ToString(), true);
            if (!hit || on)
                continue;
            page = all[i];
            (sure, said) = (false, "");
            if (page == Page.Buttons)
                button = Bar.FirstOrDefault();
            else
                Pick(Listed.FirstOrDefault());
        }
    }

    private void List()
    {
        if (page == Page.Buttons)
        {
            Branch(Bar, 0);
            Dropped();
            return;
        }

        Foldered();
    }

    private static string Does(CustomCommand c) =>
        c.About.Trim() is { Length: > 0 } about ? about
        : c.Label.Trim().Length > 0 && !c.Macro ? "/" + c.Name
        : c.Lines().Count switch
        {
            0 => "Empty",
            1 => c.Lines()[0],
            var n => $"{n} steps",
        };

    private void Right()
    {
        var side = UI.Draw.Px(22);
        var corner = new Vector2(ImGui.GetContentRegionAvail().X - side, 0);
        if (page != Page.Buttons && open is not null)
        {
            ImGui.SetCursorPos(corner);
            var (icon, tip) = AsText ? (FontAwesomeIcon.ListUl, "Show it as steps") : (FontAwesomeIcon.AlignLeft, "Write it as one text");
            if (UI.Draw.IconButton("text", icon, tip, side, UI.Draw.Px(11), plugin.Theme.Dim, plugin.Theme.Raise))
            {
                plugin.Config.ActionsAsText = !AsText;
                round++;
                plugin.SaveQuietly();
            }
        }

        if (CanShare)
        {
            ImGui.SetCursorPos(corner - new Vector2(page == Page.Buttons ? 0 : side + UI.Draw.Px(2), 0));
            ShareButton(side);
        }

        ImGui.SetCursorPos(Vector2.Zero);
        if (page == Page.Buttons && button is { } b)
            Edit(b);
        else if (page != Page.Buttons && folder is { } f)
            Edit(f);
        else if (page != Page.Buttons && open is { } c)
            Edit(c);
        else
            Nothing();
    }

    private void Nothing()
    {
        var (icon, text) = page switch
        {
            Page.Actions => (FontAwesomeIcon.Bolt, "Another name for a command,\nor several in a row."),
            Page.Macros => (FontAwesomeIcon.Scroll, "Build a macro here,\nthen save it into the game."),
            _ => (FontAwesomeIcon.GripHorizontal, "Put an action, a command\nor a text on the bar."),
        };
        var middle = ImGui.GetWindowPos() + (ImGui.GetWindowSize() / 2);
        UI.Draw.Icon(icon, middle - new Vector2(0, UI.Draw.Px(34)), Theme.Alpha(plugin.Theme.Dim, 0.6f), UI.Draw.Px(28));
        foreach (var (line, i) in text.Split('\n').Select((l, i) => (l, i)))
            UI.Draw.Text(
                UI.Draw.Round(middle + new Vector2(-UI.Draw.Size(line).X / 2, (i * ImGui.GetTextLineHeightWithSpacing()) - UI.Draw.Px(4))),
                plugin.Theme.Dim,
                line
            );
    }

    private void Edit(CustomCommand c)
    {
        var target = plugin.Window.Input.Target;
        var problem = plugin.Commands.Problem(c, target);
        var (n, most) = (c.Lines().Count, CustomCommand.MostLines);
        Head(
            (at, size) => Face(c, at, size),
            null,
            () =>
            {
                var name = c.Name;
                var changed = ImGui.InputTextWithHint(
                    "##name",
                    c.Macro ? "Name" : "name",
                    ref name,
                    c.Macro ? GameMacros.LongestName : 24,
                    ImGuiInputTextFlags.CallbackCompletion,
                    next
                );
                if (ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter)))
                    goDown = true;
                if (goDown)
                    (goDown, goTo, typeOn) = (false, c.Text.Length, true);
                if (changed)
                    (c.Name, said) = (c.Macro ? name : CustomCommand.Clean(name), "");
                if (!ImGui.IsItemDeactivatedAfterEdit())
                    return;
                if (!c.Macro && c.Name.Length > 0)
                {
                    BarButtons.Renamed(Bar, was, c.Name);
                    if (plugin.Config.ActionKept.IndexOf(was) is >= 0 and var kept)
                        plugin.Config.ActionKept[kept] = c.Name;
                    was = c.Name;
                }

                plugin.SaveQuietly();
            },
            !c.Macro,
            c.Macro || !c.IsShortcut ? $"{n} of {most} lines" : $"Another name for {c.Lines()[0]}",
            n > most
        );

        Words(c);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(4));
        AddRow(c);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(4));
        var foot = UI.Draw.Px(28) + ImGui.GetTextLineHeight() + UI.Draw.Px(16);
        var before = c.Text;
        if (AsText)
            Whole(c, foot);
        else
            Steps(c, foot);
        if (c.Text != before)
            said = "";

        ImGui.SetCursorPosY(ImGui.GetWindowHeight() - foot + UI.Draw.Px(8));
        if ((said.Length > 0 ? said : problem) is { } word)
            UI.Draw.Words(UI.Draw.Fit(word, ImGui.GetContentRegionAvail().X), plugin.Theme.Accent);
        else
            UI.Draw.Words(
                c.Macro ? "Lines without a / go where the game's chat is."
                    : c.IsShortcut ? "What you type after its name goes along."
                    : "Lines without a / go to the channel you're typing in.",
                plugin.Theme.Dim
            );

        ImGui.SetCursorPosY(ImGui.GetWindowHeight() - UI.Draw.Px(28));
        if (c.Macro)
            MacroButtons(c, problem is not null);
        else
        {
            if (Pill("Run", FontAwesomeIcon.Play, true, problem is not null))
                said = plugin.Commands.Run(c, target) ?? "";
            ImGui.SameLine();
            if (Pill("Put on the bar", FontAwesomeIcon.Thumbtack, off: problem is not null))
                NewButton("/" + c.Name);
            ImGui.SameLine();
            if (
                Pill(
                    "Use on players",
                    c.OnNames ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.User,
                    off: problem is not null && !c.OnNames,
                    lit: c.OnNames
                )
            )
            {
                c.OnNames = !c.OnNames;
                plugin.SaveQuietly();
            }

            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Right-click a name > Actions: targets them, then runs it");
        }

        if (!Delete())
            return;
        All.Remove(c);
        Pick(Listed.FirstOrDefault());
        plugin.SaveQuietly();
    }

    // What it is called in menus, and what it is for.
    private void Words(CustomCommand c)
    {
        var (wide, gap) = (ImGui.GetContentRegionAvail().X, UI.Draw.Px(6));
        var first = c.Macro ? 0 : MathF.Floor(wide * 0.38f);
        if (!c.Macro)
        {
            ImGui.SetNextItemWidth(first);
            ImGui.InputTextWithHint("##label", "Name in menus", ref c.Label, 30);
            Saved();
            ImGui.SameLine(0, gap);
        }

        ImGui.SetNextItemWidth(wide - first - (c.Macro ? 0 : gap));
        ImGui.InputTextWithHint("##about", "Description", ref c.About, 80);
        Saved();
    }

    private void Whole(CustomCommand c, float foot)
    {
        if (typeOn)
            ImGui.SetKeyboardFocusHere();
        typeOn = false;
        ImGui.InputTextMultiline(
            "##text",
            ref c.Text,
            4000,
            new Vector2(ImGui.GetContentRegionAvail().X, Math.Max(UI.Draw.Px(40), ImGui.GetContentRegionAvail().Y - foot)),
            ImGuiInputTextFlags.CallbackAlways,
            callback
        );
        Saved();
    }

    // At the right end of the last row. Asks once more.
    private bool Delete(string really = "Really delete?")
    {
        var word = sure ? really : "Delete";
        ImGui.SetCursorPos(ImGui.GetWindowSize() - new Vector2(PillWidth(word), UI.Draw.Px(28)));
        if (!Pill(word, FontAwesomeIcon.TrashAlt, sure))
            return false;
        sure = !sure;
        return !sure;
    }

    private void Saved()
    {
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.SaveQuietly();
    }

    private int Caret(ref ImGuiInputTextCallbackData data)
    {
        if (open is null)
            return 0;
        if (data.EventFlag == ImGuiInputTextFlags.CallbackCompletion)
            tabbed = true;
        var start = AsText ? 0 : Start(open, step);
        if (goTo >= start)
            data.CursorPos =
                data.SelectionStart =
                data.SelectionEnd =
                    Math.Min(
                        data.BufTextLen,
                        Encoding.UTF8.GetByteCount(open.Text.AsSpan(start, Math.Min(goTo, open.Text.Length) - start))
                    );
        goTo = -1;
        caret = start + Encoding.UTF8.GetCharCount(data.BufTextSpan[..Math.Clamp(data.CursorPos, 0, data.BufTextLen)]);
        return 0;
    }
}
