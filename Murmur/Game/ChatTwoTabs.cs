using System.Text.Json;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

namespace Murmur.Game;

// The tabs somebody made in Chat 2. Its settings are only read.
public static class ChatTwoTabs
{
    private const int Tell = 0;

    public static List<CustomTab> Read(string json)
    {
        using var all = JsonDocument.Parse(json);
        var found = new List<CustomTab>();
        if (!all.RootElement.TryGetProperty("Tabs", out var tabs) || tabs.ValueKind != JsonValueKind.Array)
            return found;
        foreach (var t in tabs.EnumerateArray())
        {
            var channel = t.TryGetProperty("Channel", out var c) && c.TryGetInt32OrNull() is { } n ? n : -1;
            // One for a tell with someone. Murmur has those by itself.
            if (channel == Tell || (t.TryGetProperty("IsTempTab", out var temp) && temp.ValueKind == JsonValueKind.True))
                continue;
            if (!t.TryGetProperty("SelectedChannels", out var selected) || selected.ValueKind != JsonValueKind.Object)
                continue;
            List<string> from = [];
            foreach (var one in selected.EnumerateObject())
                if (Source(one.Name) is { } kind)
                    from = Kind.Switch(from, kind, true);
            if (from.Count == 0)
                continue;
            var name = t.TryGetProperty("Name", out var said) ? said.GetString()?.Trim() ?? "" : "";
            var tab = new CustomTab { Name = name.Length > 0 ? name : "Chat 2", From = from };
            if (channel > Tell && OpenCatcher.ToTarget(new OpenCatcher.Channel(channel, 0)) is { } to)
                tab.Reply = from.Find(f => Sources.Target(f)?.Prefix == to.Prefix) ?? "";
            var chats = from.Select(ChatOf).Distinct().ToList();
            if (chats is [var only] && !Convs.IsTell(only))
                tab.Icon = (int)Names.Icon(only);
            found.Add(tab);
        }

        return found;
    }

    // Those that aren't there yet get a place among the others. Returns how many that were.
    public static int Add(List<CustomTab> to, IEnumerable<CustomTab> found)
    {
        var added = 0;
        foreach (var tab in found)
        {
            if (to.Exists(t => t.Name == tab.Name && t.From.ToHashSet().SetEquals(tab.From)))
                continue;
            tab.Id = CustomTab.New(to).Id;
            to.Add(tab);
            added++;
        }

        return added;
    }

    private static string ChatOf(string from) => Sources.Conv(from.IndexOf(':') is > 0 and var at ? from[..at] : from);

    private static int? TryGetInt32OrNull(this JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : null;

    // Null for what Murmur doesn't have, and for notices about a channel, which would bring in the whole channel.
    private static string? Source(string name)
    {
        if (
            name.StartsWith('$')
            || name.StartsWith("ExtraChat", StringComparison.Ordinal)
            || name.StartsWith("Gm", StringComparison.Ordinal)
        )
            return null;
        if (name is "NoviceNetworkSystem" or "PvpTeamAnnouncement" or "PvpTeamLoginLogout")
            return null;
        if (name is "TellIncoming" or "TellOutgoing")
            return Sources.Tells;
        if (name is "Damage" or "Miss" or "Action" or "Item" or "Healing" or "GainBuff" or "GainDebuff" or "LoseBuff" or "LoseDebuff")
            return Convs.Battle;
        if (name.StartsWith("Linkshell", StringComparison.Ordinal))
            return "ls" + name[^1];
        if (name.StartsWith("CrossLinkshell", StringComparison.Ordinal))
            return "cw" + name[^1];
        var type = name switch
        {
            "NpcAnnouncement" => XivChatType.NPCDialogueAnnouncements,
            "Error" => XivChatType.ErrorMessage,
            "System" => XivChatType.SystemMessage,
            "GatheringSystem" => XivChatType.GatheringSystemMessage,
            _ => Enum.TryParse<XivChatType>(name, true, out var same) ? same : XivChatType.None,
        };
        return type == XivChatType.None ? "log:other" : Kind.Of(Sources.Of(Convs.For(type), type), type);
    }
}
