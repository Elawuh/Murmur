using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// How a message was drawn, kept so that the next frame can place it again without working the text out once more.
public sealed unsafe class Drawn
{
    // Anything here being different means that the message has to be drawn anew.
    public readonly record struct Look(
        nint Font,
        int Fonts,
        float Size,
        float Wrap,
        uint Colour,
        float Opacity,
        int Theme,
        float LineHeight
    );

    private readonly record struct Part(ImTextureID Texture, ImDrawVert[] Corners, ushort[] Order);

    private readonly Look look;
    private readonly Vector2 at;
    private readonly Part[] parts;

    // Draws everything the old way, for the tests.
    public static bool Off;

    private Drawn(Look look, Vector2 at, Part[] parts) => (this.look, this.at, this.parts) = (look, at, parts);

    // Everything added to the list since it had this many corners and entries. Null if that can't be kept.
    public static Drawn? Take(ImDrawListPtr list, int corners, int order, Look look, Vector2 at, Func<ImTextureID, bool> known)
    {
        ref var commands = ref list.CmdBuffer;
        var parts = new List<Part>();
        for (var c = 0; c < commands.Size; c++)
        {
            ref var command = ref commands.Data[c];
            var from = Math.Max((int)command.IdxOffset, order);
            var to = (int)(command.IdxOffset + command.ElemCount);
            if (to <= from)
                continue;
            if (command.UserCallback != null || !known(command.TextureId))
                return null;
            var places = new Dictionary<int, ushort>();
            var kept = new List<ImDrawVert>();
            var way = new ushort[to - from];
            for (var i = from; i < to; i++)
            {
                var corner = list.IdxBuffer.Data[i] + (int)command.VtxOffset;
                if (corner < corners || corner >= list.VtxBuffer.Size || kept.Count >= ushort.MaxValue)
                    return null;
                if (!places.TryGetValue(corner, out var place))
                {
                    places[corner] = place = (ushort)kept.Count;
                    kept.Add(list.VtxBuffer.Data[corner]);
                }

                way[i - from] = place;
            }

            parts.Add(new Part(command.TextureId, [.. kept], way));
        }

        return parts.Count == 0 ? null : new Drawn(look, at, [.. parts]);
    }

    // Letters sit on whole pixels, so it can only move by whole pixels. Game textures can be unloaded at any time:
    // only ones that are known to be there this frame may be used.
    public bool Fits(in Look now, Vector2 to, Func<ImTextureID, bool> known)
    {
        var by = to - at;
        if (now != look || by != UI.Draw.Round(by))
            return false;
        foreach (var p in parts)
            if (!known(p.Texture))
                return false;
        return true;
    }

    public bool Uses(ImTextureID texture) => Array.Exists(parts, p => p.Texture == texture);

    public void Put(ImDrawListPtr list, Vector2 to)
    {
        var by = to - at;
        var l = list.Handle;
        foreach (var p in parts)
        {
            list.PushTextureID(p.Texture);
            list.PrimReserve(p.Order.Length, p.Corners.Length);
            var first = l->VtxCurrentIdx;
            var c = l->VtxWritePtr;
            foreach (ref readonly var from in p.Corners.AsSpan())
            {
                *c = from;
                c->Pos += by;
                c++;
            }

            var o = l->IdxWritePtr;
            foreach (var i in p.Order)
                *o++ = (ushort)(first + i);
            l->VtxWritePtr = c;
            l->IdxWritePtr = o;
            l->VtxCurrentIdx += (uint)p.Corners.Length;
            list.PopTextureID();
        }
    }
}
