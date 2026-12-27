using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

public sealed class Font(ImFontPtr font) : IFontHandle, IDisposable
{
    public int Depth;

    public event IFontHandle.ImFontChangedDelegate? ImFontChanged
    {
        add { }
        remove { }
    }

    public Exception? LoadException => null;

    public bool Available => true;

    public ILockedImFont Lock() => throw new NotSupportedException();

    public ILockedImFont? TryLock(out string? e)
    {
        e = null;
        return null;
    }

    public IDisposable Push()
    {
        ImGui.PushFont(font);
        Depth++;
        return this;
    }

    public void Pop()
    {
        ImGui.PopFont();
        Depth--;
    }

    public Task<IFontHandle> WaitAsync() => Task.FromResult<IFontHandle>(this);

    public Task<IFontHandle> WaitAsync(CancellationToken c) => WaitAsync();

    public void Dispose()
    {
        if (Depth > 0)
            Pop();
    }
}
