using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow : Window
{
    private readonly Plugin plugin;
    private IDisposable? style;
    private string newWord = "";
    private bool confirmDelete;
    private string editing = "";
    private bool confirmTab;

    public static readonly FontAwesomeIcon[] Icons =
    [
        FontAwesomeIcon.Star,
        FontAwesomeIcon.Heart,
        FontAwesomeIcon.Comments,
        FontAwesomeIcon.Users,
        FontAwesomeIcon.Shield,
        FontAwesomeIcon.Crown,
        FontAwesomeIcon.Bolt,
        FontAwesomeIcon.Fire,
        FontAwesomeIcon.Moon,
        FontAwesomeIcon.Sun,
        FontAwesomeIcon.Leaf,
        FontAwesomeIcon.Paw,
        FontAwesomeIcon.Cat,
        FontAwesomeIcon.Feather,
        FontAwesomeIcon.Gem,
        FontAwesomeIcon.Coins,
        FontAwesomeIcon.Dice,
        FontAwesomeIcon.Music,
        FontAwesomeIcon.GlassCheers,
        FontAwesomeIcon.Coffee,
        FontAwesomeIcon.Map,
        FontAwesomeIcon.Hammer,
        FontAwesomeIcon.Book,
        FontAwesomeIcon.Bookmark,
        FontAwesomeIcon.HandPaper,
        FontAwesomeIcon.Link,
        FontAwesomeIcon.Phone,
        FontAwesomeIcon.Gamepad,
        FontAwesomeIcon.Camera,
        FontAwesomeIcon.Tshirt,
        FontAwesomeIcon.Magic,
        FontAwesomeIcon.Terminal,
    ];

    public SettingsWindow(Plugin plugin)
        : base(
            "Murmur settings###MurmurSettings",
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        )
    {
        this.plugin = plugin;
        help = new HelpPage(plugin);
    }

    private readonly Dictionary<string, float> tall = [];

    public override void PreDraw()
    {
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.FramePadding, new Vector2(UI.Draw.Px(4), UI.Draw.Px(3)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(8), UI.Draw.Px(4)))
                .Push(ImGuiStyleVar.ItemInnerSpacing, new Vector2(UI.Draw.Px(4)))
                .Push(ImGuiStyleVar.IndentSpacing, UI.Draw.Px(21))
        );

        // At first as wide as all the tabs, and never bigger than the screen.
        var scale = Math.Max(0.1f, ImGuiHelpers.GlobalScale);
        var view = ImGui.GetMainViewport();
        var room = view.Size * new Vector2(0.96f, 0.88f) / scale;
        var s = ImGui.GetStyle();
        var tabs = Pages.Sum(p => ImGui.CalcTextSize(p.Name).X + (s.FramePadding.X * 2) + s.ItemInnerSpacing.X + 1);
        var first = UI.Draw.WindowSize(540, 520);
        first.X = Math.Max(first.X, (tabs + (s.WindowPadding.X * 2)) / scale);
        first = Vector2.Min(first, room);
        (Size, SizeCondition) = (first, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(view.Pos + ((view.Size - (first * scale)) / 2), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints { MinimumSize = Vector2.Min(UI.Draw.WindowSize(380, 240), room), MaximumSize = room };
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void OnClose() => confirmDelete = confirmTab = codeShown = helping = false;

    public override void OnOpen() => find = person = "";

    private readonly HelpPage help;
    private bool helping;

    public void OpenPages()
    {
        IsOpen = true;
        (find, helping) = ("", false);
        BringToFront();
    }

    public void OpenHelp()
    {
        OpenPages();
        helping = true;
    }

    private void Check(string label, ref bool value, string help = "", Action? changed = null)
    {
        Learn(label, help);
        if (ImGui.Checkbox(label, ref value))
        {
            changed?.Invoke();
            plugin.Save();
        }
        PointAt(label);
        if (help.Length > 0 && ImGui.IsItemHovered())
            UI.Draw.Tip(help);
    }

    private void Label(string s)
    {
        Learn(s);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(s);
        PointAt(s);
        ImGui.SameLine(UI.Draw.Px(130));
    }

    private void Section(string name)
    {
        section = name;
        Learn(name);
        // The first one is at the top already.
        if (ImGui.GetCursorPosY() > UI.Draw.Px(10))
            ImGui.Dummy(new Vector2(0, UI.Draw.Px(8)));
        UI.Draw.Words(name, plugin.Theme.Accent);
        PointAt(name);
        ImGui.Separator();
    }

    private bool Button(string label)
    {
        Learn(label);
        var hit = ImGui.Button(label);
        PointAt(label);
        return hit;
    }

    private void Slider(string label, ref int value, int min, int max, string format)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        if (ImGui.SliderInt("##" + label, ref value, min, max, format))
            value = Math.Clamp(value, min, max);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
    }

    private void Number(string label, ref int value, int max, int step, string unit)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(110));
        ImGui.InputInt("##" + label, ref value, step);
        value = Math.Clamp(value, 0, max);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        ImGui.SameLine();
        ImGui.TextDisabled(unit);
    }

    private void NeedsChat2Off()
    {
        if (plugin.OtherChatActive)
            ImGui.TextDisabled("Not while Chat 2 is on.");
    }

    private bool Choice(string label, bool on)
    {
        using var c = ImRaii
            .PushColor(ImGuiCol.Button, plugin.Theme.Accent, on)
            .Push(ImGuiCol.ButtonHovered, plugin.Theme.Accent, on)
            .Push(ImGuiCol.Text, plugin.Theme.On, on);
        return ImGui.Button(label);
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.Settings);
        DrawPages();
    }

    private void DrawPages()
    {
        var c = plugin.Config;
        if (Searching(c))
            return;
        if (helping)
        {
            using var pages = Scrolling("help");
            if (pages)
                help.Draw();
            return;
        }

        using var tabs = ImRaii.TabBar("tabs", ImGuiTabBarFlags.FittingPolicyScroll);
        if (!tabs)
            return;
        var to = open;
        foreach (var (name, draw) in Pages)
            Page(name, draw, name == to);
        open = "";

        void Page(string name, Action<Configuration> draw, bool select)
        {
            using var t = ImRaii.TabItem(name, select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            if (!t)
                return;
            drawing = name;
            using var scroll = Scrolling(name);
            if (scroll)
                draw(c);
        }
    }

    // What's above it stays in place.
    private static ImRaii.ChildDisposable Scrolling(string name) =>
        ImRaii.Child(name, Vector2.Zero, false, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.HorizontalScrollbar);

    private static float LongestList => UI.Draw.Px(190);

    // A list that has grown long scrolls by itself, so what's below it stays in reach.
    private void LongList(string name, Action draw)
    {
        var most = LongestList;
        if (tall.GetValueOrDefault(name) <= most)
        {
            Measured();
            return;
        }

        using var scroll = ImRaii.Child(name, new Vector2(ImGui.GetContentRegionAvail().X, most), false, ImGuiWindowFlags.NoBackground);
        if (scroll)
            Measured();

        void Measured()
        {
            var top = ImGui.GetCursorPosY();
            draw();
            tall[name] = ImGui.GetCursorPosY() - top;
        }
    }

    private void StartOwn(Configuration c)
    {
        if (c.MyTheme.Bg == 0)
            c.MyTheme = plugin.Theme.Copy();
        c.Theme = Theme.OwnName;
        plugin.Restyle();
        plugin.Save();
    }

    private static void Flow(ref float used, string label, float line)
    {
        var w = ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2) + ImGui.GetStyle().ItemSpacing.X;
        if (used > 0 && used + w < line)
            ImGui.SameLine();
        else
            used = 0;
        used += w;
    }

    private string? oldChat;
    private bool importing;

    private void ImportPart(Configuration c)
    {
        oldChat ??= string.Join(" and ", plugin.OldChat.Found());
        if (oldChat.Length == 0 || !c.SaveHistory || plugin.Character.Length == 0)
            return;
        ImGui.Spacing();
        using (ImRaii.Disabled(plugin.OldChat.Busy))
            if (Button("Import older chat"))
                plugin.ImportOldChat();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(
                $"From {oldChat}. Their files aren't changed."
                    + (c.HistoryDays > 0 || c is { TellsApart: true, TellDays: > 0 } ? "\nOnly as far back as you keep chat." : "")
            );
        if (plugin.OldChat.Status is { Length: > 0 } status)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(status);
        }

        // The new days can be scrolled to and searched at once.
        if (importing && !plugin.OldChat.Busy)
        {
            plugin.Older.Forget();
            plugin.Logs.Reload();
        }
        importing = plugin.OldChat.Busy;
    }

    private void TextNicknames(Configuration c) => Check("Nicknames in \"Open as text\"", ref c.NicknamesInText, "Before their real name.");

    private void HistoryPage(Configuration c)
    {
        Section("Saving");
        Check("Save chat", ref c.SaveHistory, "On this PC only, with drafts.");
        Number("Keep for", ref c.HistoryDays, 3650, 1, "days (0 = forever)");
        Check("Keep tells separately", ref c.TellsApart, "Older ones go when the game starts.");
        if (c.TellsApart)
            Number("Keep tells for", ref c.TellDays, 3650, 1, "days (0 = forever)");
        Number("Load at login", ref c.LoadLines, 10000, 100, "messages");

        Section("Saved chat");
        TextNicknames(c);
        ImportPart(c);
        if (Button("Open chat logs"))
            plugin.Logs.OpenLogs();
        ImGui.SameLine();
        if (!confirmDelete)
        {
            if (Button("Delete saved chat"))
                confirmDelete = true;
            return;
        }

        ImGui.NewLine();
        ImGui.TextUnformatted("Delete saved chat for all characters? This can't be undone.");
        if (Choice("Delete", true))
        {
            plugin.OldChat.Cancel();
            plugin.History.DeleteAll();
            plugin.Stars.Open(plugin.Character);
            plugin.Store.Clear();
            plugin.CloseSearches();
            c.Drafts.Clear();
            plugin.Save();
            plugin.Logs.Reload();
            confirmDelete = false;
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            confirmDelete = false;
    }
}
