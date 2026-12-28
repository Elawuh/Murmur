using Dalamud.Game.ClientState.Conditions;

namespace Murmur.Game;

public sealed class HoverFocus(Func<bool> enabled) : IDisposable
{
    // The game and other plugins do a lot for each new target, so running down a list should not change it for everyone.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.3),
        Leave = TimeSpan.FromSeconds(0.1);

    public Func<string, string, ulong> Find = (name, world) => GameActions.Nearby(name, world)?.GameObjectId ?? 0;
    public Func<ulong> Get = () => Svc.Targets.FocusTarget?.GameObjectId ?? 0;
    public Action<ulong> Set = id => Svc.Targets.FocusTarget = id == 0 ? null : Svc.Objects.SearchById(id);
    public Func<bool> Busy = () => Svc.Condition[ConditionFlag.InCombat];
    public Func<DateTime> Now = () => DateTime.UtcNow;

    private (string Name, string World) over;
    private DateTime since,
        seen;
    private bool looked;
    private ulong ours,
        before;

    public bool Pointing => Now() - seen <= Leave;

    public bool Holds => ours != 0;

    public void Over(string name, string world)
    {
        var now = Now();
        if (over != (name, world) || now - seen > Leave)
            (over, since, looked) = ((name, world), now, false);
        seen = now;
    }

    public void Update()
    {
        var now = Now();
        var pointing = now - seen <= Leave && enabled() && !Busy();
        if (!pointing)
        {
            Restore();
            return;
        }
        if (looked || now - since < Settle)
            return;
        looked = true;
        Restore();
        var id = Find(over.Name, over.World);
        if (id == 0)
            return;
        before = Get();
        if (before == id)
            return;
        ours = id;
        Set(id);
    }

    private void Restore()
    {
        if (ours == 0)
            return;
        if (Get() == ours)
            Set(before);
        ours = before = 0;
    }

    public void Dispose() => Restore();
}
