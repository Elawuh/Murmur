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
    public const uint OnlineDot = 0xFF7AD16E;

    private readonly Plugin plugin;
    private readonly StreamView stream;
    private IDisposable? style;
    private readonly Shrinker shrink;
    private ChatSearch choosing;
    private string popup = "";
    private (string Name, string World) who;
    private bool hasId,
        recruits;
    private bool? elsewhere;
    private float height;
    private bool docked;
    private ItemPayload? item;
    private ChatMessage? message;
    private Place? place;
    private string placeNote = "";
    private bool leftDuty;
    private DateTime keepUntil;
    private string fullView = Convs.Home;
    private readonly Dictionary<string, float> middles = [];
    private readonly ImGuiWindowClass own = Screens.Class(0x4D740000);
    public Func<bool> InDuty = () =>
        Svc.Condition[ConditionFlag.BoundByDuty]
        && Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(Svc.ClientState.TerritoryType) is { ContentFinderCondition.RowId: > 0 } z
        && !Crowds.Contains(z.TerritoryIntendedUse.RowId);

    // Duties only by name, full of people talking: Gold Saucer, the Diadem, Eureka, ocean fishing, Bozja, the island, Cosmic Exploration, the Occult Crescent.
    private static readonly uint[] Crowds = [23, 26, 41, 46, 47, 48, 49, 60, 61];
    private float fade = 1;
    private DateTime lastHover = DateTime.UtcNow;
    private int lastFrame = -10,
        tuckedFrame = -10;
    private ChatMessage? newFrom;
    private System.Action? copySelected,
        toPicture,
        toPins;

    // More than one where the same thing was said several times.
    private List<ChatMessage> behind = [];
    private readonly TellPicker tells;
    private string? nickname;
    private string alt = "";
    private bool altWrong;

    private (Vector2 At, Vector2 Size)? putBack;

    private bool Small => plugin.Config.InDutyLayout;

    public ChatInput Input { get; }

    public ChatSearch Search { get; }

    public string View { get; private set; } = Convs.Home;

    public Vector2 At { get; private set; }

    public float Width { get; private set; }

    public float Height => height;

    public uint Key { get; private set; }

    // With the popouts that are docked to it.
    public (Vector2 At, Vector2 Size) Whole => With(false);

    // The same, also while they have faded out.
    public (Vector2 At, Vector2 Size) Room => With(true);

    private (Vector2 At, Vector2 Size) With(bool steady)
    {
        var p = plugin.Panels;
        var before = new Vector2(p.Beside(DockSide.Left, steady), p.Beside(DockSide.Above, steady));
        var after = new Vector2(p.Beside(DockSide.Right, steady), p.Beside(DockSide.Below, steady));
        return (At - before, new Vector2(Width, height) + before + after);
    }

    public float Fade => fade;

    public bool CanFocus => ImGui.GetFrameCount() - lastFrame <= 2;

    // Hidden with its own button. The game's chat stays away, and Enter or an answer brings ours back.
    public bool Tucked { get; private set; }

    // Said in Home since it was minimised. Tells have a count of their own.
    public int Missed { get; private set; }

    public bool Ready => CanFocus || (Tucked && ImGui.GetFrameCount() - tuckedFrame <= 2);

    public static bool GameReady =>
        Svc.ClientState.IsLoggedIn && !Svc.Condition[ConditionFlag.BetweenAreas] && !Svc.Condition[ConditionFlag.BetweenAreas51];

    public bool InUse =>
        Input.Active
        || (DateTime.UtcNow - lastHover).TotalSeconds < 0.5
        || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

    public ChatWindow(Plugin plugin)
        : base("Murmur###MurmurMain")
    {
        this.plugin = plugin;
        stream = new StreamView(plugin, "stream");
        stream.Box = Input = new ChatInput(plugin);
        (shrink, row, tells) = (new Shrinker(plugin), new ToolRow(plugin), new TellPicker(plugin));
        Search = choosing = new ChatSearch(plugin);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    // Inside another plugin's window the mouse belongs to that one.
    private bool LetsThrough => plugin.Config.ClickThrough && !docked;

    public void Wake() => lastHover = DateTime.UtcNow;

    // Hidden, or on its way to or from there.
    public bool Away => Tucked || shrink.Moving;

    private void Tuck()
    {
        Search.Close();
        Input.Rest();
        if (!CanFocus || docked || !shrink.Leave())
            Hide();
    }

    private void Hide()
    {
        Tucked = true;
        Missed = 0;
        tuckedFrame = ImGui.GetFrameCount();
    }

    public void Untuck()
    {
        shrink.Grow(Tucked && !docked);
        Tucked = false;
        Wake();
    }

    public void Ask(string question) => popup = question;

    public void AskWho(ChatSearch on) => (choosing, popup) = (on, "people");

    public void WhileTucked()
    {
        tuckedFrame = ImGui.GetFrameCount();
        DrawPopups();
    }

    // Bigger text can make the window grow past the edge of the screen. The new font takes a moment to load.
    public void KeepOnScreen() => keepUntil = DateTime.UtcNow.AddSeconds(3);

    public override bool DrawConditions() => plugin.Config.Shown && GameReady && !Tucked;

    public override void PreDraw()
    {
        var idle =
            plugin.Config.FadeWhenIdle
            && !Input.Active
            && !Input.HasText
            && !Search.Finding
            && (DateTime.UtcNow - lastHover).TotalSeconds > plugin.Config.IdleSeconds;
        fade += ((idle ? 0 : 1) - fade) * Math.Min(1, ImGui.GetIO().DeltaTime * (idle ? 4 : 14));
        if (fade < 0.01f)
            fade = 0;
        BgAlpha = 0;
        (Size, SizeCondition) = (UI.Draw.WindowSize(400, 285), ImGuiCond.FirstUseEver);
        var switched = SwitchLayout();
        // Not before that, or the small chat would get the smallest size of the big one.
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = Small ? UI.Draw.WindowSize(220, 100) : UI.Draw.WindowSize(290, 190),
            MaximumSize = new Vector2(3000, 2400),
        };
        if (putBack is { } p)
        {
            ImGui.SetNextWindowPos(p.At, ImGuiCond.Always);
            (Size, SizeCondition) = (p.Size / Math.Max(0.1f, Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale), ImGuiCond.Always);
            putBack = null;
        }
        else if (!switched)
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
        if (plugin.Config.IsLocked(null))
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        // Other plugins dock with it the ImGui way. Popouts have a class of their own, and leave that to us.
        var mine = own;
        ImGui.SetNextWindowClass(ref mine);
        if (shrink.Leaving)
            Flags |= ImGuiWindowFlags.NoInputs;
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

        ImGui.SetNextWindowPos(Screens.Keep(pos, size), ImGuiCond.Always);
        // Through the window's own size: Dalamud sets that one last, and scales it.
        Size = size / Math.Max(0.1f, Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
        SizeCondition = ImGuiCond.Always;
        return true;
    }

    public override void PostDraw()
    {
        if (LetsThrough)
        {
            ClickThrough.Apply(WindowName, ClickThrough.Takes(row.Through.At, new Vector2(row.Through.Side)) || stream.TakesMouse);
            if (ClickThrough.Hovers(At, new Vector2(Width, height)))
                Wake();
        }

        if (shrink.Step(WindowName, plugin.Bubble.Spot + new Vector2(UI.Draw.Px(17), UI.Draw.Px(25))))
            Hide();
        style?.Dispose();
        style = null;
    }

    // To the corner it first came up in, no bigger than the screen.
    public void PutBack()
    {
        if (docked || Width <= 0)
            return;
        var view = ImGui.GetMainViewport();
        var size = Vector2.Min(new Vector2(Width, height), view.Size);
        var at = Vector2.Max(view.Pos, view.Pos + new Vector2(20, view.Size.Y - size.Y - UI.Draw.Px(55)));
        at = Vector2.Min(at, view.Pos + view.Size - size);
        putBack = (at, size);
        (At, Width, height) = (at, size.X, size.Y);
    }

    public void Shift(Vector2 by)
    {
        if (docked || by == Vector2.Zero)
            return;
        At += by;
        putBack = (At, new Vector2(Width, height));
    }

    // The round corners of a part: the chat itself, or what is docked to that side of it.
    public ImDrawFlags Corners(DockSide part)
    {
        var (panels, side) = (plugin.Panels, plugin.Side);
        var (left, right) = (panels.Beside(DockSide.Left) > 0, panels.Beside(DockSide.Right) > 0);
        bool Free(DockSide a, bool aEnd, DockSide b, bool bEnd) => !panels.Reaches(a, aEnd) && !panels.Reaches(b, bEnd);
        bool Open(DockSide a, bool end) => !panels.Reaches(a, end, true);
        var list = side.Tab.Length > 0 && side.DrawConditions();
        var (topLeft, topRight, lowLeft, lowRight) = part switch
        {
            DockSide.Left => (Open(DockSide.Above, false), false, Open(DockSide.Below, false), false),
            DockSide.Right => (false, Open(DockSide.Above, true), false, Open(DockSide.Below, true)),
            DockSide.Above => (true, true, false, false),
            DockSide.Below => (false, false, true, true),
            _ => (
                Free(DockSide.Left, false, DockSide.Above, false),
                Free(DockSide.Right, false, DockSide.Above, true),
                Free(DockSide.Left, true, DockSide.Below, false),
                Free(DockSide.Right, true, DockSide.Below, true)
            ),
        };
        // The list from the side tabs comes after whatever is docked there.
        if (list && side.OnLeft && part == (left ? DockSide.Left : DockSide.Middle))
            (topLeft, lowLeft) = (false, lowLeft && !side.Full);
        if (list && !side.OnLeft && part == (right ? DockSide.Right : DockSide.Middle))
            (topRight, lowRight) = (false, lowRight && !side.Full);
        var round =
            (topLeft ? ImDrawFlags.RoundCornersTopLeft : 0)
            | (topRight ? ImDrawFlags.RoundCornersTopRight : 0)
            | (lowLeft ? ImDrawFlags.RoundCornersBottomLeft : 0)
            | (lowRight ? ImDrawFlags.RoundCornersBottomRight : 0);
        return round == 0 ? ImDrawFlags.RoundCornersNone : round;
    }

    private static ImDrawFlags Only(ImDrawFlags round, ImDrawFlags some) =>
        (round & some) is var left && left == 0 ? ImDrawFlags.RoundCornersNone : left;

    public void Reset()
    {
        View = Convs.Home;
        Search.Close();
        Input.Reset();
        if (plugin.Config.EnterOpens.TryGetValue("", out var first) && Every().Contains(first) && plugin.Panels.For(first) is null)
            Open(first);
    }

    public void ShowEnd() => stream.ScrollToEnd();

    public void Open(string conv)
    {
        plugin.Store.ShowTell(conv);
        plugin.Unnoticed.Opened(conv);
        if (plugin.TellsAtHome && conv == Convs.Home)
            foreach (var tell in plugin.Store.Tells)
                plugin.Unnoticed.Opened(tell);
        if (plugin.TellsAtHome && Convs.IsTell(conv))
        {
            Open(Convs.Home);
            if (Names.ReplyTarget(conv) is { } to)
                Input.SetTarget(to);
            return;
        }

        if (conv != View && (plugin.Panels.Raise(conv) || plugin.Panels.Show(conv, false)))
            return;
        var changed = View != conv;
        if (changed)
            Input.Leave(View);
        View = conv;
        Search.Close();
        if (changed)
            newFrom = null;
        See();
        plugin.Previews.Seen(conv);
        if (changed && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } friend)
            plugin.Online.Look(friend.Name, friend.World);
        var own = Names.ReplyTarget(conv);
        // Among all tells, to whoever was last.
        if (conv == plugin.Config.Tells.Key() && Input.Target.Chan != Chan.Tell && plugin.Store.Tells.FirstOrDefault() is { } last)
            own = Convs.ReplyTarget(last);
        if (Input.Returning(conv, own) is { } t && (Input.Target.Conv != t.Conv || Convs.IsTab(conv) || own is null))
            Input.SetTarget(t);
    }

    private void See()
    {
        if (plugin.Store.MarkRead(View) is { } first)
            newFrom = first;
    }

    private bool Notice(Vector2 local, float width)
    {
        if (plugin is { OtherChatActive: true, HideChatTwoWarning: false })
            Notice(
                local,
                width,
                "Chat 2 is on too",
                "Turn it off",
                "Opens your plugin list",
                () => UI.Draw.OpenInstaller("Chat 2"),
                () => plugin.HideChatTwoWarning = true
            );
        else if (plugin.NewVersion is { } version)
            Notice(local, width, $"Murmur {version} is out", "Update", "Opens the plugin installer", UI.Draw.OpenUpdates, () =>
            {
                plugin.Config.HiddenUpdate = version;
                plugin.SavePlaces();
            });
        else
            return false;
        return true;
    }

    private void Notice(Vector2 local, float width, string text, string button, string tip, System.Action press, System.Action hide)
    {
        var t = plugin.Theme;
        var (gap, tall, side) = (UI.Draw.Px(8), UI.Draw.Px(28), UI.Draw.Px(20));
        ImGui.SetCursorPos(local + new Vector2(gap, 0));
        var at = ImGui.GetCursorScreenPos();
        var box = new Vector2(width - (gap * 2), tall);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + box, t.Accent, UI.Draw.Px(7));
        var middle = (tall - ImGui.GetTextLineHeight()) / 2;
        var word = UI.Draw.Size(button).X;
        var x = box.X - side - UI.Draw.Px(4);

        ImGui.SetCursorPos(local + new Vector2(gap + x, (tall - side) / 2));
        if (UI.Draw.IconButton("noticex", FontAwesomeIcon.Times, "Hide this", side, UI.Draw.Px(11), t.On, Theme.Mix(t.Accent, t.On, 0.2f)))
            hide();

        x -= word + UI.Draw.Px(20);
        ImGui.SetCursorPos(local + new Vector2(gap + x, UI.Draw.Px(4)));
        var from = ImGui.GetCursorScreenPos();
        var size = new Vector2(word + UI.Draw.Px(14), tall - UI.Draw.Px(8));
        if (ImGui.InvisibleButton("notice", size))
            press();
        var over = ImGui.IsItemHovered();
        if (over)
            UI.Draw.Tip(tip);
        ImGui.GetWindowDrawList().AddRectFilled(from, from + size, over ? Theme.Mix(t.On, t.Accent, 0.2f) : t.On, UI.Draw.Px(5));
        UI.Draw.Text(from + new Vector2(UI.Draw.Px(7), (size.Y - ImGui.GetTextLineHeight()) / 2), t.Accent, button);
        UI.Draw.Text(at + new Vector2(UI.Draw.Px(9), middle), t.On, UI.Draw.Fit(text, x - UI.Draw.Px(14)));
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

        Untuck();
        if (target is not null)
        {
            Input.SetTarget(target);
            Input.Meant();
        }
        if (text.Length > 0)
            Input.StartCommand(text);
        else
            Input.Focus();
        plugin.Summon();
    }

    public void ShowOnly(string name, string world)
    {
        Untuck();
        Search.ShowOnly(name, world);
    }

    public bool TellFromHome(Target to)
    {
        if (!plugin.Config.TellFromHome || View != Convs.Home)
            return false;
        Untuck();
        Input.ReplyTo(to);
        plugin.Summon();
        return true;
    }

    public void Answer(string conv)
    {
        Open(conv);
        if (View == conv)
        {
            Untuck();
            Input.Focus();
        }
        else if (plugin.Panels.For(conv) is { Typing: true } p)
            p.Input.Focus();
        else if (Names.ReplyTarget(conv) is { } target)
            Focus(target, "");
    }

    // Opens what was chosen for Enter with that key held, ready to type.
    public bool EnterTo(string with)
    {
        var opens = plugin.Config.EnterOpens;
        // The small chat in duties has a tab of its own.
        if (!opens.TryGetValue(with, out var chosen) || (with.Length == 0 && Small && chosen != Configuration.LastWindow))
            return false;
        // Not a tell from another day, unless asked for: it is easily written to by mistake.
        var last = plugin.LoggedInAt is { } since ? plugin.Store.LastTell(since) : null;
        if ((Writable(chosen, last) ?? Writable(opens.GetValueOrDefault(Configuration.Otherwise + with), OlderTell())) is not { } conv)
            return false;
        if (conv == Configuration.LastWindow)
        {
            // Without that popout it is the main window.
            if (!plugin.Panels.TypeAgain())
                Focus(null, "");
            return true;
        }

        plugin.Summon();
        if (conv == View && plugin.Panels.For(conv) is null)
            Focus(null, "");
        else
            Answer(conv);
        return true;
    }

    private string? OlderTell() =>
        plugin.Actions.ReplyTo() is { } who && Convs.Tell(who.Name, who.World) is var conv && !plugin.Store.Closed.ContainsKey(conv)
            ? conv
            : null;

    // The chat itself, when it is there and has somewhere to type.
    private string? Writable(string? conv, string? tell)
    {
        if (conv == Convs.AnyTell)
            return tell;
        if (conv == Configuration.LastWindow)
            return conv;
        if (conv is null || !Every().Contains(conv))
            return null;
        // A popout with nowhere to type, and no channel to write to from here.
        return plugin.Panels.For(conv) is { Typing: false } && Names.ReplyTarget(conv) is null ? null : conv;
    }

    public void OpenPlayer(string name, string world)
    {
        who = (name, world);
        hasId = GameActions.CharacterId(name, world) > 0;
        recruits = plugin.Config.ListingMenu && GameActions.Recruits(name, world);
        elsewhere = GameActions.Elsewhere(name, world);
        popup = "player";
    }

    public void OpenGameMenu(string name, string world)
    {
        if (!GameActions.HasGameMenu(name, world))
        {
            OpenPlayer(name, world);
            return;
        }
        GameActions.OpenGameMenu(name, world, Taken(), ImGui.GetMousePos());
    }

    public List<(Vector2 At, Vector2 Size)> Taken()
    {
        var all = plugin.Panels.Taken();
        if (DrawConditions())
            all.Add((At, new Vector2(Width, height)));
        if (plugin.Side.DrawConditions())
            all.Add(plugin.Side.Drawn);
        return all;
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

    public void OpenMessage(
        ChatMessage m,
        System.Action? selected = null,
        System.Action? picture = null,
        System.Action? pins = null,
        List<ChatMessage>? all = null
    )
    {
        message = m;
        (copySelected, toPicture, toPins, behind) = (selected, picture, pins, all ?? [m]);
        popup = "message";
    }

    public bool Shows(ChatMessage m) =>
        CanFocus && !Search.On && (plugin.Store.Covers(View, m.Conv, m.Kind) || (View == Convs.Mentions && MessageStore.IsMention(m)));

    // To where a message was said, also if that is in a popout.
    public void GoTo(ChatMessage m)
    {
        var place = plugin.PlaceOf(m);
        if (plugin.TellsAtHome && Convs.IsTell(place))
            place = Convs.Home;
        Open(place);
        if (plugin.Panels.For(place) is { } panel)
            panel.GoTo(m);
        else
            stream.GoTo(m);
    }

    public void OnReceived(ChatMessage m)
    {
        if (m.Mine && Shows(m))
            newFrom = null;
        else if (Shows(m) && stream.Missed(m))
            newFrom = m;
        if (m.Mine || m.Quiet || Shows(m) || plugin.IsPopped(m) || (m.Conv is Convs.Log or Convs.Battle && m.Own.Length == 0))
            return;
        plugin.Store.MarkUnread(m);
        if (Tucked && plugin.Store.InHome(m.Kind) && !Convs.IsTell(m.Conv))
            Missed++;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.ChatWindow);
        lastFrame = ImGui.GetFrameCount();
        At = ImGui.GetWindowPos();
        Width = ImGui.GetWindowWidth();
        height = ImGui.GetWindowHeight();
        docked = ImGui.IsWindowDocked();
        Key = ImGuiP.GetCurrentWindow().ID;
        if (DateTime.UtcNow < keepUntil && !ImGui.IsWindowDocked())
        {
            var view = ImGui.GetWindowViewport();
            ImGui.SetWindowPos(Vector2.Clamp(At, view.Pos, Vector2.Max(view.Pos, view.Pos + view.Size - new Vector2(Width, height))));
        }
        var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        if (hovered || Input.Active)
            lastHover = DateTime.UtcNow;

        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var size = ImGui.GetWindowSize();
        var rail = Small ? 0 : UI.Draw.Px(36);
        var a = plugin.Config.Opacity * fade;
        var round = UI.Draw.Px(12);
        var corners = Corners(DockSide.Middle);
        if (Small)
            dl.AddRectFilled(At, At + size, Theme.Alpha(t.Bg, a), round, corners);
        else
            dl.AddRectFilled(
                At + new Vector2(rail, 0),
                At + size,
                Theme.Alpha(t.Bg, a),
                round,
                Only(corners, ImDrawFlags.RoundCornersRight)
            );
        if (!Small)
            dl.AddRectFilled(
                At,
                At + new Vector2(rail, size.Y),
                Theme.Alpha(t.Side, a),
                round,
                Only(corners, ImDrawFlags.RoundCornersLeft)
            );
        if (plugin.Flashes(View))
            t.Flash(plugin.Config.FlashWindow, dl, At, At + size, fade, round, corners);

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
            var warn = Notice(new Vector2(rail, head), w) ? UI.Draw.Px(34) : 0;
            ImGui.SetCursorPos(new Vector2(rail, head + warn));
            var area = new Vector2(w, Math.Max(UI.Draw.Px(30), size.Y - head - warn - below));
            if (!Search.DrawFound(stream, area, View == Convs.Battle))
            {
                stream.NewFrom = newFrom;
                stream.Draw(
                    area,
                    View,
                    plugin.Older.With(View),
                    plugin.Store.Version(View),
                    Convs.IsMixed(View),
                    Names.Tab(View) is { From.Count: 0 } ? "Right-click the tab to pick its channels"
                        : View == Convs.Novice && !plugin.Standing.Now.InNovice
                            ? "You're not in the Novice Network. The arrow at the top joins it"
                        : View == Convs.Mentions ? "Nobody has said your name or a highlighted word yet"
                        : plugin.HidesTells && Convs.IsTell(View) ? "Tells are hidden along with the names"
                        : "Nothing here yet"
                );
                See();
                if (hovered || Input.Active)
                    plugin.Looking(View, Input.Active);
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

        DropSpot();
        DrawPopups();
    }

    private void DrawHeader(float width, float height)
    {
        var t = plugin.Theme;
        var origin = ImGui.GetCursorPos();
        var side = UI.Draw.Px(22);
        var y = origin.Y + ((height - side) / 2);
        var x = DrawTools(origin, width, height);
        var left = origin.X + UI.Draw.Px(10);
        var line = UI.Draw.Top(origin.Y + (height / 2));
        if (Small && !Search.On && View != plugin.Config.DutyView)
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
        if (Search.On)
        {
            Search.DrawTitle(x - left - UI.Draw.Px(6), View == Convs.Battle ? "Search the battle log" : "Search all your chat", fade);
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
