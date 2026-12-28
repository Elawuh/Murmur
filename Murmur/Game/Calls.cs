using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;

namespace Murmur.Game;

public sealed unsafe class Calls : IDisposable
{
    private const string Duty = "duty",
        Check = "ready";
    private const uint Started = 3790,
        StartedBy = 3791,
        Done = 3794;

    private readonly Plugin plugin;
    private DateTime next;
    private bool popped,
        queued,
        checking,
        warned;
    private List<(string Name, Answer Answer)> answers = [];
    public Func<List<(string Name, Answer Answer)>> ReadAnswers = ReadInGame;
    public Func<(bool Queued, bool Inside)> ReadDuty = () =>
        (Svc.Condition[ConditionFlag.InDutyQueue], Svc.Condition[ConditionFlag.BoundByDuty] || Svc.Condition[ConditionFlag.BetweenAreas]);

    public Calls(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.ClientState.CfPop += OnPop;
        Svc.Chat.LogMessage += OnLog;
    }

    public void Dispose()
    {
        Svc.ClientState.CfPop -= OnPop;
        Svc.Chat.LogMessage -= OnLog;
    }

    private void OnPop(ContentFinderCondition c)
    {
        try
        {
            Pop(c.RowId == 0 ? "" : c.Name.ExtractText());
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not read which duty is ready");
            Pop("");
        }
    }

    public void Pop(string name)
    {
        if (!plugin.Config.CallPreviews)
            return;
        if (name.Length > 0)
            name = char.ToUpperInvariant(name[0]) + name[1..];
        (popped, queued) = (true, false);
        plugin.Previews.Ring(Duty, FontAwesomeIcon.DoorOpen, () => name.Length > 0 ? "Duty ready: " + name : "Your duty is ready", 45);
    }

    private void OnLog(ILogMessage e)
    {
        if (e.LogMessageId is Started or StartedBy)
            Start();
        else if (e.LogMessageId == Done)
            Finish();
    }

    private void Start()
    {
        if (!plugin.Config.CallPreviews)
            return;
        checking = true;
        answers = [];
        next = default;
        plugin.Previews.Ring(
            Check,
            FontAwesomeIcon.Check,
            () => answers.Count > 0 ? $"Ready check: {answers.Count(a => a.Answer == Answer.Ready)} of {answers.Count}" : "Ready check",
            30
        );
    }

    private void Finish()
    {
        if (!checking)
            return;
        Look();
        checking = false;
        var no = answers.Where(a => a.Answer != Answer.Ready).ToList();
        if (answers.Count == 0)
        {
            plugin.Previews.Silence(Check);
            return;
        }
        plugin.Previews.Ring(
            Check,
            no.Count == 0 ? FontAwesomeIcon.CheckDouble : FontAwesomeIcon.Times,
            () =>
                no.Count == 0 ? "Everyone is ready"
                : no.TrueForAll(a => a.Name.Length > 0) && no.Count <= 3
                    ? "Not ready: " + string.Join(", ", no.Select(a => UI.Names.Mask.FirstName(a.Name)))
                : $"{no.Count} not ready",
            8
        );
    }

    private void Look()
    {
        try
        {
            if (ReadAnswers() is { Count: > 0 } now)
                answers = now;
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not follow the ready check. Further failures are not logged.");
            warned = true;
        }
    }

    public void Update()
    {
        if ((!popped && !checking) || DateTime.UtcNow < next)
            return;
        next = DateTime.UtcNow.AddSeconds(0.25);
        if (checking)
        {
            Look();
            if (!plugin.Previews.Rings(Check))
                checking = false;
        }
        if (!popped)
            return;
        var (inQueue, inside) = ReadDuty();
        queued |= inQueue;
        if (inside || (queued && !inQueue))
            plugin.Previews.Silence(Duty);
        popped = plugin.Previews.Rings(Duty);
    }

    private static List<(string, Answer)> ReadInGame()
    {
        var found = new List<(string, Answer)>();
        var agent = AgentReadyCheck.Instance();
        if (agent == null)
            return found;
        foreach (ref var e in agent->ReadyCheckEntries)
        {
            if (e.ContentId == 0 || e.Status == ReadyCheckStatus.Unknown)
                continue;
            found.Add(
                (
                    NameOf(e.ContentId),
                    e.Status switch
                    {
                        ReadyCheckStatus.Ready => Answer.Ready,
                        ReadyCheckStatus.AwaitingResponse => Answer.Waiting,
                        _ => Answer.NotReady,
                    }
                )
            );
        }

        return found;
    }

    private static string NameOf(ulong id)
    {
        if (GroupManager.Instance() is var groups && groups != null && groups->GetGroup() is var g && g != null)
            foreach (ref var m in g->PartyMembers)
                if (m.ContentId == id)
                    return m.NameString;
        if (InfoProxyCrossRealm.Instance() is var cross && cross != null && InfoProxyCrossRealm.IsCrossRealmParty())
            for (var i = 0u; i < InfoProxyCrossRealm.GetGroupMemberCount(cross->LocalPlayerGroupIndex); i++)
                if (InfoProxyCrossRealm.GetGroupMember(i, cross->LocalPlayerGroupIndex) is var m && m != null && m->ContentId == id)
                    return m->NameString;
        return "";
    }

    public enum Answer
    {
        Waiting,
        Ready,
        NotReady,
    }
}
