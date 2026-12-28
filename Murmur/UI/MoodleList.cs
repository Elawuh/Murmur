using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Someone's Moodles, under their card. More than fits scrolls with the mouse wheel, while you keep pointing at them.
public sealed class MoodleList(Plugin plugin)
{
    // The wheel stays with the chat or list below until you rest on someone.
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(0.35),
        Gone = TimeSpan.FromSeconds(0.2);
    private (string, string) who;
    private DateTime since,
        seen;
    private float scrolled;
    public Func<DateTime> Clock = () => DateTime.UtcNow;

    private static Vector2 Icon => new(UI.Draw.Px(20), UI.Draw.Px(26));

    private static float Indent => Icon.X + UI.Draw.Px(8);

    private static float Gap => UI.Draw.Px(6);

    public void Draw(string name, string world, IReadOnlyList<Moodle> all, float width)
    {
        if (all.Count == 0)
            return;
        var texts = all.Select(m => (m.Icon, Title: Shown(m.Title), Text: Shown(m.Text))).ToList();
        var most = UI.Draw.Px(330);
        if (texts.Sum(m => Height(m.Title, m.Text, width)) <= most)
        {
            foreach (var m in texts)
                One(m.Icon, m.Title, m.Text, width);
            return;
        }

        var inner = width - UI.Draw.Px(10);
        var over = texts.Sum(m => Height(m.Title, m.Text, inner)) - most;
        Turn((name, world), over);
        var at = ImGui.GetCursorScreenPos();
        const ImGuiWindowFlags Flags =
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoInputs;
        using (var list = ImRaii.Child("moodles", new Vector2(width, most), false, Flags))
            if (list)
            {
                ImGui.SetCursorPosY(-scrolled);
                foreach (var m in texts)
                    One(m.Icon, m.Title, m.Text, inner);
            }

        var grip = most * most / (most + over);
        var from = at + new Vector2(width - UI.Draw.Px(4), (most - grip) * scrolled / over);
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(from, from + new Vector2(UI.Draw.Px(4), grip), Theme.Alpha(plugin.Theme.Dim, 0.6f), UI.Draw.Px(2));
        using var small = UI.Draw.Small();
        UI.Draw.Words($"{all.Count} Moodles, scroll to see them all", plugin.Theme.Dim);
    }

    private void Turn((string, string) now, float over)
    {
        var time = Clock();
        if (now != who || time - seen > Gone)
            (who, since, scrolled) = (now, time, 0);
        seen = time;
        var wheel = ImGui.GetIO().MouseWheel;
        if (time - since >= Rest)
        {
            KeepWheel();
            scrolled -= wheel * ImGui.GetTextLineHeight() * 3;
        }
        else if (wheel != 0)
            since = time;
        scrolled = Math.Clamp(scrolled, 0, over);
    }

    // What you point at would scroll as well. ImGui leaves the wheel alone if the thing pointed at uses it itself.
    private static unsafe void KeepWheel()
    {
        var g = ImGui.GetCurrentContext().Handle;
        g->HoveredIdUsingMouseWheel = 1;
    }

    private static float Height(string title, string text, float width)
    {
        var wrap = width - Indent;
        var between = ImGui.GetStyle().ItemSpacing.Y;
        var words = Tall(title, wrap) + Tall(text, wrap) + (title.Length > 0 && text.Length > 0 ? between : 0);
        return Gap + between + Math.Max(Icon.Y, words) + between;
    }

    private static float Tall(string text, float wrap) => text.Length == 0 ? 0 : ImGui.CalcTextSize(text, false, wrap).Y;

    private void One(uint icon, string title, string text, float width)
    {
        ImGui.Dummy(new Vector2(1, Gap));
        UI.Draw.GameIcon(icon, ImGui.GetCursorScreenPos(), Icon);
        ImGui.Dummy(Icon);
        ImGui.SameLine(0, UI.Draw.Px(8));
        using var group = ImRaii.Group();
        if (title.Length > 0)
            UI.Draw.Wrapped(title, plugin.Theme.Ink, width - Indent);
        if (text.Length > 0)
            UI.Draw.Wrapped(text, plugin.Theme.Dim, width - Indent);
    }

    private static string Shown(string text)
    {
        var safe = Names.Mask.Text(text, Mask.Kind.Talk);
        return safe.Any(Names.Mask.IsBar) ? string.Concat(safe.Select(c => Names.Mask.IsBar(c) ? "(hidden)" : c.ToString())) : safe;
    }
}
