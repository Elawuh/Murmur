using Dalamud.Game.Text.SeStringHandling.Payloads;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Text;
// The address as Lifestream shares it with other plugins.
using Address = (
    string Name,
    int World,
    int City,
    int Ward,
    int PropertyType,
    int Plot,
    int Apartment,
    bool ApartmentSubdivision,
    bool AliasEnabled,
    string Alias
);

namespace Murmur.Game;

public static class Travel
{
    private static Dictionary<string, string>? worlds;
    private static List<(string Name, uint Territory, uint Map)>? zones;

    public static Func<string> Here = () => Svc.Player.CurrentWorld.ValueNullable?.Name.ExtractText() ?? "";
    public static Func<bool> HasLifestream = () => OtherPlugins.IsOn("Lifestream");
    public static Func<bool> Busy = () => Svc.Interface.GetIpcSubscriber<bool>("Lifestream.IsBusy").InvokeFunc();
    public static System.Action Stop = () => Svc.Interface.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction();
    public static Func<Place, bool> Go = GoWithLifestream;

    public static Func<Trips> Read = ReadTrips;
    private static Trips? trips;
    private static DateTime tripsRead;

    // What to suggest after /li, or nothing while Lifestream is off. The worlds differ by data center, so it is read again now and then.
    public static Trips? Trips(IReadOnlyCollection<(string Name, string World)> friends)
    {
        if (!Try(HasLifestream, false))
            return null;
        if (trips is null || DateTime.UtcNow - tripsRead > TimeSpan.FromSeconds(20))
            (trips, tripsRead) = (Try(Read, new([], [], [], [])), DateTime.UtcNow);
        return trips with
        {
            Friends = friends.OrderBy(f => f.Name).Select(f => new Suggestion(SuggestKind.Player, f.Name, "", f.Name)).ToList(),
        };
    }

    public static string? World(string word)
    {
        worlds ??= Svc
            .Data.GetExcelSheet<World>()
            .Where(w => w.IsPublic)
            .Select(w => w.Name.ExtractText())
            .Where(n => n.Length > 0)
            .DistinctBy(n => n.ToLowerInvariant())
            .ToDictionary(n => n.ToLowerInvariant());
        return worlds.GetValueOrDefault(word.ToLowerInvariant());
    }

    public static (string Name, uint Territory, uint Map) Zone(string text)
    {
        zones ??= Svc
            .Data.GetExcelSheet<TerritoryType>()
            .Where(t => t.Map.RowId > 0 && t.ContentFinderCondition.RowId == 0 && t.TerritoryIntendedUse.RowId is 0 or 1)
            .Select(t => (Name: t.PlaceName.ValueNullable?.Name.ExtractText() ?? "", Territory: t.RowId, Map: t.Map.RowId))
            .Where(t => t.Name.Length > 4)
            .DistinctBy(t => t.Name)
            .OrderByDescending(t => t.Name.Length)
            .ToList();
        foreach (var z in zones)
            if (text.Contains(z.Name, StringComparison.OrdinalIgnoreCase))
                return z;
        var here = Svc.ClientState.TerritoryType;
        return (
            Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(here)?.PlaceName.ValueNullable?.Name.ExtractText() ?? "",
            here,
            Svc.ClientState.MapId
        );
    }

    public static void OpenMap(Place p, string message)
    {
        var z = Zone(message);
        if (z.Territory == 0 || z.Map == 0)
            return;
        try
        {
            Svc.GameGui.OpenMapWithMapLink(new MapLinkPayload(z.Territory, z.Map, p.X, p.Y));
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not open the map there");
        }
    }

    public static string Full(Place p) => p.IsMap ? p.Label : $"{(p.World.Length > 0 ? p.World : Here())}, {p.Label}".TrimStart(',', ' ');

    private static bool GoWithLifestream(Place p)
    {
        var world = p.World.Length > 0 ? p.World : Here();
        var made = Svc
            .Interface.GetIpcSubscriber<string, string, string, string, bool, bool, Address>("Lifestream.BuildAddressBookEntry")
            .InvokeFunc(
                world,
                p.District,
                p.Ward.ToString(),
                (p.Apartment > 0 ? p.Apartment : p.Plot).ToString(),
                p.Apartment > 0,
                p.Subdivision
            );
        if (made.World == 0 || made.Ward != p.Ward)
            return false;
        Svc.Interface.GetIpcSubscriber<Address, object>("Lifestream.GoToHousingAddress").InvokeAction(made);
        return true;
    }

    private static Trips ReadTrips()
    {
        var near = Svc.Interface.GetIpcSubscriber<string, bool>("Lifestream.CanVisitSameDC");
        var far = Svc.Interface.GetIpcSubscriber<string, bool>("Lifestream.CanVisitCrossDC");
        var here = Here();
        var worlds = Svc
            .Data.GetExcelSheet<World>()
            .Where(w => w.IsPublic)
            .Select(w => (Name: w.Name.ExtractText(), Center: w.DataCenter.ValueNullable?.Name.ExtractText() ?? ""))
            .Where(w => w.Name.Length > 0)
            .Select(w => (w.Name, w.Center, Near: near.InvokeFunc(w.Name)))
            .Where(w => w.Name != here && (w.Near || far.InvokeFunc(w.Name)))
            .OrderByDescending(w => w.Near)
            .ThenBy(w => w.Center)
            .ThenBy(w => w.Name)
            .ToList();
        var centers = worlds.Where(w => w.Center.Length > 0).Select(w => w.Center).Distinct();
        var places = Svc
            .Aetherytes.Where(a => a is { Ward: 0, Plot: 0, IsApartment: false, IsSharedHouse: false })
            .Select(a => a.AetheryteData.ValueNullable)
            .Select(a =>
                (
                    Name: a?.PlaceName.ValueNullable?.Name.ExtractText() ?? "",
                    Zone: a?.Territory.ValueNullable?.PlaceName.ValueNullable?.Name.ExtractText() ?? ""
                )
            )
            .Where(a => a.Name.Length > 0)
            .DistinctBy(a => a.Name)
            .OrderBy(a => a.Name)
            .Select(a => new Suggestion(SuggestKind.Place, a.Name, a.Zone == a.Name ? "" : a.Zone, "tp " + a.Name));
        var saved = Try(() => Svc.Interface.GetIpcSubscriber<List<Address>>("Lifestream.GetAddressBookEntries").InvokeFunc(), []);
        return new(
            saved.Select(Saved).OfType<Suggestion>().DistinctBy(s => (s.Label, s.Insert)).ToList(),
            [
                .. worlds.Select(w => new Suggestion(SuggestKind.World, w.Name, w.Center, w.Name)),
                .. centers.Select(c => new Suggestion(SuggestKind.World, c, "Any world there", c)),
            ],
            places.ToList(),
            []
        );
    }

    public static Suggestion? Saved(Address a)
    {
        var district = a.City switch
        {
            2 => "Lavender Beds",
            8 => "Mist",
            9 => "Goblet",
            70 => "Empyreum",
            111 => "Shirogane",
            _ => "",
        };
        var world = Svc.Data.GetExcelSheet<World>().GetRowOrDefault((uint)a.World)?.Name.ExtractText() ?? "";
        if (district.Length == 0 || world.Length == 0 || a.Ward == 0)
            return null;
        var flat = a.PropertyType == 1;
        var place = new Place(world, district, a.Ward, flat ? 0 : a.Plot, flat ? a.Apartment : 0, flat && a.ApartmentSubdivision);
        var typed = $"{world} {district} w{a.Ward} " + (flat ? $"{(a.ApartmentSubdivision ? "s " : "")}a{a.Apartment}" : $"p{a.Plot}");
        var alias = a.AliasEnabled && a.Alias is { Length: > 0 } ? a.Alias : null;
        return new(SuggestKind.Address, a.Name is { Length: > 0 } ? a.Name : alias ?? place.Label, Full(place), alias ?? typed);
    }

    public static T Try<T>(Func<T> ask, T otherwise)
    {
        try
        {
            return ask();
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Lifestream did not answer");
            return otherwise;
        }
    }
}
