using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;

namespace Murmur.UI;

public sealed partial class ChatWindow : Window
{
    private const uint OnlineDot = 0xFF7AD16E,
        AwayDot = 0xFF4FB4F0;

    private readonly Plugin plugin;
    private readonly StreamView stream;
    private IDisposable? style;
    private bool finding;
    private bool focusFind;
    private string query = "",
        searched = "";
    private List<ChatMessage> found = [];
    private int foundVersion;
    private string popup = "";
    private (string Name, string World) who;
    private bool hasId;
    private (string Name, string World)? only;
    private List<ChatMessage> theirs = [];
    private int theirsAt = -1;
    private float height;
    private ItemPayload? item;
    private ChatMessage? message;
    private Place? place;
    private string placeNote = "";
    private bool leftDuty;
    private DateTime keepUntil;
    private string fullView = Convs.Home;
    public Func<bool> InDuty = () =>
        Svc.Condition[ConditionFlag.BoundByDuty]
        && Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(Svc.ClientState.TerritoryType) is { ContentFinderCondition.RowId: > 0 } z
        && !Crowds.Contains(z.TerritoryIntendedUse.RowId);

    // Duties only by name, full of people talking: Gold Saucer, the Diadem, Eureka, ocean fishing, Bozja, the island, Cosmic Exploration, the Occult Crescent.
    private static readonly uint[] Crowds = [23, 26, 41, 46, 47, 48, 49, 60, 61];
    private float fade = 1;
    private DateTime lastHover = DateTime.Now;
    private int lastFrame = -10;
    private ChatMessage? newFrom;
    private System.Action? toPicture;
    private string alt = "";
    private bool altWrong;

    private bool Small => plugin.Config.InDutyLayout;

    public ChatInput Input { get; }

    public string View { get; private set; } = Convs.Home;

    public Vector2 At { get; private set; }

    public float Width { get; private set; }

    public float Height => height;

    public float Fade => fade;

    public bool CanFocus => ImGui.GetFrameCount() - lastFrame <= 2;

    public static bool GameReady =>
        Svc.ClientState.IsLoggedIn && !Svc.Condition[ConditionFlag.BetweenAreas] && !Svc.Condition[ConditionFlag.BetweenAreas51];

    public bool InUse =>
        Input.Active
        || (DateTime.Now - lastHover).TotalSeconds < 0.5
        || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

    public ChatWindow(Plugin plugin)
        : base("Murmur###MurmurMain")
    {
        this.plugin = plugin;
        stream = new StreamView(plugin, "stream");
        Input = new ChatInput(plugin);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Wake() => lastHover = DateTime.Now;

    // Bigger text can make the window grow past the edge of the screen. The new font takes a moment to load.
    public void KeepOnScreen() => keepUntil = DateTime.Now.AddSeconds(3);

    public override bool DrawConditions() => plugin.Config.Shown && GameReady;

    public override void PreDraw()
    {
        var idle =
            plugin.Config.FadeWhenIdle
            && !Input.Active
            && !Input.HasText
            && !finding
            && (DateTime.Now - lastHover).TotalSeconds > plugin.Config.IdleSeconds;
        fade += ((idle ? 0 : 1) - fade) * Math.Min(1, ImGui.GetIO().DeltaTime * (idle ? 4 : 14));
        if (fade < 0.01f)
            fade = 0;
        BgAlpha = 0;
        (Size, SizeCondition) = (UI.Draw.WindowSize(400, 285), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = Small ? UI.Draw.WindowSize(220, 100) : UI.Draw.WindowSize(290, 190),
            MaximumSize = new Vector2(3000, 2400),
        };
        if (!SwitchLayout())
            ImGui.SetNextWindowPos(
                ImGui.GetMainViewport().Pos + new Vector2(20, Math.Max(60, ImGui.GetMainViewport().Size.Y - UI.Draw.Px(340))),
                ImGuiCond.FirstUseEver
            );
        Flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoFocusOnAppearing;
        if (plugin.Config.Locked)
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        style = new Stack2(plugin.Theme.Push(UI.Draw.Scale), ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero));
    }

    private bool SwitchLayout()
    {
        var c = plugin.Config;
        var duty = InDuty();
        if (!duty)
            leftDuty = false;
        var want = duty && c.DutyMode && !leftDuty;
        if (want == Small)
            return false;
        var view = ImGui.GetMainViewport();
        var (pos, size) = want ? (c.DutyPos, c.DutySize) : (c.FullPos, c.FullSize);
        if (Width > 0 && want)
            (c.FullPos, c.FullSize) = (At, new Vector2(Width, height));
        else if (Width > 0)
            (c.DutyPos, c.DutySize) = (At, new Vector2(Width, height));
        c.InDutyLayout = want;
        if (want)
        {
            fullView = View;
            Open(c.DutyView);
        }
        else if (View == c.DutyView)
            Open(fullView);
        plugin.Save();
        if (size.X <= 0)
        {
            if (!want || Width <= 0)
                return false;
            size = new Vector2(Math.Min(Width, UI.Draw.Px(300)), Math.Min(height, UI.Draw.Px(150)));
            pos = At + new Vector2(0, height - size.Y);
        }

        var most = Vector2.Max(view.Pos, view.Pos + view.Size - size);
        ImGui.SetNextWindowPos(Vector2.Clamp(pos, view.Pos, most), ImGuiCond.Always);
        // Through the window's own size: Dalamud sets that one last, and scales it.
        Size = size / Math.Max(0.1f, Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
        SizeCondition = ImGuiCond.Always;
        return true;
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public void Reset()
    {
        View = Convs.Home;
        CloseFind();
        Input.Reset();
    }

    public void ShowEnd() => stream.ScrollToEnd();

    public void Open(string conv)
    {
        plugin.Store.ShowTell(conv);
        if (conv != View && (plugin.Panels.Raise(conv) || plugin.Panels.Show(conv, false)))
            return;
        var changed = View != conv;
        if (changed)
            Input.Leave(View);
        View = conv;
        CloseFind();
        if (changed)
            newFrom = null;
        See();
        plugin.Previews.Seen(conv);
        if (changed && plugin.Config.OnlineDots && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } friend)
            plugin.Online.Look(friend.Name, friend.World);
        if (
            Input.Returning(conv, Names.ReplyTarget(conv)) is { } t
            && (Input.Target.Conv != t.Conv || Convs.IsTab(conv) || Names.ReplyTarget(conv) is null)
        )
            Input.SetTarget(t);
    }

    private void See()
    {
        if (plugin.Store.MarkRead(View == Convs.Home ? [View, .. Convs.HomeSet(plugin.Store.Linkshells)] : [View]) is { } first)
            newFrom = first;
    }

    private void ChatTwoWarning(Vector2 local, float width)
    {
        var t = plugin.Theme;
        var (gap, tall, side) = (UI.Draw.Px(8), UI.Draw.Px(28), UI.Draw.Px(20));
        ImGui.SetCursorPos(local + new Vector2(gap, 0));
        var at = ImGui.GetCursorScreenPos();
        var box = new Vector2(width - (gap * 2), tall);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + box, t.Accent, UI.Draw.Px(7));
        var middle = (tall - ImGui.GetTextLineHeight()) / 2;
        const string button = "Turn it off";
        var word = UI.Draw.Size(button).X;
        var x = box.X - side - UI.Draw.Px(4);

        ImGui.SetCursorPos(local + new Vector2(gap + x, (tall - side) / 2));
        if (UI.Draw.IconButton("chat2x", FontAwesomeIcon.Times, "Hide this", side, UI.Draw.Px(11), t.On, Theme.Mix(t.Accent, t.On, 0.2f)))
            plugin.HideChatTwoWarning = true;

        x -= word + UI.Draw.Px(20);
        ImGui.SetCursorPos(local + new Vector2(gap + x, UI.Draw.Px(4)));
        var from = ImGui.GetCursorScreenPos();
        var size = new Vector2(word + UI.Draw.Px(14), tall - UI.Draw.Px(8));
        if (ImGui.InvisibleButton("chat2off", size))
            UI.Draw.OpenInstaller("Chat 2");
        var over = ImGui.IsItemHovered();
        if (over)
            UI.Draw.Tip("Opens your plugin list");
        ImGui.GetWindowDrawList().AddRectFilled(from, from + size, over ? Theme.Mix(t.On, t.Accent, 0.2f) : t.On, UI.Draw.Px(5));
        UI.Draw.Text(from + new Vector2(UI.Draw.Px(7), (size.Y - ImGui.GetTextLineHeight()) / 2), t.Accent, button);
        UI.Draw.Text(at + new Vector2(UI.Draw.Px(9), middle), t.On, UI.Draw.Fit("Chat 2 is on too", x - UI.Draw.Px(14)));
    }

    public void Focus(Target? target, string text)
    {
        if (text == "/r ")
        {
            if (plugin.Actions.ReplyTo() is { } r)
                target = new Target(Chan.Tell, 0, r.Name, r.World);
            else
                Input.Fail("Nobody has sent you a tell yet.");
            text = "";
        }

        if (target is { Chan: Chan.Tell } && text.Length == 0 && plugin.PanelFor(target) is { } panel)
        {
            plugin.Summon();
            plugin.Panels.Raise(target.Conv);
            panel.Input.Focus();
            return;
        }

        if (target is { Chan: Chan.Tell } && text.Length == 0 && plugin.Panels.Show(target.Conv, true))
            return;

        if (target is not null)
        {
            Input.SetTarget(target);
            Input.Meant();
        }
        if (text.Length > 0)
            Input.StartCommand(text);
        else
            Input.Focus();
        lastHover = DateTime.Now;
        plugin.Summon();
    }

    public void ShowOnly(string name, string world)
    {
        CloseFind();
        only = (name, world);
        theirsAt = -1;
    }

    public void Answer(string conv)
    {
        Open(conv);
        if (View == conv)
            Input.Focus();
        else if (plugin.Panels.For(conv) is { Typing: true } p)
            p.Input.Focus();
        else if (Names.ReplyTarget(conv) is { } target)
            Focus(target, "");
    }

    public void OpenPlayer(string name, string world)
    {
        who = (name, world);
        hasId = GameActions.CharacterId(name, world) > 0;
        popup = "player";
    }

    public void OpenGameMenu(string name, string world)
    {
        if (!GameActions.HasGameMenu(name, world))
        {
            OpenPlayer(name, world);
            return;
        }
        GameActions.OpenGameMenu(name, world, new Vector4(At, At.X + Width, At.Y + height), ImGui.GetMousePos().Y);
    }

    public void OpenPlace(Place p)
    {
        place = p;
        placeNote = "";
        popup = "place";
    }

    public void OpenItem(ItemPayload i)
    {
        item = i;
        popup = "item";
    }

    public void OpenMessage(ChatMessage m, System.Action? picture = null)
    {
        message = m;
        toPicture = picture;
        popup = "message";
    }

    public bool Shows(ChatMessage m) =>
        CanFocus
        && !finding
        && only is null
        && (plugin.Store.Covers(View, m.Conv, m.Source) || (View == Convs.Home && Convs.InHome(m.Conv)));

    public void OnReceived(ChatMessage m)
    {
        if (m.Mine && Shows(m))
            newFrom = null;
        if (m.Mine || m.Quiet || Shows(m) || plugin.IsPopped(m) || m.Conv is Convs.Log or Convs.Battle)
            return;
        plugin.Store.MarkUnread(m);
    }

    public override void Draw()
    {
        lastFrame = ImGui.GetFrameCount();
        At = ImGui.GetWindowPos();
        Width = ImGui.GetWindowWidth();
        height = ImGui.GetWindowHeight();
        if (DateTime.Now < keepUntil && !ImGui.IsWindowDocked())
        {
            var view = ImGui.GetWindowViewport();
            ImGui.SetWindowPos(Vector2.Clamp(At, view.Pos, Vector2.Max(view.Pos, view.Pos + view.Size - new Vector2(Width, height))));
        }
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) || Input.Active)
            lastHover = DateTime.Now;

        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var size = ImGui.GetWindowSize();
        var rail = Small ? 0 : UI.Draw.Px(36);
        var a = plugin.Config.Opacity * fade;
        var round = UI.Draw.Px(12);
        var joined = plugin.Side.Tab.Length > 0;
        if (Small)
            dl.AddRectFilled(At, At + size, Theme.Alpha(t.Bg, a), round);
        else
            dl.AddRectFilled(
                At + new Vector2(rail, 0),
                At + size,
                Theme.Alpha(t.Bg, a),
                round,
                !joined || plugin.Side.OnLeft ? ImDrawFlags.RoundCornersRight
                    : plugin.Side.Full ? ImDrawFlags.RoundCornersNone
                    : ImDrawFlags.RoundCornersBottomRight
            );
        if (!Small)
            dl.AddRectFilled(
                At,
                At + new Vector2(rail, size.Y),
                Theme.Alpha(t.Side, a),
                round,
                !joined || !plugin.Side.OnLeft ? ImDrawFlags.RoundCornersLeft
                    : plugin.Side.Full ? ImDrawFlags.RoundCornersNone
                    : ImDrawFlags.RoundCornersBottomLeft
            );

        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero))
        {
            ImGui.SetCursorPos(new Vector2(0, UI.Draw.Px(4)));
            if (!Small)
                DrawRail(rail, size.Y - UI.Draw.Px(8));

            var w = size.X - rail;
            var head = UI.Draw.Px(Small ? 24 : 28);
            ImGui.SetCursorPos(new Vector2(rail, 0));
            DrawHeader(w, head);

            var bar = plugin.ServerBar.Height();
            var below = Input.Height(w) + bar;
            var warn = plugin is { OtherChatActive: true, HideChatTwoWarning: false } ? UI.Draw.Px(34) : 0;
            if (warn > 0)
                ChatTwoWarning(new Vector2(rail, head), w);
            ImGui.SetCursorPos(new Vector2(rail, head + warn));
            var area = new Vector2(w, Math.Max(UI.Draw.Px(30), size.Y - head - warn - below));
            if (only is { } p)
            {
                if (theirsAt != plugin.Store.Total)
                    (theirs, theirsAt) = (plugin.Store.From(plugin.Alts.Everyone(p.Name, p.World), 1000), plugin.Store.Total);
                stream.Draw(area, $"only:{p.Name}@{p.World}", theirs, theirsAt, true, "Nothing from them yet");
            }
            else if (finding && query.Trim().Length > 0)
            {
                Search();
                stream.Draw(area, "find:" + searched, found, foundVersion, true, "No messages match");
            }
            else
            {
                stream.NewFrom = newFrom;
                stream.Draw(
                    area,
                    View,
                    plugin.Store.Get(View),
                    plugin.Store.Version(View),
                    View == Convs.Home || Convs.IsTab(View),
                    Names.Tab(View) is { From.Count: 0 } ? "Right-click the tab to pick its channels"
                        : View == Convs.Novice && !plugin.Standing.Now.InNovice
                            ? "You're not in the Novice Network. The arrow at the top joins it"
                        : plugin.HidesTells && Convs.IsTell(View) ? "Tells are hidden along with the names"
                        : "Nothing here yet"
                );
                See();
            }

            ImGui.SetCursorPos(new Vector2(rail, size.Y - below));
            using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, Math.Max(0.001f, fade)))
                Input.Draw(w, fade);
            if (bar > 0)
            {
                ImGui.SetCursorPos(new Vector2(rail, size.Y - bar - UI.Draw.Px(3)));
                plugin.ServerBar.Draw(w, fade);
            }
        }

        DrawPopups();
    }

    private void Search()
    {
        var q = query.Trim();
        if (q == searched && foundVersion >= 0)
            return;
        searched = q;
        found = plugin.Store.Search(q, 500, View == Convs.Battle);
        foundVersion++;
    }

    private void CloseFind()
    {
        finding = false;
        query = searched = "";
        only = null;
        theirs = [];
        found = [];
    }

    private void DrawHeader(float width, float height)
    {
        var t = plugin.Theme;
        var origin = ImGui.GetCursorPos();
        var side = UI.Draw.Px(22);
        var y = origin.Y + ((height - side) / 2);
        var x = origin.X + width - side - UI.Draw.Px(5);
        ImGui.SetCursorPos(new Vector2(x, y));
        if (
            UI.Draw.IconButton(
                "find",
                finding || only is not null ? FontAwesomeIcon.Times : FontAwesomeIcon.Search,
                only is not null ? "Show everyone again"
                    : finding ? "Close search"
                    : "Search messages",
                side,
                UI.Draw.Px(12),
                t.Dim,
                t.Raise,
                fade
            )
        )
        {
            if (finding || only is not null)
                CloseFind();
            else
                finding = focusFind = true;
        }

        if (Small && !finding)
        {
            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            if (
                UI.Draw.IconButton(
                    "full",
                    FontAwesomeIcon.ExpandAlt,
                    "Full chat for the rest of this duty",
                    side,
                    UI.Draw.Px(11),
                    t.Dim,
                    t.Raise,
                    fade
                )
            )
                leftDuty = true;
        }

        if (!finding && !Small)
        {
            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            if (
                UI.Draw.IconButton(
                    "only",
                    FontAwesomeIcon.Filter,
                    "Show only one player",
                    side,
                    UI.Draw.Px(12),
                    only is null ? t.Dim : t.Accent,
                    t.Raise,
                    fade
                )
            )
                popup = "people";
        }

        if (!finding && !Small && only is null && View is not (Convs.Home or Convs.Log or Convs.Battle))
        {
            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            if (UI.Draw.IconButton("pop", FontAwesomeIcon.ExternalLinkAlt, "Pop out", side, UI.Draw.Px(12), t.Dim, t.Raise, fade))
                TogglePop(View);
        }

        if (!finding && !Small && only is null)
        {
            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            if (UI.Draw.IconButton("duel", FontAwesomeIcon.Dice, "Death roll", side, UI.Draw.Px(12), t.Dim, t.Raise, fade))
                plugin.Duel.Open();

            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            var away = plugin.Standing.Now.Away;
            if (
                UI.Draw.IconButton(
                    "afk",
                    FontAwesomeIcon.Moon,
                    away ? "You're marked as away. Click to be back" : "Mark yourself as away",
                    side,
                    UI.Draw.Px(12),
                    away ? t.Accent : t.Dim,
                    t.Raise,
                    fade
                ) && plugin.Outbox.Send(away ? "/afk off" : "/afk on", Target.Say) is { } problem
            )
                Input.Fail(problem);

            // These tabs have a button more. In a narrow window the name needs the room.
            var extra = View == Convs.Novice || (View == Convs.Party && plugin.Standing.Now.InParty);
            if (!extra || width > UI.Draw.Px(290))
            {
                x -= side + UI.Draw.Px(2);
                ImGui.SetCursorPos(new Vector2(x, y));
                if (UI.Draw.IconButton("logs", FontAwesomeIcon.Book, "Chat logs", side, UI.Draw.Px(11), t.Dim, t.Raise, fade))
                    plugin.Logs.OpenLogs();
            }

            x -= side + UI.Draw.Px(2);
            ImGui.SetCursorPos(new Vector2(x, y));
            var hiding = plugin.Config.HideNames;
            if (
                UI.Draw.IconButton(
                    "names",
                    FontAwesomeIcon.UserSecret,
                    hiding ? "Names are hidden. Click to show them" : "Hide names, for a screenshot",
                    side,
                    UI.Draw.Px(12),
                    hiding ? t.Accent : t.Dim,
                    t.Raise,
                    fade
                )
            )
                plugin.HideNames(!hiding);

            if (View == Convs.Party && plugin.Standing.Now.InParty)
            {
                x -= side + UI.Draw.Px(2);
                ImGui.SetCursorPos(new Vector2(x, y));
                if (UI.Draw.IconButton("party", FontAwesomeIcon.SignOutAlt, "Leave the party…", side, UI.Draw.Px(12), t.Dim, t.Raise, fade))
                    popup = "leaveparty";
            }

            if (View == Convs.Novice)
            {
                x -= side + UI.Draw.Px(2);
                ImGui.SetCursorPos(new Vector2(x, y));
                var inside = plugin.Standing.Now.InNovice;
                if (
                    UI.Draw.IconButton(
                        "novice",
                        inside ? FontAwesomeIcon.SignOutAlt : FontAwesomeIcon.SignInAlt,
                        inside ? "Leave the Novice Network…" : "Join the Novice Network",
                        side,
                        UI.Draw.Px(12),
                        inside ? t.Dim : t.Accent,
                        t.Raise,
                        fade
                    )
                )
                {
                    if (inside)
                        popup = "leave";
                    else
                        plugin.Standing.JoinNovice();
                }
            }
        }

        var left = origin.X + UI.Draw.Px(10);
        var line = origin.Y + ((height - ImGui.GetTextLineHeight()) / 2);
        if (Small && !finding && only is null && View != plugin.Config.DutyView)
        {
            ImGui.SetCursorPos(new Vector2(origin.X + UI.Draw.Px(4), y));
            if (
                UI.Draw.IconButton(
                    "back",
                    FontAwesomeIcon.ChevronLeft,
                    "Back to " + Names.Of(plugin.Config.DutyView),
                    side,
                    UI.Draw.Px(10),
                    t.Dim,
                    t.Raise,
                    fade
                )
            )
                Open(plugin.Config.DutyView);
            left = origin.X + UI.Draw.Px(28);
        }

        ImGui.SetCursorPos(new Vector2(left, line));
        if (finding)
        {
            if (focusFind)
            {
                ImGui.SetKeyboardFocusHere();
                focusFind = false;
            }
            ImGui.SetNextItemWidth(x - left - UI.Draw.Px(4));
            using var c = ImRaii.PushColor(ImGuiCol.FrameBg, 0u).Push(ImGuiCol.FrameBgHovered, 0u).Push(ImGuiCol.FrameBgActive, 0u);
            using var s = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero);
            ImGui.InputTextWithHint("##find", View == Convs.Battle ? "Search the battle log" : "Search all loaded messages", ref query, 80);
            return;
        }

        if (only is { } p)
        {
            UI.Draw.Text(
                ImGui.GetCursorScreenPos(),
                Theme.Alpha(plugin.Config.NameColours ? t.NameColour(p.Name) : t.Accent, fade),
                UI.Draw.Fit(
                    "Only " + Names.Mask.Name(p.Name) + (plugin.Alts.Of(p.Name, p.World) is null ? "" : " and alts"),
                    x - left - UI.Draw.Px(6)
                )
            );
            return;
        }

        UI.Draw.Text(
            ImGui.GetCursorScreenPos(),
            Theme.Alpha(t.Colour(Names.ColourOf(View)), fade),
            UI.Draw.Fit(Names.Of(View), x - left - UI.Draw.Px(6))
        );
    }

    internal sealed class Stack2(IDisposable a, IDisposable b) : IDisposable
    {
        public void Dispose()
        {
            b.Dispose();
            a.Dispose();
        }
    }
}
