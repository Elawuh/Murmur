using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Lumina.Text;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.Game;

public sealed unsafe class PartyWatch(Plugin plugin)
{
    private readonly PartyChange change = new();
    private bool warned;

    public Func<List<PartyChange.Member>?> Read = ReadInGame;

    public void Clear() => change.Clear();

    public void Update()
    {
        try
        {
            foreach (var line in change.Look(Read()))
                if (plugin.Config.PartyChanges)
                    plugin.Listener.Put(Message(line));
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not look at your party. Further failures are not logged.");
            warned = true;
        }
    }

    private ChatMessage Message(PartyChange.Line line)
    {
        var sb = new SeStringBuilder().Append(line.Before);
        for (var i = 0; i < line.Who.Count; i++)
        {
            var m = line.Who[i];
            UI.Names.Mask.Learn(m.Name, true);
            if (i > 0)
                sb.Append(i == line.Who.Count - 1 ? " and " : ", ");
            if (plugin.Config.JobIcons && JobNames.Icon(m.Job) is > 0 and var icon)
                sb.AppendIcon(icon).Append(" ");
            sb.PushLinkCharacter(m.Name, GameActions.WorldId(m.World)).Append(m.Name).PopLink();
        }

        var body = sb.Append(line.After).ToArray();
        return new ChatMessage
        {
            Time = DateTime.Now,
            Type = XivChatType.SystemMessage,
            Conv = Convs.Party,
            Body = body,
            Text = MessageText.Plain(body),
            Quiet = true,
        };
    }

    private static List<PartyChange.Member>? ReadInGame()
    {
        if (
            !Svc.ClientState.IsLoggedIn
            || !Svc.Player.IsLoaded
            || Svc.Condition[ConditionFlag.BetweenAreas]
            || Svc.Condition[ConditionFlag.BetweenAreas51]
        )
            return null;
        var found = new List<PartyChange.Member>();
        var worlds = Svc.Data.GetExcelSheet<World>();
        var (me, home) = (Svc.Player.CharacterName, Svc.Player.HomeWorld.RowId);
        void Add(string name, uint world, byte job)
        {
            if (name.Length > 0 && !(name == me && world == home) && worlds.GetRowOrDefault(world) is { } w)
                found.Add(new(name, w.Name.ExtractText(), job));
        }

        var groups = GroupManager.Instance();
        if (groups != null && groups->GetGroup() is var g && g != null && g->MemberCount > 0)
        {
            for (var i = 0; i < Math.Min((int)g->MemberCount, g->PartyMembers.Length); i++)
                Add(g->PartyMembers[i].NameString, g->PartyMembers[i].HomeWorld, g->PartyMembers[i].ClassJob);
            return found;
        }

        var cross = InfoProxyCrossRealm.Instance();
        if (cross != null && InfoProxyCrossRealm.IsCrossRealmParty())
            for (var i = 0u; i < InfoProxyCrossRealm.GetGroupMemberCount(cross->LocalPlayerGroupIndex); i++)
                if (InfoProxyCrossRealm.GetGroupMember(i, cross->LocalPlayerGroupIndex) is var m && m != null)
                    Add(m->NameString, (uint)m->HomeWorld, m->ClassJobId);
        return found;
    }
}
