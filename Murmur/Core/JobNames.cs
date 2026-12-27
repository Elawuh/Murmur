namespace Murmur.Core;

public sealed class JobNames
{
    private readonly Dictionary<(string Name, string World), byte> jobs = [];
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

    public void Clear() => Set([]);

    public byte Of(string name, string world) => jobs.GetValueOrDefault((name, world));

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
