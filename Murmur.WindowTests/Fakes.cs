using System.Reflection;

public class Fake : DispatchProxy
{
    public Dictionary<string, Func<object?[], object?>> On = [];

    public static T Of<T>(params (string, Func<object?[], object?>)[] on)
        where T : class
    {
        var p = Create<T, Fake>();
        foreach (var (n, f) in on)
            ((Fake)(object)p).On[n] = f;
        return p;
    }

    protected override object? Invoke(MethodInfo? m, object?[]? a)
    {
        if (On.TryGetValue(m!.Name, out var f))
            return f(a ?? []);
        var t = m.ReturnType;
        return t == typeof(void) || !t.IsValueType ? null : Activator.CreateInstance(t);
    }
}
