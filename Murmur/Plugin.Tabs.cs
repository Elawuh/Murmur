using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

namespace Murmur;

// Which chats have a tab or a window of their own, and which of them flash.
public sealed partial class Plugin
{
    public Panel? PanelFor(Target t) => Panels.For(t.Conv) is { Typing: true } p ? p : null;

    public void SyncPopouts() => Panels.Sync();

    public void KeepTellsApart()
    {
        if (Store.SetApart(Config.PoppedTellsApart ? Config.Popouts.Where(p => Convs.IsTell(p) || Convs.IsFolder(p)) : []))
            Older.Forget();
    }

    public bool IsPopped(string conv) => Panels.All.ContainsKey(conv);

    // Whether it flashes when something is said there.
    public bool CanFlash(string conv) => Convs.IsTell(conv) ? Config.FlashTells : Config.FlashFor.Contains(conv);

    public bool Flashes(string conv) => Waits(conv) && !(Config.CalmFlash && Busy());

    public Func<bool> Busy = () =>
        Svc.Condition[ConditionFlag.InCombat]
        || Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent]
        || Svc.Condition[ConditionFlag.WatchingCutscene]
        || Svc.Condition[ConditionFlag.WatchingCutscene78];

    // Something there would flash, if not right now.
    public bool Waits(string conv)
    {
        if ((CanFlash(conv) && New(conv)) || Unnoticed.Starred(conv))
            return true;
        // A tab of your own flashes for what is in it.
        if (Convs.IsTab(conv))
        {
            foreach (var c in Config.FlashFor)
                if (New(c))
                    foreach (var kind in Sources.In(c))
                        if (Store.Covers(conv, c, kind))
                            return true;
            foreach (var (c, kind) in Unnoticed.Stars)
                if (Store.Covers(conv, c, kind))
                    return true;
        }

        if (conv == Convs.Home && TellsAtHome && !HidesTells && Config.FlashTells && Store.Tells.Any(New))
            return true;
        // For a favourite in a chat without a tab.
        if (conv == Convs.Home)
            foreach (var (c, kind) in Unnoticed.Stars)
                if (Config.HiddenTabs.Contains(c) && Store.InHome(kind))
                    return true;
        return false;

        bool New(string c) => Store.Unread(c) > 0 || Unnoticed.Has(c);
    }

    // Whether anything flashes in the main window, for while it is minimised.
    public bool AnyFlashes() =>
        Store
            .Tells.Where(_ => !HidesTells)
            .Concat(Config.FlashFor)
            .Concat(Unnoticed.Stars.Select(s => s.Conv))
            .Any(c => !IsPopped(c) && Flashes(c));

    // The last word in that tell is theirs, and it isn't long ago.
    public bool Unanswered(string conv)
    {
        if (!Config.MarkUnanswered || !Convs.IsTell(conv) || Unseen(conv) > 0)
            return false;
        var all = Store.Get(conv);
        for (var i = all.Count - 1; i >= 0; i--)
            if (all[i].Mine || all[i].Type == Dalamud.Game.Text.XivChatType.TellIncoming)
                return !all[i].Mine
                    && DateTime.Now - all[i].Time < TimeSpan.FromDays(1)
                    && !(Config.NoAnswer.TryGetValue(conv, out var until) && all[i].Time <= until)
                    && !IsMuted(conv);
        return false;
    }

    public void NeedsNoAnswer(string conv)
    {
        foreach (var old in Config.NoAnswer.Where(n => DateTime.Now - n.Value > TimeSpan.FromDays(1)).Select(n => n.Key).ToList())
            Config.NoAnswer.Remove(old);
        Config.NoAnswer[conv] = DateTime.Now;
        Save();
    }

    public void SetFavourite(string name, string world, bool on)
    {
        Favourites.Set(name, world, on);
        Save();
    }

    // Where to read it: alerts of a plugin with a tab of its own are only there.
    public string PlaceOf(ChatMessage m) => m.Own.Length > 0 && Config.Tabs.Find(t => t.Has(m.Own)) is { } tab ? tab.Id : m.Conv;

    public void KnowPlugin(Text.PluginIcon from) => Config.PluginNames[from.Id] = from.Name;

    public void OwnTab(Text.PluginIcon from)
    {
        KnowPlugin(from);
        var tab = CustomTab.New(Config.Tabs);
        (tab.Name, tab.Icon, tab.From) = (from.Name, 0xf0f3, [Kind.FromPlugin + from.Id]);
        Config.Tabs.Add(tab);
        TabsChanged();
        Window.Open(tab.Id);
    }

    public void SaveLayout(string name)
    {
        var now = Panels.Layout(name);
        var at = Config.Layouts.FindIndex(l => l.Name == name);
        if (at < 0)
            Config.Layouts.Add(now);
        else
            Config.Layouts[at] = now;
        Save();
    }

    public bool UseLayout(string name)
    {
        if (Config.Layouts.Find(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } layout)
            return false;
        // Not now: the windows may be being drawn.
        Svc.Framework.RunOnTick(() => Panels.Use(layout));
        return true;
    }

    // Unread, or in an open tab you haven't looked at yet.
    public int Unseen(string conv) =>
        conv == Convs.Home && TellsAtHome
            ? (HidesTells ? 0 : Store.Tells.Sum(Unseen))
            : Math.Max(Store.Unread(conv), CanFlash(conv) || Unnoticed.Starred(conv) ? Unnoticed.Count(conv) : 0);

    public void Looking(string view, bool typing)
    {
        // Turning the camera across it is not looking at it.
        if (typing || !(ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right)))
            Unnoticed.Looking((conv, kind) => Store.Covers(view, conv, kind), typing, DateTime.Now);
    }

    private void OnTell(ChatMessage m)
    {
        var favourite =
            !m.Mine && m.Name.Length > 0 && m.Type != Dalamud.Game.Text.XivChatType.StandardEmote && Favourites.Has(m.Name, m.World);
        if (Convs.IsTell(m.Conv) || CanFlash(m.Conv) || favourite || m.Mine)
            Unnoticed.Add(m, DateTime.Now, favourite);
        if (m.Mine)
        {
            CatchUp.Answered(m.Conv);
            Reminders.Forget(m.Conv);
        }
        else if (!m.Quiet && (favourite || m.Mention || Convs.IsTell(m.Conv)))
        {
            CatchUp.Add(m, DateTime.Now);
            Window.Input.CatSees("!");
        }

        if (!Convs.IsTell(m.Conv))
            return;
        used |= Config.SaveHistory;
        if (Config.FlashTaskbar && !m.Mine && !m.Quiet)
            FlashGame();
    }

    public bool IsPopped(ChatMessage m)
    {
        foreach (var (id, p) in Panels.All)
            if ((p.Showing || Panels.Faded(id)) && Store.Covers(id, m.Conv, m.Kind))
                return true;
        return false;
    }

    public void ShowInHome(string what, bool on)
    {
        Config.HomeFrom = Kind.Switch(Config.HomeFrom!, what, on);
        UseHome();
        Older.Forget();
        Previews.Seen(Window.View);
        Save();
    }

    // The ones with a tab. With a limit that is still each one in a folder of yours, with something unread, or open.
    public IEnumerable<string> ShownTells()
    {
        var others = 0;
        foreach (var t in Store.Tells.Where(t => !IsMuted(t)))
            if (
                Config.MostTells <= 0
                || t == Window.View
                || Core.TabFolders.Of(Config.Folders, t) is not null
                || Unseen(t) > 0
                || ++others <= Config.MostTells
            )
                yield return t;
    }

    private void UseHome() => Store.SetHome(TellsAtHome ? Config.HomeFrom!.Append(Sources.Tells) : Config.HomeFrom!);

    public void TellTabs(bool on)
    {
        Config.HiddenTabs.RemoveAll(t => t == Sources.Tells);
        if (!on)
        {
            Config.HiddenTabs.Add(Sources.Tells);
            Config.Popouts.RemoveAll(Convs.IsTell);
            if (Convs.IsTell(Window.View))
                Window.Open(Convs.Home);
        }

        UseHome();
        Older.Forget();
        if (TellWindow)
            Panels.Gather();
        Previews.Seen(Window.View);
        Save();
        // Not now: the windows are being drawn.
        Svc.Framework.RunOnTick(SyncPopouts);
    }

    public void ShellsChanged()
    {
        Restyle();
        UseHome();
        TabsChanged();
    }

    public void TabsChanged()
    {
        Store.SetTabs(Config.Tabs);
        Older.Forget();
        Config.Popouts.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        Config.NoTextBox.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        Config.TabOrder.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        foreach (var f in Config.Folders)
            f.Tabs.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        foreach (var (with, id) in Config.EnterOpens)
            if (Convs.IsTab(id) && Names.Tab(id) is null)
                Config.EnterOpens.Remove(with);
        TabFolders.Tidy(Config.Folders);
        if (Convs.IsTab(Window.View) && Names.Tab(Window.View) is null)
            Window.Open(Convs.Home);
        Save();
        // Not now: the window list may be being drawn.
        Svc.Framework.RunOnTick(SyncPopouts);
    }
}
