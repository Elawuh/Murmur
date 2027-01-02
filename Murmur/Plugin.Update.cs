using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;
using Murmur.UI;

namespace Murmur;

// What happens between frames.
public sealed partial class Plugin
{
    // For a log someone else sends: the version, and what they have switched off.
    private string Setup()
    {
        var c = Config;
        var off = new[]
        {
            (c.PairTab, "sync pairs"),
            (c.PairEffects, "animations"),
            (c.Broadcasts, "broadcasts"),
            (c.SyncIcon || c.ListSync, "sync icons"),
            (c.Watchers, "targeting"),
            (c.ZoneTab, "nearby"),
            (c.Moodles, "moodles"),
            (c.OnlineDots, "online"),
            (c.OnlineTab, "online tab"),
            (c.BarInChat, "server bar"),
            (c.JobIcons, "job icons"),
            (c.HairColours, "hair colours"),
            (c.Spelling, "spelling"),
        }.Where(s => !s.Item1);
        return $"Murmur {GetType().Assembly.GetName().Version}, {c.Layout}, {Environment.ProcessorCount} threads, off: {string.Join(", ", off.Select(s => s.Item2))}";
    }

    private string Circumstances() =>
        $"{ImGui.GetIO().Framerate:0} fps, {Panels.All.Count} popouts, chat {(Window.Tucked ? "minimised" : "open")}{(Busy() ? ", busy" : "")}";

    private static string Around()
    {
        var plugins = Svc.Interface.InstalledPlugins.Where(p => p.IsLoaded).SelectMany(p => new[] { p.Name, p.InternalName }).ToList();
        var outside = UI.Screens.Outside(plugins);
        return $"{UI.Screens.Windows} windows{(GameActions.OverGameUi() ? ", over the game's UI" : "")}{(outside.Length > 0 ? $" | {outside}" : "")}";
    }

    private void OnUpdate(Dalamud.Plugin.Services.IFramework game)
    {
        if (Starting)
            return;
        // Of the frame before, so what was going on is asked before anything changes.
        var doing =
            HoverFocus.Holds ? Doing.Focus
            : HoverFocus.Pointing ? Doing.Pointing
            : Doing.Nothing;
        using (Cost.Of(Part.Rest))
            Update();
        Cost.Wanted = Profiling;
        var second = Cost.Frame(game.UpdateDelta.TotalMilliseconds);
        if (Cost is { Wanted: true, On: true })
            costLog.Frame(second, game.UpdateDelta.TotalMilliseconds, doing, Around);
    }

    private void Update()
    {
        try
        {
            if (DateTime.UtcNow >= nextCheck)
                CheckAll();

            Absence.Update();
            Reminders.Update();
            using (Cost.Of(Part.Browser))
                Web.Update();
            Openings.Update();
            Listener.Update();
            using (Cost.Of(Part.Keys))
                keys.Update();
            TypingSound.Update(IsTyping, Config.TypingSounds, DateTime.UtcNow);
            HoverFocus.Update();
            using (Cost.Of(Part.Watchers))
                Watchers.Update();
            var sides = Side.DrawConditions();
            using (Cost.Of(Part.Moodles))
                Moodles.Update(
                    Config.Moodles && ((sides && Side.Tab.Length > 0) || Panels.Showing(Convs.Around) || Panels.Showing(Convs.Looking))
                );
            using (Cost.Of(Part.Pairs))
                PairStats.Update(
                    Character.Length > 0 && Side.HasPairs,
                    Side.HasPairs && (sides || Panels.Showing(Convs.Pairs)),
                    Side.Shows(SidePanel.Pairs)
                );
            using (Cost.Of(Part.WhoIsOnline))
                Roster.Update();
            Standing.Update();
            Unsent.Update();
            CatchUp.Update(Config.CatchUp && Standing.Now.Away, Absence.Seen);
            EmoteBack.Update();
            Calls.Update();
            CheckAway();
            using (Cost.Of(Part.GameChat))
            {
                GameActions.PlaceGameMenu();
                native.Update();
            }
        }
        catch (Exception e)
        {
            // This runs every frame: say it a few times, not sixty times a second.
            if (updateErrors++ < 3)
                Svc.Log.Error(e, "Update failed");
        }
    }

    private void CheckAll()
    {
        using var _ = Cost.Of(Part.Checks);
        nextCheck = DateTime.UtcNow.AddSeconds(1);
        using (Cost.Slow("character"))
        {
            OtherChatActive = OtherPlugins.IsOn(OtherPlugins.ChatTwo);
            CheckCharacter();
        }

        using (Cost.Of(Part.Saving))
        {
            SaveDrafts();
            if (used && DateTime.UtcNow >= nextQuiet)
            {
                nextQuiet = DateTime.UtcNow.AddMinutes(1);
                SaveQuietly();
            }

            WriteFile();
        }
        if (UI.Theme.Assigned.Changes != coloured)
        {
            coloured = UI.Theme.Assigned.Changes;
            Relook("name colour");
            used = Config.SaveHistory;
        }
        if (Mutes.Expire(DateTime.Now))
            Save();
        Commands.Register();
        using (Cost.Slow("plugin icons"))
            PluginArt.Update();
        if (Config.UpdateNotice)
            using (Cost.Slow("updates"))
                Updates.Update(DateTime.UtcNow);
        if (Character.Length > 0)
            UpdatePeople();
        if (Config.Spelling && (Window.Input.HasText || Panels.All.Values.Any(p => p.Input.HasText)))
            using (Cost.Slow("spelling"))
                Spelling.Refresh();
        using var shellsTook = Cost.Slow("linkshells");
        var shells = Character.Length > 0 ? ReadLinkshells() : [];
        if (!shells.SequenceEqual(joined))
        {
            joined = shells;
            Relook("linkshells");
            Svc.Log.Information(
                "Linkshells found: {Local}, cross-world: {Cross}",
                shells.Count(c => c[0] == 'l'),
                shells.Count(c => c[0] == 'c')
            );
        }

        if (Character.Length > 0)
            Shells.Update(shells);
    }

    // Every open chat is laid out again after this, so the log says what it was for.
    private void Relook(string why)
    {
        StyleStamp++;
        Cost.Note(why);
    }

    private void UpdatePeople()
    {
        using var _ = Cost.Of(Part.People);
        using (Cost.Slow("name changes"))
            NameChanges.Update();
        if (Config.OnlineDots)
            using (Cost.Slow("online"))
                Online.Update();
        People.ReadsSync = Config.PairTab || Config.SyncIcon || (Config.ListSync && (Config.ZoneTab || Config.Web)) || PreferredSync.Works;
        People.Show(Config.ChatStatusIcons);
        using (Cost.Slow("friends"))
            if (People.Refresh(Store.HasFrom))
                Relook("friends, pairs or what people do");
        if (NameLengths.Refresh())
            Relook("name lengths");
        var allJobs = (Config.JobIcons && Config.JobIconsAll) || (Config.JobColours && Config.NameColours);
        if (Config.JobIcons || Config.HideNames || allJobs)
            using (Cost.Slow("jobs"))
                Jobs.Refresh(allJobs);
        if (Config is { HairColours: true, NameColours: true })
            using (Cost.Slow("hair colours"))
                if (Hair.Refresh(Store.HasFrom))
                {
                    Relook("hair colours");
                    used |= Config.SaveHistory;
                }

        if (Config.HideNames && LearnNames())
            Relook("hidden names");
        PartyWatch.Update();
    }

    // When Murmur is loaded later than that, it is when the game was started.
    public DateTime? LoggedInAt { get; private set; }

    private void CheckCharacter()
    {
        if (!Svc.ClientState.IsLoggedIn)
        {
            LoggedInAt = null;
            Listener.LoggedOut();
        }

        var name = Svc.ClientState.IsLoggedIn && Svc.Player.IsLoaded ? Svc.Player.CharacterName : "";
        var world = name.Length > 0 ? Svc.Player.HomeWorld.ValueNullable?.Name.ExtractText() ?? "" : "";
        var now = name.Length > 0 && world.Length > 0 ? $"{name}@{world}" : "";
        if (now == Character)
            return;
        if (KeepTells())
            unsaved = true;
        Shells.LoggedOut();
        Character = now;
        if (now.Length == 0)
        {
            if (Mutes.LoggedOut())
                Save();
            return;
        }

        // Anything saved until the tells are back would be without them.
        loading = true;
        try
        {
            LoggedIn(now, name, world);
        }
        finally
        {
            loading = false;
        }
    }

    private void LoggedIn(string now, string name, string world)
    {
        LoggedInAt ??= DateTime.Now;
        (PlayerName, HomeWorld) = (name, world);
        // Before there were lists for each character, whoever logs in first keeps what is there.
        if (Config.TellPopouts.Count > 0)
        {
            (Config.TellPopouts.GetValueOrDefault(now) ?? new OwnTells { Shells = Config.ShellsBefore is null ? null : [] }).Use(
                Config.Popouts,
                Config.Docks,
                Renames.Conv
            );
            SyncPopouts();
        }
        else
            used = true;
        RefreshHighlights();
        People.Clear();
        Moodles.Clear();
        PairStats.Clear();
        Online.Clear();
        Roster.Clear();
        Unsent.Clear();
        CatchUp.Clear();
        Jobs.Clear();
        Hair.Clear();
        Names.Mask.Clear();
        Watchers.Reset();
        PartyWatch.Clear();
        Store.Clear();
        Stars.Open(now);
        NameChanges.LoggedIn();
        UI.Theme.Assigned.Forget();
        Window.Reset();
        foreach (var p in Panels.All.Values)
        {
            p.Input.Reset();
            p.Search.Close();
        }

        if (Config.SaveHistory && Config.Drafts.TryGetValue(now, out var unsent))
        {
            Window.Input.Import(unsent);
            foreach (var (id, p) in Panels.All)
            {
                p.Input.Settled();
                foreach (var (k, s) in unsent)
                    if (k.StartsWith(InPanel + id + "/", StringComparison.Ordinal))
                        p.Input.Give(k[(InPanel + id).Length..], s);
            }
        }

        if (Config.SaveHistory)
        {
            var open = new Dictionary<string, DateTime>();
            foreach (var (tell, at) in Config.TellPopouts.GetValueOrDefault(now)?.Open ?? [])
                open[Renames.Conv(tell)] = at;
            var tabs = open.Keys.Concat(Config.Popouts).Where(t => !Store.Closed.ContainsKey(t)).ToHashSet();
            foreach (var m in History.Load(now, Config.LoadLines, t => tabs.Contains(Renames.Conv(t))))
            {
                m.Conv = Renames.Conv(m.Conv);
                Store.Add(m);
            }

            var oldest = History.From(TellDays);
            foreach (var (tell, at) in open.Where(t => t.Value >= oldest))
                Store.KeepOpen(tell, at);

            Panels.Forget();
        }

        Listener.CatchUp();
        Web.StartOver();
        SayWhatsNew();
    }
}
