using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Config;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace Murmur.Game;

public sealed unsafe class Standing
{
    private const uint AwayStatus = 17;

    public Func<State> Read = ReadInGame;
    public System.Action Join = () =>
    {
        var n = InfoProxyNoviceNetwork.Instance();
        if (n != null)
            n->SendJoinRequest();
    };
    public System.Action Leave = InfoProxyNoviceNetwork.Leave;
    private DateTime next;
    private bool warned;

    public State Now { get; private set; }

    // Whether what you do with an emote is written in chat, which the game never shows.
    public string? SilentEmotes(Plugin plugin, bool on)
    {
        next = DateTime.UtcNow.AddSeconds(0.2);
        return plugin.Outbox.Send(on ? "/emotelog off" : "/emotelog on", Core.Target.Say);
    }

    public void Update()
    {
        if (DateTime.UtcNow < next)
            return;
        next = DateTime.UtcNow.AddSeconds(0.5);
        try
        {
            Now = Svc.ClientState.IsLoggedIn ? Read() : default;
        }
        catch (Exception e)
        {
            Now = default;
            if (!warned)
                Svc.Log.Warning(e, "Could not read your status");
            warned = true;
        }
    }

    public void JoinNovice() => Run(Join);

    public void LeaveNovice() => Run(Leave);

    private static void Run(System.Action what) =>
        Svc.Framework.RunOnTick(() =>
        {
            try
            {
                what();
            }
            catch (Exception e)
            {
                Svc.Log.Warning(e, "The Novice Network did not answer");
            }
        });

    private static State ReadInGame()
    {
        var p = PlayerState.Instance();
        var n = InfoProxyNoviceNetwork.Instance();
        return new State(
            Svc.Objects.LocalPlayer?.OnlineStatus.RowId == AwayStatus,
            n != null && n->IsInNoviceNetwork,
            p != null && (p->IsMentor() || p->IsNovice() || p->IsReturner()),
            !Svc.Condition[ConditionFlag.BoundByDuty] && (Svc.Party.Length > 1 || InfoProxyCrossRealm.IsCrossRealmParty()),
            Svc.GameConfig.TryGet(UiConfigOption.EmoteTextType, out uint shows) && shows == 0
        );
    }

    public readonly record struct State(bool Away, bool InNovice, bool Allowed, bool InParty = false, bool Silent = false);
}
