using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed class LogWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private readonly StreamView stream;
    private readonly LogReader reader;
    private IDisposable? style;
    private string character = "";
    private readonly Calendar calendar;
    private List<DateTime> days = [];
    private Period period;
    private (int Many, TimeUnit Unit) last = (7, TimeUnit.Days);
    private string from = "",
        until = "",
        typing = "";
    private string words = "",
        findPerson = "",
        problem = "";
    private readonly HashSet<string> channels = [];
    private LogReader.Person? who;
    private LogReader.Result result = new([], [], [], false);
    private int asked,
        version;
    private string shown = "log:";
    private DateTime readAt = DateTime.MaxValue;
    private DateTime began;
    private float filled;

    // How full the bar is that shows now.
    public float Bar { get; private set; }
    private bool toToday,
        allDays,
        narrowed,
        regex,
        starred;
    private string mistake = "";
    private LogReader.Result? foundIn;
    private List<ChatMessage> found = [];
    private List<LogReader.Person>? learned;
    private (List<LogReader.Person> From, string Find) listedFor;
    private List<LogReader.Person> listed = [];

    public LogReader.Result Shown => result;

    public bool Reading => reader.Busy || readAt != DateTime.MaxValue;

    private bool Filtered => words.Length > 0 || channels.Count > 0 || who is not null || starred;

    public LogWindow(Plugin plugin)
        : base("Chat logs###MurmurLogs")
    {
        this.plugin = plugin;
        stream = new StreamView(plugin, "logs");
        reader = new LogReader(plugin.History);
        calendar = new Calendar(plugin);
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Dispose() => reader.Dispose();

    // From a popout it opens with that chat picked, which isn't kept for the next time.
    // With words to look for it opens on all days.
    public void OpenLogs(string conv = "", string find = "")
    {
        if (conv.Length > 0 || find.Length > 0 || narrowed)
        {
            // Or the first look at another character's logs would clear it again.
            character = plugin.Character;
            ClearFilters();
            if (Core.Convs.IsTell(conv) && Core.Convs.ReplyTarget(conv) is { } t)
                who = new LogReader.Person(t.Name, t.World);
            else if (Names.Tab(conv) is { } tab)
                channels.UnionWith(tab.From);
            else if (conv.Length > 0)
                channels.UnionWith(Core.Sources.All.Where(s => Core.Sources.Conv(s) == conv));
        }

        words = find.Length > 0 ? find : words;
        allDays = find.Length > 0;
        narrowed = conv.Length > 0 || find.Length > 0;
        if (IsOpen)
            Reload();
        IsOpen = true;
        BringToFront();
    }

    public override void OnOpen()
    {
        toToday = true;
        Reload();
    }

    public void Reload()
    {
        if (character != plugin.Character)
        {
            ClearFilters();
            toToday = true;
        }
        character = plugin.Character;
        days = plugin.History.Days(character);
        calendar.Fill(days);
        if (allDays)
            Pick(default);
        else if (toToday)
            Pick(days.Count > 0 ? Period.Day(days[0]) : default);
        toToday = allDays = false;
        problem = "";
        Read();
    }

    private void Pick(Period p, double wait = 0)
    {
        (period, problem) = (p, "");
        var newest = days.Count > 0 ? days[0] : DateTime.Today;
        var end = p.At(DateTime.Now).Until?.AddTicks(-1) ?? newest;
        calendar.Show(end < newest ? end : newest);
        Read(wait);
    }

    private IReadOnlyList<ChatMessage> Found()
    {
        if (!plugin.HidesTells)
            return result.Messages;
        if (!ReferenceEquals(foundIn, result))
            (foundIn, found) = (result, result.Messages.Where(m => !Core.Convs.IsTell(m.Conv)).ToList());
        return found;
    }

    private void ClearFilters()
    {
        (words, regex, starred) = ("", false, false);
        channels.Clear();
        who = null;
    }

    private void Read(double wait = 0) => readAt = DateTime.UtcNow.AddSeconds(wait);

    public override bool DrawConditions() => ChatWindow.GameReady && plugin.Config.Shown;

    public override void PreDraw()
    {
        BgAlpha = 1;
        Flags =
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse;
        var view = ImGui.GetMainViewport();
        (Size, SizeCondition) = (UI.Draw.WindowSize(600, 380), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints { MinimumSize = UI.Draw.WindowSize(430, 240), MaximumSize = new Vector2(3000, 2400) };
        var size = Size!.Value * ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowPos(Vector2.Max(view.Pos, view.Pos + ((view.Size - size) / 2)), ImGuiCond.FirstUseEver);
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
        if (character != plugin.Character)
            Reload();
        if (DateTime.UtcNow >= readAt)
        {
            readAt = DateTime.MaxValue;
            mistake = "";
            var pattern = regex && words.Length > 0 ? Core.Pattern.Read(words, out mistake) : null;
            if (mistake.Length > 0)
                reader.Stop();
            else
            {
                asked++;
                (began, filled) = (DateTime.UtcNow, 0);
                reader.Start(
                    new LogReader.Query(character, period.At(DateTime.Now), regex ? "" : words.Trim(), channels.ToHashSet(), who)
                    {
                        Pattern = pattern,
                        Starred = starred,
                        Named =
                            Names.Mask.On ? null
                            : pattern is null ? plugin.Nicknames.Like(words.Trim())
                            : plugin.Nicknames.Like(pattern.IsMatch),
                    }
                );
            }
        }

        if (reader.Take() is { } r)
        {
            result = r;
            shown = (words.Length > 0 ? "find:log:" : "log:") + asked;
            version++;
        }

        if (Names.Mask.On && !ReferenceEquals(learned, result.People))
        {
            learned = result.People;
            foreach (var p in learned)
                Names.Mask.Learn(p.Name, true);
        }

        var t = plugin.Theme;
        var full = ImGui.GetContentRegionAvail().X;
        var side = UI.Draw.Px(20);
        UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(0, UI.Draw.Px(2)), t.Accent, "Chat logs");
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + full - side);
        if (UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Close", side, UI.Draw.Px(12), t.Dim, t.Raise))
        {
            IsOpen = false;
            return;
        }

        Filters(full);

        var foot = ImGui.GetFrameHeight();
        var tall = ImGui.GetContentRegionAvail().Y - foot - UI.Draw.Px(6);
        var wide = UI.Draw.Px(161);
        var at = ImGui.GetCursorPos();
        var bar = PickerHeight > tall ? ImGui.GetStyle().ScrollbarSize : 0;
        using (var pick = ImRaii.Child("when", new Vector2(wide + bar, tall)))
            if (pick)
                When(wide);
        var x = wide + bar + UI.Draw.Px(12);
        var head = UI.Draw.Px(24);
        ImGui.SetCursorPos(at + new Vector2(x, 0));
        Heading(full - x);
        ImGui.SetCursorPos(at + new Vector2(x, head));
        LoadingBar(ImGui.GetCursorScreenPos(), full - x);
        stream.Grown = version;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero))
            stream.Draw(new Vector2(full - x, tall - head), shown, Found(), version, true, Empty());
        ImGui.SetCursorPos(at + new Vector2(0, tall + ImGui.GetStyle().ItemSpacing.Y));

        Footer(full, foot);
    }

    // Above the messages. Most of the time it is done before anyone could see it.
    private void LoadingBar(Vector2 at, float wide)
    {
        if (!reader.Busy || DateTime.UtcNow - began < TimeSpan.FromSeconds(0.25))
        {
            Bar = 0;
            return;
        }

        filled = Math.Max(filled, filled + ((reader.Done - filled) * Math.Min(1, ImGui.GetIO().DeltaTime * 10)));
        Bar = filled;
        var (t, dl) = (plugin.Theme, ImGui.GetWindowDrawList());
        var (from, size) = (at - new Vector2(0, UI.Draw.Px(4)), new Vector2(wide, UI.Draw.Px(3)));
        dl.AddRectFilled(from, from + size, t.Raise, size.Y / 2);
        if (wide * filled > size.Y)
            dl.AddRectFilled(from, from + size with { X = wide * filled }, t.Accent, size.Y / 2);
    }

    private string Empty() =>
        Reading ? "Reading…"
        : days.Count == 0
            ? plugin.Config.SaveHistory ? "Nothing saved yet"
                : "Chat isn't being saved. Turn it on in Settings, History."
        : starred && plugin.Stars.Count == 0 ? "No stars yet. Right-click a message to give it one."
        : Filtered && !period.IsAll ? "Nothing here. Try All time."
        : Filtered ? "Nothing found"
        : "Nothing here";

    private void Filters(float full)
    {
        var each = Math.Min(UI.Draw.Px(150), full * 0.3f);
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var small = UI.Draw.Px(28);
        ImGui.SetNextItemWidth(full - (2 * (each + gap)) - (2 * (small + gap)));
        if (ImGui.InputTextWithHint("##words", regex ? "Search with a pattern" : "Search the logs", ref words, 300))
            Read(0.25);

        ImGui.SameLine();
        if (Lit(".*", regex, small))
        {
            regex = !regex;
            Read();
        }
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Search with regex");

        ImGui.SameLine();
        if (Lit("##starred", starred, small))
        {
            starred = !starred;
            // They can be from any day.
            if (starred && !period.IsAll)
                Pick(default);
            else
                Read();
        }
        var (star, corner) = (plugin.Theme, ImGui.GetItemRectMin());
        UI.Draw.Icon(FontAwesomeIcon.Star, corner + (ImGui.GetItemRectSize() / 2), starred ? star.On : star.Dim, UI.Draw.Px(11));
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Only starred messages");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(each);
        var picked =
            channels.Count == 0 ? "All channels"
            : channels.Count == 1 ? Names.Source(channels.First())
            : $"{channels.Count} channels";
        using (var c = ImRaii.Combo("##channels", picked, ImGuiComboFlags.HeightLarge))
            if (c)
            {
                if (ImGui.Selectable("All channels", channels.Count == 0))
                {
                    channels.Clear();
                    Read();
                }
                foreach (var s in Core.Sources.All.Where(s => result.Channels.Contains(s) || channels.Contains(s)))
                {
                    var on = channels.Contains(s);
                    using var colour = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Colour(Core.Sources.Conv(s)));
                    if (!ImGui.Checkbox($"{Names.Source(s)}##{s}", ref on))
                        continue;
                    if (on)
                        channels.Add(s);
                    else
                        channels.Remove(s);
                    Read();
                }
            }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(each);
        var at = ImGui.GetCursorScreenPos() + ImGui.GetStyle().FramePadding;
        var chosen = who is null ? "Everyone" : NameOf(who);
        using (var c = ImRaii.Combo("##people", Names.Mask.On ? "" : chosen, ImGuiComboFlags.HeightLarge))
            if (c)
            {
                if (ImGui.IsWindowAppearing())
                {
                    findPerson = "";
                    ImGui.SetKeyboardFocusHere();
                }
                ImGui.SetNextItemWidth(UI.Draw.Px(170));
                ImGui.InputTextWithHint("##person", "Find a player", ref findPerson, 40);
                if (ImGui.Selectable("Everyone", who is null))
                {
                    who = null;
                    Read();
                }
                var find = findPerson.Trim();
                if (listedFor != (result.People, find))
                {
                    listedFor = (result.People, find);
                    listed = result.People.FindAll(p =>
                        NameOf(p).Contains(find, StringComparison.OrdinalIgnoreCase)
                        || (!p.Me && p.Name.Contains(find, StringComparison.OrdinalIgnoreCase))
                    );
                }

                OnlySeen(listed, One);
            }

        if (Names.Mask.On)
            UI.Draw.Text(at, plugin.Theme.Ink, chosen);
    }

    private void One(LogReader.Person p)
    {
        if (UI.Draw.Option(NameOf(p), p.Name + p.World, who == p))
        {
            who = p;
            Read();
        }
        if (Names.Mask.On || p.World.Length == 0 || p.World == plugin.HomeWorld)
            return;
        ImGui.SameLine();
        ImGui.TextDisabled(p.World);
    }

    // Years of chat have more players and days in them than can be drawn every frame.
    private static void OnlySeen<T>(List<T> all, Action<T> draw)
    {
        var clip = new ImGuiListClipper();
        clip.Begin(all.Count, ImGui.GetTextLineHeightWithSpacing());
        while (clip.Step())
            for (var i = clip.DisplayStart; i < clip.DisplayEnd; i++)
                draw(all[i]);
        clip.End();
    }

    private static string NameOf(LogReader.Person p) => p.Me ? "You" : Names.Person(p.Name, p.World);

    private bool Lit(string text, bool on, float width)
    {
        var t = plugin.Theme;
        using var colour = ImRaii
            .PushColor(ImGuiCol.Text, on ? t.On : t.Dim)
            .Push(ImGuiCol.Button, t.Accent, on)
            .Push(ImGuiCol.ButtonHovered, t.Accent, on);
        using var pad = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, ImGui.GetStyle().FramePadding.Y));
        return ImGui.Button(text, new Vector2(width, 0));
    }

    private static float PickerHeight => (4 * ImGui.GetFrameHeightWithSpacing()) + Calendar.Height + UI.Draw.Px(8);

    private void When(float width)
    {
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var half = MathF.Floor((width - gap) / 2);
        if (Lit("All time", period.IsAll, half))
            Pick(default);
        ImGui.SameLine();
        if (Lit("Today", period.OneDay == DateTime.Today, half))
            Pick(Period.Day(DateTime.Today));

        var word = UI.Draw.Px(38);
        var number = UI.Draw.Px(40);
        var changed = Lit("Last", period.Last > 0, word);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(number);
        if (ImGui.InputInt("##many", ref last.Many, 0))
        {
            last.Many = Math.Clamp(last.Many, 1, 9999);
            changed = true;
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width - word - number - (2 * gap));
        using (var units = ImRaii.Combo("##unit", last.Unit.ToString().ToLowerInvariant()))
            if (units)
                foreach (var unit in Enum.GetValues<TimeUnit>())
                    if (ImGui.Selectable(unit.ToString().ToLowerInvariant(), unit == last.Unit))
                        (last.Unit, changed) = (unit, true);
        if (changed)
            Pick(new Period { Last = last.Many, Unit = last.Unit }, 0.25);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(4));
        var at = ImGui.GetCursorPos();
        if (calendar.Draw(width, ref period))
        {
            problem = "";
            Read();
        }

        ImGui.SetCursorPos(at + new Vector2(0, Calendar.Height + UI.Draw.Px(4)));
        Moment("From", "The start", ref from, false, width);
        Moment("To", "Now", ref until, true, width);
    }

    private void Moment(string label, string hint, ref string text, bool end, float width)
    {
        var room = UI.Draw.Px(38);
        var part = period.At(DateTime.Now);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(label);
        ImGui.SameLine(room);
        ImGui.SetNextItemWidth(width - room);
        if (typing != label)
            text = Period.Text(end ? part.Until : part.From, end, DateTime.Now, plugin.Config.Clock24);
        ImGui.InputTextWithHint("##" + label, hint, ref text, 40, ImGuiInputTextFlags.AutoSelectAll);
        if (ImGui.IsItemActive())
        {
            typing = label;
            return;
        }

        if (typing != label)
            return;
        typing = "";
        if (!ImGui.IsItemDeactivatedAfterEdit())
            return;
        if (!Period.Read(text, end, DateTime.Now, out var moment))
        {
            problem = "Write a date like 28 Dec or 28 Dec 20:00";
            return;
        }

        // The other one gives way when it no longer fits.
        part = end ? new Period(part.From, moment) : new Period(moment, part.Until);
        if (part.From >= part.Until)
            part = end ? new Period(null, moment) : new Period(moment, null);
        Pick(part);
    }

    private void Heading(float width)
    {
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        var at = ImGui.GetCursorPos();
        var middle = ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(8), (side - ImGui.GetTextLineHeight()) / 2);
        var name = period.Name(DateTime.Now, plugin.Config.Clock24);
        if (period.OneDay is { } day)
        {
            UI.Draw.Text(middle, t.Ink, UI.Draw.Fit(name, width - (2 * side) - UI.Draw.Px(16)));
            // The newest is first.
            Go("back", FontAwesomeIcon.ChevronLeft, "Previous day", days.Find(d => d < day), 2);
            Go("on", FontAwesomeIcon.ChevronRight, "Next day", days.FindLast(d => d > day), 1);
            return;
        }

        var top = Found().Count > 0 && stream.TopDay is { } seen ? DayName(seen, DateTime.Today) : "";
        var room = UI.Draw.Size(top).X;
        UI.Draw.Text(middle, t.Ink, UI.Draw.Fit(name, width - room - UI.Draw.Px(28)));
        UI.Draw.Text(middle + new Vector2(width - room - UI.Draw.Px(20), 0), t.Dim, top);

        void Go(string id, FontAwesomeIcon icon, string tip, DateTime to, int place)
        {
            if (to == default)
                return;
            ImGui.SetCursorPos(at + new Vector2(width - (place * side) - UI.Draw.Px(6), 0));
            if (UI.Draw.IconButton(id, icon, tip, side, UI.Draw.Px(10), t.Dim, t.Raise))
                Pick(Period.Day(to));
        }
    }

    public static string DayName(DateTime d, DateTime today) =>
        d == today ? "Today"
        : d == today.AddDays(-1) ? "Yesterday"
        : d.ToString(d.Year == today.Year ? "ddd d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    private void Footer(float full, float height)
    {
        var at = ImGui.GetCursorPos();
        var n = Found().Count;
        var text =
            problem.Length > 0 ? problem
            : mistake.Length > 0 ? mistake
            : Reading ? "Reading…"
            : result.More ? $"The newest {n:N0} messages"
            : n == 1 ? "1 message"
            : $"{n:N0} messages";
        UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(0, (height - ImGui.GetTextLineHeight()) / 2), plugin.Theme.Dim, text);

        var pad = ImGui.GetStyle().FramePadding.X * 2;
        var x = full - ImGui.CalcTextSize("Open as text").X - pad;
        ImGui.SetCursorPos(at + new Vector2(x, 0));
        using (ImRaii.Disabled(n == 0 || Reading))
            if (ImGui.Button("Open as text"))
                OpenAsText();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Opens in your text editor");
        if (!Filtered)
            return;
        ImGui.SetCursorPos(at + new Vector2(x - ImGui.CalcTextSize("Clear filters").X - pad - ImGui.GetStyle().ItemSpacing.X, 0));
        if (ImGui.Button("Clear filters"))
        {
            ClearFilters();
            Read();
        }
    }

    private static string Covered(ChatMessage m)
    {
        var (mask, tell) = (Names.Mask, Core.Convs.IsTell(m.Conv));
        return mask.Plain(
            LogReader.AsText(
                new ChatMessage
                {
                    Time = m.Time,
                    Type = m.Type,
                    Mine = m.Mine,
                    Body = m.Body,
                    Name = mask.Name(m.Name),
                    Text = StreamView.TextOf(m),
                    Conv = tell ? "tell:" + mask.Name(Core.Convs.ReplyTarget(m.Conv)!.Name) : m.Conv,
                },
                Names.Source(m.Source)
            )
        );
    }

    private void OpenAsText()
    {
        problem = "";
        try
        {
            Func<string, string, string>? nickname = plugin.Config.NicknamesInText ? plugin.Nicknames.Of : null;
            UI.Draw.OpenFile(
                plugin.History.WriteText(
                    Found().Select(m => Names.Mask.On ? Covered(m) : LogReader.AsText(m, Names.Source(m.Source), nickname))
                )
            );
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not open the chat log as text");
            problem = "Couldn't open it as text";
        }
    }
}
