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

    private static Found? Find(string id)
    {
        if (!OtherPlugins.IsOn(id))
            return null;
        var dalamud = typeof(IDalamudPlugin).Assembly;
        var type = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!;
        var plugins = dalamud
            .GetType("Dalamud.Service`1", true)!
            .MakeGenericType(type)
            .GetMethod("Get", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)!
            .Invoke(null, null);
        foreach (var p in Items(Get(plugins, "InstalledPlugins")))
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

    private static object? Call(object from, string method, params object[] with) =>
        (
            from.GetType().GetMethod(method, Any, [.. with.Select(w => w.GetType())])
            ?? throw new MissingMethodException(from.GetType().Name, method)
        ).Invoke(from, with);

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
        public object Service(string type) =>
            Services.GetService(Assembly.GetType(type, true)!) ?? throw new MissingMemberException("There is no " + type);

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
