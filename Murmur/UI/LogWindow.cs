using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Store;

namespace Murmur.UI;

public sealed class LogWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private readonly StreamView stream;
    private readonly LogReader reader;
    private IDisposable? style;
    private string character = "";
    private List<DateTime> days = [];
    private DateTime? day;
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
    private bool toToday,
        allDays,
        narrowed,
        regex;
    private string mistake = "";
    private LogReader.Result? foundIn;
    private List<ChatMessage> found = [];
    private List<LogReader.Person>? learned;
    private (List<LogReader.Person> From, string Find) listedFor;
    private List<LogReader.Person> listed = [];

    public LogReader.Result Shown => result;

    public bool Reading => reader.Busy || readAt != DateTime.MaxValue;

    private bool Filtered => words.Length > 0 || channels.Count > 0 || who is not null;

    public LogWindow(Plugin plugin)
        : base("Chat logs###MurmurLogs")
    {
        this.plugin = plugin;
        stream = new StreamView(plugin, "logs");
        reader = new LogReader(plugin.History);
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
        if (toToday || (day is { } d && !days.Contains(d)))
            day = days.Count > 0 ? days[0] : null;
        if (allDays)
            day = null;
        toToday = allDays = false;
        problem = "";
        Read();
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
        (words, regex) = ("", false);
        channels.Clear();
        who = null;
    }

    private void Read(double wait = 0) => readAt = DateTime.Now.AddSeconds(wait);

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
        if (character != plugin.Character)
            Reload();
        if (DateTime.Now >= readAt)
        {
            readAt = DateTime.MaxValue;
            mistake = "";
            var pattern = regex && words.Length > 0 ? Core.Pattern.Read(words, out mistake) : null;
            if (mistake.Length > 0)
                reader.Stop();
            else
            {
                asked++;
                reader.Start(
                    new LogReader.Query(character, day, regex ? "" : words.Trim(), channels.ToHashSet(), who) { Pattern = pattern }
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
        var wide = UI.Draw.Px(104);
        using (var list = ImRaii.Child("days", new Vector2(wide, tall)))
            if (list)
                Days();
        ImGui.SameLine();
        stream.Grown = version;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero))
            stream.Draw(new Vector2(full - wide - UI.Draw.Px(6), tall), shown, Found(), version, true, Empty());

        Footer(full, foot);
    }

    private string Empty() =>
        Reading ? "Reading…"
        : days.Count == 0
            ? plugin.Config.SaveHistory ? "Nothing saved yet"
                : "Chat isn't being saved. Turn it on in Settings, History."
        : Filtered && day is not null ? "Nothing on this day. Try All days."
        : Filtered ? "Nothing found"
        : "Nothing here";

    private void Filters(float full)
    {
        var each = Math.Min(UI.Draw.Px(150), full * 0.3f);
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var small = UI.Draw.Px(28);
        ImGui.SetNextItemWidth(full - (2 * (each + gap)) - small - gap);
        if (ImGui.InputTextWithHint("##words", regex ? "Search with a pattern" : "Search the logs", ref words, regex ? 300 : 80))
            Read(0.25);

        ImGui.SameLine();
        using (
            ImRaii
                .PushColor(ImGuiCol.Text, regex ? plugin.Theme.On : plugin.Theme.Dim)
                .Push(ImGuiCol.Button, plugin.Theme.Accent, regex)
                .Push(ImGuiCol.ButtonHovered, plugin.Theme.Accent, regex)
        )
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, ImGui.GetStyle().FramePadding.Y)))
            if (ImGui.Button(".*", new Vector2(small, 0)))
            {
                regex = !regex;
                Read();
            }
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Regex: search with a pattern\nsold .* \\d+ gil finds \"sold for 500 gil\"");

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
                    listed = result.People.FindAll(p => (p.Me ? "You" : p.Name).Contains(find, StringComparison.OrdinalIgnoreCase));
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

    private static string NameOf(LogReader.Person p) => p.Me ? "You" : Names.Mask.Name(p.Name);

    private void Days()
    {
        if (ImGui.Selectable("All days", day is null))
        {
            day = null;
            Read();
        }
        OnlySeen(days, One);

        void One(DateTime d)
        {
            if (ImGui.Selectable($"{DayName(d, DateTime.Today)}##{d:yyyyMMdd}", day == d))
            {
                day = d;
                Read();
            }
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
            UI.Draw.Tip("Opens what is shown here in your text editor");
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
            UI.Draw.OpenFile(
                plugin.History.WriteText(Found().Select(m => Names.Mask.On ? Covered(m) : LogReader.AsText(m, Names.Source(m.Source))))
            );
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not open the chat log as text");
            problem = "Couldn't open it as text";
        }
    }
}
