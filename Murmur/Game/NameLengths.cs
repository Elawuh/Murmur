using Dalamud.Game.Config;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// How much of someone's name is shown: what the game is set to, or what was chosen for people like them.
public sealed unsafe class NameLengths(Plugin plugin)
{
    public Func<uint> Setting = () => Svc.GameConfig.TryGet(UiConfigOption.LogNameType, out uint n) ? n : 0;
    public Func<(List<(string Name, string World)> Party, List<(string Name, string World)> Alliance)> ReadGroups = InGame;
    private readonly Dictionary<string, Relation> near = [];
    private NameStyle game = NameStyle.Full;
    private bool warned;

    public string Of(string name, string world)
    {
        var nickname = plugin.Nicknames.Of(name, world);
        return nickname.Length == 0 ? Shortened(name, world)
            : plugin.Config.NameWithNickname ? $"{nickname} ({Shortened(name, world)})"
            : nickname;
    }

    private string Shortened(string name, string world)
    {
        var how = plugin.Config.NameStyles;
        // Mostly there is nothing to look up.
        if (how.Count == 0 && game == NameStyle.Full)
            return name;
        var style = how.GetValueOrDefault(Is(name, world));
        return ShortName.Of(name, style == NameStyle.Game ? game : style);
    }

    // The world isn't known for names inside a message.
    private Relation Is(string name, string world)
    {
        if (name == plugin.PlayerName && (world.Length == 0 || world == plugin.HomeWorld))
            return Relation.You;
        if (near.TryGetValue(world.Length > 0 ? $"{name}@{world}" : name, out var there))
            return there;
        var people = plugin.People;
        if (world.Length > 0 ? people.IsFriend(name, world) : people.Friends.Contains(name))
            return Relation.Friend;
        return (world.Length > 0 ? people.IsCompany(name, world) : people.IsCompany(name)) ? Relation.Company : Relation.Other;
    }

    // Whether names may have to be written another way now.
    public bool Refresh()
    {
        try
        {
            var now = Setting() switch
            {
                1 => NameStyle.Surname,
                2 => NameStyle.Forename,
                3 => NameStyle.Initials,
                _ => NameStyle.Full,
            };
            var changed = now != game;
            game = now;
            var how = plugin.Config.NameStyles;
            if (
                !how.ContainsKey(Relation.Party)
                && !how.ContainsKey(Relation.Alliance)
                && !how.ContainsKey(Relation.Friend)
                && !how.ContainsKey(Relation.Other)
            )
            {
                near.Clear();
                return changed;
            }

            var (party, alliance) = ReadGroups();
            var found = new Dictionary<string, Relation>();
            foreach (var (people, relation) in new[] { (party, Relation.Party), (alliance, Relation.Alliance) })
            foreach (var (name, world) in people)
            {
                found.TryAdd($"{name}@{world}", relation);
                found.TryAdd(name, relation);
            }

            if (found.Count == near.Count && found.All(f => near.TryGetValue(f.Key, out var was) && was == f.Value))
                return changed;
            near.Clear();
            foreach (var (key, relation) in found)
                near.Add(key, relation);
            return true;
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not look up how names are shown. Further failures are not logged.");
            warned = true;
            return false;
        }
    }

    private static (List<(string, string)>, List<(string, string)>) InGame()
    {
        var (party, alliance) = (new List<(string, string)>(), new List<(string, string)>());
        var worlds = Svc.Data.GetExcelSheet<World>();
        void Add(List<(string, string)> to, string name, uint world)
        {
            if (name.Length > 0 && worlds.GetRowOrDefault(world) is { } w)
                to.Add((name, w.Name.ExtractText()));
        }

        var groups = GroupManager.Instance();
        if (groups != null && groups->GetGroup() is var group && group != null && group->MemberCount > 0)
        {
            for (var i = 0; i < Math.Min((int)group->MemberCount, group->PartyMembers.Length); i++)
                Add(party, group->PartyMembers[i].NameString, group->PartyMembers[i].HomeWorld);
            if (group->IsAlliance)
                foreach (ref var m in group->AllianceMembers)
                    Add(alliance, m.NameString, m.HomeWorld);
            return (party, alliance);
        }

        var cross = InfoProxyCrossRealm.Instance();
        if (cross == null || !InfoProxyCrossRealm.IsCrossRealmParty())
            return (party, alliance);
        for (var g = 0; g < cross->GroupCount; g++)
        for (var i = 0u; i < InfoProxyCrossRealm.GetGroupMemberCount(g); i++)
            if (InfoProxyCrossRealm.GetGroupMember(i, g) is var m && m != null)
                Add(g == cross->LocalPlayerGroupIndex ? party : alliance, m->NameString, (uint)m->HomeWorld);
        return (party, alliance);
    }
}
