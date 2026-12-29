using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Store;

namespace Murmur.UI;

// One month, with the days that have chat. A click picks a day; dragging or Shift picks all from one to another.
public sealed class Calendar(Plugin plugin)
{
    private const int Weeks = 6;

    private HashSet<DateTime> days = [];
    private List<DateTime> months = [];
    private DateTime month = MonthOf(DateTime.Today);
    private DateTime? from;
    private DateTime to,
        last;
    private Vector2 grid,
        cell;

    private static DateTime MonthOf(DateTime d) => new(d.Year, d.Month, 1);

    private static DayOfWeek Monday => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    // The day in the first corner, mostly from the month before.
    private DateTime Corner => month.AddDays(-(((int)month.DayOfWeek - (int)Monday + 7) % 7));

    public void Fill(List<DateTime> newestFirst)
    {
        days = [.. newestFirst];
        months = [.. newestFirst.Select(MonthOf).Distinct()];
    }

    public void Show(DateTime day) => month = MonthOf(day);

    public static float Height => UI.Draw.Px(20 + 4 + 16 + (Weeks * 19));

    public bool Draw(float width, ref Period period)
    {
        using var id = ImRaii.PushId("calendar");
        var at = ImGui.GetCursorPos();
        Title(at, width);

        var t = plugin.Theme;
        cell = new Vector2(MathF.Floor(width / 7), UI.Draw.Px(19));
        ImGui.SetCursorPos(at + new Vector2(0, UI.Draw.Px(24)));
        var top = ImGui.GetCursorScreenPos();
        for (var i = 0; i < 7; i++)
        {
            var name = CultureInfo.InvariantCulture.DateTimeFormat.ShortestDayNames[((int)Monday + i) % 7];
            Middle(top + new Vector2(i * cell.X, 0), new Vector2(cell.X, UI.Draw.Px(16)), t.Dim, name, true);
        }

        grid = top + new Vector2(0, UI.Draw.Px(16));
        ImGui.SetCursorScreenPos(grid);
        ImGui.InvisibleButton("days", new Vector2(cell.X * 7, cell.Y * Weeks));
        var over = ImGui.IsItemHovered() || ImGui.IsItemActive() ? Under(ImGui.GetMousePos()) : null;
        if (ImGui.IsItemHovered() && ImGui.GetScrollMaxY() <= 0 && ImGui.GetIO().MouseWheel is not 0 and var wheel)
            Turn(wheel > 0 ? 1 : -1);

        var picked = false;
        if (ImGui.IsItemActivated())
            from = to = over is { } start ? (ImGui.GetIO().KeyShift && last != default ? last : start) : default;
        if (from is { } a && a != default)
        {
            to = over ?? to;
            if (ImGui.IsItemDeactivated() && (a != to || days.Contains(a)))
            {
                (period, picked) = (Period.Days(a, to), true);
                last = a;
            }
        }

        if (!ImGui.IsItemActive())
            from = null;

        var marked = from is { } b && b != default ? Period.Days(b, to) : period.At(DateTime.Now);
        for (var i = 0; i < 7 * Weeks; i++)
            if (Corner.AddDays(i) is var day && day.Month == month.Month)
                Day(day, grid + (cell * new Vector2(i % 7, i / 7)), marked, over == day);
        return picked;
    }

    private DateTime? Under(Vector2 mouse)
    {
        var (x, y) = ((int)MathF.Floor((mouse.X - grid.X) / cell.X), (int)MathF.Floor((mouse.Y - grid.Y) / cell.Y));
        return x is >= 0 and < 7 && y is >= 0 and < Weeks && Corner.AddDays(x + (y * 7)) is var day && day.Month == month.Month
            ? day
            : null;
    }

    private void Day(DateTime day, Vector2 at, Period marked, bool hover)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var (has, on) = (days.Contains(day), !marked.IsAll && day <= DateTime.Today && marked.HasDay(day));
        var (first, end) = (on && !marked.HasDay(day.AddDays(-1)), on && (day == DateTime.Today || !marked.HasDay(day.AddDays(1))));
        var (gap, round) = (UI.Draw.Px(1), UI.Draw.Px(5));
        var (from, to) = (at + new Vector2(0, gap), at + cell - new Vector2(0, gap));
        if (first || end)
            dl.AddRectFilled(from, to, t.Accent, round);
        else if (on)
            dl.AddRectFilled(from, to, Theme.Alpha(t.Accent, 0.22f));
        else if (hover && has)
            dl.AddRectFilled(from, to, t.Raise, round);
        var ink =
            first || end ? t.On
            : day == DateTime.Today ? t.Accent
            : has ? t.Ink
            : Theme.Alpha(t.Dim, 0.45f);
        Middle(at, cell, ink, day.Day.ToString(CultureInfo.InvariantCulture), false);
    }

    private static void Middle(Vector2 at, Vector2 box, uint colour, string text, bool small) =>
        UI.Draw.Text(at + ((box - UI.Draw.Size(text, small)) / 2), colour, text, small);

    private void Title(Vector2 at, float width)
    {
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        if (Next(-1) is not null)
        {
            ImGui.SetCursorPos(at);
            if (UI.Draw.IconButton("back", FontAwesomeIcon.ChevronLeft, "Previous month", side, UI.Draw.Px(10), t.Dim, t.Raise))
                Turn(-1);
        }

        if (Next(1) is not null)
        {
            ImGui.SetCursorPos(at + new Vector2(width - side, 0));
            if (UI.Draw.IconButton("on", FontAwesomeIcon.ChevronRight, "Next month", side, UI.Draw.Px(10), t.Dim, t.Raise))
                Turn(1);
        }

        ImGui.SetCursorPos(at + new Vector2(side + UI.Draw.Px(4), 0));
        var (corner, size) = (ImGui.GetCursorScreenPos(), new Vector2(width - (2 * side) - UI.Draw.Px(8), side));
        if (ImGui.InvisibleButton("month", size))
            ImGui.OpenPopup("months");
        if (ImGui.IsItemHovered())
            ImGui.GetWindowDrawList().AddRectFilled(corner, corner + size, t.Raise, UI.Draw.Px(5));
        Middle(corner, size, t.Ink, month.ToString("MMMM yyyy", CultureInfo.InvariantCulture), false);

        ImGui.SetNextWindowSizeConstraints(new Vector2(size.X, 0), new Vector2(size.X * 2, UI.Draw.Px(230)));
        using var list = ImRaii.Popup("months");
        if (!list)
            return;
        foreach (var m in months)
            if (ImGui.Selectable(m.ToString("MMMM yyyy", CultureInfo.InvariantCulture), m == month))
                month = m;
    }

    // Months without any chat are passed over.
    private DateTime? Next(int way)
    {
        var there = months.Where(m => way > 0 ? m > month : m < month).ToList();
        return there.Count == 0 ? null
            : way > 0 ? there[^1]
            : there[0];
    }

    private void Turn(int way) => month = Next(way) ?? month;
}
