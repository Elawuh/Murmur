using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Murmur.Core;

public enum PoseKind
{
    Idle,
    Chair,
    Ground,
    Doze,
    Weapon,
    Parasol,
    Accessory,
}

// How your character looks. Race is as the game counts them, 801 for a Miqo'te woman.
public readonly record struct Body(int Race, int Face, uint Job);

// How your character is now, and the pose you last picked for each. Next is where changing it goes, null when that can't be told.
public readonly record struct Poses(string Posture, int Chair, int Ground, int Doze, string? Next);

// The animation files an emote plays. They are different for each race and gender.
public static partial class EmoteFiles
{
    private const string Faces = "facial/pose/";

    // In front of one that is also there without a weapon.
    private const string InHand = "weapon:";

    // Where the ones with a weapon in hand are, by job.
    private static string? Weapon(uint job) =>
        job switch
        {
            1 or 19 => "swd_sld",
            2 or 20 => "clw_clw",
            3 or 21 => "2ax_emp",
            4 or 22 => "2sp_emp",
            5 or 23 => "2bw_emp",
            6 or 24 => "stf_sld",
            7 or 25 => "jst_sld",
            26 or 27 or 28 => "2bk_emp",
            29 or 30 => "dgr_dgr",
            31 => "2gn_emp",
            32 => "2sw_emp",
            33 => "2gl_emp",
            34 => "2kt_emp",
            35 => "2rp_emp",
            36 => "rod_emp",
            37 => "2gb_emp",
            38 => "chk_chk",
            39 => "2km_emp",
            40 => "2ff_emp",
            41 => "bld_bld",
            42 => "brs_plt",
            43 => "axe_sld",
            _ => null,
        };

    // Who borrows an animation from whom when there is none of their own.
    private static int Borrows(int race) =>
        race switch
        {
            101 => 0,
            1201 => 1101,
            1501 => 901,
            201 or 301 or 501 or 701 or 901 or 1101 or 1301 or 1701 => 101,
            _ => 201,
        };

    public const uint ChangePose = 90;
    public const string Standing = "standing";

    public const string Ground = "ground";
    public const string Chair = "chair";
    public const string Mounted = "mounted";

    // In the order the game has them for each emote.
    private static readonly string[] Ways = [Standing, Standing, Ground, Chair, Mounted, Mounted, Mounted];

    // Each with its files and how many there are. Counted as mods do: the one you start with is 0.
    private static readonly (PoseKind Kind, string First, string Files, int Many)[] Kept =
    [
        (PoseKind.Idle, "resident/idle", "emote/pose", 6),
        (PoseKind.Chair, "emote/sit", "emote/s_pose", 4),
        (PoseKind.Ground, "emote/jmn", "emote/j_pose", 3),
        (PoseKind.Doze, "emote/bed_liedown_loop", "emote/l_pose", 2),
        (PoseKind.Weapon, InHand + "resident/idle", "emote/b_pose", 1),
        (PoseKind.Parasol, "", "ornament_sp/m6001/onm_pose", 3),
        (PoseKind.Accessory, "", "ornament_sp/m6016/onm_pose", 1),
    ];

    public static string Pose(PoseKind kind, int number)
    {
        var name = kind == PoseKind.Idle ? "pose" : $"{kind.ToString().ToLowerInvariant()} pose";
        return number == 0 ? "default " + name : $"{name} {number}";
    }

    // What an emote plays, and when.
    public static IEnumerable<(string Timeline, string Way)> Plays(uint emote, IReadOnlyList<string> timelines)
    {
        var kinds = Kinds(emote, timelines);
        for (var i = 0; i < timelines.Count; i++)
            if (timelines[i].Length > 0)
                yield return (
                    timelines[i],
                    kinds is [PoseKind.Chair or PoseKind.Ground, ..] ? Pose(kinds[0], 0) : Ways[Math.Min(i, Ways.Length - 1)]
                );
        foreach (var (kind, first, files, many) in Kept)
        {
            if (!kinds.Contains(kind))
                continue;
            if (first.Length > 0)
                yield return (first, Pose(kind, 0));
            for (var n = 1; n <= many; n++)
                foreach (var part in new[] { "loop", "start" })
                    yield return ($"{files}{n:00}_{part}", Pose(kind, n));
        }
    }

    // Sitting down is on the ground when there is no chair, and dozing is another one in a bed.
    private static PoseKind[] Kinds(uint emote, IReadOnlyList<string> timelines) =>
        emote == ChangePose ? [.. Kept.Select(p => p.Kind)]
        : timelines.Contains("emote/sit") ? [PoseKind.Chair, PoseKind.Ground]
        : timelines.Contains("emote/jmn") ? [PoseKind.Ground]
        : timelines.Contains("emote/doze") ? [PoseKind.Doze]
        : [];

    // Which of the ways an emote has it would be played in right now. More than one when it depends on what is near.
    public static IEnumerable<string> Now(uint emote, IReadOnlySet<string> ways, Poses now)
    {
        if (emote == ChangePose)
            return now.Next is { } next ? [next] : [];
        var picked = new[] { (PoseKind.Chair, now.Chair), (PoseKind.Ground, now.Ground), (PoseKind.Doze, now.Doze) }
            .Where(p => ways.Contains(Pose(p.Item1, 0)))
            .Select(p => Pose(p.Item1, p.Item2));
        var plain = ways.Contains(now.Posture) ? now.Posture : Standing;
        return ways.Contains(plain) ? picked.Prepend(plain) : picked;
    }

    // The same, as files. Each only once for a way.
    public static List<ModdedEmotes.Play> PlaysOf(uint emote, IReadOnlyList<string> timelines, Body body, Func<string, bool> exists)
    {
        var plays = new List<ModdedEmotes.Play>();
        foreach (var (timeline, way) in Plays(emote, timelines))
            if (Of(timeline, body, exists) is { } file && !plays.Exists(p => p.File == file && p.Way == way))
                plays.Add(new ModdedEmotes.Play(emote, way, file, Events(timeline) is var e && e != file && exists(e) ? e : null));
        return plays;
    }

    // The sounds and effects an animation starts.
    public static string[] Starts(ReadOnlySpan<byte> file)
    {
        // In front of them is the movement itself, which is most of the file.
        if (file.Length > 26 && file[..4].SequenceEqual("pap "u8))
        {
            var from = BinaryPrimitives.ReadInt32LittleEndian(file[22..]);
            if (from > 0 && from < file.Length)
                file = file[from..];
        }

        return
        [
            .. Named()
                .Matches(Encoding.Latin1.GetString(file))
                .Select(m => m.Value.ToLowerInvariant())
                // Only keeps the time, and is nothing you'd see.
                .Where(f => !f.EndsWith("/syncactiontimelineclip01t.avfx", StringComparison.Ordinal))
                .Distinct(),
        ];
    }

    [GeneratedRegex(@"[A-Za-z0-9_/.\-]+\.(?:scd|avfx)(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    // Null when there is no such file.
    public static string? Of(string timeline, Body body, Func<string, bool> exists)
    {
        var (race, face, job) = body;
        if (timeline.StartsWith(Faces, StringComparison.Ordinal))
            // A few of them are together in one file.
            return new[] { $"nonresident/{timeline[Faces.Length..]}", "resident/face" }
                .SelectMany(f => new[] { face, 2 }, (f, n) => $"chara/human/c{race:0000}/animation/f{n:0000}/{f}.pap")
                .FirstOrDefault(exists);
        string? In(string folder, string name)
        {
            for (var r = race; r > 0; r = Borrows(r))
                if ($"chara/human/c{r:0000}/animation/a0001/bt_{folder}/{name}.pap" is var file && exists(file))
                    return file;
            return null;
        }

        var weapon = Weapon(job);
        if (timeline.StartsWith(InHand, StringComparison.Ordinal))
            return weapon is null ? null : In(weapon, timeline[InHand.Length..]);
        if ((In("common", timeline) ?? (weapon is null ? null : In(weapon, timeline))) is { } own)
            return own;
        // What isn't there for this job.
        return Events(timeline) is var all && exists(all) ? all : null;
    }

    // What happens while it plays, for all races.
    public static string Events(string timeline) => $"chara/action/{timeline}.tmb";

    // Bypass Emote plays an emote you don't have over one you do. It takes that back once you use the one you have.
    private const string Borrowed = "_BypassEmote_";

    // The folder of the mod a file is from. Empty when it isn't from one that can be told, null when nothing changed it.
    public static string? Folder(string mods, string asked, string got) =>
        In(mods, asked, got) is { } folder && !folder.StartsWith(Borrowed, StringComparison.OrdinalIgnoreCase) ? folder : null;

    private static string? In(string mods, string asked, string got)
    {
        static string Plain(string s) => s.Replace('\\', '/').TrimEnd('/');
        (mods, got) = (Plain(mods), Plain(got));
        if (got.Equals(asked, StringComparison.OrdinalIgnoreCase))
            return null;
        if (mods.Length == 0 || !got.StartsWith(mods + "/", StringComparison.OrdinalIgnoreCase))
            return "";
        var rest = got[(mods.Length + 1)..];
        return rest.IndexOf('/') is > 0 and var end ? rest[..end] : "";
    }
}
