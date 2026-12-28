using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

public sealed unsafe class Jobs
{
    public Func<IEnumerable<(string Name, string World, byte Job)>> Read = ReadInGame;
    public Func<IEnumerable<(string Name, string World, byte Job)>> ReadFar = ListedInGame;
    private DateTime nextFar;
    private bool warned;

    public JobNames Names { get; } = new();

    public void Refresh(bool everyone = false)
    {
        try
        {
            Names.Set(Read());
            if (!everyone || DateTime.UtcNow < nextFar)
                return;
            nextFar = DateTime.UtcNow.AddSeconds(10);
            Names.SetFar(ReadFar());
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not look up jobs. Further failures are not logged.");
            warned = true;
        }
    }

    public void Clear()
    {
        Names.Clear();
        nextFar = default;
    }

    private static List<(string, string, byte)> ListedInGame()
    {
        var found = new List<(string, string, byte)>();
        var worlds = Svc.Data.GetExcelSheet<World>();
        void Add(ReadOnlySpan<InfoProxyCommonList.CharacterData> list)
        {
            foreach (ref readonly var p in list)
                if (p.Job != 0 && p.NameString is { Length: > 0 } name && worlds.GetRowOrDefault(p.HomeWorld) is { } w)
                    found.Add((name, w.Name.ExtractText(), p.Job));
        }

        if (InfoProxyLinkshellMember.Instance() is var shell && shell != null)
            Add(shell->CharDataSpan);
        if (InfoProxyCrossWorldLinkshellMember.Instance() is var cross && cross != null)
            Add(cross->CharDataSpan);
        if (InfoProxyFreeCompanyMember.Instance() is var company && company != null)
            Add(company->CharDataSpan);
        if (InfoProxyFriendList.Instance() is var friends && friends != null)
            Add(friends->CharDataSpan);
        return found;
    }

    private static List<(string, string, byte)> ReadInGame()
    {
        var found = new List<(string, string, byte)>();
        var worlds = Svc.Data.GetExcelSheet<World>();
        void Add(string name, uint world, byte job)
        {
            if (name.Length > 0 && worlds.GetRowOrDefault(world) is { } w)
                found.Add((name, w.Name.ExtractText(), job));
        }

        foreach (var p in Svc.Objects.OfType<IPlayerCharacter>())
            Add(p.Name.TextValue, p.HomeWorld.RowId, (byte)p.ClassJob.RowId);

        var cross = InfoProxyCrossRealm.Instance();
        if (cross != null && InfoProxyCrossRealm.IsCrossRealmParty())
            for (var g = 0; g < cross->GroupCount; g++)
            for (var i = 0u; i < InfoProxyCrossRealm.GetGroupMemberCount(g); i++)
                if (InfoProxyCrossRealm.GetGroupMember(i, g) is var m && m != null)
                    Add(m->NameString, (uint)m->HomeWorld, m->ClassJobId);

        var groups = GroupManager.Instance();
        if (groups != null && groups->GetGroup() is var group && group != null)
        {
            if (group->IsAlliance)
                foreach (ref var m in group->AllianceMembers)
                    Add(m.NameString, m.HomeWorld, m.ClassJob);
            for (var i = 0; i < Math.Min((int)group->MemberCount, group->PartyMembers.Length); i++)
                Add(group->PartyMembers[i].NameString, group->PartyMembers[i].HomeWorld, group->PartyMembers[i].ClassJob);
        }

        if (PlayerState.Instance() is var me && me != null && Svc.Player.IsLoaded)
            Add(Svc.Player.CharacterName, Svc.Player.HomeWorld.RowId, me->CurrentClassJobId);
        return found;
    }
}
