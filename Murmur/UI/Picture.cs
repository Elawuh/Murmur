using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Store;

namespace Murmur.UI;

public sealed class Picture : IDisposable
{
    private const float Tallest = 8000;

    private readonly Plugin plugin;
    private readonly StreamView view;
    private ImDrawListPtr last;

    public Action<ImDrawListPtr, Vector2, Action<bool>> Deliver = ToClipboard;

    public Picture(Plugin plugin)
    {
        this.plugin = plugin;
        view = new StreamView(plugin, "picture");
    }

    public void Take(IReadOnlyList<ChatMessage> messages, bool mixed, float width, bool cover, Action<string> say)
    {
        var mask = Names.Mask;
        var was = mask.On;
        Vector2 size;
        try
        {
            mask.On = cover;
            if (cover)
                plugin.LearnNames();
            if (view.Paint(messages, mixed, width) is not { } drawn)
            {
                say("Those messages are gone");
                return;
            }

            Free();
            (last, size) = drawn;
        }
        finally
        {
            mask.On = was;
        }

        if (size.Y > Tallest)
        {
            say("That's too long for one picture");
            return;
        }
        try
        {
            Deliver(last, size, ok => say(ok ? "Copied. Paste it anywhere" : "Couldn't copy the picture"));
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not make a picture");
            say("Couldn't make the picture");
        }
    }

    private static void ToClipboard(ImDrawListPtr dl, Vector2 size, Action<bool> done)
    {
        var tex = Svc.Textures.CreateDrawListTexture("Murmur picture");
        try
        {
            tex.Size = size;
            tex.Draw(dl, Vector2.Zero, Vector2.One);
        }
        catch
        {
            tex.Dispose();
            throw;
        }

        // Lets go of the texture itself when it is done.
        Svc.Readback.CopyToClipboardAsync(tex, "chat")
            .ContinueWith(t =>
            {
                if (t.Exception is { } e)
                    Svc.Log.Error(e, "Could not copy a picture");
                Svc.Framework.RunOnTick(() => done(t.IsCompletedSuccessfully));
            });
    }

    private void Free()
    {
        if (!last.IsNull)
            last.Destroy();
        last = default;
    }

    public void Dispose() => Free();
}
