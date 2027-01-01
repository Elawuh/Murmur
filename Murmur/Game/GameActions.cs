using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using Murmur.Text;
using Murmur.UI;

namespace Murmur.Game;

public sealed record MacroInfo(string Name, uint Icon, bool Shared, int Index)
{
    // Each character has their own in the same places.
    public string Key => $"{(Shared ? "shared" : "own")} {Index} {Name}";
}

public sealed record EmoteInfo(string Name, string Command, uint Icon, uint Id, string Category);

public sealed unsafe class GameActions(Plugin plugin)
{
    private List<EmoteInfo>? emotes;
    private List<CommandEntry>? gameCommands;
    private readonly Dictionary<string, string> shellCommands = new(StringComparer.OrdinalIgnoreCase);
    private static bool warned;
    private static IReadOnlyList<(Vector2 At, Vector2 Size)> menuAround = [];
    private static Vector2 menuFrom;
    private static int menuFrames;

    // For things the window asks every frame. After a game patch some lookups can fail until Dalamud catches up;
    // a missing name must not take the whole chat window down with it.
    private static T Safe<T>(Func<T> ask, T otherwise)
    {
        try
        {
            return ask();
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "A game lookup failed. Further ones are not logged.");
            warned = true;
            return otherwise;
        }
    }

    public (string Name, string World)? ReplyTo()
    {
        var who = plugin.Store.LastTeller ?? Safe<(string Name, string World)?>(FromGame, null);
        if (who is not { } w || !plugin.Mutes.Has(w.Name, w.World))
            return who;
        return plugin
            .Store.Tells.Where(c => !plugin.IsMuted(c))
            .Select(Core.Convs.ReplyTarget)
            .OfType<Core.Target>()
            .Select(t => ((string, string)?)(t.Name, t.World))
            .FirstOrDefault();
    }

    private static (string, string)? FromGame()
    {
        var m = AcquaintanceModule.Instance();
        if (m == null || m->NumTellHistoryEntries == 0)
            return null;
        var a = m->GetTellHistory(0);
        if (a == null)
            return null;
        var name = a->Name.ToString();
        var world = a->WorldName.ToString();
        if (world.Length == 0)
            world = Svc.Data.GetExcelSheet<World>().GetRowOrDefault(a->WorldId)?.Name.ExtractText() ?? "";
        return name.Length > 0 ? (name, world) : null;
    }

    public List<MacroInfo> Macros(bool shared) => Safe(() => AskMacros(shared), []);

    public static Func<bool, List<MacroInfo>> AskMacros = ReadMacros;

    private static List<MacroInfo> ReadMacros(bool shared)
    {
        var list = new List<MacroInfo>();
        var m = RaptureMacroModule.Instance();
        if (m == null)
            return list;
        for (var i = 0; i < 100; i++)
        {
            var macro = m->GetMacro(shared ? 1u : 0u, (uint)i);
            if (macro == null || !macro->IsNotEmpty())
                continue;
            var name = macro->Name.ToString();
            list.Add(new MacroInfo(name.Length > 0 ? name : $"Macro {i}", macro->IconId, shared, i));
        }

        return list;
    }

    public void RunMacro(MacroInfo info) =>
        Svc.Framework.RunOnTick(() =>
        {
            var m = RaptureMacroModule.Instance();
            var shell = RaptureShellModule.Instance();
            if (m == null || shell == null || shell->MacroLocked)
                return;
            var macro = m->GetMacro(info.Shared ? 1u : 0u, (uint)info.Index);
            if (macro != null && macro->IsNotEmpty())
                shell->ExecuteMacro(macro);
        });

    // Goes through all emotes and commands of the game, which takes a while the first time.
    public void Prepare() => gameCommands ??= TextCommands();

    public IReadOnlyList<EmoteInfo> Emotes() =>
        emotes ??= Svc
            .Data.GetExcelSheet<Emote>()
            .Where(e => e.Icon != 0 && e.TextCommand.RowId != 0 && e.TextCommand.IsValid)
            .Select(e => new EmoteInfo(
                e.Name.ExtractText(),
                e.TextCommand.Value.Command.ExtractText(),
                e.Icon,
                e.RowId,
                e.EmoteCategory.ValueNullable?.Name.ExtractText() ?? ""
            ))
            .Where(e => e.Name.Length > 0 && e.Command.StartsWith('/'))
            .OrderBy(e => e.Name)
            .ToList();

    public EmoteInfo? EmoteOf(string line)
    {
        var word = line.Trim().Split(' ')[0];
        if (!word.StartsWith('/'))
            return null;
        gameCommands ??= TextCommands();
        return Emotes().FirstOrDefault(e => e.Command.Equals(word, StringComparison.OrdinalIgnoreCase))
            ?? (
                gameCommands.FirstOrDefault(c => c.IsEmote && c.Name.Equals(word, StringComparison.OrdinalIgnoreCase)) is { } c
                    ? Emotes().FirstOrDefault(e => e.Name == c.Detail)
                    : null
            );
    }

    public static Func<EmoteInfo, bool> Unlocked = e => Safe(() => UIState.Instance()->IsEmoteUnlocked((ushort)e.Id), true);

    // Bypass Emote plays the others, when their command is used as usual.
    public static bool AnyEmote => OtherPlugins.IsOn(OtherPlugins.BypassEmote);

    public static PluginIcon? Bypass =>
        !AnyEmote
            ? null
            : Safe(
                () =>
                    Svc.Interface.InstalledPlugins.FirstOrDefault(p => p.InternalName == OtherPlugins.BypassEmote) is { } p
                        ? PluginIcons.Of(p)
                        : null,
                null
            ) ?? new PluginIcon(OtherPlugins.BypassEmote, "Bypass Emote", null);

    public IReadOnlyList<CommandEntry> Commands()
    {
        gameCommands ??= TextCommands();
        return gameCommands.Select(Named).Concat(PluginCommands()).Concat(plugin.Commands.Entries).DistinctBy(c => c.Name).ToList();
    }

    // The ones for a linkshell say which it is.
    private CommandEntry Named(CommandEntry c) =>
        shellCommands.TryGetValue(c.Name, out var conv) && Names.Tag(conv, "") is { Length: > 0 } name ? c with { Detail = name } : c;

    // Looked through once, not on the first frame that needs them.
    public bool Ready => gameCommands is not null;

    public static bool RunsInMacros(string command) => !Svc.Commands.Commands.TryGetValue(command, out var c) || c.AllowedInMacros;

    public bool Taken(string command)
    {
        gameCommands ??= TextCommands();
        return gameCommands.Exists(c => c.Name.Equals(command, StringComparison.OrdinalIgnoreCase))
            || Svc.Commands.Commands.Keys.Any(c => c.Equals(command, StringComparison.OrdinalIgnoreCase));
    }

    public static IEnumerable<CommandEntry> PluginCommands() =>
        Svc
            .Commands.Commands.Where(c => c.Value.ShowInHelp)
            .Select(c => new CommandEntry(
                c.Key,
                c.Value.HelpMessage.Split('\n')[0].Trim(),
                false,
                Safe(() => PluginIcons.Of(c.Value), null)
            ));

    private List<CommandEntry> TextCommands()
    {
        // Several emotes can share a command: each Grand Company has its own /gcsalute.
        var byCommand = Emotes()
            .DistinctBy(e => e.Command, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(e => e.Command, StringComparer.OrdinalIgnoreCase);
        var list = new List<CommandEntry>();
        var local = new Dictionary<string, string>();
        foreach (var c in Svc.Data.GetExcelSheet<TextCommand>())
        {
            var english = ChatCommand(c.RowId);
            var main = c.Command.ExtractText();
            var emote = byCommand.GetValueOrDefault(main);
            foreach (var name in new[] { main, c.ShortCommand.ExtractText(), c.Alias.ExtractText(), c.ShortAlias.ExtractText() })
                if (name.StartsWith('/'))
                {
                    list.Add(new CommandEntry(name, emote?.Name ?? (name == main ? "" : main), emote is not null, Icon: emote?.Icon ?? 0));
                    if (english.Length > 1 && char.IsDigit(english[^1]))
                        shellCommands[name] = (english[0] == 'c' ? "cw" : "ls") + english[^1];
                    if (english.Length > 0)
                        local[name[1..].ToLowerInvariant()] = english;
                }
        }

        CommandParser.Local = local;
        return list.DistinctBy(c => c.Name).ToList();
    }

    // The rows of the ones that pick a channel, which are the same in every language.
    private static string ChatCommand(uint row) =>
        row switch
        {
            >= 13 and <= 20 => $"cwl{row - 12}",
            >= 107 and <= 114 => $"l{row - 106}",
            26 => "dice",
            91 => "pt",
            92 => "cwl",
            101 => "n",
            102 => "s",
            103 => "sh",
            104 => "t",
            105 => "p",
            106 => "l",
            115 => "fc",
            116 => "e",
            117 => "y",
            118 => "r",
            119 => "a",
            _ => "",
        };

    public static IPlayerCharacter? Nearby(string name, string world) =>
        Players.Here.FirstOrDefault(p =>
            p.Name.TextValue == name && (world.Length == 0 || p.HomeWorld.ValueNullable?.Name.ExtractText() == world)
        );

    // Who a placeholder like <t> stands for right now.
    public static unsafe string NameFor(string sign)
    {
        var names = PronounModule.Instance();
        if (names == null)
            return "";
        var o = names->ResolvePlaceholder(sign, 1, 0);
        return o == null ? "" : o->NameString;
    }

    // The item or place a link in chat would show.
    public static unsafe string LinkFor(string sign)
    {
        if (sign == "<item>")
        {
            var chat = AgentChatLog.Instance();
            var id = chat == null ? 0 : chat->LinkedItem.ItemId;
            return id == 0 ? "" : Dalamud.Utility.ItemUtil.GetItemName(id).ExtractText();
        }

        var map = AgentMap.Instance();
        if (map == null || map->FlagMarkerCount == 0)
            return "";
        var flag = map->FlagMapMarkers[0];
        var link = new MapLinkPayload(flag.TerritoryId, flag.MapId, (int)(flag.XFloat * 1000), (int)(flag.YFloat * 1000));
        return $"{link.PlaceName} {link.CoordinateString}";
    }

    // The same for a tell. Only players can get one.
    public static unsafe Target? PlayerFor(string sign)
    {
        var names = PronounModule.Instance();
        var o = names == null ? null : names->ResolvePlaceholder(sign, 1, 0);
        return
            o != null
            && Svc.Objects.CreateObjectReference((nint)o) is IPlayerCharacter p
            && p.HomeWorld.ValueNullable?.Name.ExtractText() is { Length: > 0 } world
            ? new Target(Chan.Tell, 0, p.Name.TextValue, world)
            : null;
    }

    public static void Target(IPlayerCharacter p) => Svc.Targets.Target = p;

    public static void OpenPlate(string name, string world) =>
        Svc.Framework.RunOnTick(() =>
        {
            var a = AgentCharaCard.Instance();
            if (a == null)
                return;
            if (Nearby(name, world) is { } p)
                a->OpenCharaCard((GameObject*)p.Address);
            else if (CharacterId(name, world) is > 0 and var id)
                a->OpenCharaCard(id);
        });

    public static void Examine(string name, string world) =>
        Svc.Framework.RunOnTick(() =>
        {
            var a = AgentInspect.Instance();
            if (a != null && Nearby(name, world) is { } p)
                a->ExamineCharacter(p.EntityId);
        });

    public static ulong CharacterId(string name, string world) => Safe(() => FindCharacterId(name, world), 0ul);

    private static ulong FindCharacterId(string name, string world)
    {
        if (Nearby(name, world) is { } p)
            return ((Character*)p.Address)->ContentId;
        if (Friend(name, world).Id is > 0 and var friend)
            return friend;
        var log = RaptureLogModule.Instance();
        var worldId = WorldId(world);
        if (log == null || log->MsgSourceArray == null || worldId == 0)
            return 0;
        var wanted = Encoding.UTF8.GetBytes(name);
        var sources = new List<LogMessageSource>();
        for (var i = 0; i < log->MsgSourceArrayLength; i++)
            if (log->MsgSourceArray[i] is { ContentId: > 0 } s && s.World == worldId)
                sources.Add(s);

        // The list has no names, so check each against the sender of its message. Without a match, do nothing:
        // acting on the wrong person would be worse.
        using var sender = new Utf8String();
        using var text = new Utf8String();
        foreach (var s in sources.OrderByDescending(s => s.LogMessageIndex).Take(200))
        {
            LogInfo info;
            int time;
            if (log->GetLogMessageDetail(s.LogMessageIndex, &info, &sender, &text, &time) && HasName(sender.AsSpan(), wanted))
                return s.ContentId;
        }

        return 0;
    }

    // The whole name, so that looking for "Ann Lee" never finds "Joann Lee".
    public static bool HasName(ReadOnlySpan<byte> sender, ReadOnlySpan<byte> name)
    {
        for (var from = 0; name.Length > 0 && sender[from..].IndexOf(name) is >= 0 and var at; from += at + 1)
        {
            var (start, end) = (from + at, from + at + name.Length);
            if ((start == 0 || !InName(sender[start - 1])) && (end == sender.Length || !InName(sender[end])))
                return true;
        }

        return false;
    }

    private static bool InName(byte b) => char.IsAsciiLetter((char)b) || b is (byte)'\'' or (byte)'-';

    public static uint WorldId(string world) =>
        Svc.Data.GetExcelSheet<World>().FirstOrDefault(w => w.IsPublic && w.Name.ExtractText() == world).RowId;

    public static bool HasGameMenu(string name, string world) => Nearby(name, world) is not null || Safe(() => PartySlot(name) >= 0, false);

    public static void OpenGameMenu(string name, string world, IReadOnlyList<(Vector2 At, Vector2 Size)> around, Vector2 from) =>
        Svc.Framework.RunOnTick(() =>
        {
            var hud = AgentHUD.Instance();
            if (hud == null)
                return;
            (menuAround, menuFrom, menuFrames) = (around, from, 30);
            if (Nearby(name, world) is { } p)
            {
                hud->OpenContextMenuFromTarget((GameObject*)p.Address);
                return;
            }

            var slot = PartySlot(name);
            var list = Svc.GameGui.GetAddonByName<AtkUnitBase>("_PartyList");
            if (slot < 0 || list == null)
                return;
            hud->OpenContextMenuFromPartyAddon(list->Id, slot);
            // Party order on screen and in memory can differ. Never leave a menu open for someone else.
            var context = AgentContext.Instance();
            if (context != null && context->TargetName.ToString() != name)
            {
                Svc.Log.Warning("The party menu opened for the wrong member, so it was closed");
                context->Hide();
            }
        });

    private static int PartySlot(string name)
    {
        var hud = AgentHUD.Instance();
        if (hud == null)
            return -1;
        for (var i = 0; i < Math.Min((int)hud->PartyMemberCount, hud->PartyMembers.Length); i++)
            if (hud->PartyMembers[i].Name.HasValue && hud->PartyMembers[i].Name.ToString() == name)
                return i;
        return -1;
    }

    public static Func<bool> GameMenuOpen = () =>
        Svc.GameGui.GetAddonByName<AtkUnitBase>("ContextMenu") is var menu && menu != null && menu->IsVisible;

    // Also when one of Murmur's windows lies on top of it.
    public static unsafe bool OverGameUi()
    {
        var stage = AtkStage.Instance();
        return stage != null && stage->AtkCollisionManager != null && stage->AtkCollisionManager->IntersectingAddon != null;
    }

    public static void PlaceGameMenu()
    {
        if (menuFrames <= 0)
            return;
        menuFrames--;
        var menu = Svc.GameGui.GetAddonByName<AtkUnitBase>("ContextMenu");
        if (menu == null || !menu->IsReady || !menu->IsVisible)
            return;
        // With one already open, the game takes a moment to change it for the next.
        menuFrames = Math.Min(menuFrames, 10);
        var screen = ImGui.GetMainViewport();
        var size = new Vector2(menu->GetScaledWidth(true), menu->GetScaledHeight(true));
        var at = MenuSpot.Find(size, menuFrom, menuAround, (screen.Pos, screen.Size)) - screen.Pos;
        menu->SetPosition((short)at.X, (short)at.Y);
    }

    // The game invites people on this world by name, and those on another one by character id.
    public static void Invite(string name, string world, bool elsewhere) =>
        Svc.Framework.RunOnTick(() =>
        {
            var proxy = InfoProxyPartyInvite.Instance();
            var worldId = WorldId(world);
            if (proxy == null || worldId == 0)
                return;
            var id = CharacterId(name, world);
            if (Svc.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty])
            {
                if (Nearby(name, world) is { } p)
                    proxy->InviteToPartyInInstanceByEntityId(p.EntityId);
                else if (id != 0)
                    proxy->InviteToPartyInInstanceByContentId(id);
            }
            else if (elsewhere && id != 0)
                proxy->InviteToPartyContentId(id, (ushort)worldId);
            else
                proxy->InviteToParty(id, name, (ushort)worldId);
        });

    // Whether someone is on another world right now. Null if the game doesn't know.
    public static bool? Elsewhere(string name, string world)
    {
        if (Nearby(name, world) is not null)
            return false;
        var here = Svc.Player.CurrentWorld.RowId;
        return here > 0 && Safe(() => Friend(name, world).World, (ushort)0) is > 0 and var there ? there != here : null;
    }

    private static (ulong Id, ushort World, ulong State) Friend(string name, string world)
    {
        var list = InfoProxyFriendList.Instance();
        var home = WorldId(world);
        if (list == null || home == 0)
            return default;
        foreach (ref readonly var f in list->CharDataSpan)
            if (f.HomeWorld == home && f.NameString == name)
                return (f.ContentId, f.CurrentWorld, (ulong)f.State);
        return default;
    }

    // Whether someone has a party listed in the Party Finder, as far as their status says.
    public static Func<string, string, bool> Recruits = (name, world) =>
        Nearby(name, world) is { } p
            ? p.OnlineStatus.RowId == Statuses.Recruiting
            : Safe(() => (Friend(name, world).State & (1ul << Statuses.Recruiting)) != 0, false);

    // Friends who are a mentor or so. Someone near you only shows one thing at a time, and this is known from the friend list.
    public static Dictionary<(string Name, ushort Home), ulong> LastingOfFriends()
    {
        var found = new Dictionary<(string, ushort), ulong>();
        var list = InfoProxyFriendList.Instance();
        if (list != null)
            foreach (ref readonly var f in list->CharDataSpan)
                if (((ulong)f.State & Statuses.Lasting) is > 0 and var lasting)
                    found[(f.NameString, f.HomeWorld)] = lasting;
        return found;
    }

    public static void OpenListing(string name, string world) =>
        Svc.Framework.RunOnTick(() =>
        {
            var finder = AgentLookingForGroup.Instance();
            if (finder != null && CharacterId(name, world) is > 0 and var id)
                finder->OpenListingByContentId(id);
        });

    public static void OpenPage(LinkMacroPayloadType kind, uint id) =>
        Svc.Framework.RunOnTick(() =>
        {
            switch (kind)
            {
                case LinkMacroPayloadType.Achievement when AgentAchievement.Instance() is var a && a != null:
                    a->OpenById(id);
                    break;
                case LinkMacroPayloadType.HowTo when AgentHowTo.Instance() is var h && h != null:
                    h->OpenHowTo(id);
                    break;
                case LinkMacroPayloadType.PartyFinderNotification when AgentLookingForGroup.Instance() is var f && f != null:
                    if (!f->IsAgentActive())
                        f->Show();
                    break;
            }
        });

    public static string? StatusOf(uint id) =>
        Svc.Data.GetExcelSheet<Status>().GetRowOrDefault(id) is { } s && s.Name.ExtractText() is { Length: > 0 } name
            ? $"{name}\n{s.Description.ExtractText()}".Trim()
            : null;

    public static void TryOn(uint itemId) => AgentTryon.TryOn(0, itemId);

    public static bool LinkItem(uint rawItemId)
    {
        var a = AgentChatLog.Instance();
        if (a == null)
            return false;
        LinkCatcher.Quietly(() => a->LinkItem(rawItemId));
        return true;
    }

    public static void Open(Payload? payload, ReadOnlySpan<byte> fromLink)
    {
        switch (payload)
        {
            case MapLinkPayload map:
                Svc.GameGui.OpenMapWithMapLink(map);
                break;
            case PartyFinderPayload pf when pf.ListingId != 0:
                var finder = AgentLookingForGroup.Instance();
                if (finder != null)
                    finder->OpenListing(pf.ListingId);
                break;
            case QuestPayload q:
                var journal = AgentQuestJournal.Instance();
                if (journal != null)
                    journal->OpenForQuest(q.Quest.RowId & 0xFFFF, 1);
                break;
            case DalamudLinkPayload d when Svc.Chat.RegisteredLinkHandlers.TryGetValue((d.Plugin, d.CommandId), out var handler):
                var link = new Lumina.Text.SeStringBuilder();
                foreach (var p in new ReadOnlySeStringSpan(fromLink))
                {
                    link.Append(p);
                    if (
                        p.Type == ReadOnlySePayloadType.Macro
                        && p.MacroCode == MacroCode.Link
                        && p.TryGetExpression(out var e)
                        && e.TryGetUInt(out var t)
                        && t == (uint)LinkMacroPayloadType.Terminator
                    )
                        break;
                }

                handler(d.CommandId, SeString.Parse(link.ToArray()));
                break;
        }
    }

    public static string LinkshellName(string conv) =>
        Safe(() => ReadLinkshellName(conv) is { Length: > 0 } n ? n : ChannelListName(conv), "");

    public static string CompanyName() =>
        Safe(
            () =>
            {
                var company = InfoProxyFreeCompany.Instance();
                return company == null || company->Id == 0 ? "" : company->NameString.Trim();
            },
            ""
        );

    public static List<string> Linkshells() =>
        [.. new[] { "ls", "cw" }.SelectMany(k => Enumerable.Range(1, 8).Select(i => k + i)).Where(c => LinkshellName(c).Length > 0)];

    private static string ChannelListName(string conv)
    {
        var a = AgentChatLog.Instance();
        if (a == null)
            return "";
        var names = conv[0] == 'c' ? a->ChannelSelectorCWLSNames : a->ChannelSelectorLSNames;
        return names[conv[2] - '1'].ToString().Trim();
    }

    private static string ReadLinkshellName(string conv)
    {
        var i = (uint)(conv[2] - '1');
        if (conv[0] == 'c')
        {
            var cw = InfoProxyCrossWorldLinkshell.Instance();
            var n = cw == null ? null : cw->GetCrossworldLinkshellName(i);
            return n == null ? "" : n->ToString();
        }

        var ls = InfoProxyLinkshell.Instance();
        if (ls == null || i >= ls->GetEntryCount())
            return "";
        var info = ls->GetLinkshellInfo(i);
        return info == null || info->Id == 0 ? "" : ls->GetLinkshellName(info->Id).ToString();
    }
}
