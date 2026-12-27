using Murmur.Game;

public static class PairTestData
{
    public const long Mb = 1048576;

    public static List<LoadedFile>? Files(nint address) =>
        address switch
        {
            200 =>
            [
                new("|a_1|C:/mods/coat.tex", 170 * Mb, false),
                new("|a_1|C:/mods/shared.tex", 30 * Mb, false),
                new("|a_1|C:/mods/coat.mdl", 0, true),
            ],
            300 => [new("|a_1|C:/mods/shared.tex", 30 * Mb, false), new("|b_2|C:/mods/hair.mdl", 0, true)],
            _ => [],
        };

    public static (long, long) Model(string path) => path.EndsWith("coat.mdl") ? (16 * Mb, 240_000) : (4 * Mb, 900_000);
}
