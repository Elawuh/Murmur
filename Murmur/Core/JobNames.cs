namespace Murmur.Core;

public enum JobRole
{
    None,
    Tank,
    Healer,
    Damage,
    Crafter,
    Gatherer,
}

public sealed class JobNames
{
    private readonly Dictionary<(string Name, string World), byte> jobs = [];
    private Dictionary<(string Name, string World), byte> far = [];
    private List<(string Text, byte Job)> texts = [];

    public IEnumerable<string> All => jobs.Keys.Select(k => k.Name);

    public static uint Icon(byte job) =>
        job switch
        {
            >= 1 and <= 40 => 127u + job,
            41 => 170, // Viper
            42 => 171, // Pictomancer
            43 => 183, // Beastmaster
            _ => 0,
        };

    public static JobRole Role(byte job) =>
        job switch
        {
            1 or 3 or 19 or 21 or 32 or 37 => JobRole.Tank,
            6 or 24 or 28 or 33 or 40 => JobRole.Healer,
            >= 8 and <= 15 => JobRole.Crafter,
            >= 16 and <= 18 => JobRole.Gatherer,
            _ => Icon(job) != 0 ? JobRole.Damage : JobRole.None,
        };

    // From the game's member lists, so it can be a while old. Anyone near or in the party is known better.
    public void SetFar(IEnumerable<(string Name, string World, byte Job)> people)
    {
        far = [];
        foreach (var (name, world, job) in people)
            if (name.Length > 0 && Icon(job) != 0)
                far[(name, world)] = job;
    }

    public void Set(IEnumerable<(string Name, string World, byte Job)> people)
    {
        jobs.Clear();
        foreach (var (name, world, job) in people)
            if (name.Length > 0 && Icon(job) != 0)
                jobs[(name, world)] = job;
        texts = jobs.SelectMany(p => Forms(p.Key.Name).Select(f => (Text: f, Job: p.Value)))
            .GroupBy(f => f.Text)
            .Where(g => g.Select(f => f.Job).Distinct().Count() == 1)
            .Select(g => g.First())
            .OrderByDescending(f => f.Text.Length)
            .ToList();
    }

    public void Clear()
    {
        Set([]);
        SetFar([]);
    }

    public byte Of(string name, string world) => jobs.TryGetValue((name, world), out var job) ? job : far.GetValueOrDefault((name, world));

    public List<(string Text, byte Job)>? In(string line)
    {
        List<(string, byte)>? found = null;
        foreach (var t in texts)
            if (At(line, t.Text, 0) >= 0)
                (found ??= []).Add(t);
        return found;
    }

    public static int At(string line, string name, int from)
    {
        for (var i = line.IndexOf(name, from, StringComparison.Ordinal); i >= 0; i = line.IndexOf(name, i + 1, StringComparison.Ordinal))
        {
            var end = i + name.Length;
            if ((i == 0 || !char.IsLetter(line[i - 1])) && (end == line.Length || !char.IsLetter(line[end])))
                return i;
        }

        return -1;
    }

    private static IEnumerable<string> Forms(string name)
    {
        yield return name;
        if (name.Split(' ') is not [{ Length: > 0 } first, { Length: > 0 } last])
            yield break;
        yield return $"{first} {last[0]}.";
        yield return $"{first[0]}. {last}";
        yield return $"{first[0]}. {last[0]}.";
    }
}
