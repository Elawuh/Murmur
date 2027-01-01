using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.Game;

public enum Presence
{
    Unknown,
    Offline,
    Online,
    Away,
    Busy,
    Posing,
}

public sealed unsafe class Online : IDisposable
{
    private const uint NotSent = 50,
        NotSentAway = 7485;

    private static readonly TimeSpan Between = TimeSpan.FromMinutes(1),
        Good = TimeSpan.FromMinutes(10);
    private readonly Plugin plugin;
    private readonly Dictionary<(string Name, string World), Presence> listed = [];
    private readonly Dictionary<(string Name, string World), (Presence Is, DateTime At)> heard = [];
    private DateTime asked,
        looked;
    private bool waiting,
        warned;
    private (string Name, string World, DateTime At) wrote;
    public Func<IEnumerable<(string Name, string World, Presence Is)>> Read = FromGame;
    public Func<bool> Ask = AskGame;

    public Online(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Chat.LogMessage += OnLog;
    }

    public void Dispose() => Svc.Chat.LogMessage -= OnLog;

    public (Presence Is, DateTime At, bool Fresh) Of(string name, string world)
    {
        if (!plugin.People.IsFriend(name, world))
            return default;
        var (now, at) = heard.TryGetValue((name, world), out var h) ? h : (listed.GetValueOrDefault((name, world)), looked);
        return (now, at == default ? default : at.ToLocalTime(), DateTime.UtcNow - at < Good);
    }

    public void Look(string name, string world)
    {
        if (!plugin.Config.OnlineDots || !plugin.People.IsFriend(name, world) || DateTime.UtcNow - asked < Between)
            return;
        try
        {
            if (!Ask())
                return;
            (asked, waiting) = (DateTime.UtcNow, true);
        }
        catch (Exception e)
        {
            Warn(e);
        }
    }

    public void Update()
    {
        try
        {
            var any = false;
            foreach (var (name, world, now) in Read())
            {
                listed[(name, world)] = now;
                any = true;
            }
            if (!waiting || !any || DateTime.UtcNow - asked < TimeSpan.FromSeconds(3))
                return;
            (waiting, looked) = (false, asked);
            foreach (var k in heard.Where(h => h.Value.At < asked).Select(h => h.Key).ToList())
                heard.Remove(k);
        }
        catch (Exception e)
        {
            Warn(e);
        }
    }

    public void OnReceived(ChatMessage m)
    {
        if (!Convs.IsTell(m.Conv) || Convs.ReplyTarget(m.Conv) is not { } t)
            return;
        if (m.Type is XivChatType.TellIncoming or XivChatType.TellOutgoing)
            Hear(t.Name, t.World, Presence.Online);
    }

    public void Wrote(Target t)
    {
        if (t.Chan == Chan.Tell)
            wrote = (t.Name, t.World, DateTime.UtcNow);
    }

    private void OnLog(ILogMessage e)
    {
        if (e.LogMessageId is not (NotSent or NotSentAway) || DateTime.UtcNow - wrote.At > TimeSpan.FromSeconds(5))
            return;
        Hear(wrote.Name, wrote.World, Presence.Offline);
    }

    private void Hear(string name, string world, Presence now) => heard[(name, world)] = (now, DateTime.UtcNow);

    public void Clear()
    {
        listed.Clear();
        heard.Clear();
        (asked, looked, waiting) = (default, default, false);
    }

    private void Warn(Exception e)
    {
        if (!warned)
            Svc.Log.Warning(e, "Could not see which friends are online. Further failures are not logged.");
        warned = true;
    }

    private static List<(string, string, Presence)> FromGame()
    {
        var found = new List<(string, string, Presence)>();
        var list = InfoProxyFriendList.Instance();
        if (list == null)
            return found;
        var worlds = Svc.Data.GetExcelSheet<World>();
        foreach (ref readonly var f in list->CharDataSpan)
            if (f.NameString is { Length: > 0 } name && worlds.GetRowOrDefault(f.HomeWorld) is { } w)
                found.Add((name, w.Name.ExtractText(), FromState((ulong)f.State)));
        return found;
    }

    // Rows of the game's list of online states.
    public const int BusyRow = 12,
        AwayRow = 17,
        PosingRow = 18,
        OnlineRow = 47;

    // One bit for each of them. Of several, the game shows them in this order too.
    public static Presence FromState(ulong s) =>
        (s & (1ul << BusyRow)) != 0 ? Presence.Busy
        : (s & (1ul << AwayRow)) != 0 ? Presence.Away
        : (s & (1ul << PosingRow)) != 0 ? Presence.Posing
        : (s & (1ul << OnlineRow)) != 0 ? Presence.Online
        : Presence.Offline;

    // Of someone who can be seen, where the game only gives the one it shows.
    public static Presence FromRow(uint row) =>
        row switch
        {
            BusyRow => Presence.Busy,
            AwayRow => Presence.Away,
            PosingRow => Presence.Posing,
            _ => Presence.Online,
        };

    private static bool AskGame()
    {
        if (!Svc.ClientState.IsLoggedIn || Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
            return false;
        var list = InfoProxyFriendList.Instance();
        var window = AgentFriendlist.Instance();
        // With the window open the game is already looking after it.
        return list != null && window != null && !window->IsAgentActive() && list->RequestData();
    }
}
