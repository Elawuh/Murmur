namespace Murmur.Game;

public enum PluginState
{
    Missing,
    Off,
    On,
}

public static class OtherPlugins
{
    public const string ChatTwo = "ChatTwo",
        BypassEmote = "BypassEmote";

    public static Func<string, PluginState> State = Find;

    public static bool IsOn(string name) => State(name) == PluginState.On;

    private static PluginState Find(string name)
    {
        var found = PluginState.Missing;
        foreach (var p in Svc.Interface.InstalledPlugins)
            if (p.InternalName == name)
            {
                if (p.IsLoaded)
                    return PluginState.On;
                found = PluginState.Off;
            }

        return found;
    }
}
