using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.UI;

public sealed class ComposeWindow : Window
{
    private readonly Plugin plugin;
    private readonly ImGui.ImGuiInputTextCallbackDelegate callback;
    private readonly byte[] buffer = new byte[ChatInput.BufferSize];
    private readonly SpellMarks marks;
    private IDisposable? style;

    private string shown = "",
        made = "";
    private float madeWidth;
    private int caret = -1;
    private bool active,
        focus,
        replace,
        sendNow;
    private string held = "",
        before = "";
    private int heldCaret;

    public bool Active => IsOpen && active;

    public ComposeWindow(Plugin plugin)
        : base("Write a longer post###MurmurCompose")
    {
        this.plugin = plugin;
        callback = Callback;
        marks = new SpellMarks(plugin);
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Open()
    {
        IsOpen = true;
        Focus();
        BringToFront();
    }

    public void Focus() => focus = true;

    public override void OnClose()
    {
        active = false;
        plugin.Window.Input.Attach();
    }

    public override bool DrawConditions() => ChatWindow.GameReady && plugin.Config.Shown;

    public override void PreDraw()
    {
        BgAlpha = Math.Max(0.95f, plugin.Config.Opacity);
        Flags =
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse;
        (Size, SizeCondition) = (UI.Draw.WindowSize(440, 330), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints { MinimumSize = UI.Draw.WindowSize(300, 220), MaximumSize = new Vector2(3000, 2400) };
        FirstPlace(plugin, Size!.Value);
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(6)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)))
        );
    }

    // Above the chat.
    public static void FirstPlace(Plugin plugin, Vector2 size)
    {
        var view = ImGui.GetMainViewport();
        var tall = size * ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowPos(
            Vector2.Clamp(
                plugin.Window.Whole.At - new Vector2(0, tall.Y + UI.Draw.Px(8)),
                view.Pos,
                Vector2.Max(view.Pos, view.Pos + view.Size - tall)
            ),
            ImGuiCond.FirstUseEver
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
        var t = plugin.Theme;
        var input = plugin.Window.Input;
        var full = ImGui.GetContentRegionAvail().X;
        var side = UI.Draw.Px(20);
        var parts = input.Parts();
        var total = input.PartsSent + parts.Count;

        UI.Draw.Text(
            ImGui.GetCursorScreenPos() + new Vector2(0, UI.Draw.Px(2)),
            t.Colour(input.Target),
            UI.Draw.Fit(Names.Hint(input.Target), full - side - UI.Draw.Px(8))
        );
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + full - side);
        if (UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Back to the small box", side, UI.Draw.Px(12), t.Dim, t.Raise))
        {
            IsOpen = false;
            return;
        }

        var bar = ImGui.GetFrameHeight();
        var room = ImGui.GetContentRegionAvail().Y - bar - UI.Draw.Px(6);
        var all = Previews(parts, total);
        var list = 0f;
        for (var i = 0; i < all.Count; i++)
            list += Sketch(i, all[i].Line, all[i].Label, full - ImGui.GetStyle().ScrollbarSize) + UI.Draw.Px(5);
        list = MathF.Ceiling(Math.Min(list, room * 0.45f));
        TextBox(new Vector2(full, room - list - (list > 0 ? UI.Draw.Px(5) : 0)));
        if (list > 0)
            Messages(all, new Vector2(full, list));

        ImGui.AlignTextToFramePadding();
        var left = input.Room(parts);
        var many = parts.Count > 1 ? $"{parts.Count} messages" : "";
        if (plugin.Config.RoomLeft == RoomLeft.Bar)
        {
            var wide = UI.Draw.Px(70);
            input.RoomBar(ImGui.GetCursorScreenPos() + new Vector2(0, (bar / 2) - UI.Draw.Px(1)), wide, left, 1);
            ImGui.Dummy(new Vector2(wide, bar));
            if (ImGui.IsItemHovered())
                UI.Draw.Tip(ChatInput.RoomTip(left.Left));
            if (many.Length > 0)
            {
                ImGui.SameLine();
                ImGui.TextDisabled(many);
            }
        }
        else
        {
            var number = plugin.Config.RoomLeft == RoomLeft.Number ? $"{left.Left} left" : "";
            ImGui.TextDisabled(many + (many.Length > 0 && number.Length > 0 ? ", " : "") + number);
            if (number.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(ChatInput.RoomTip(left.Left));
        }

        ImGui.SameLine(0, UI.Draw.Px(14));
        if (ImGui.Checkbox("Number them", ref plugin.Config.NumberParts))
            plugin.SavePlaces();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Adds (1/3) and so on.");
        var send = total > 1 ? $"Send {input.PartsSent + 1}/{total}" : "Send";
        var w = ImGui.CalcTextSize(send).X + UI.Draw.Px(26);
        ImGui.SameLine(full - w + UI.Draw.Px(10));
        using (ImRaii.Disabled(parts.Count == 0))
        using (
            ImRaii
                .PushColor(ImGuiCol.Button, t.Accent)
                .Push(ImGuiCol.ButtonHovered, Theme.Mix(t.Accent, t.Ink, 0.2f))
                .Push(ImGuiCol.Text, t.On)
        )
            if (ImGui.Button(send, new Vector2(w, 0)))
                input.Send();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Ctrl+Enter. Hold it to send the rest too.");
        if (sendNow)
        {
            input.Send();
            focus = true;
        }
    }

    private void TextBox(Vector2 size)
    {
        var input = plugin.Window.Input;
        var width = size.X - (ImGui.GetStyle().FramePadding.X * 2) - ImGui.GetStyle().ScrollbarSize - UI.Draw.Px(4);
        if (made != input.Text || madeWidth != width)
            Load(input.Text, width, made == input.Text ? caret : input.Text.Length);
        if (focus)
            ImGui.SetKeyboardFocusHere();
        ImGui.InputTextMultiline(
            "##post",
            buffer.AsSpan(),
            size,
            ImGuiInputTextFlags.CallbackAlways | ImGuiInputTextFlags.NoUndoRedo,
            callback
        );
        var was = active;
        active = ImGui.IsItemActive();
        if ((active || focus) && plugin.Config.TypingOutline)
            UI.Draw.Outline(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), plugin.Theme.Accent, ImGui.GetStyle().FrameRounding);
        // The box lets go of the keyboard on Ctrl+Enter, so ask before that is forgotten.
        var holding = ImGui.GetIO().KeyCtrl && (ImGui.IsKeyDown(ImGuiKey.Enter) || ImGui.IsKeyDown(ImGuiKey.KeypadEnter));
        if (was && !active && holding)
        {
            focus = true;
            ChatInput.KeepKeys();
        }

        sendNow =
            (was || active || focus)
            && holding
            && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) || input.NextIsDue);
        if (active)
            focus = false;
        if (made.Length == 0 && !active)
            UI.Draw.Text(ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding, plugin.Theme.Dim, "Enter starts a new message");
        if (marks.Draw("##post", shown, caret, active, ImGui.GetStyle().FramePadding) is { } fix && marks.Apply(made, fix) is { } better)
        {
            input.Note();
            Load(better, width, fix.Start + fix.With.Length);
            input.SetWritten(better);
            input.Note();
            Focus();
            return;
        }

        if (was && !active && ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            // ImGui answers Escape by putting back the text from when the box was opened. Keep what was typed.
            Load(input.Text, width, input.Text.Length);
            return;
        }

        if (active && input.Correct(before, made, caret) is { } right)
        {
            input.Note();
            Load(right.Text, width, right.Caret);
            input.SetWritten(right.Text);
        }

        before = made;
        if (active && !input.Undo())
            input.Note();
    }

    private void Load(string raw, float width, int at)
    {
        (made, madeWidth) = (raw, width);
        shown = SoftWrap.Flow(raw, width, s => ImGui.CalcTextSize(s).X);
        caret = Math.Clamp(at, 0, shown.Length);
        Array.Clear(buffer);
        Encoding.UTF8.GetBytes(shown, 0, Fit(shown), buffer, 0);
        if (!active)
            (held, heldCaret) = (shown, caret);
        replace = true;
    }

    private static int Fit(string s)
    {
        var n = s.Length;
        while (Encoding.UTF8.GetByteCount(s.AsSpan(0, n)) > ChatInput.BufferSize - 1)
            n--;
        return n;
    }

    private int Callback(ref ImGuiInputTextCallbackData data)
    {
        try
        {
            var now = Encoding.UTF8.GetString(data.BufTextSpan);
            var added = now.Length - held.Length;
            if (
                replace
                && added > 0
                && now.StartsWith(held[..heldCaret], StringComparison.Ordinal)
                && now.EndsWith(held[heldCaret..], StringComparison.Ordinal)
            )
            {
                // A key pressed in the same frame has already gone into the old text. Carry it over.
                var extra = now.Substring(heldCaret, added).Replace('\n', ' ');
                Load(made.Insert(Math.Min(caret, made.Length), extra), madeWidth, caret + extra.Length);
                plugin.Window.Input.SetWritten(made);
            }

            if (!replace)
            {
                caret = Encoding.UTF8.GetCharCount(data.BufTextSpan[..Math.Clamp(data.CursorPos, 0, data.BufTextLen)]);
                (held, heldCaret) = (now, caret);
                if (now == shown)
                    return 0;
                var (raw, at) = SoftWrap.Read(now, shown, caret);
                Load(raw, madeWidth, at);
                plugin.Window.Input.SetWritten(raw);
                if (shown == now && at == caret)
                {
                    replace = false;
                    return 0;
                }
            }

            replace = false;
            data.DeleteChars(0, data.BufTextLen);
            data.InsertChars(0, shown);
            data.CursorPos = Encoding.UTF8.GetByteCount(shown.AsSpan(0, Math.Clamp(caret, 0, shown.Length)));
            data.ClearSelection();
            (held, heldCaret) = (shown, Math.Clamp(caret, 0, shown.Length));
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "The big writing box failed");
        }
        return 0;
    }

    // How they will look, one below the other.
    private readonly List<(string Line, Target To, ChatMessage Message, StreamView View)> sketches = [];

    // Several are always shown, or you wouldn't see where one ends.
    private List<(string Line, string Label)> Previews(List<string> parts, int total)
    {
        var input = plugin.Window.Input;
        if (parts.Count > 1)
            return input.Numbered(parts).Select((p, i) => (p, $"Preview {input.PartsSent + i + 1}/{total}")).ToList();
        return parts.Count == 1 && input.Preview() is not null ? [(input.Numbered(parts)[0], "Preview")] : [];
    }

    private float Sketch(int at, string line, string label, float width)
    {
        var input = plugin.Window.Input;
        if (sketches.Count == at)
            sketches.Add(("", input.Target, input.Unsent(line), new StreamView(plugin, "sketch" + at)));
        var s = sketches[at];
        if (s.Line != line || s.To != input.Target)
            sketches[at] = s = s with { Line = line, To = input.Target, Message = input.Unsent(line) };
        return s.View.Sketch(s.Message, width, label);
    }

    private void Messages(List<(string Line, string Label)> all, Vector2 size)
    {
        using var child = ImRaii.Child("parts", size, false, ImGuiWindowFlags.NoBackground);
        if (!child)
            return;
        var width = size.X - ImGui.GetStyle().ScrollbarSize;
        for (var i = 0; i < all.Count; i++)
        {
            var tall = Sketch(i, all[i].Line, all[i].Label, width);
            var from = ImGui.GetCursorPos();
            sketches[i].View.DrawSketch(ImGui.GetCursorScreenPos(), width);
            ImGui.SetCursorPos(from + new Vector2(0, tall + UI.Draw.Px(5)));
        }

        ImGui.Dummy(Vector2.Zero);
    }
}
