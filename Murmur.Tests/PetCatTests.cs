using Murmur.Core;

internal static class PetCatTests
{
    // Hours of it, without having to watch.
    public static void Run(Action<string, bool, object?> ok)
    {
        const float Room = 380,
            Frame = 1 / 30f;
        var did = new Dictionary<PetCat.Act, float>();
        var looks = new HashSet<string>();
        var (outside, jumps, wide) = (0, 0, "");
        for (var n = 0; n < 6; n++)
        {
            var cat = new PetCat(new Random(n));
            var x = cat.X;
            for (var i = 0; i < 30 * 60 * 20; i++)
            {
                cat.Step(Frame, Room, 34, false);
                did[cat.Doing] = did.GetValueOrDefault(cat.Doing) + Frame;
                looks.Add(cat.Looks + cat.Sign);
                outside += cat.X is < 0 or > Room ? 1 : 0;
                jumps += Math.Abs(cat.X - x) > 34 * 3.5f * Frame ? 1 : 0;
                wide = cat.Looks.Length > wide.Length ? cat.Looks : wide;
                x = cat.X;
            }
        }

        var all = did.Values.Sum();
        var shares = string.Join(", ", did.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value / all:0.0%}"));
        ok("pet: does everything there is", did.Count == Enum.GetValues<PetCat.Act>().Length, shares);
        ok("pet: stays on its line", outside == 0 && jumps == 0, $"{outside} {jumps}");
        ok("pet: not too busy", did[PetCat.Act.Run] + did[PetCat.Act.Chase] < all * 0.1f && did[PetCat.Act.Nap] > all * 0.25f, shares);
        ok("pet: no wider than it says", wide.Length <= PetCat.Longest.Length, wide);
        ok(
            "pet: looks",
            new[] { "~=^.^=", "=^.^=~", "~=^-^= zz", "~=^q^=", "~===^-^=", "~=^o^=/", "\\=^o^=~" }.All(looks.Contains),
            string.Join("|", looks)
        );
        Console.WriteLine($"a cat's day: {shares}");

        var one = new PetCat(new Random(1));
        while (one.Doing != PetCat.Act.Nap)
            one.Step(Frame, Room, 34, false);
        one.Sees("!");
        ok(
            "pet: wakes up for a message",
            one.Doing == PetCat.Act.Sit && one.Looks.Contains("o.o") && one.Sign == " !",
            one.Looks + one.Sign
        );
        while (one.Doing != PetCat.Act.Walk)
            one.Step(Frame, Room, 34, false);
        var at = one.X;
        for (var i = 0; i < 90; i++)
            one.Step(Frame, Room, 34, true);
        ok("pet: purrs under a hand", one.X == at && one.Looks.Contains("^w^") && one.Sign == " purr", one.Looks + one.Sign);
        one.Step(Frame, Room, 34, false);
        ok("pet: and walks on", one.X != at && one.Sign.Length == 0, one.Looks + one.Sign);
        var (hearts, words) = (0, new HashSet<string>());
        for (var i = 0; i < 300; i++)
        {
            one.Click();
            hearts += one.Sign == " ♥" && one.Says.Length == 0 ? 1 : 0;
            if (one.Says.Length > 0)
                words.Add(one.Says + one.Sign);
        }

        ok(
            "pet: says something now and then",
            hearts is > 140 and < 220 && words.SetEquals(["nya~", "mew", "mrrp"]),
            $"{hearts} {string.Join(" ", words)}"
        );
        for (var i = 0; i < 90; i++)
            one.Step(Frame, Room, 34, false);
        ok("pet: not for long", one.Says.Length + one.Sign.Length == 0 || one.Doing == PetCat.Act.Nap, one.Says + one.Sign);
        one.SeesTyping();
        ok("pet: paws at what is typed", one.Doing == PetCat.Act.Paw, one.Doing);
        while (one.Doing == PetCat.Act.Paw)
        {
            one.Step(Frame, Room, 34, false);
            one.SeesTyping();
        }

        ok("pet: only when it begins", one.Doing != PetCat.Act.Paw, one.Doing);
        for (var i = 0; i < 2000; i++)
            one.Step(Frame, 90, 34, false);
        ok("pet: a smaller box", one.X <= 90, one.X);
    }
}
