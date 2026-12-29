using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

public sealed class Font(ImFontPtr font) : IFontHandle, IDisposable
{
    public int Depth;
    private bool gone;

    public event IFontHandle.ImFontChangedDelegate? ImFontChanged
    {
        add { }
        remove { }
    }

    public Exception? LoadException => null;

    // Like Dalamud's, it can't be used any more once it is thrown away.
    public bool Available => gone ? throw new ObjectDisposedException(nameof(Font)) : true;

    public ILockedImFont Lock() => throw new NotSupportedException();

    public ILockedImFont? TryLock(out string? e)
    {
        e = null;
        return null;
    }

    public IDisposable Push()
    {
        ObjectDisposedException.ThrowIf(gone, this);
        ImGui.PushFont(font);
        Depth++;
        return new Pushed(this);
    }

    public void Pop()
    {
        ImGui.PopFont();
        Depth--;
    }

    public Task<IFontHandle> WaitAsync() => Task.FromResult<IFontHandle>(this);

    public Task<IFontHandle> WaitAsync(CancellationToken c) => WaitAsync();

    public void Dispose() => gone = true;

    private sealed class Pushed(Font font) : IDisposable
    {
        public void Dispose()
        {
            if (font.Depth > 0)
                font.Pop();
        }
    }
}
