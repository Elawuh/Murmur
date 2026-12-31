using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

// Where notes are written, with the ones there are below that.
public sealed class NoteWindow : Window
{
    private const int Longest = 4000;

    private readonly Plugin plugin;
    private IDisposable? style;
    private string text = "",
        draft = "";
    private Note? editing,
        sure;
    private bool focus;

    public NoteWindow(Plugin plugin)
        : base("Notes###MurmurNotes")
    {
        this.plugin = plugin;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    // What was being written is still there when it is opened again.
    public void Open(Note? note = null)
    {
        if (note is not null || editing is not null)
            Edit(note);
        sure = null;
        IsOpen = focus = true;
        BringToFront();
    }

    private void Edit(Note? note)
    {
        if (editing is null)
            draft = text;
        (editing, text, focus) = (note, note?.Text ?? draft, true);
    }

    public override bool DrawConditions() => ChatWindow.GameReady && plugin.Config.Shown;

    public override void PreDraw()
    {
        BgAlpha = Math.Max(0.95f, plugin.Config.Opacity);
        Flags =
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse;
        (Size, SizeCondition) = (UI.Draw.WindowSize(300, 270), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints { MinimumSize = UI.Draw.WindowSize(220, 170), MaximumSize = new Vector2(3000, 2400) };
        ComposeWindow.FirstPlace(plugin, Size!.Value);
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(6)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)))
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.OtherWindows);
        if (editing is not null && !plugin.Notes.All.Contains(editing))
            Edit(null);
        var (t, side, top) = (plugin.Theme, UI.Draw.Px(20), ImGui.GetWindowPos());
        UI.Draw.Icon(FontAwesomeIcon.StickyNote, top + new Vector2(UI.Draw.Px(19), UI.Draw.Px(14)), t.Accent, UI.Draw.Px(13));
        UI.Draw.Text(top + new Vector2(UI.Draw.Px(32), UI.Draw.Top(UI.Draw.Px(14))), t.Ink, editing is null ? "New note" : "Edit note");
        ImGui.SetCursorPos(new Vector2(ImGui.GetWindowWidth() - side - UI.Draw.Px(5), UI.Draw.Px(4)));
        if (UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Close", side, UI.Draw.Px(12), t.Dim, t.Raise))
            IsOpen = false;
        ImGui.SetCursorPos(new Vector2(UI.Draw.Px(10), UI.Draw.Px(30)));

        var room = ImGui.GetContentRegionAvail();
        var (row, gap, count) = (Row, ImGui.GetStyle().ItemSpacing.Y, plugin.Notes.All.Count);
        var list = count == 0 ? 0 : Math.Min(count * row, MathF.Floor(room.Y * 0.4f / row) * row);
        var box = room.Y - ImGui.GetFrameHeight() - gap - (list > 0 ? list + gap : 0);
        Box(new Vector2(room.X, Math.Max(UI.Draw.Px(40), box)));
        Buttons();
        if (list > 0)
            List(new Vector2(room.X, list));
    }

    private static float Row => UI.Draw.Fit(ImGui.GetTextLineHeight() + UI.Draw.Px(8));

    private void Box(Vector2 size)
    {
        if (focus)
            ImGui.SetKeyboardFocusHere();
        focus = false;
        using var wrap = ImRaii.PushColor(ImGuiCol.FrameBg, plugin.Theme.Raise);
        if (ImGui.InputTextMultiline("##note", ref text, Longest, size))
            plugin.NeedLetters(text);
        if (text.Length == 0 && !ImGui.IsItemActive())
            UI.Draw.Text(ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding, plugin.Theme.Dim, "What to remember");
        if (ImGui.IsItemDeactivated() && ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Enter, false))
            Save();
    }

    private void Buttons()
    {
        var t = plugin.Theme;
        using (ImRaii.Disabled(text.Trim().Length == 0))
        using (
            ImRaii
                .PushColor(ImGuiCol.Button, t.Accent)
                .Push(ImGuiCol.ButtonHovered, Theme.Mix(t.Accent, t.Ink, 0.2f))
                .Push(ImGuiCol.Text, t.On)
        )
            if (ImGui.Button(editing is null ? "Pin it" : "Save"))
                Save();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Ctrl+Enter");
        if (editing is null)
            return;
        ImGui.SameLine();
        if (ImGui.Button("New note"))
            Edit(null);
    }

    private void Save()
    {
        if (text.Trim().Length == 0)
            return;
        if (editing is { } note)
            plugin.Notes.Change(note, text);
        else
        {
            plugin.Notes.Add(text);
            text = "";
        }

        Edit(null);
    }

    private void List(Vector2 size)
    {
        using var child = ImRaii.Child("notes", size, false, ImGuiWindowFlags.NoBackground);
        if (!child)
            return;
        var (t, side, row) = (plugin.Theme, UI.Draw.Px(20), Row);
        var width = ImGui.GetContentRegionAvail().X;
        var left = side + UI.Draw.Px(4);
        foreach (var note in plugin.Notes.All.ToList())
        {
            using var id = ImRaii.PushId(plugin.Notes.All.IndexOf(note));
            var (at, mid) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos() + new Vector2(0, row / 2));
            var high = MathF.Round((row - side) / 2);
            ImGui.SetCursorPos(at + new Vector2(0, high));
            if (
                UI.Draw.IconButton(
                    "pin",
                    FontAwesomeIcon.Thumbtack,
                    note.Shown ? "Unpin" : "Pin",
                    side,
                    UI.Draw.Px(11),
                    note.Shown ? t.Accent : t.Dim,
                    t.Raise
                )
            )
                plugin.Notes.Show(note, !note.Shown);

            ImGui.SetCursorPos(at + new Vector2(width - side, high));
            var asked = sure == note;
            if (
                UI.Draw.IconButton(
                    "delete",
                    asked ? FontAwesomeIcon.Check : FontAwesomeIcon.TrashAlt,
                    asked ? "Really delete it" : "Delete",
                    side,
                    UI.Draw.Px(11),
                    asked ? t.Accent : t.Dim,
                    t.Raise
                )
            )
            {
                if (asked)
                    plugin.Notes.Remove(note);
                sure = asked ? null : note;
            }
            else if (asked && !ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                sure = null;

            ImGui.SetCursorPos(at + new Vector2(left, 0));
            var wide = width - (left * 2);
            if (ImGui.InvisibleButton("edit", new Vector2(wide, row)))
                Edit(note);
            if (ImGui.IsItemHovered())
                UI.Draw.List.AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), t.Raise, UI.Draw.Px(5));
            UI.Draw.Text(
                new Vector2(mid.X + left + UI.Draw.Px(5), UI.Draw.Top(mid.Y)),
                editing == note ? t.Accent
                    : note.Shown ? t.Ink
                    : t.Dim,
                UI.Draw.Fit(note.Title, wide - UI.Draw.Px(10))
            );
            ImGui.SetCursorPos(at);
            ImGui.Dummy(new Vector2(width, row - ImGui.GetStyle().ItemSpacing.Y));
        }
    }
}
