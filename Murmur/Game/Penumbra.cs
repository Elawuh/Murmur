using Murmur.Core;

namespace Murmur.Game;

public static class Penumbra
{
    public const string Name = "Penumbra";

    private static bool warned;

    // For the collection your own character uses. Null without Penumbra.
    public static ModdedEmotes.Mods? Emotes()
    {
        if (!OtherPlugins.IsOn(Name))
            return null;
        try
        {
            if (!Ask<bool>("GetEnabledState").InvokeFunc())
                return null;
            var (_, _, (collection, _)) = Svc
                .Interface.GetIpcSubscriber<int, (bool Valid, bool Own, (Guid Id, string Name) Collection)>(
                    "Penumbra.GetCollectionForObject.V5"
                )
                .InvokeFunc(0);
            var changed = Svc
                .Interface.GetIpcSubscriber<Guid, Dictionary<string, object?>>("Penumbra.GetChangedItemsForCollection")
                .InvokeFunc(collection);
            var (_, settings) = Svc
                .Interface.GetIpcSubscriber<
                    Guid,
                    bool,
                    bool,
                    int,
                    (
                        int Problem,
                        Dictionary<
                            string,
                            (bool On, int Priority, Dictionary<string, List<string>> Options, bool Inherited, bool Temporary)
                        >? All
                    )
                >("Penumbra.GetAllModSettings")
                .InvokeFunc(collection, false, false, 0);
            if (changed is null || settings is null)
                return null;
            var names = Ask<Dictionary<string, string>>("GetModList").InvokeFunc();
            var items = Ask<IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>>("GetChangedItemAdapterDictionary")
                .InvokeFunc();
            return new ModdedEmotes.Mods(
                changed.Keys,
                [
                    .. from mod in settings
                    where mod.Value.On
                    let has = items.GetValueOrDefault(mod.Key)
                    where has is not null
                    select new ModdedEmotes.Mod(names.GetValueOrDefault(mod.Key, mod.Key), mod.Value.Priority, has.ContainsKey),
                ]
            );
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not ask Penumbra about emotes, so modded ones aren't marked");
            warned = true;
            return null;
        }
    }

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T> Ask<T>(string what) => Svc.Interface.GetIpcSubscriber<T>("Penumbra." + what);
}
