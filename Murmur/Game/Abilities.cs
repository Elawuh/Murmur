using System.Text.RegularExpressions;
using Lumina.Excel.Sheets;
using Murmur.Text;
using Action = Lumina.Excel.Sheets.Action;

namespace Murmur.Game;

// What a line like /ac "Great Strides" <me> uses: its icon, and the names that can go there.
public static partial class Abilities
{
    private enum Kind
    {
        Usual,
        Pvp,
        General,
    }

    private sealed record Ability(string Name, uint Icon, Kind Kind, uint Job, string Jobs, int Level);

    public sealed record Shown(string Name, uint Icon, string Jobs, string Line, bool General);

    private const int Most = 60;

    private static ILookup<string, Ability>? all;
    private static Task? looking;

    public static Func<uint> Job = () => Svc.Objects.LocalPlayer?.ClassJob.RowId ?? 0;

    public static bool Known => all is not null;

    private static List<(uint Id, string Short, string Name, uint Class)>? classes;

    private static List<(uint Id, string Short, string Name, uint Class)> Classes =>
        classes ??= Svc
            .Data.GetExcelSheet<ClassJob>()
            .Where(j => j.RowId > 0 && j.Abbreviation.ExtractText().Length > 0)
            .Select(j => (j.RowId, j.Abbreviation.ExtractText(), j.Name.ExtractText(), j.ClassJobParent.RowId))
            .ToList();

    // Not the ones that became another job.
    public static IEnumerable<(uint Id, string Short, string Name)> Jobs =>
        Classes.Where(j => !Classes.Exists(o => o.Id != j.Id && o.Class == j.Id)).Select(j => (j.Id, j.Short, j.Name));

    // Not known yet, so there is no use in remembering that there is none.
    public static bool Looking => all is null && looking is { IsCompleted: false };

    public static void Look()
    {
        if (all is null)
            looking ??= Task.Run(Read);
    }

    // Reading them all takes a moment, so that starts while the command is still being typed.
    public static void Ahead(string typed)
    {
        if (typed.StartsWith('/') && Start().IsMatch(typed))
            Look();
    }

    // Every job has its own picture of some crafting actions.
    public static uint IconOf(string line) => Of(line)?.Icon ?? 0;

    public static (string Name, string Jobs)? About(string line) => Of(line) is { } a ? (a.Name, a.Jobs) : null;

    private static Ability? Of(string line)
    {
        if (!line.StartsWith('/') || Uses().Match(line.Trim()) is not { Success: true } m)
            return null;
        Look();
        var (kind, job) = (KindOf(m), Job());
        return all
            ?[m.Groups["name"].Value.Trim().ToLowerInvariant()].Where(a => a.Kind == kind)
            .OrderBy(a => a.Job != job)
            .FirstOrDefault();
    }

    // Those of the current job first.
    public static Completer.Result? After(string before)
    {
        if (Typing().Match(before) is not { Success: true } m)
            return null;
        Look();
        if (all is null)
            return null;
        var (kind, mine, q) = (KindOf(m), Of(Job()), m.Groups["name"].Value);
        var found = all.SelectMany(g => g)
            .Where(a =>
                a.Kind == kind
                && (
                    a.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) || a.Name.Contains(" " + q, StringComparison.OrdinalIgnoreCase)
                )
            )
            .OrderBy(a => !mine(a))
            .ThenBy(a => !a.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(a => a.Name)
            .Take(Most)
            .Select(a => new Suggestion(SuggestKind.Option, a.Name, a.Jobs, $"\"{a.Name}\" ", Icon: a.Icon))
            .ToList();
        return new(m.Groups["from"].Index, found);
    }

    // A job has those of the class it was as well.
    private static Func<Ability, bool> Of(uint job)
    {
        var c = Classes.Find(c => c.Id == job);
        return a =>
            job > 0
            && (a.Job == job || (c.Class > 0 && a.Job == c.Class) || (c.Short is { Length: > 0 } && a.Jobs.Split(' ').Contains(c.Short)));
    }

    // Of one job from its first on, or those of any with these words in their name. The general ones come last.
    public static IReadOnlyList<Shown> For(uint job, string q, bool pvp)
    {
        var mine = Of(job);
        return (all ?? Enumerable.Empty<IGrouping<string, Ability>>())
            .SelectMany(g => g)
            .Where(a => pvp ? a.Kind == Kind.Pvp : a.Kind == Kind.General || (a.Kind == Kind.Usual && a.Jobs.Length > 0))
            .Where(a => q.Length > 0 ? a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) : mine(a) || a.Kind == Kind.General)
            .OrderBy(a => a.Kind == Kind.General)
            .ThenBy(a => !mine(a))
            .ThenBy(a => a.Level)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(a => (a.Name, a.Kind))
            .Take(200)
            .Select(a => new Shown(a.Name, a.Icon, a.Jobs, $"/{Command(a.Kind)} \"{a.Name}\"", a.Kind == Kind.General))
            .ToList();
    }

    private static string Command(Kind kind) =>
        kind switch
        {
            Kind.Pvp => "pvpac",
            Kind.General => "gaction",
            _ => "ac",
        };

    private static Kind KindOf(Match m) =>
        m.Groups["command"].Value.ToLowerInvariant() switch
        {
            "pvpac" or "pvpaction" => Kind.Pvp,
            "gaction" or "generalaction" => Kind.General,
            _ => Kind.Usual,
        };

    private static void Read()
    {
        try
        {
            var list = new List<Ability>();
            foreach (var a in Svc.Data.GetExcelSheet<Action>())
                // Those for no job were taken out of the game.
                if (a.IsPlayerAction && (a.IsPvP || a.ClassJobCategory.RowId > 0))
                    list.Add(
                        new Ability(
                            a.Name.ExtractText(),
                            a.Icon,
                            a.IsPvP ? Kind.Pvp : Kind.Usual,
                            a.ClassJob.RowId,
                            a.ClassJobCategory.ValueNullable?.Name.ExtractText() ?? "",
                            a.ClassJobLevel
                        )
                    );
            foreach (var a in Svc.Data.GetExcelSheet<CraftAction>())
                list.Add(
                    new Ability(
                        a.Name.ExtractText(),
                        a.Icon,
                        Kind.Usual,
                        a.ClassJob.RowId,
                        a.ClassJobCategory.ValueNullable?.Name.ExtractText() ?? "",
                        a.ClassJobLevel
                    )
                );
            foreach (var a in Svc.Data.GetExcelSheet<GeneralAction>())
            {
                var general = new Ability(
                    a.Name.ExtractText(),
                    (uint)Math.Max(0, (int)a.Icon),
                    Kind.General,
                    0,
                    "",
                    a.UIPriority == 0 ? 255 : a.UIPriority
                );
                list.Add(general);
                // Some, like Sprint, work as a usual one too.
                if (a.Action.RowId != 0)
                    list.Add(general with { Kind = Kind.Usual });
            }

            all = list.Where(a => a.Name.Length > 0 && a.Icon != 0)
                .GroupBy(a => (a.Name, a.Kind))
                .SelectMany(g => g.Count() > 1 && g.All(a => a.Job is >= 8 and <= 15) ? g.Select(a => a with { Jobs = "Crafters" }) : g)
                .ToLookup(a => a.Name.ToLowerInvariant());
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not read the game's actions");
        }
    }

    private const string Commands = @"^/(?<command>ac|action|pvpac|pvpaction|gaction|generalaction|blueaction)\s+";

    [GeneratedRegex(@"^/(ac|pvpac|gac|generalac|blueac)", RegexOptions.IgnoreCase)]
    private static partial Regex Start();

    [GeneratedRegex(Commands + @"(?:""(?<name>[^""]*)""|(?<name>[^""<]+))", RegexOptions.IgnoreCase)]
    private static partial Regex Uses();

    [GeneratedRegex(Commands + @"(?<from>""?(?<name>[^""<]*))$", RegexOptions.IgnoreCase)]
    private static partial Regex Typing();
}
