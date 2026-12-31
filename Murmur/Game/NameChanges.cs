using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.UI;

namespace Murmur.Game;

// PlayerTrack knows when someone has a new name or world. Only the people Murmur keeps something for are asked about.
public sealed class NameChanges(Plugin plugin)
{
    public const string PlayerTrack = "PlayerTrack";

    // It writes its alert just before it has the new name itself.
    private static readonly TimeSpan AfterLogin = TimeSpan.FromSeconds(15),
        AfterAlert = TimeSpan.FromSeconds(10),
        TooSlow = TimeSpan.FromMilliseconds(15),
        Again = TimeSpan.FromHours(20);

    public Func<string, uint, string> Ask = (name, world) =>
        Svc.Interface.GetIpcSubscriber<string, uint, string>("PlayerTrack.GetPlayerCurrentNameWorld").InvokeFunc(name, world);

    private readonly Queue<string> waiting = [];
    private readonly HashSet<string> alerted = [];
    private DateTime next = DateTime.MaxValue;
    private bool everyone;
    private int slow;

    public void LoggedIn()
    {
        waiting.Clear();
        alerted.Clear();
        slow = 0;
        everyone = DateTime.Now - plugin.Config.NamesAsked > Again;
        next = everyone ? DateTime.UtcNow + AfterLogin : DateTime.MaxValue;
    }

    // "[PlayerTrack] Old Name World 》 New Name World". Only tells whom to ask about: anyone could type such a line.
    public void OnNotice(string text)
    {
        if (!text.StartsWith($"[{PlayerTrack}]", StringComparison.Ordinal))
            return;
        foreach (var key in Kept().Where(k => text.Contains(Alts.Split(k).Name, StringComparison.Ordinal)))
            alerted.Add(key);
        if (alerted.Count > 0 && next == DateTime.MaxValue)
            next = DateTime.UtcNow + AfterAlert;
    }

    // One a second, so it is never felt.
    public void Update()
    {
        if (waiting.Count == 0 && DateTime.UtcNow < next)
            return;
        if (!plugin.Config.FollowNames || !OtherPlugins.IsOn(PlayerTrack))
        {
            LoggedIn();
            return;
        }

        if (plugin.Window.Input.Active || plugin.Panels.All.Values.Any(p => p.Input.Active))
            return;
        if (waiting.Count == 0)
        {
            next = DateTime.MaxValue;
            foreach (var key in everyone ? Kept().Distinct() : alerted)
                waiting.Enqueue(key);
            if (everyone)
                plugin.Config.NamesAsked = DateTime.Now;
            alerted.Clear();
            everyone = false;
        }

        if (!waiting.TryDequeue(out var one))
            return;
        var from = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var now = Current(one);
            // The game waits for the answer. With a lot of players in there, its alerts have to do.
            if (System.Diagnostics.Stopwatch.GetElapsedTime(from) is var took && took > TooSlow && ++slow >= 3)
            {
                waiting.Clear();
                Svc.Log.Information("PlayerTrack takes {Time:0} ms for one name, so it isn't asked about everyone", took.TotalMilliseconds);
            }

            if (now is not null && now != one)
                Follow(one, now);
        }
        catch (Exception e)
        {
            waiting.Clear();
            Svc.Log.Warning(e, "PlayerTrack didn't answer");
        }
    }

    private IEnumerable<string> Kept()
    {
        var c = plugin.Config;
        var tells = plugin.Store.Tells.Concat(c.Popouts).Concat(c.ClosedTells.Keys).Where(Convs.IsTell).Select(Convs.ReplyTarget);
        return c
            .PeopleColours.Keys.Concat(c.PeopleLooks.Keys)
            .Concat(c.Nicknames.Keys)
            .Concat(plugin.Alts.All.SelectMany(g => g.Who))
            .Concat(plugin.Mutes.All.Select(m => Alts.Key(m.Name, m.World)))
            .Concat(plugin.Favourites.All)
            .Concat(tells.Select(t => Alts.Key(t!.Name, t.World)))
            .Where(k => k != plugin.Character && Alts.Split(k).World.Length > 0 && plugin.Renames.Follows(k));
    }

    // "Name Surname 63", the same as asked when it doesn't know them.
    private string? Current(string key)
    {
        var (name, world) = Alts.Split(key);
        if (GameActions.WorldId(world) is not (> 0 and var id))
            return null;
        var answer = Ask(name, id);
        var cut = answer.LastIndexOf(' ');
        if (cut < 0 || !uint.TryParse(answer[(cut + 1)..], out var at) || answer[..cut].Split(' ').Length != 2)
            return null;
        var home = Svc.Data.GetExcelSheet<World>().GetRowOrDefault(at)?.Name.ExtractText();
        return home is { Length: > 0 } ? Alts.Key(answer[..cut], home) : null;
    }

    private void Follow(string was, string now)
    {
        var c = plugin.Config;
        Move(c.PeopleColours, was, now);
        Move(c.PeopleLooks, was, now);
        Move(c.Nicknames, was, now);
        plugin.Nicknames.Changed();
        if (c.PeopleOff.Remove(was))
            c.PeopleOff.Add(now);
        plugin.Alts.Rename(was, now);
        plugin.Mutes.Rename(Alts.Split(was), Alts.Split(now));
        plugin.Favourites.Rename(was, now);
        plugin.Renames.Add(was, now);
        plugin.Alts.Changed();
        if (Alts.Split(was).Name is var old && old != Alts.Split(now).Name)
            Theme.Assigned.Carry(old, Alts.Split(now).Name);
        MoveTell(Convs.Tell(Alts.Split(was)), Convs.Tell(Alts.Split(now)));
        plugin.Restyle();
        plugin.Save();
    }

    private void MoveTell(string was, string now)
    {
        var c = plugin.Config;
        var (from, to) = (Convs.ReplyTarget(was)!, Convs.ReplyTarget(now)!);
        var main = plugin.Window.Input;
        var written = main.Take(from);
        if (plugin.Panels.All.GetValueOrDefault(was) is { } panel)
            written = $"{written} {panel.Input.Take(from)}".Trim();
        Move(c.ClosedTells, was, now);
        Move(c.NoAnswer, was, now);
        if (TabFolders.Of(c.Folders, was) is { } folder)
        {
            var at = folder.Tabs.IndexOf(was);
            folder.Tabs.RemoveAt(at);
            if (TabFolders.Of(c.Folders, now) is null)
                folder.Tabs.Insert(at, now);
        }

        plugin.Store.Rename(was, now);
        plugin.Older.Forget();
        if (plugin.Window.View == was)
            plugin.Window.Open(now);
        if (main.Target.Prefix == from.Prefix)
            main.SetTarget(to);
        main.Give(to.Prefix, written);
        if (c.NoTextBox.Remove(was) && !c.NoTextBox.Contains(now))
            c.NoTextBox.Add(now);
        if (!c.Popouts.Contains(was))
            return;
        if (c.Popouts.Contains(now))
            c.Popouts.Remove(was);
        else
        {
            c.Popouts[c.Popouts.IndexOf(was)] = now;
            foreach (var part in c.Docks.Select(d => d.Find(was)).OfType<DockPart>())
            {
                part.Tabs[part.Tabs.IndexOf(was)] = now;
                if (part.Open == was)
                    part.Open = now;
            }
        }

        plugin.SyncPopouts();
    }

    // What the new name has already stays.
    private static void Move<T>(Dictionary<string, T> all, string was, string now)
    {
        if (all.Remove(was, out var kept))
            all.TryAdd(now, kept);
    }
}
