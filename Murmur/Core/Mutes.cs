namespace Murmur.Core;

public sealed class Mutes
{
    private readonly List<Mute> all;
    private readonly string session;

    public IReadOnlyList<Mute> All => all;

    public Mutes(List<Mute> all, string session)
    {
        this.all = all;
        this.session = session;
        all.RemoveAll(m => m.Until is null && m.Session != session);
    }

    public bool Has(string name, string world) => all.Count > 0 && Find(name, world) is not null;

    public Mute? Find(string name, string world) =>
        all.Find(m => m.Name == name && (m.World == world || m.World.Length == 0 || world.Length == 0));

    public void Add(string name, string world, DateTime? until)
    {
        Remove(name, world);
        all.Add(
            new Mute
            {
                Name = name,
                World = world,
                Until = until,
                Session = session,
            }
        );
    }

    public void Rename((string Name, string World) was, (string Name, string World) now)
    {
        if (all.Find(m => m.Name == was.Name && m.World == was.World) is not { } mute)
            return;
        Remove(now.Name, now.World);
        (mute.Name, mute.World) = now;
    }

    public bool Remove(string name, string world) => all.RemoveAll(m => m.Name == name && m.World == world) > 0;

    public bool Expire(DateTime now) => all.RemoveAll(m => m.Until <= now) > 0;

    public bool LoggedOut() => all.RemoveAll(m => m.Until is null) > 0;

    public static string Left(Mute m, DateTime now) =>
        m.Until is not { } u ? "until you log out"
        : u - now < TimeSpan.FromMinutes(1.5) ? "1 minute left"
        : $"{Math.Ceiling((u - now).TotalMinutes)} minutes left";
}
