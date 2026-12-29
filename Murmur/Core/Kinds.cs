using Dalamud.Game.Text;

namespace Murmur.Core;

// What alerts and the game log are made of, for tabs that only want some of it.
public sealed record Kind(string Id, string Name, params XivChatType[] Types)
{
    public static readonly Kind[] All =
    [
        new("alerts:debug", "Debug", XivChatType.Debug),
        new("alerts:echo", "Echo", XivChatType.Echo),
        new("alerts:notices", "Notices", XivChatType.Notice, XivChatType.Urgent),
        new("alerts:rolls", "Random rolls", XivChatType.RandomNumber),
        new("alerts:company", "Free company news", XivChatType.FreeCompanyAnnouncement, XivChatType.FreeCompanyLoginLogout),
        new("alerts:sales", "Retainer sales", XivChatType.RetainerSale),
        new("alerts:alarms", "Alarms", XivChatType.Alarm),
        new("alerts:books", "Message books", XivChatType.MessageBook),
        new("log:system", "System messages", XivChatType.SystemMessage),
        new("log:errors", "Errors", XivChatType.ErrorMessage, XivChatType.SystemError),
        new("log:loot", "Loot", XivChatType.LootNotice, XivChatType.LootRoll),
        new("log:progress", "Progress", XivChatType.Progress),
        new("log:npcs", "NPC dialogue", XivChatType.NPCDialogue, XivChatType.NPCDialogueAnnouncements),
        new("log:crafting", "Crafting and gathering", XivChatType.Crafting, XivChatType.Gathering, XivChatType.GatheringSystemMessage),
        new("log:other", "The rest"),
    ];

    // A plugin in a tab of your own. What it writes then isn't in Alerts or the game log.
    public const string FromPlugin = "plugin:";

    public static bool IsPlugin(string kind) => kind.StartsWith(FromPlugin, StringComparison.Ordinal);

    private static readonly Dictionary<XivChatType, string> byType = All.SelectMany(k => k.Types.Select(t => (t, k.Id)))
        .ToDictionary(k => k.t, k => k.Id);

    public static IEnumerable<Kind> In(string source) => All.Where(k => IsIn(k.Id, source));

    public static string Of(string source, XivChatType type) =>
        source is not (Convs.Alerts or Convs.Log) ? source
        : byType.TryGetValue(type, out var kind) && IsIn(kind, source) ? kind
        : source == Convs.Log ? "log:other"
        : source;

    // A whole source stands for every kind in it.
    public static bool Has(IReadOnlyCollection<string> from, string kind) =>
        from.Contains(kind) || (Whole(kind) is { } source && from.Contains(source));

    // Whether it can be among them. Only the text of a message tells which plugin it is from.
    public static bool MayHave(IReadOnlyCollection<string> from, string conv, XivChatType type) =>
        Has(from, Of(Sources.Of(conv, type), type)) || (conv is Convs.Alerts or Convs.Log && from.Any(IsPlugin));

    public static bool HasSome(IEnumerable<string> from, string source) => from.Any(f => f == source || IsIn(f, source));

    public static List<string> Switch(IReadOnlyCollection<string> from, string what, bool on)
    {
        if (IsPlugin(what))
            return [.. from.Where(f => f != what), .. on ? [what] : Array.Empty<string>()];
        var source = Whole(what) ?? what;
        var kinds = In(source).Select(k => k.Id).ToList();
        var now = what == source ? (on ? kinds : []) : kinds.Where(k => k == what ? on : Has(from, k)).ToList();
        var rest = from.Where(f => f != source && !IsIn(f, source));
        return
        [
            .. rest,
            .. kinds.Count == 0 ? (on ? [source] : [])
            : now.Count == kinds.Count ? [source]
            : now,
        ];
    }

    private static bool IsIn(string kind, string source) => Whole(kind) == source;

    private static string? Whole(string kind) => kind.IndexOf(':') is > 0 and var at ? kind[..at] : null;
}
