using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestCalendar(LogWindow logs, Action ready)
    {
        ChatMessage Said(DateTime time, string text) =>
            new()
            {
                Time = time,
                Type = XivChatType.Say,
                Conv = Convs.Near,
                Name = "Tam Reed",
                World = plugin.HomeWorld,
                Body = Encoding.UTF8.GetBytes(text),
                Text = text,
            };
        // A month without other chat, so that nothing depends on today.
        var month = new DateTime(DateTime.Today.Year - 2, 5, 1);
        foreach (var day in new[] { 4, 11, 12, 13, 20 })
            plugin.History.Import(
                plugin.Character,
                [Said(month.AddDays(day - 1).AddHours(9), $"morning {day}"), Said(month.AddDays(day - 1).AddHours(21), $"evening {day}")]
            );
        T Of<T>(object o, string field) => (T)o.GetType().GetField(field, Any)!.GetValue(o)!;
        var calendar = Of<Calendar>(logs, "calendar");
        Period Picked() => Of<Period>(logs, "period");
        string Got() => string.Join("|", logs.Shown.Messages.Select(m => m.Text));
        void Look(Period p)
        {
            logs.GetType().GetMethod("Pick", Any)!.Invoke(logs, [p, 0.0]);
            ready();
        }
        Vector2 On(int day)
        {
            var corner = (DateTime)typeof(Calendar).GetProperty("Corner", Any)!.GetValue(calendar)!;
            var n = (month.AddDays(day - 1) - corner).Days;
            return Of<Vector2>(calendar, "grid") + (Of<Vector2>(calendar, "cell") * new Vector2((n % 7) + 0.5f, (n / 7) + 0.5f));
        }
        void Press(Vector2 from, Vector2 to)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            io.AddMousePosEvent(to.X, to.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, false);
            ready();
        }

        logs.GetType().GetMethod("ClearFilters", Any)!.Invoke(logs, []);
        logs.Reload();
        Look(Period.Day(month.AddDays(11)));
        var title = month.AddDays(11).ToString("dddd'12May'yyyy", System.Globalization.CultureInfo.InvariantCulture);
        Ok(
            "calendar: one day, with its date in full",
            Got() == "morning 12|evening 12" && Paint.Letters().Contains(title),
            Paint.Letters()
        );
        Press(On(4), On(4));
        Ok("calendar: a click picks a day", Got() == "morning 4|evening 4", (Got(), Picked()));
        Press(On(6), On(6));
        Ok("calendar: a day without chat can't be", Got() == "morning 4|evening 4", (Got(), Picked()));
        Press(On(13), On(11));
        Ok("calendar: dragging picks several", Picked() == Period.Days(month.AddDays(10), month.AddDays(12)), Picked());
        Ok("calendar: with what was said on them", Got() == "morning 11|evening 11|morning 12|evening 12|morning 13|evening 13", Got());
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32h-logs-calendar");
        Ok("calendar: and the date of the messages in sight", Of<StreamView>(logs, "stream").TopDay is { Month: 5 });

        Look(Period.Day(month.AddDays(12)));
        var next = Hover("Nextday", new Vector2(700, 162), new Vector2(748, 162));
        ClickOn(next?.X ?? 0, next?.Y ?? 0);
        ready();
        Ok("calendar: the next day with chat", next is not null && Got() == "morning 20|evening 20", (next, Got()));

        void Write(string box, string text)
        {
            var at = LineOf("From") + new Vector2(0, box == "To" ? 28 : 0);
            ClickOn(at.X + 60, at.Y + 8);
            Frames(2);
            foreach (var ch in text)
                ImGui.GetIO().AddInputCharacter(ch);
            Frames(3);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
            Frames(2);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
            ready();
        }
        Write("From", $"12 May {month.Year} 12:00");
        Ok("calendar: from a time that was typed", Got() == "evening 12|morning 13|evening 13|morning 20|evening 20", (Got(), Picked()));
        Write("To", $"13 may {month.Year}");
        Ok("calendar: to the end of a day", Got() == "evening 12|morning 13|evening 13", (Got(), Picked()));
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32i-logs-from-to");
        Write("To", "soon");
        Ok(
            "calendar: says so when it can't read it",
            Paint.Letters().Contains("Writeadatelike") && Got() == "evening 12|morning 13|evening 13",
            Paint.Letters()
        );

        var last = LineOf("Last");
        ClickOn(last.X + 8, last.Y + 8);
        Frames(20);
        Thread.Sleep(260);
        ready();
        Ok(
            "calendar: the last days",
            Picked() is { Last: 7, Unit: TimeUnit.Days } && logs.Shown.Messages.Count > 0 && Paint.Letters().Contains("Last7days"),
            (Picked(), logs.Shown.Messages.Count)
        );
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32j-logs-last-days");
        var all = LineOf("Alltime");
        ClickOn(all.X + 8, all.Y + 8);
        ready();
        Ok("calendar: all of it", Picked().IsAll && Got().Contains("morning 4"), Picked());
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32k-logs-all");
    }
}
