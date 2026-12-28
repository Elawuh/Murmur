namespace Murmur.Core;

public sealed class NameColours
{
    // Nobody shares a colour with the last 12 people to talk, and a new one is unlike those of the last 6.
    private const int Talking = 12,
        Close = 6;
    private const int Most = 300;
    private const double Alike = 0.12;

    private static readonly uint[] OnDark =
    [
        0x3ec7fe,
        0xff49c0,
        0x4aea00,
        0xd98b00,
        0x08ad72,
        0xfadf27,
        0xa884ff,
        0xfea2d7,
        0x53ffce,
        0xfa676e,
        0x9dba00,
        0x12d890,
        0xfeb263,
        0x009edb,
        0xe056fe,
        0xaff84d,
        0xd179ca,
        0xff7ef6,
        0x0becfe,
        0x10c4bc,
        0xff958e,
        0x01bf35,
        0xc4a4fe,
        0xa4d76a,
        0x82a8fe,
        0x909c07,
        0xfe74b0,
        0xd6b529,
        0xfe6a00,
        0x06f891,
    ];
    private static readonly uint[] OnLight =
    [
        0x0044a8,
        0x670242,
        0x00791d,
        0xcf1001,
        0x4303af,
        0xa74d65,
        0x613ea6,
        0x950183,
        0x0602ad,
        0x6f0000,
        0x452e86,
        0x5e42fe,
        0x9e5d00,
        0x0f68a2,
        0x570072,
        0x9649a7,
        0xb505af,
        0x70306c,
        0x0058d4,
        0x00317e,
        0xa70700,
        0x025112,
        0x6a01d1,
        0x750098,
        0x0922d7,
        0x9c19db,
        0xc60475,
        0x900041,
        0x8c3f00,
        0x6863b1,
    ];
    public static readonly uint[] Dark = OnDark.Select(Flip).ToArray(),
        Light = OnLight.Select(Flip).ToArray();
    private readonly Dictionary<string, int> given;
    private readonly List<string> recent = [];

    public int Changes { get; private set; }

    public NameColours(Dictionary<string, int> given) => this.given = given;

    public static int Leaning(string name)
    {
        var h = 0;
        foreach (var c in name)
            h = ((h * 33) + c) % 9973;
        return h % OnDark.Length;
    }

    public int Of(string name) => given.TryGetValue(name, out var g) && g >= 0 && g < OnDark.Length ? g : Leaning(name);

    public void Meet(string name, bool settled = false)
    {
        var known = recent.Remove(name);
        if (!known && !settled && !given.ContainsKey(name))
        {
            var lean = Leaning(name);
            var taken = recent.Take(Talking).Select(Of).ToHashSet();
            var near = recent.Take(Close).Select(Of).ToList();
            if (taken.Contains(lean) || near.Exists(n => Unlike(lean, n) < Alike))
            {
                given[name] = Enumerable
                    .Range(0, OnDark.Length)
                    .Where(i => !taken.Contains(i))
                    .MaxBy(i => near.Select(n => Unlike(i, n)).DefaultIfEmpty(0).Min());
                if (given.Count > Most)
                    given.Remove(given.Keys.First(k => !recent.Contains(k) && k != name));
                Changes++;
            }
        }

        recent.Insert(0, name);
        if (recent.Count > 60)
            recent.RemoveAt(60);
    }

    public void Carry(string was, string now)
    {
        if (given.TryAdd(now, Of(was)))
            Changes++;
    }

    public void Forget() => recent.Clear();

    private static double Unlike(int a, int b) => Math.Min(Apart(OnDark[a], OnDark[b]), Apart(OnLight[a], OnLight[b]));

    public static double Apart(uint a, uint b)
    {
        var (x, y) = (Lab(a), Lab(b));
        return Math.Sqrt(Math.Pow(x.L - y.L, 2) + Math.Pow(x.A - y.A, 2) + Math.Pow(x.B - y.B, 2));
    }

    public static double Clash(uint a, uint b)
    {
        var (x, y) = (Lab(a), Lab(b));
        var turn = Math.Abs(Math.IEEERemainder(Math.Atan2(x.B, x.A) - Math.Atan2(y.B, y.A), Math.Tau)) * 180 / Math.PI;
        return (Math.Abs(turn - 80) / 80) + (Math.Abs(x.L - y.L) * 2);
    }

    private static (double L, double A, double B) Lab(uint c)
    {
        static double Lin(uint v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow(((v / 255.0) + 0.055) / 1.055, 2.4);
        var (r, g, b) = (Lin((c >> 16) & 255), Lin((c >> 8) & 255), Lin(c & 255));
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        return (
            (0.2104542553 * l) + (0.793617785 * m) - (0.0040720468 * s),
            (1.9779984951 * l) - (2.428592205 * m) + (0.4505937099 * s),
            (0.0259040371 * l) + (0.7827717662 * m) - (0.808675766 * s)
        );
    }

    private static uint Flip(uint rgb) => 0xFF000000 | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | (rgb >> 16);
}
