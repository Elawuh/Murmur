namespace Murmur.Core;

[Serializable]
public sealed class SideSize
{
    public float Wide;

    // At most, or 0 for as tall as the chat.
    public float Tall;

    // How much of the room each gets when there isn't enough for all, next to the others.
    public Dictionary<string, float> Shares = [];

    // What one doesn't need goes to the others.
    public static List<float> Split(IReadOnlyList<float> needed, IReadOnlyList<float> shares, float room, float least)
    {
        if (needed.Sum() <= room)
            return [.. needed];
        var given = new float?[needed.Count];
        least = Math.Min(least, room / needed.Count);
        while (true)
        {
            var open = Enumerable.Range(0, given.Length).Where(i => given[i] is null).ToList();
            var left = room - given.Sum(g => g ?? 0);
            var all = open.Sum(i => shares[i]);
            float Part(int i) => left * shares[i] / all;
            var few = open.FindAll(i => needed[i] < Part(i));
            var low = few.Count > 0 ? [] : open.FindAll(i => Part(i) < Math.Min(least, needed[i]));
            if (few.Count + low.Count == 0)
            {
                foreach (var (i, part) in open.ConvertAll(i => (i, Part(i))))
                    given[i] = part;
                return given.Select(g => g!.Value).ToList();
            }

            foreach (var i in few)
                given[i] = needed[i];
            foreach (var i in low)
                given[i] = Math.Min(least, needed[i]);
        }
    }
}
