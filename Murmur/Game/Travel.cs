using Dalamud.Game.Text.SeStringHandling.Payloads;
using Lumina.Excel.Sheets;
using Murmur.Core;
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
    public static Func<bool> HasLifestream = () => Svc.Interface.InstalledPlugins.Any(p => p.InternalName == "Lifestream" && p.IsLoaded);
    public static Func<bool> Busy = () => Svc.Interface.GetIpcSubscriber<bool>("Lifestream.IsBusy").InvokeFunc();
    public static System.Action Stop = () => Svc.Interface.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction();
    public static Func<Place, bool> Go = GoWithLifestream;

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
