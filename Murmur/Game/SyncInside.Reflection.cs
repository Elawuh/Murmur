using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Plugin;

namespace Murmur.Game;

public sealed unsafe partial class SyncInside
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static string Root(string plugin) => plugin == Lightless ? "LightlessSync" : "MareSynchronos";

    private static Found? Running(string name) => Find(People.SyncPlugins.First(p => p.Name == name).Plugin);

    private static Found Needed(string name) => Running(name) ?? throw new InvalidOperationException("It is not running.");

    // While several things are read in a row, the plugins are only looked for once. Forgotten right after that.
    private static Dictionary<string, Found?>? found;

    public static IDisposable Once()
    {
        found = [];
        return new Forgetting();
    }

    private sealed class Forgetting : IDisposable
    {
        public void Dispose() => found = null;
    }

    private static Found? Find(string id)
    {
        if (found is null)
            return LookFor(id);
        if (!found.TryGetValue(id, out var known))
            found[id] = known = LookFor(id);
        return known;
    }

    // Dalamud's own, so this can be kept.
    private static readonly Lazy<MethodInfo> manager = new(() =>
    {
        var dalamud = typeof(IDalamudPlugin).Assembly;
        return dalamud
            .GetType("Dalamud.Service`1", true)!
            .MakeGenericType(dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!)
            .GetMethod("Get", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)!;
    });

    private static Found? LookFor(string id)
    {
        if (!OtherPlugins.IsOn(id))
            return null;
        foreach (var p in Items(Get(manager.Value.Invoke(null, null), "InstalledPlugins")))
        {
            if (Get(p, "InternalName") as string != id || Field(p, "instance") is not { } plugin)
                continue;
            var host = Field(plugin, "_host") ?? Field(Field(plugin, "_lifecycle"), "_host");
            return Get(host, "Services") is IServiceProvider services
                ? new Found(plugin.GetType().Assembly, services)
                : throw new MissingMemberException("Its services were not found.");
        }

        return null;
    }

    private static object? Field(object? from, string name)
    {
        for (var t = from?.GetType(); t is not null; t = t.BaseType)
            if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field)
                return field.GetValue(from);
        return null;
    }

    // Looking a property up costs more than reading it. The table lets go of a plugin's types once it unloads.
    private static readonly ConditionalWeakTable<Type, Dictionary<string, PropertyInfo?>> properties = [];
    private static readonly Dictionary<string, string[]> paths = [];

    private static object? Get(object? from, string path)
    {
        if (!paths.TryGetValue(path, out var names))
            paths[path] = names = path.Split('.');
        foreach (var name in names)
        {
            if (from is null)
                return null;
            var known = properties.GetOrCreateValue(from.GetType());
            if (!known.TryGetValue(name, out var property))
                known[name] = property = from.GetType().GetProperty(name, Any);
            from = property?.GetValue(from);
        }

        return from;
    }

    // The same goes for methods, and for the numbers behind the names of an enum.
    private static readonly ConditionalWeakTable<Type, Dictionary<(string Name, Type? First, int Count), MethodInfo>> methods = [];
    private static readonly ConditionalWeakTable<Type, Dictionary<string, int>> values = [];

    public static object? Call(object from, string method, params object[] with)
    {
        var known = methods.GetOrCreateValue(from.GetType());
        var key = (method, with.Length > 0 ? with[0].GetType() : null, with.Length);
        // What is called all the time has one value at most, or two of the same type.
        var keep = with.Length < 2 || (with.Length == 2 && with[0].GetType() == with[1].GetType());
        if (!keep || !known.TryGetValue(key, out var found))
        {
            found = from.GetType().GetMethod(method, Any, [.. with.Select(w => w.GetType())])
                ?? throw new MissingMethodException(from.GetType().Name, method);
            if (keep)
                known[key] = found;
        }

        return found.Invoke(from, with);
    }

    public static int ValueOf(Type type, string name)
    {
        var known = values.GetOrCreateValue(type);
        if (!known.TryGetValue(name, out var value))
            known[name] = value = Convert.ToInt32(Enum.Parse(type, name));
        return value;
    }

    // What a constructor has a default for can be left out.
    public static object Make(Type type, params object[] with)
    {
        var make = type.GetConstructors()
            .FirstOrDefault(c =>
                c.GetParameters() is var p
                && p.Length >= with.Length
                && p.Skip(with.Length).All(x => x.HasDefaultValue)
                && with.Zip(p).All(x => x.Second.ParameterType.IsInstanceOfType(x.First))
            )
            ?? throw new MissingMethodException(type.Name, "constructor");
        return make.Invoke([.. with, .. make.GetParameters().Skip(with.Length).Select(p => p.DefaultValue)]);
    }

    private static object? OutOf(object from, string method, object key)
    {
        object?[] with = [key, null];
        return from.GetType().GetMethod(method, Any)?.Invoke(from, with) is true ? with[1] : null;
    }

    private static IEnumerable<object> Items(object? list) => (list as IEnumerable)?.Cast<object>() ?? [];

    private static long Number(object? from, string path) =>
        Get(from, path) switch
        {
            long n => n,
            int n => n,
            _ => -1,
        };

    private sealed record Found(Assembly Assembly, IServiceProvider Services)
    {
        private readonly Dictionary<string, object> asked = [];

        public object Service(string type)
        {
            if (!asked.TryGetValue(type, out var service))
                asked[type] = service = Services.GetService(Assembly.GetType(type, true)!)
                    ?? throw new MissingMemberException("There is no " + type);
            return service;
        }

        // Texts stand for the names of enum values.
        public void Publish(string message, params object[] with)
        {
            var type = Assembly.GetType(message, true)!;
            var make = type.GetConstructors()
                .FirstOrDefault(c =>
                    c.GetParameters() is var p
                    && p.Length >= with.Length
                    && p.Skip(with.Length).All(x => x.HasDefaultValue)
                    && (p.Length == 0 || p[0].ParameterType != type)
                    && with.Zip(p).All(x => x.First is string ? Plain(x.Second).IsEnum : Plain(x.Second).IsInstanceOfType(x.First))
                )
                ?? throw new MissingMethodException(type.Name, "constructor");
            var values = make.GetParameters()
                .Select(
                    (p, i) =>
                        i >= with.Length ? p.DefaultValue
                        : with[i] is string s ? Enum.Parse(Plain(p), s)
                        : with[i]
                )
                .ToArray();
            var mediator = Service(
                message[..message.LastIndexOf('.')] + (message.StartsWith("Mare") ? ".MareMediator" : ".LightlessMediator")
            );
            mediator.GetType().GetMethod("Publish")!.MakeGenericMethod(type).Invoke(mediator, [make.Invoke(values)]);
        }

        private static Type Plain(ParameterInfo p) => Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
    }
}
