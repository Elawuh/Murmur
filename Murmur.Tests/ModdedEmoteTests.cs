using Lumina;
using Lumina.Excel.Sheets;
using Murmur.Core;

internal static class ModdedEmoteTests
{
    public static void Run(Action<string, bool, object?> ok, GameData game)
    {
        const string mods = @"D:\Some Mods";
        static string Body(int race, string what) => $"chara/human/c{race:0000}/animation/a0001/bt_common/{what}.pap";
        var there = new HashSet<string> { Body(101, "emote/a"), Body(201, "emote/b"), Body(101, "emote/b"), Body(901, "emote/a") };
        there.Add("chara/human/c0801/animation/f0002/nonresident/grin.pap");
        there.Add("chara/human/c0801/animation/f0003/nonresident/grin.pap");
        there.Add("chara/action/emote/battle.tmb");
        string? Of(string what, int race, int face = 1, uint job = 0) => EmoteFiles.Of(what, new Body(race, face, job), there.Contains);
        ok("emote files: borrowed from the race before", Of("emote/a", 801) == Body(101, "emote/a"), Of("emote/a", 801));
        ok("emote files: from the nearest one", Of("emote/b", 1401) == Body(201, "emote/b"), Of("emote/b", 1401));
        ok("emote files: men and women differ", Of("emote/b", 1301) == Body(101, "emote/b"), Of("emote/b", 1301));
        ok("emote files: Hrothgar from Roegadyn", Of("emote/a", 1501) == Body(901, "emote/a"), Of("emote/a", 1501));
        ok("emote files: your own face", Of("facial/pose/grin", 801, 3)!.Contains("f0003"), Of("facial/pose/grin", 801, 3));
        ok("emote files: or the usual one", Of("facial/pose/grin", 801)!.Contains("f0002"), Of("facial/pose/grin", 801));
        ok("emote files: with a weapon", Of("emote/battle", 801) == "chara/action/emote/battle.tmb", Of("emote/battle", 801));
        there.Add("chara/human/c0101/animation/a0001/bt_2bk_emp/emote/battle.pap");
        there.Add("chara/human/c0101/animation/a0001/bt_2bk_emp/resident/idle.pap");
        there.Add(Body(101, "resident/idle"));
        ok("emote files: one for each job", Of("emote/battle", 801, 1, 28)!.Contains("bt_2bk_emp"), Of("emote/battle", 801, 1, 28));
        ok(
            "emote files: the one for all when it has none",
            Of("emote/battle", 801, 1, 19)!.EndsWith("tmb"),
            Of("emote/battle", 801, 1, 19)
        );
        ok("emote files: standing with a weapon", Of("weapon:resident/idle", 801, 1, 28)!.Contains("bt_2bk_emp"), null);
        ok("emote files: and without", Of("resident/idle", 801, 1, 28) == Body(101, "resident/idle"), null);
        ok("emote files: no weapon, no pose with one", Of("weapon:resident/idle", 801) is null, null);
        ok("emote files: none is none", Of("emote/no", 801) is null, null);

        var asked = Body(101, "emote/a");
        ok("mod of a file: nothing changed", EmoteFiles.Folder(mods, asked, asked.Replace('/', '\\')) is null, null);
        ok("mod of a file: its folder", EmoteFiles.Folder(mods + "\\", asked, @"d:\some mods\Night Pack\x\a.pap") == "Night Pack", null);
        ok("mod of a file: another file of the game", EmoteFiles.Folder(mods, asked, Body(101, "emote/c")) == "", null);
        ok(
            "mod of a file: not what Bypass Emote borrowed the emote for",
            EmoteFiles.Folder(mods, asked, mods + @"\_BypassEmote_Juno_Farrow_1a2b3c4d\swaps\a.pap") is null,
            null
        );
        ok("mod of a file: a folder beside it", EmoteFiles.Folder(mods, asked, @"D:\Some Mods 2\Pack\a.pap") == "", null);

        // What each file really is, and what it starts. The big pack has things for others too, which never come up.
        var real = new Dictionary<string, string>
        {
            ["waltz"] = mods + @"\Waltz\waltz.pap",
            ["ground"] = mods + @"\Night Pack\ground.pap",
            ["clap.scd"] = mods + @"\Claps\clap.scd",
            ["own.avfx"] = mods + @"\Waltz\own.avfx",
            ["swap"] = "waltz",
        };
        var starts = new Dictionary<string, string[]>
        {
            ["waltz"] = ["old.scd"],
            [mods + @"\Waltz\waltz.pap"] = ["old.scd", "own.avfx", "drum.scd", "gone.scd"],
            ["plain"] = ["clap.scd"],
        };
        var asked2 = 0;
        IReadOnlyList<ModdedEmotes.Change> Sorted(params ModdedEmotes.Play[] plays) =>
            ModdedEmotes
                .Sort(
                    plays,
                    f =>
                    {
                        asked2++;
                        return [.. f.Select(x => real.GetValueOrDefault(x, x.Replace('/', '\\')))];
                    },
                    f => starts.GetValueOrDefault(f, []),
                    f => f == "drum.scd",
                    mods,
                    new Dictionary<string, string>
                    {
                        ["Waltz"] = "Slow Waltz",
                        ["Night Pack"] = "The Night Pack",
                        ["Claps"] = "Loud Claps",
                    }
                )
                .GetValueOrDefault(1u)
                ?.Changes
            ?? [];
        static ModdedEmotes.Play Play(string file, string way = EmoteFiles.Standing, string? events = null) => new(1, way, file, events);
        // What stands out is between stars.
        static string Lines(ModdedEmotes.Seen? seen) =>
            seen is null
                ? ""
                : string.Concat(ModdedEmotes.Tell(seen).Select(l => string.Concat(l.Select(b => b.Lit ? $"*{b.Text}*" : b.Text)) + "\n"));
        void Tells(string what, IReadOnlyList<ModdedEmotes.Change> changes, string tells, params string[] now)
        {
            var got = Lines(new(changes, new HashSet<string>([EmoteFiles.Standing, .. now])));
            ok("modded emotes: " + what, got == tells, got);
        }
        Tells("nothing for one that is left alone", Sorted(Play("quiet"), Play("chara/x")), "");
        Tells("animation, and what it starts anew", Sorted(Play("waltz")), "Slow Waltz: animation, sound, effects\n");
        ok("modded emotes: asked only twice", asked2 == 3, asked2);
        Tells("only a sound", Sorted(Play("plain")), "Loud Claps: sound\n");
        Tells("a sound from beside it", Sorted(Play("quiet", events: "plain")), "Loud Claps: sound\n");
        Tells("another file of the game", Sorted(Play("swap")), "Modded: animation\n");
        Tells(
            "each mod with its own, the first one first",
            Sorted(Play("waltz"), Play("ground", "ground"), Play("plain", "chair")),
            "Slow Waltz: animation, sound, effects\nThe Night Pack: animation (ground)\nLoud Claps: sound (chair)\n"
        );
        var slow = new ModdedEmotes.Mod("Slow Waltz", "Waltz");
        ModdedEmotes.Change Move(string way, EmotePart part = EmotePart.Animation) => new(slow, part, way);
        Tells(
            "poses together",
            [
                Move("default pose"),
                Move("pose 1"),
                Move("pose 2"),
                Move("chair pose 1"),
                Move("chair pose 4"),
                Move("pose 2", EmotePart.Sound),
            ],
            "Slow Waltz: animation (default pose, 1, *2*, chair pose 1, 4), sound (*pose 2*)\n",
            "pose 2"
        );
        Tells("standing is said next to others", [Move("standing"), Move("ground")], "Slow Waltz: animation (*standing*, ground)\n");
        Tells(
            "not too many mods",
            [.. Enumerable.Range(1, 10).Select(n => new ModdedEmotes.Change(new("Mod " + n, "f" + n), EmotePart.Sound, "standing"))],
            string.Concat(Enumerable.Range(1, 8).Select(n => $"Mod {n}: sound\n")) + "and 2 more\n"
        );

        // As in the files: the movement first, then what it starts.
        var pap = new byte[60];
        "pap "u8.CopyTo(pap);
        pap[22] = 40;
        "not/this.scd"u8.CopyTo(pap.AsSpan(27));
        byte[] whole =
        [
            .. pap[..40],
            .. "TMLB\0sound/A/B-c.scd\0vfx/x/eff/y.avfx\0sound/a/b-C.scd\0vfx/common/eff/syncactiontimelineclip01t.avfx\0"u8,
        ];
        ok(
            "emote files: what one starts",
            EmoteFiles.Starts(whole) is ["sound/a/b-c.scd", "vfx/x/eff/y.avfx"],
            string.Join(",", EmoteFiles.Starts(whole))
        );
        ok("emote files: an odd one is no trouble", EmoteFiles.Starts("pap "u8).Length == 0 && EmoteFiles.Starts([]).Length == 0, null);

        foreach (var race in new[] { 101, 201, 801, 1101, 1201, 1401, 1501, 1601, 1801 })
        {
            var none = new List<string>();
            var many = 0;
            foreach (var e in game.GetExcelSheet<Emote>()!)
            {
                var plays = e.ActionTimeline.Where(t => t.RowId != 0).Select(t => t.Value.Key.ExtractText()).ToList();
                if (e.Icon == 0 || e.TextCommand.RowId == 0 || plays.Count == 0)
                    continue;
                many++;
                if (plays.All(p => EmoteFiles.Of(p, new Body(race, 1, 19), game.FileExists) is null))
                    none.Add(e.Name.ExtractText());
            }

            ok($"emote files: the game has them for {race}", many > 250 && none.Count == 0, $"{many}: {string.Join(", ", none)}");
        }

        List<ModdedEmotes.Play> Whole(string command, uint job = 24)
        {
            var e = game.GetExcelSheet<Emote>()!
                .First(e =>
                    e.Icon != 0 && (e.TextCommand.ValueNullable?.Command.ExtractText() == command || e.Name.ExtractText() == command)
                );
            return EmoteFiles.PlaysOf(
                e.RowId,
                [.. e.ActionTimeline.Select(t => t.RowId == 0 ? "" : t.Value.Key.ExtractText())],
                new Body(801, 1, job),
                game.FileExists
            );
        }
        string Ways(string command) => string.Join("|", Whole(command).Select(p => p.Way).Distinct());
        ok(
            "emote files: all poses",
            Ways("/changepose")
                == "default pose|pose 1|pose 2|pose 3|pose 4|pose 5|pose 6|default chair pose|chair pose 1|chair pose 2|chair pose 3|chair pose 4|default ground pose|ground pose 1|ground pose 2|ground pose 3|default doze pose|doze pose 1|doze pose 2|default weapon pose|weapon pose 1|parasol pose 1|parasol pose 2|parasol pose 3|accessory pose 1",
            Ways("/changepose")
        );
        ok(
            "emote files: sitting has its poses",
            Ways("/lounge")
                == "default chair pose|chair pose 1|chair pose 2|chair pose 3|chair pose 4|default ground pose|ground pose 1|ground pose 2|ground pose 3",
            Ways("/lounge")
        );
        ok(
            "emote files: so has the ground",
            Ways("/groundsit") == "default ground pose|ground pose 1|ground pose 2|ground pose 3",
            Ways("/groundsit")
        );
        ok(
            "emote files: and dozing",
            Ways("/doze") == "standing|ground|chair|mounted|default doze pose|doze pose 1|doze pose 2",
            Ways("/doze")
        );
        var bed = game.GetExcelSheet<Emote>()!.GetRow(88).ActionTimeline.Select(t => t.ValueNullable?.Key.ExtractText()).ToList();
        ok("emote files: in a bed it is lying down", bed.Contains("emote/bed_liedown_loop"), string.Join(",", bed));

        // Only what it would do right now counts.
        string Does(string command, Poses now)
        {
            var id = game.GetExcelSheet<Emote>()!
                .First(e => e.Icon != 0 && e.TextCommand.ValueNullable?.Command.ExtractText() == command)
                .RowId;
            return string.Join("|", EmoteFiles.Now(id, Whole(command).Select(p => p.Way).ToHashSet(), now));
        }
        var standing = new Poses(EmoteFiles.Standing, 2, 1, 0, "pose 3");
        var onGround = standing with { Posture = EmoteFiles.Ground, Next = "ground pose 2" };
        ok(
            "emote now: sits in the picked pose, or on the ground",
            Does("/lounge", standing) == "chair pose 2|ground pose 1",
            Does("/lounge", standing)
        );
        ok("emote now: on the ground", Does("/groundsit", standing) == "ground pose 1", Does("/groundsit", standing));
        ok("emote now: dozing, or in a bed", Does("/doze", standing) == "standing|default doze pose", Does("/doze", standing));
        ok("emote now: changes to the next pose", Does("/changepose", onGround) == "ground pose 2", Does("/changepose", onGround));
        ok("emote now: or to none it knows", Does("/changepose", standing with { Next = null }) == "", null);
        ok("emote now: standing", Does("/doubt", standing) == "standing", Does("/doubt", standing));
        ok("emote now: sitting has its own", Does("/poke", onGround) == "ground", Does("/poke", onGround));
        ok("emote now: unless there is none", Does("/stepdance", onGround) == "standing", Does("/stepdance", onGround));

        var all = new ModdedEmotes(() =>
            () =>
                new Dictionary<uint, ModdedEmotes.Emote>
                {
                    [50] = new(
                        [new(slow, EmotePart.Animation, "chair pose 1"), new(slow, EmotePart.Animation, "chair pose 2")],
                        new HashSet<string> { "default chair pose", "chair pose 1", "chair pose 2" }
                    ),
                }
        );
        all.Look(true);
        for (var i = 0; i < 400 && all.Take() is null; i++)
            Thread.Sleep(5);
        ok(
            "modded emotes: the picked pose stands out",
            all.See(standing) && Lines(all.Of(50)) == "Slow Waltz: animation (chair pose 1, *2*)\n" && all.Of(50)!.Applies,
            Lines(all.Of(50))
        );
        ok("modded emotes: the same is no news", !all.See(standing), null);
        ok(
            "modded emotes: none does when that one isn't changed",
            all.See(standing with { Chair = 0 })
                && Lines(all.Of(50)) == "Slow Waltz: animation (chair pose 1, 2)\n"
                && !all.Of(50)!.Applies,
            Lines(all.Of(50))
        );
        ok(
            "modded emotes: standing is said when you aren't",
            Lines(new([Move("standing")], new HashSet<string> { "ground" })) == "Slow Waltz: animation (standing)\n",
            null
        );

        var jobs = game.GetExcelSheet<ClassJob>()!
            .Where(j => j.RowId > 0 && j.DohDolJobIndex < 0 && j.Abbreviation.ExtractText().Length > 0)
            .ToList();
        foreach (var j in jobs)
            ok(
                $"emote files: {j.Abbreviation.ExtractText()} has its own with a weapon",
                Whole("/changepose", j.RowId).Count(p => p.Way.Contains("weapon pose") && p.File.Contains("/bt_")) >= 3
                    && Whole("Victory", j.RowId) is [{ File: var f }]
                    && f.EndsWith("/emote/battle03.pap"),
                string.Join(",", Whole("/changepose", j.RowId).Where(p => p.Way.Contains("weapon pose")).Select(p => p.File))
            );
        ok("emote files: which are all jobs", jobs.Count > 28, jobs.Count);
        ok(
            "emote files: crafters have none",
            !Whole("/changepose", 8).Any(p => p.Way.Contains("weapon pose") && p.File.Contains("/bt_")),
            null
        );
        ok("emote now: with a weapon drawn", Does("/changepose", standing with { Next = "weapon pose 1" }) == "weapon pose 1", null);

        ok("emote files: a dance has none", Ways("/stepdance") == "standing", Ways("/stepdance"));
        var heard = game.GetExcelSheet<Emote>()!
            .SelectMany(e => e.ActionTimeline.Where(t => t.RowId != 0).Select(t => t.Value.Key.ExtractText()))
            .Distinct()
            .Take(400)
            .Select(t => EmoteFiles.Of(t, new Body(101, 1, 19), game.FileExists))
            .OfType<string>()
            .SelectMany(f => EmoteFiles.Starts(game.GetFile(f)!.Data))
            .Distinct()
            .ToList();
        ok("emote files: what they start is there", heard.Count > 5 && heard.All(game.FileExists), heard.Count);
    }
}
