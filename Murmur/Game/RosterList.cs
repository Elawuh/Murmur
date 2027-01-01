using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// The game's own lists of friends and members.
public static unsafe class RosterList
{
    public readonly record struct Entry(string Name, string World, Presence Is, string Where, uint Status = 0);

    // Asks for the members of a cross-world linkshell by its number. Nothing in the game's known functions does.
    private const string AskCrossWorld =
        "40 53 48 83 EC 20 8B C2 48 69 D0 88 00 00 00 48 8B 9C 0A 70 01 00 00 48 85 DB 74 ?? 48 8B 49 08 48 8B 01 "
        + "FF 90 ?? ?? ?? ?? 48 8B 88 ?? ?? ?? ?? 48 85 C9 74 ?? 48 8B D3";

    // Looking through the whole game takes a moment, so not while it waits.
    private static readonly Lazy<Task<nint>> crossWorld = new(() => Task.Run(FindCrossWorld));

    private static nint FindCrossWorld()
    {
        if (Svc.Scanner.TryScanText(AskCrossWorld, out var at))
            return at;
        Svc.Log.Warning("The members of cross-world linkshells can't be asked for in this version of the game.");
        return 0;
    }

    // Which one a list is about, where its own window keeps it.
    private const int Which = 0xD0,
        WhichChat = 0xD8,
        OnlineMembers = 0xE0,
        IsComplete = 0xC8;

    // With its window open, the game is looking after the list itself.
    public static bool Ready(string id)
    {
        if (!Svc.ClientState.IsLoggedIn || Svc.ClientState.IsPvP)
            return false;
        if (Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
            return false;
        if (id[0] == 'c' && !crossWorld.Value.IsCompleted)
            return false;
        return !(
            id == Roster.Friends ? FriendsOpen()
            : id == Convs.Company ? AgentFreeCompany.Instance()->IsAgentActive()
            : id[0] == 'c' ? AgentCrossWorldLinkshell.Instance()->IsAgentActive()
            : AgentLinkshell.Instance()->IsAgentActive()
        );
    }

    public static bool FriendsOpen() => AgentFriendlist.Instance()->IsAgentActive();

    public static bool Ask(string id) =>
        id == Roster.Friends ? AskFriends()
        : id == Convs.Company ? AskCompany()
        : id[0] == 'c' ? AskCross((uint)(id[2] - '1'))
        : AskShell((uint)(id[2] - '1'));

    private static bool AskFriends()
    {
        var list = InfoProxyFriendList.Instance();
        return list != null && list->RequestData();
    }

    private static bool AskCompany()
    {
        var list = InfoProxyFreeCompanyMember.Instance();
        var company = InfoProxyFreeCompany.Instance();
        if (list == null || company == null || company->Id == 0)
            return false;
        if (list->FreeCompanyId == 0)
            list->FreeCompanyId = company->Id;
        // Without this number it would send those who are offline.
        var online = (ushort*)((byte*)list + OnlineMembers);
        if (*online == 0)
            *online = Math.Max((ushort)1, company->OnlineMembers);
        var sent = list->RequestData();
        if (sent)
            list->ClearData();
        return sent;
    }

    private static bool AskShell(uint i)
    {
        var list = InfoProxyLinkshellMember.Instance();
        var shells = InfoProxyLinkshell.Instance();
        if (list == null || shells == null || i >= shells->GetEntryCount())
            return false;
        var shell = shells->GetLinkshellInfo(i);
        if (shell == null || shell->Id == 0)
            return false;
        *(ulong*)((byte*)list + Which) = shell->Id;
        *(ulong*)((byte*)list + WhichChat) = shell->ChatId;
        return list->RequestData();
    }

    // There is one list for all linkshells.
    private static bool IsAbout(InfoProxyCommonList* list, uint i)
    {
        var shells = InfoProxyLinkshell.Instance();
        var shell = shells == null || i >= shells->GetEntryCount() ? null : shells->GetLinkshellInfo(i);
        return shell != null && shell->Id != 0 && *(ulong*)((byte*)list + Which) == shell->Id;
    }

    private static bool AskCross(uint i)
    {
        var shells = InfoProxyCrossWorldLinkshell.Instance();
        return shells != null
            && i < 8
            && crossWorld.Value is { IsCompletedSuccessfully: true, Result: not 0 and var at }
            && ((delegate* unmanaged<InfoProxyCrossWorldLinkshell*, uint, byte>)at)(shells, i) != 0;
    }

    private static InfoProxyCommonList* ListOf(string id) =>
        id == Roster.Friends ? (InfoProxyCommonList*)InfoProxyFriendList.Instance()
        : id == Convs.Company ? (InfoProxyCommonList*)InfoProxyFreeCompanyMember.Instance()
        : id[0] == 'c' ? (InfoProxyCommonList*)InfoProxyCrossWorldLinkshellMember.Instance()
        : (InfoProxyCommonList*)InfoProxyLinkshellMember.Instance();

    // The game takes this back when it asks, and sets it with the last of the answer. Not for a free company.
    public static bool? Complete(string id) =>
        id != Convs.Company && ListOf(id) is var list && list != null ? *((byte*)list + IsComplete) != 0 : null;

    public static List<Entry> Read(string id)
    {
        var list = ListOf(id);
        var all = new List<Entry>();
        if (list == null || list->CharData == null || (id[0] == 'l' && !IsAbout(list, (uint)(id[2] - '1'))))
            return all;
        var (worlds, places) = (Svc.Data.GetExcelSheet<World>(), Svc.Data.GetExcelSheet<TerritoryType>());
        foreach (ref readonly var p in list->CharDataSpan)
        {
            var now = Online.FromState((ulong)p.State);
            var where = "";
            if (now != Presence.Offline)
            {
                where = places.GetRowOrDefault(p.Location)?.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
                if (p.CurrentWorld != p.HomeWorld && worlds.GetRowOrDefault(p.CurrentWorld)?.Name.ExtractText() is { Length: > 0 } world)
                    where = where.Length > 0 ? $"{where}, {world}" : world;
            }
            all.Add(
                new Entry(
                    p.NameString,
                    worlds.GetRowOrDefault(p.HomeWorld)?.Name.ExtractText() ?? "",
                    now,
                    where,
                    Statuses.First((ulong)p.State)
                )
            );
        }

        return all;
    }
}
