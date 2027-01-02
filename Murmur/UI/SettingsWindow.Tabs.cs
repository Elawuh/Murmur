using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    public void EditTab(string id)
    {
        (editing, confirmTab) = (id, false);
        OpenPages();
        Go("Tabs");
    }

    public void NewTab()
    {
        var tab = CustomTab.New(plugin.Config.Tabs);
        plugin.Config.Tabs.Add(tab);
        plugin.TabsChanged();
        plugin.Window.Open(tab.Id);
        EditTab(tab.Id);
    }

    private bool? hasChatTwo;
    private string copied = "";

    private void FromChatTwo(Configuration c, ref float used, float line)
    {
        hasChatTwo ??= File.Exists(plugin.ChatTwoFile);
        if (hasChatTwo != true)
            return;
        Flow(ref used, "Copy from Chat 2", line);
        if (Button("Copy from Chat 2"))
            copied = plugin.CopyChatTwoTabs();
        if (copied.Length > 0)
            ImGui.TextDisabled(copied);
    }

    private void Tabs(Configuration c)
    {
        var line = UI.Draw.Px(400);
        Section("Custom tabs");
        var used = 0f;
        foreach (var t in c.Tabs)
        {
            using var id = ImRaii.PushId(t.Id);
            var name = Names.Of(t.Id);
            Flow(ref used, name, line);
            if (Choice(name, t.Id == editing))
                (editing, confirmTab) = (t.Id, false);
        }

        Flow(ref used, "+ New tab", line);
        if (Button("+ New tab"))
            NewTab();
        FromChatTwo(c, ref used, line);
        if (c.Tabs.Find(t => t.Id == editing) is { } tab)
        {
            ImGui.Spacing();
            EditOne(c, tab);
        }

        EnterOpens(c, "", "Enter opens");
        Section("Home");
        SourceBoxes("home", c.HomeFrom!, plugin.ShowInHome);
        ImGui.TextDisabled("Channels you leave out show no previews either.");

        Section("Built-in tabs");
        BuiltInPart(c);

        Section("Side tabs");
        Check("Who's online", ref c.OnlineTab, "Friends, free company and linkshells.");
        Check("Nearby players", ref c.ZoneTab, "Not in PvP.");
        Check("Who's targeting me", ref c.Watchers, "Not in PvP.");
        if (People.SyncOn)
            SyncPairs(c);
    }

    private void TellPart(Configuration c)
    {
        TellsOpen(c);
        Label("In popouts");
        foreach (var (style, name) in PanelWindow.Styles)
        {
            if (Choice(name, c.TellTabs == style))
            {
                c.TellTabs = style;
                plugin.Save();
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
        using (ImRaii.Disabled(plugin.TellsAtHome))
        {
            Label("Tabs for");
            foreach (var (most, name) in new[] { (0, "All tells"), (15, "15 newest"), (8, "8 newest") })
            {
                if (Choice(name, c.MostTells == most))
                {
                    c.MostTells = most;
                    plugin.Save();
                }

                if (most > 0 && ImGui.IsItemHovered())
                    UI.Draw.Tip("Also unread ones and those in your folders.");
                ImGui.SameLine();
            }

            ImGui.NewLine();
        }

        using (ImRaii.Disabled(plugin.TellsAtHome))
            Check("All tells in one folder", ref c.TellFolder, "Except popped out ones.");
        PoppedTells(c);
        StayHome(c);
        Waiting(c);
    }

    private void BuiltInPart(Configuration c)
    {
        Label("Battle");
        foreach (
            var (scope, name) in new[]
            {
                (BattleScope.Off, "Off"),
                (BattleScope.Mine, "Me"),
                (BattleScope.Party, "My party"),
                (BattleScope.Everyone, "Everyone"),
            }
        )
        {
            if (Choice(name, c.Battle == scope))
            {
                c.Battle = scope;
                if (scope == BattleScope.Off && plugin.Window.View == Convs.Battle)
                    plugin.Window.Open(Convs.Home);
                plugin.Save();
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
        BuiltIn(c);
        Check("Free company's own name", ref c.CompanyOnTab, "When off, Free Company.");
    }

    private void PopoutPart(Configuration c)
    {
        Check("Keep popouts in main window", ref c.KeepPopped);
        PopoutInput(c);
        Slider("Fade after", ref c.PopoutFade, 3, 60, "%d seconds");
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("For popouts you've set to fade.");
        Layouts(c);
    }

    private void TellsOpen(Configuration c)
    {
        Label("Open tells in");
        using var off = ImRaii.Disabled(plugin.TellsAtHome);
        foreach (var (window, each, name) in new[] { (false, false, "Own tabs"), (true, false, "One popout"), (true, true, "Own popouts") })
        {
            if (Choice(name, c.TellWindow == window && (!window || c.TellsEach == each)))
            {
                var had = c is { TellWindow: true, TellsEach: true };
                (c.TellWindow, c.TellsEach) = (window, each);
                if (plugin.TellWindow)
                    plugin.Panels.Gather();
                else
                    plugin.Panels.Scatter(each: had);
                plugin.Save();
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
    }

    private void PoppedTells(Configuration c)
    {
        using (ImRaii.Disabled(plugin.TellsAtHome))
            Check("Popped out tells only in their popout", ref c.PoppedTellsApart, "Not in Home or your own tabs.", plugin.KeepTellsApart);
    }

    private void StayHome(Configuration c)
    {
        if (!plugin.TellsAtHome)
            Check("Right-click tell stays in Home", ref c.TellFromHome, "Instead of opening their tab or popout.");
    }

    private string layout = "";

    private void Layouts(Configuration c)
    {
        Section("Popout layouts");
        foreach (var l in c.Layouts.ToList())
        {
            using var id = ImRaii.PushId("layout" + l.Name);
            UI.Draw.Words(UI.Draw.Fit(l.Name, UI.Draw.Px(150)));
            ImGui.SameLine(UI.Draw.Px(160));
            if (ImGui.SmallButton("Use"))
                plugin.UseLayout(l.Name);
            ImGui.SameLine();
            if (ImGui.SmallButton("Update"))
                plugin.SaveLayout(l.Name);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Saves your current popouts to it.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove"))
            {
                c.Layouts.Remove(l);
                plugin.Save();
            }
        }

        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        var enter = ImGui.InputTextWithHint("##layout", "Name, like Raids", ref layout, 30, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        var name = layout.Trim();
        using (ImRaii.Disabled(name.Length == 0))
            enter |= Button("Save current layout");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            UI.Draw.Tip("Which popouts are open, and where.");
        if (enter && name.Length > 0)
        {
            plugin.SaveLayout(name);
            layout = "";
        }
    }

    private void PluginsIn(CustomTab tab)
    {
        Label("Plugins");
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        var on = tab.From.Where(Kind.IsPlugin).ToList();
        var chosen = on.Count == 0 ? "None" : string.Join(", ", on.Select(Names.Source));
        using (var combo = ImRaii.Combo("##plugins", UI.Draw.Fit(chosen, UI.Draw.Px(180)), ImGuiComboFlags.HeightLargest))
            if (combo)
            {
                var seen = plugin.PluginTags.In(plugin.Store.Written());
                var all = seen.Select(p => (Id: Kind.FromPlugin + p.Id, p.Name))
                    .Concat(on.Select(f => (Id: f, Name: Names.Source(f))))
                    .DistinctBy(p => p.Id)
                    .OrderBy(p => p.Name)
                    .ToList();
                if (all.Count == 0)
                    ImGui.TextDisabled("No plugin has written anything yet");
                foreach (var (from, name) in all)
                {
                    var has = on.Contains(from);
                    if (!ImGui.Checkbox($"{name}##{from}", ref has))
                        continue;
                    if (seen.Find(p => Kind.FromPlugin + p.Id == from) is { } known)
                        plugin.KnowPlugin(known);
                    tab.From = Kind.Switch(tab.From, from, has);
                    plugin.TabsChanged();
                    if (plugin.Window.View == tab.Id)
                        plugin.Window.Open(tab.Id);
                }
            }

        ImGui.TextDisabled("Their messages move here from Alerts and Home.");
    }

    private void BuiltIn(Configuration c)
    {
        if (!ImGui.BeginTable("built", 3))
            return;
        foreach (
            var conv in new[]
            {
                Convs.Near,
                Convs.Company,
                Convs.Party,
                Convs.Novice,
                Convs.Pvp,
                Convs.Mentions,
                Convs.Alerts,
                Convs.Log,
            }.Concat(plugin.Linkshells)
        )
        {
            ImGui.TableNextColumn();
            var on = !c.HiddenTabs.Contains(conv);
            if (!ImGui.Checkbox(UI.Draw.Fit(Names.Of(conv), UI.Draw.Px(105)) + "##" + conv, ref on))
                continue;
            if (on)
                c.HiddenTabs.Remove(conv);
            else
                c.HiddenTabs.Add(conv);
            plugin.Save();
        }

        ImGui.TableNextColumn();
        var tells = !plugin.TellsAtHome;
        if (ImGui.Checkbox("Tells##tabs", ref tells))
            plugin.TellTabs(tells);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("When off, tells only show in Home.");
        ImGui.EndTable();
    }

    private static string? Like(string kind) =>
        kind switch
        {
            "alerts:debug" => "Where most plugins write.",
            "log:system" => "Like party invites, sanctuaries and the emote log.",
            "log:errors" => "Like why something can't be done.",
            "log:progress" => "Like EXP, levels and new emotes.",
            _ => null,
        };

    private void SourceBoxes(string name, IReadOnlyList<string> from, Action<string, bool> set)
    {
        if (ImGui.BeginTable(name, 3))
        {
            // Home starts with all sixteen linkshells, so there they only show once you are in one.
            var shells = plugin.Linkshells.Concat(name == "home" ? [] : from).ToHashSet();
            foreach (var source in Sources.All.Where(x => !Kind.In(x).Any() && (!Convs.IsLinkshell(x) || shells.Contains(x))))
            {
                ImGui.TableNextColumn();
                Box(source, UI.Draw.Px(105));
                if (source == Convs.Battle && plugin.Config.Battle == BattleScope.Off && ImGui.IsItemHovered())
                    UI.Draw.Tip("Battle is off under Built-in tabs.");
            }

            ImGui.EndTable();
        }

        foreach (var source in new[] { Convs.Alerts, Convs.Log })
        {
            Label(Names.Source(source));
            ImGui.SetNextItemWidth(UI.Draw.Px(220));
            var on = Kind.In(source).Where(k => Kind.Has(from, k.Id)).ToList();
            var chosen =
                on.Count == 0 ? "None"
                : from.Contains(source) ? "Everything"
                : string.Join(", ", on.Select(k => k.Name));
            using var combo = ImRaii.Combo($"##{name}{source}", UI.Draw.Fit(chosen, UI.Draw.Px(180)), ImGuiComboFlags.HeightLargest);
            if (!combo)
                continue;
            Box(source, 0, "Everything");
            foreach (var kind in Kind.In(source))
            {
                Box(kind.Id, 0, kind.Name);
                if (Like(kind.Id) is { } like && ImGui.IsItemHovered())
                    UI.Draw.Tip(like);
            }
        }

        void Box(string what, float room, string label = "")
        {
            var fixedOn = name == "home" && what == Sources.Tells && plugin.TellsAtHome;
            var on = fixedOn || Kind.Has(from, what);
            using var off = ImRaii.Disabled(fixedOn);
            label = label.Length > 0 ? label : UI.Draw.Fit(Names.Source(what), room);
            using var ink = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Colour(Sources.Conv(what)), room > 0);
            if (ImGui.Checkbox($"{label}##{what}", ref on))
                set(what, on);
        }
    }

    private void EditOne(Configuration c, CustomTab tab)
    {
        using var id = ImRaii.PushId("edit" + tab.Id);
        Label("Name");
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        ImGui.InputText("##name", ref tab.Name, 30);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();

        var side = UI.Draw.Px(24);
        for (var i = 0; i < Icons.Length; i++)
        {
            if (i % 12 == 0)
                Label(i == 0 ? "Icon" : "");
            var on = tab.Icon == (int)Icons[i];
            var at = ImGui.GetCursorScreenPos();
            if (on)
                ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(side), plugin.Theme.Accent, UI.Draw.Px(6));
            if (ImGui.InvisibleButton("icon" + i, new Vector2(side)))
            {
                tab.Icon = (int)Icons[i];
                plugin.Save();
            }
            if (ImGui.IsItemHovered() && !on)
                ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(side), plugin.Theme.Raise, UI.Draw.Px(6));
            UI.Draw.Icon(Icons[i], at + new Vector2(side / 2), on ? plugin.Theme.On : plugin.Theme.Ink, UI.Draw.Px(12));
            if (i % 12 < 11 && i < Icons.Length - 1)
                ImGui.SameLine(0, 0);
        }

        ImGui.TextDisabled("Shows");
        SourceBoxes("from", tab.From, (what, on) =>
        {
            tab.From = Kind.Switch(tab.From, what, on);
            plugin.TabsChanged();
            if (plugin.Window.View == tab.Id)
                plugin.Window.Open(tab.Id);
        });

        PluginsIn(tab);

        Label("Send to");
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        using (var combo = ImRaii.Combo("##reply", tab.Target is { } now ? Names.Of(now) : "Last used"))
        {
            if (combo)
                foreach (var source in Sources.All.Where(x => tab.Has(x) && Sources.Target(x) is not null))
                    if (ImGui.Selectable(Names.Source(source), Sources.Target(source) == tab.Target))
                    {
                        tab.Reply = source;
                        plugin.Save();
                        if (plugin.Window.View == tab.Id)
                            plugin.Window.Open(tab.Id);
                    }
        }

        var place = c.Tabs.IndexOf(tab);
        using (ImRaii.Disabled(place == 0))
            if (ImGui.Button("Move up"))
                Move(-1);
        ImGui.SameLine();
        using (ImRaii.Disabled(place == c.Tabs.Count - 1))
            if (ImGui.Button("Move down"))
                Move(1);
        ImGui.SameLine();
        if (!confirmTab)
        {
            if (ImGui.Button("Delete"))
                confirmTab = true;
        }
        else
        {
            if (ImGui.Button("Delete tab"))
            {
                c.Tabs.Remove(tab);
                editing = "";
                confirmTab = false;
                plugin.TabsChanged();
            }
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Your messages are kept.");
            ImGui.SameLine();
            if (ImGui.Button("Cancel"))
                confirmTab = false;
        }

        void Move(int by)
        {
            (c.Tabs[place], c.Tabs[place + by]) = (c.Tabs[place + by], c.Tabs[place]);
            plugin.Save();
        }
    }
}
