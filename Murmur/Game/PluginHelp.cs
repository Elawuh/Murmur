using Murmur.Text;

namespace Murmur.Game;

public static class PluginHelp
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private static readonly Dictionary<string, (DateTime Read, IReadOnlyList<string> Names)> names = [];
    private static (string Command, DateTime Read, CommandHelp? Help) last = ("", default, null);

    public static Func<string, IEnumerable<string>> Ask = AskPlugin;
    public static Func<IEnumerable<string>> Layouts = () => [];

    public static CommandHelp? Of(string command)
    {
        if (last.Command == command && DateTime.UtcNow - last.Read < Fresh)
            return last.Help;
        last = (command, DateTime.UtcNow, Read(command));
        return last.Help;
    }

    public static void Forget()
    {
        last = ("", default, null);
        names.Clear();
    }

    private static CommandHelp? Read(string command)
    {
        var all = Svc.Commands.Commands;
        if (all.FirstOrDefault(c => c.Key.Equals(command, StringComparison.OrdinalIgnoreCase)) is not { Value: { } asked, Key: { } name })
            return null;
        // A short form of a command often has no help of its own, or only says what it is short for.
        var own = asked.HelpMessage ?? "";
        var same = all.Where(c =>
                c.Key == name
                || (
                    c.Value.Handler.Equals(asked.Handler)
                    && (own.Trim().Length == 0 || own == c.Value.HelpMessage || own.Contains(c.Key + " ") || own.EndsWith(c.Key))
                )
            )
            .ToList();
        var keys = same.Select(c => c.Key).ToList();
        var usages = same.SelectMany(c => CommandHelp.Read(c.Value.HelpMessage ?? "", keys))
            .Concat(keys.SelectMany(k => KnownCommands.Of(k, Names)))
            .ToList();
        return usages.Count > 0 ? new CommandHelp(usages) : null;
    }

    private static IReadOnlyList<string> Names(string kind)
    {
        if (names.TryGetValue(kind, out var had) && DateTime.UtcNow - had.Read < Fresh)
            return had.Names;
        IReadOnlyList<string> now = [];
        try
        {
            now = Ask(kind).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e)
        {
            Svc.Log.Debug(e, "No list of this kind: {Kind}", kind);
        }

        names[kind] = (DateTime.UtcNow, now);
        return now;
    }

    private static IEnumerable<string> AskPlugin(string kind) =>
        kind switch
        {
            "design" => Svc.Interface.GetIpcSubscriber<Dictionary<Guid, string>>("Glamourer.GetDesignList.V2").InvokeFunc().Values,
            "collection" => Svc.Interface.GetIpcSubscriber<Dictionary<Guid, string>>("Penumbra.GetCollections.V5").InvokeFunc().Values,
            "mod" => Svc.Interface.GetIpcSubscriber<Dictionary<string, string>>("Penumbra.GetModList").InvokeFunc().Values,
            "profile" => Svc
                .Interface.GetIpcSubscriber<IList<(Guid, string Name, string, List<(string, ushort, byte, ushort)>, int, bool)>>(
                    "CustomizePlus.Profile.GetList"
                )
                .InvokeFunc()
                .Select(p => p.Name),
            "layout" => Layouts(),
            _ => [],
        };
}
