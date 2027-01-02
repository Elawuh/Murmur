using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    private void DrawRail(float width, float height)
    {
        using var _ = plugin.Cost.Of(Part.Tabs);
        using var child = ImRaii.Child(
            "rail",
            new Vector2(width, height),
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar
        );
        if (!child)
            return;
        var t = plugin.Theme;
        var side = UI.Draw.Px(28);
        var x = (width - side) / 2;
        var settingsY = ImGui.GetWindowHeight() - side;
        using (
            var list = ImRaii.Child(
                "list",
                new Vector2(width, settingsY - UI.Draw.Px(2)),
                false,
                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar
            )
        )
        {
            if (list)
            {
                var tabs = Rail().ToList();
                var (from, tall) = (ImGui.GetWindowPos(), ImGui.GetWindowHeight());
                OutOfView? up = ImGui.GetScrollY() > 1 ? Beyond(tabs, y => y < from.Y + UI.Draw.Px(11)) : null;
                OutOfView? down =
                    ImGui.GetScrollY() < ImGui.GetScrollMaxY() - 1 ? Beyond(tabs, y => y > from.Y + tall - UI.Draw.Px(11)) : null;
                // Before the tabs under them, so that these get the click.
                onArrow = false;
                if (up is { } above)
                    Jump(from, false, above);
                if (down is { } below)
                    Jump(from + new Vector2(0, tall), true, below);
                foreach (var row in TabFolders.Rows(tabs, plugin.InBar()))
                {
                    if (row.Hidden)
                    {
                        // Its folder stands in for it.
                        middles[row.Conv] = middles[row.Folder!.Key()];
                        continue;
                    }

                    ImGui.SetCursorPosX(x);
                    if (row.IsHead)
                        FolderButton(row.Folder!, tabs.Where(row.Folder!.Tabs.Contains).ToList(), side);
                    else
                        RailButton(row.Conv, side);
                }

                ImGui.SetCursorPosX(x);
                if (UI.Draw.IconButton("new", FontAwesomeIcon.Plus, "New tab, note or tell", side, UI.Draw.Px(10), t.Dim, t.Raise, fade))
                    AskNew();

                if (up is { } a)
                    More(from, false, a);
                if (down is { } b)
                    More(from + new Vector2(0, tall), true, b);
            }
        }

        ImGui.SetCursorPos(new Vector2(x, settingsY));
        if (UI.Draw.IconButton("settings", FontAwesomeIcon.SlidersH, "Settings", side, UI.Draw.Px(14), t.Dim, t.Raise, fade))
            plugin.Settings.Toggle();
    }

    private OutOfView Beyond(List<string> tabs, Func<float, bool> hidden)
    {
        var there = new OutOfView();
        foreach (var c in tabs)
            if (middles.TryGetValue(c, out var y) && hidden(y))
                there.Add(plugin, c);
        return there;
    }

    private static (Vector2 At, Vector2 Size) ArrowSpot(Vector2 edge, bool down, string count)
    {
        var size = new Vector2(UI.Draw.Px(28), count.Length > 0 ? UI.Draw.Size(count, true).Y + UI.Draw.Px(2) : UI.Draw.Px(11));
        return (edge + new Vector2(UI.Draw.Px(4), down ? -size.Y : 0), size);
    }

    // To the next tab where something waits, or else just further along.
    private void Jump(Vector2 edge, bool down, OutOfView there)
    {
        var before = ImGui.GetCursorPos();
        var (at, size) = ArrowSpot(edge, down, there.Count);
        ImGui.SetCursorScreenPos(at);
        var hit = ImGui.InvisibleButton(down ? "further" : "back", size);
        if (ImGui.IsItemHovered())
        {
            onArrow = true;
            UI.Draw.Tip(there.Tip(down));
        }
        ImGui.SetCursorPos(before);
        if (!hit)
            return;
        if (there.Next(down) is { } next)
        {
            Open(next);
            reveal = next;
        }
        else
            ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY() + (ImGui.GetWindowHeight() * (down ? 0.8f : -0.8f)), 0, ImGui.GetScrollMaxY()));
    }

    private string reveal = "";
    private bool onArrow;

    private void More(Vector2 edge, bool down, OutOfView there)
    {
        var count = there.Count;
        var number = UI.Draw.Size(count, true);
        var (at, size) = ArrowSpot(edge, down, count);
        var (back, ink) = there.Colours(plugin.Theme);
        var ring = new Vector2(UI.Draw.Px(2));
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at - ring, at + size + ring, Theme.Alpha(plugin.Theme.Side, fade));
        dl.AddRectFilled(at, at + size, Theme.Alpha(back, fade), UI.Draw.Px(5));
        var arrow = UI.Draw.Px(8);
        var gap = count.Length > 0 ? UI.Draw.Px(3) : 0;
        var x = at.X + ((size.X - arrow - gap - number.X) / 2);
        UI.Draw.Icon(
            down ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronUp,
            new Vector2(x + (arrow / 2), at.Y + (size.Y / 2)),
            Theme.Alpha(ink, fade),
            arrow
        );
        if (count.Length > 0)
            UI.Draw.Text(new Vector2(x + arrow + gap, UI.Draw.Top(at.Y + (size.Y / 2), true)), Theme.Alpha(ink, fade), count, true);
    }

    private IEnumerable<string> Rail() => Ordered().Where(c => c == View || plugin.Config.KeepPopped || plugin.Panels.For(c) is null);

    public IEnumerable<string> Ordered()
    {
        if (plugin.Config.TabOrder.Count == 0)
            return Every();
        var all = Every().ToList();
        var order = TabOrder.Of(plugin.Config.TabOrder, all.Select(KeyOf));
        return all.OrderBy(c => order.IndexOf(KeyOf(c)));
    }

    private string KeyOf(string conv) => TabFolders.Of(plugin.Config.Folders, conv)?.Key() ?? TabOrder.Key(conv);

    public void NewFolder(string name, string conv)
    {
        var c = plugin.Config;
        var at = c.TabOrder.IndexOf(KeyOf(conv));
        var folder = TabFolders.Add(c.Folders, name, conv);
        if (at >= 0)
            c.TabOrder.Insert(at, folder.Key());
        TabFolders.Tidy(c.Folders);
        plugin.Save();
    }

    public bool Slide(string conv, float y)
    {
        var folders = plugin.Config.Folders;
        var rows = TabFolders.Rows(Rail(), plugin.InBar());
        var from = TabFolders.Of(folders, conv);
        plugin.Panels.Into = null;
        if (conv != Convs.Home && rows.Exists(r => r.IsHead))
        {
            var spot = TabFolders.Where(rows, r => middles.GetValueOrDefault(r.IsHead ? r.Folder!.Key() : r.Conv), UI.Draw.Px(14), conv, y);
            // Nothing can be put there. A tell from another folder goes back to it by itself.
            if (spot.Folder == plugin.Config.Tells)
                spot = default;
            if (spot is { Folder: { } closed, Closed: true })
            {
                plugin.Panels.Into = closed;
                return true;
            }

            if (spot.Folder is { } folder)
            {
                var beside = rows.Where(r => r.Folder == folder && !r.IsHead && r.Conv != conv).Select(r => r.Conv).ToList();
                var was = rows.Where(r => r.Folder == folder && !r.IsHead).Select(r => r.Conv).ToList().IndexOf(conv);
                if (was == spot.At)
                    return false;
                TabFolders.Put(folders, folder, conv, beside, spot.At);
                plugin.Save();
                return true;
            }

            if (from is not null)
            {
                TabFolders.Put(folders, null, conv);
                plugin.Save();
            }
        }

        // All tells move as one, which taking one of them out of a folder shouldn't do.
        if (from is not null && Convs.IsTell(conv))
            return true;
        var key = KeyOf(conv);
        var seen = Rail().GroupBy(KeyOf).ToList();
        var others = seen.Where(g => g.Key != key).ToList();
        var to = others.Count(g => g.Average(c => middles.GetValueOrDefault(c)) < y);
        if (others.Count == 0 || seen.FindIndex(g => g.Key == key) is var now && (now < 0 || now == to))
            return false;
        var all = TabOrder.Of(plugin.Config.TabOrder, Every().Select(KeyOf));
        plugin.Config.TabOrder = TabOrder.Move(all, key, others.ConvertAll(g => g.Key), to);
        plugin.SavePlaces();
        return true;
    }

    private static void ScrollAlong()
    {
        var (from, y) = (ImGui.GetWindowPos().Y, ImGui.GetMousePos().Y);
        var (edge, step) = (UI.Draw.Px(14), UI.Draw.Px(240) * ImGui.GetIO().DeltaTime);
        if (y < from + edge)
            ImGui.SetScrollY(Math.Max(0, ImGui.GetScrollY() - step));
        else if (y > from + ImGui.GetWindowHeight() - edge)
            ImGui.SetScrollY(Math.Min(ImGui.GetScrollMaxY(), ImGui.GetScrollY() + step));
    }

    public IEnumerable<string> Every()
    {
        yield return Convs.Home;
        foreach (var tab in plugin.Config.Tabs)
            yield return tab.Id;
        foreach (var c in new[] { Convs.Near, Convs.Company, Convs.Party })
            if (Wanted(c))
                yield return c;
        if (
            (
                View == Convs.Novice
                || plugin.Standing.Now is { InNovice: true } or { Allowed: true }
                || plugin.Store.Get(Convs.Novice).Count > 0
            ) && Wanted(Convs.Novice)
        )
            yield return Convs.Novice;
        if (!plugin.HidesTells && !plugin.TellsAtHome)
            foreach (var c in plugin.ShownTells())
                yield return c;
        if (Convs.IsTell(View) && (plugin.HidesTells || plugin.IsMuted(View) || plugin.Store.Get(View).Count == 0))
            yield return View;
        foreach (var c in plugin.Linkshells)
            if (Wanted(c))
                yield return c;
        if (plugin.Store.Get(Convs.Pvp).Count > 0 && Wanted(Convs.Pvp))
            yield return Convs.Pvp;
        if ((View == Convs.Mentions || plugin.Store.Get(Convs.Mentions).Count > 0) && Wanted(Convs.Mentions))
            yield return Convs.Mentions;
        if (plugin.Store.Get(Convs.Pinned).Count > 0)
            yield return Convs.Pinned;
        if (Wanted(Convs.Alerts))
            yield return Convs.Alerts;
        if (plugin.Config.Battle != BattleScope.Off)
            yield return Convs.Battle;
        if (Wanted(Convs.Log))
            yield return Convs.Log;
    }

    private bool Wanted(string conv) => View == conv || !plugin.Config.HiddenTabs.Contains(conv);

    // What a chat looks like as a button: its icon and colour, or someone's first letter.
    public static void Face(Plugin plugin, string conv, Vector2 at, float side, float alpha, bool flash, bool little = false)
    {
        var t = plugin.Theme;
        var mid = at + new Vector2(side / 2);
        if (Convs.IsTell(conv))
        {
            var box = new Vector2(UI.Draw.Fit(UI.Draw.Px(little ? 15 : 19), little));
            var from = UI.Draw.Round(mid - (box / 2));
            var (name, world) = (Convs.ReplyTarget(conv)!.Name, Convs.ReplyTarget(conv)!.World);
            var paint = t.NamePaint(name, t.Colour(conv), t.Colour(conv));
            // What helps to read a name is only a dark rim here.
            if (Theme.HairOf(name) is { } hair && HairInk.Glows(t, hair.Main))
                paint = paint with { Glow = 0 };
            NameArt.Square(ImGui.GetWindowDrawList(), from, from + box, paint, UI.Draw.Px(little ? 5 : 6), alpha);
            var letter = Names.Mask.On ? "" : System.Globalization.StringInfo.GetNextTextElement(Names.Short(name, world));
            var back = paint.To == 0 ? paint.Colour : Theme.Mix(paint.Colour, paint.To, 0.5f);
            UI.Draw.Centred(from, box, Theme.Alpha(t.Over(back), alpha), letter, little);
        }
        else
            UI.Draw.Icon(
                Names.Icon(conv),
                mid,
                Theme.Alpha(flash ? t.On : t.Colour(Names.ColourOf(conv)), alpha),
                UI.Draw.Px(little ? 11 : 14)
            );

        if (little || !Convs.IsLinkshell(conv))
            return;
        var number = conv[2..];
        // The same room for each, or a narrow 1 would be somewhere else than the rest.
        var room = UI.Draw.Size("0", true);
        var corner = at + new Vector2(side) - room - new Vector2(UI.Draw.Px(3), UI.Draw.Px(1));
        UI.Draw.Centred(corner, room, Theme.Alpha(flash ? t.On : t.Ink, alpha), number, true);
    }

    private void RailButton(string conv, float side)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        var here = conv == View && !Search.Finding;
        middles[conv] = at.Y + (side / 2);
        // Scrolled away, and nothing is being dragged or has its menu open.
        if (
            reveal != conv
            && !ImGui.IsRectVisible(new Vector2(side))
            && !ImGui.IsAnyItemActive()
            && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel)
        )
        {
            ImGui.Dummy(new Vector2(side));
            return;
        }

        if (ImGui.InvisibleButton(conv, new Vector2(side)) && !plugin.Panels.Sliding)
            Open(conv);
        if (reveal == conv)
        {
            ImGui.SetScrollHereY();
            reveal = "";
        }
        if (ImGui.IsItemActivated())
            plugin.Panels.Down(conv);
        if (ImGui.IsItemActive() && plugin.Panels.Sliding)
            ScrollAlong();
        var hover = ImGui.IsItemHovered() && !onArrow;
        if (hover)
            UI.Draw.Tip(TabTip(conv) + (!here && Input.HasDraft(conv) ? "\nUnsent text" : ""));
        RailMenu(conv);
        if (here || hover)
            dl.AddRectFilled(at, at + new Vector2(side), Theme.Alpha(t.Raise, (here ? 1 : 0.6f) * fade), UI.Draw.Px(8));

        if (plugin.Flashes(conv))
            Theme.Soft(dl, at, at + new Vector2(side), t.Blink(!Convs.IsTell(conv)), UI.Draw.Px(8));
        Face(plugin, conv, at, side, fade, plugin.Flashes(conv));
        OnlineMark(conv, at, side, fade);

        if (!here && Input.HasDraft(conv))
        {
            var spot = at + new Vector2(UI.Draw.Px(5), side - UI.Draw.Px(6));
            ImGui.GetWindowDrawList().AddCircleFilled(spot, UI.Draw.Px(6.5f), Theme.Alpha(t.Side, fade));
            UI.Draw.Icon(FontAwesomeIcon.Pen, spot, Theme.Alpha(t.Accent, fade), UI.Draw.Px(8));
        }
        else if (!here && plugin.Unanswered(conv))
            ReplyMark(plugin, at, side, fade);

        Badge(plugin, conv, at, side);
    }

    public string TabTip(string conv) =>
        Names.Full(conv)
        + (Dot(conv) is { Is: not Presence.Unknown } o ? "\n" + OnlineText(o) : "")
        + (plugin.Unanswered(conv) ? "\nYou haven't answered yet" : "")
        + (plugin.Reminders.For(conv) is { } r ? "\n" + When(r) : "");

    private string When(Reminder r) =>
        r.At is not { } at ? "Reminder after this duty"
        : at.Date == DateTime.Today ? $"Reminder at {at.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm tt")}"
        : "Reminder tomorrow";

    public void RemindMenu(string conv)
    {
        if (!Convs.IsTell(conv))
            return;
        if (plugin.Reminders.For(conv) is { } there)
        {
            if (UI.Draw.Option("Remove the reminder", "unremind"))
                plugin.Reminders.Forget(conv);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip(When(there));
            return;
        }

        using var menu = ImRaii.Menu("Remind me");
        if (!menu)
            return;
        if (ImGui.Selectable("In 10 minutes"))
            plugin.Reminders.Set(conv, TimeSpan.FromMinutes(10));
        if (ImGui.Selectable("In an hour"))
            plugin.Reminders.Set(conv, TimeSpan.FromHours(1));
        if (InDuty() && ImGui.Selectable("After this duty"))
            plugin.Reminders.Set(conv, null);
    }

    public void OnlineMark(string conv, Vector2 at, float side, float alpha)
    {
        if (Dot(conv) is not { Is: not Presence.Unknown } dot)
            return;
        var (t, dl) = (plugin.Theme, ImGui.GetWindowDrawList());
        var spot = at + new Vector2(side - UI.Draw.Px(6));
        var a = alpha * (dot.Fresh ? 1 : 0.5f);
        dl.AddCircleFilled(spot, UI.Draw.Px(5.5f), Theme.Alpha(t.Side, alpha));
        if (dot.Is == Presence.Offline)
            dl.AddCircle(spot, UI.Draw.Px(3), Theme.Alpha(t.Dim, a), 0, Math.Max(1, UI.Draw.Px(1.5f)));
        else
            dl.AddCircleFilled(spot, UI.Draw.Px(3.5f), Theme.Alpha(StatusLook.Colour(dot.Is, t), a));
    }

    public static void ReplyMark(Plugin plugin, Vector2 at, float side, float alpha)
    {
        var spot = at + new Vector2(UI.Draw.Px(5), side - UI.Draw.Px(6));
        ImGui.GetWindowDrawList().AddCircleFilled(spot, UI.Draw.Px(6.5f), Theme.Alpha(plugin.Theme.Side, alpha));
        UI.Draw.Icon(FontAwesomeIcon.Reply, spot, Theme.Alpha(plugin.Theme.Ink, 0.85f * alpha), UI.Draw.Px(8));
    }

    public static void Badge(Plugin plugin, string conv, Vector2 at, float side) =>
        Badge(plugin, plugin.Unseen(conv), plugin.Flashes(conv), at, side);

    public static void Badge(Plugin plugin, int n, bool flash, Vector2 at, float side)
    {
        if (n <= 0)
            return;
        var t = plugin.Theme;
        var s = n > 99 ? "99" : n.ToString();
        var size = UI.Draw.Size(s, true);
        var h = size.Y + UI.Draw.Px(1);
        var w = Math.Max(h, size.X + UI.Draw.Px(6));
        var o = new Vector2(at.X + side - w + UI.Draw.Px(2), at.Y);
        var (back, ink) = flash ? (t.On, t.Accent) : (t.Accent, t.On);
        UI.Draw.Count(o, new Vector2(w, h), back, ink, s);
    }

    public (Presence Is, DateTime At, bool Fresh) Dot(string conv) =>
        plugin.Config.OnlineDots && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } t ? plugin.Online.Of(t.Name, t.World) : default;

    private string OnlineText((Presence Is, DateTime At, bool Fresh) o) =>
        $"{StatusLook.Called(o.Is)}, "
        + (o.At == default ? "may be old" : $"as of {o.At.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm")}");

    private void RailMenu(string conv)
    {
        using var pad = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(4)));
        using var menu = ImRaii.ContextPopupItem("menu" + conv);
        if (!menu)
            return;
        UI.Draw.Words(Names.Of(conv), plugin.Theme.Dim);
        var part = ImGui.GetCursorPosY();
        if (CanPop(conv) && ImGui.Selectable(plugin.IsPopped(conv) ? "Close popout" : "Pop out"))
            TogglePop(conv);
        if (Convs.IsTab(conv) && ImGui.Selectable("Edit this tab…"))
            plugin.Settings.EditTab(conv);
        if (conv == Convs.Home && ImGui.Selectable("Choose what it shows…"))
            plugin.Settings.EditTab("");
        if (conv == Convs.Home && plugin.Config.Layouts.Count > 0)
            LayoutMenu();
        if (Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } t && ImGui.Selectable("Player options…"))
            OpenPlayer(t.Name, t.World);
        PinsMenu(conv);

        UI.Draw.MenuLine(ref part);
        if (plugin.Unanswered(conv) && ImGui.Selectable("No answer needed"))
            plugin.NeedsNoAnswer(conv);
        RemindMenu(conv);
        if (conv != Convs.Home)
            FolderMenu(conv);
        if (Convs.IsLinkshell(conv))
            ShellColour(conv);

        UI.Draw.MenuLine(ref part);
        if (Sources.In(conv).ToList() is { Count: > 0 } sources)
        {
            var shown = sources.Exists(s => Kind.HasSome(plugin.Config.HomeFrom!, s));
            if (ImGui.Selectable(shown ? "Leave out of Home" : "Show in Home"))
                foreach (var s in sources)
                    plugin.ShowInHome(s, !shown);
        }

        if (Convs.IsLinkshell(conv))
        {
            var quiet = plugin.Config.QuietShells.Contains(conv);
            if (ImGui.Selectable(quiet ? "Always show this tab" : "Only show once someone talks"))
            {
                if (!plugin.Config.QuietShells.Remove(conv))
                    plugin.Config.QuietShells.Add(conv);
                plugin.Save();
            }
        }

        if (Hideable(conv) && ImGui.Selectable("Hide this tab"))
        {
            plugin.Config.HiddenTabs.Add(conv);
            if (View == conv)
                Open(Convs.Home);
            plugin.Save();
        }

        if (Convs.IsTell(conv) && ImGui.Selectable("Remove from the list"))
            ClosePop(conv);

        UI.Draw.MenuLine(ref part);
        if (ImGui.Selectable("New tab…"))
            plugin.Settings.NewTab();
        if (plugin.Config.HiddenTabs.Count > 0 && ImGui.Selectable("Hidden tabs…"))
            plugin.Settings.EditTab("");
        if (plugin.Config.TabOrder.Count > 0 && ImGui.Selectable("Reset the order"))
        {
            plugin.Config.TabOrder.Clear();
            plugin.SavePlaces();
        }
    }

    private void ShellColour(string conv)
    {
        using var menu = ImRaii.Menu("Colour");
        if (!menu)
            return;
        var own = plugin.Config.Colours;
        if (Colours.Choose(plugin.Theme, plugin.Theme.Colour(conv), 8, out var now, out var done))
        {
            own[conv] = now;
            plugin.Restyle();
        }

        if (own.ContainsKey(conv) && ImGui.Selectable("Same as the others"))
        {
            own.Remove(conv);
            plugin.Restyle();
            done = true;
        }

        if (done)
            plugin.Save();
    }

    public static bool CanPop(string conv) => conv is not (Convs.Home or Convs.Mentions or Convs.Log or Convs.Battle);

    public bool OnTabs(Vector2 at, float slack = 0) =>
        !Small && at.X >= At.X - slack && at.X < At.X + UI.Draw.Px(36) + slack && at.Y >= At.Y - slack && at.Y < At.Y + height + slack;

    // What letting go of a popout there does. The edges, also from just outside, dock it to that side. The rest takes it back.
    public DockSide? SideAt(Vector2 at)
    {
        var (size, reach) = (new Vector2(Width, height), UI.Draw.Px(45));
        var (first, last) = (at - At, At + size - at);
        if (Math.Min(Math.Min(first.X, first.Y), Math.Min(last.X, last.Y)) < -reach)
            return null;
        var outside = first.X < 0 || first.Y < 0 || last.X < 0 || last.Y < 0;
        if (Small)
            return outside ? null : DockSide.Middle;
        if (!outside && OnTabs(at))
            return DockSide.Middle;
        if (!outside)
            first.X -= UI.Draw.Px(36);
        var near = new[]
        {
            (Side: DockSide.Left, By: first.X, Deep: size.X),
            (Side: DockSide.Right, By: last.X, Deep: size.X),
            (Side: DockSide.Above, By: first.Y, Deep: size.Y),
            (Side: DockSide.Below, By: last.Y, Deep: size.Y),
        }.MinBy(e => e.By);
        return near.By < Math.Min(near.Deep * 0.18f, UI.Draw.Px(80)) ? near.Side : DockSide.Middle;
    }

    private void DropSpot()
    {
        if (plugin.Panels.OverMain is { } side)
            PanelWindow.Mark(plugin, At, new Vector2(Width, height), side, side == DockSide.Middle ? "Put back" : "Dock here");
        else if (plugin.Panels.Moving.Length > 0 && !Small)
        {
            var edge = new Vector2(UI.Draw.Px(3));
            var to = At + new Vector2(UI.Draw.Px(36), height) - edge;
            ImGui
                .GetWindowDrawList()
                .AddRect(
                    At + edge,
                    to,
                    Theme.Alpha(plugin.Theme.Accent, 0.45f),
                    UI.Draw.Px(9),
                    ImDrawFlags.None,
                    Math.Max(1, UI.Draw.Px(1.5f))
                );
        }
    }

    private void LayoutMenu()
    {
        using var menu = ImRaii.Menu("Popout layout");
        if (!menu)
            return;
        foreach (var l in plugin.Config.Layouts)
            if (UI.Draw.Option(l.Name, "layout" + l.Name))
                plugin.UseLayout(l.Name);
    }

    public static bool Hideable(string conv) =>
        !Convs.IsTab(conv) && !Convs.IsTell(conv) && conv is not (Convs.Home or Convs.Battle or Convs.Pinned);

    public void PinsMenu(string conv)
    {
        if (conv != Convs.Pinned)
            return;
        if (ImGui.Selectable("Write a note"))
            plugin.NoteWindow.Open();
        if (ImGui.Selectable("Unpin everything"))
            UnpinAll();
    }

    // The window itself stays, without being drawn, so that it is in the same place the next time.
    public void UnpinAll()
    {
        plugin.Notes.HideAll();
        plugin.Store.UnpinAll();
        if (View == Convs.Pinned)
            Open(Convs.Home);
    }

    public void ClosePop(string conv)
    {
        if (conv == Convs.Pinned)
        {
            UnpinAll();
            return;
        }

        if (Convs.IsTell(conv))
        {
            if (View == conv)
                Open(Convs.Home);
            if (View == conv)
                View = Convs.Home;
            plugin.Store.HideTell(conv, DateTime.Now);
            // In the main window, or closed a moment ago already.
            if (!plugin.Config.Popouts.Contains(conv))
            {
                plugin.SavePlaces();
                return;
            }
        }

        TogglePop(conv);
    }

    public void TogglePop(string conv)
    {
        if (!plugin.Config.Popouts.Remove(conv))
        {
            MoveOut(conv);
        }

        plugin.SavePlaces();
        // Not now: the window list is being drawn.
        Svc.Framework.RunOnTick(plugin.SyncPopouts);
    }

    public void MoveOut(string conv)
    {
        plugin.Config.Popouts.Add(conv);
        plugin.Store.MarkRead(conv);
        plugin.Unnoticed.Opened(conv);
        plugin.Previews.Seen(conv);
        if (View == conv)
            View = Convs.Home;
    }
}
