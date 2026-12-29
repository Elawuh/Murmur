using System.Numerics;

namespace Murmur.Core;

// Which popouts there are and where. Tells come and go, so only the place for them is kept.
[Serializable]
public sealed class SavedLayout
{
    [Serializable]
    public sealed class Spot
    {
        public string Id = "";
        public Vector2 At,
            Size;
    }

    private const string TellsHere = "tells";

    public string Name = "";
    public List<string> Popouts = [];
    public List<Dock> Docks = [];
    public List<Spot> Spots = [];

    public static SavedLayout Of(string name, IEnumerable<string> popouts, IEnumerable<Dock> docks)
    {
        var kept = docks.Select(d => d.Copy()).ToList();
        foreach (var d in kept)
        foreach (var l in d.Root.Leaves())
        {
            var at = l.Tabs.FindIndex(Convs.IsTell);
            if (at < 0)
                continue;
            var front = Convs.IsTell(l.Open);
            l.Tabs.RemoveAll(Convs.IsTell);
            if (d.Tells)
                l.Tabs.Insert(at, TellsHere);
            if (front)
                l.Open = d.Tells ? TellsHere : "";
        }

        return new SavedLayout
        {
            Name = name,
            Popouts = popouts.Where(p => !Convs.IsTell(p)).ToList(),
            Docks = kept.Where(d => d.Tabs().Any()).ToList(),
        };
    }

    // The tells that are open now stay open. Docks.Sync has to tidy up afterwards.
    public void Use(List<string> popouts, List<Dock> docks, Func<string, bool> exists)
    {
        var tells = popouts.Where(Convs.IsTell).ToList();
        var now = Docks.Select(d => d.Copy()).ToList();
        var placed = false;
        foreach (var l in now.SelectMany(d => d.Root.Leaves()))
        {
            var at = l.Tabs.IndexOf(TellsHere);
            if (at < 0)
                continue;
            l.Tabs.RemoveAt(at);
            if (!placed)
                l.Tabs.InsertRange(at, tells);
            if (l.Open == TellsHere)
                l.Open = tells.FirstOrDefault() ?? "";
            placed = true;
        }

        if (!placed)
            foreach (var d in docks.Where(d => d.Tabs().Any(Convs.IsTell)).Select(d => d.Copy()))
            {
                foreach (var l in d.Root.Leaves())
                    l.Tabs.RemoveAll(t => !Convs.IsTell(t));
                while (now.Exists(o => o.Id == d.Id))
                    d.Id += "~";
                // Two can't be docked to the same side.
                if (now.Exists(o => o.Beside == d.Beside))
                    d.Beside = DockSide.Middle;
                now.Add(d);
            }

        popouts.Clear();
        popouts.AddRange(Popouts.Where(exists).Concat(tells));
        docks.Clear();
        docks.AddRange(now);
    }
}
