using System.Numerics;
using Dalamud.Bindings.ImGui;

public static unsafe class Paint
{
    public static int Untextured;

    public static string Letters()
    {
        var dd = ImGui.GetDrawData();
        var sb = new System.Text.StringBuilder();
        for (var n = 0; n < dd.CmdListsCount; n++)
            sb.Append(Letters(dd.CmdLists[n])).Append('\n');
        return sb.ToString();
    }

    public static string Letters(ImDrawListPtr list) => string.Concat(Glyphs(list.Handle).Select(g => g.Letter));

    public static Vector2? Find(string letters, bool last = false)
    {
        var dd = ImGui.GetDrawData();
        for (var n = dd.CmdListsCount - 1; n >= 0; n--)
        {
            var all = Glyphs(dd.CmdLists[n]);
            var at = string.Concat(all.Select(g => g.Letter)).IndexOf(letters, StringComparison.Ordinal);
            if (at >= 0)
                return all[last ? at + letters.Length - 1 : at].At - new Vector2(0, 4);
        }

        return null;
    }

    public static List<Vector2> FindAll(string letters)
    {
        var dd = ImGui.GetDrawData();
        List<Vector2> found = [];
        for (var n = 0; n < dd.CmdListsCount; n++)
        {
            var all = Glyphs(dd.CmdLists[n]);
            var text = string.Concat(all.Select(g => g.Letter));
            for (
                var at = text.IndexOf(letters, StringComparison.Ordinal);
                at >= 0;
                at = text.IndexOf(letters, at + 1, StringComparison.Ordinal)
            )
                found.Add(all[at].At - new Vector2(0, 4));
        }

        return found;
    }

    // In a menu, where the same word can be in its header.
    public static Vector2? FindLowest(string letters)
    {
        var dd = ImGui.GetDrawData();
        for (var n = dd.CmdListsCount - 1; n >= 0; n--)
        {
            var all = Glyphs(dd.CmdLists[n]);
            var at = string.Concat(all.Select(g => g.Letter)).LastIndexOf(letters, StringComparison.Ordinal);
            if (at >= 0)
                return all[at].At - new Vector2(0, 4);
        }

        return null;
    }

    public static uint InkOf(string letters)
    {
        if (Find(letters) is not { } at)
            return 0;
        var dd = ImGui.GetDrawData();
        for (var n = dd.CmdListsCount - 1; n >= 0; n--)
        {
            var list = dd.CmdLists[n];
            for (var i = 0; i < list->VtxBuffer.Size; i++)
                if (list->VtxBuffer.Data[i].Pos == at + new Vector2(0, 4))
                    return list->VtxBuffer.Data[i].Col;
        }

        return 0;
    }

    private static List<(char Letter, Vector2 At)> Glyphs(ImDrawList* list)
    {
        var at = new Dictionary<(float, float), char>();
        var fonts = ImGui.GetIO().Fonts;
        for (var i = 0; i < fonts.Fonts.Size; i++)
            foreach (var c in Enumerable.Range('!', '~' - '!' + 1).Concat(Enumerable.Range('♠', 8)).Select(n => (char)n))
            {
                var g = (Dalamud.Interface.Utility.ImGuiHelpers.ImFontGlyphReal*)fonts.Fonts[i].FindGlyphNoFallback(c);
                if (g != null)
                    at[(g->U0, g->V0)] = c;
            }

        var found = new List<(char, Vector2)>();
        for (var k = 0; k < list->CmdBuffer.Size; k++)
        {
            var (cmd, was) = (list->CmdBuffer.Data[k], uint.MaxValue);
            for (var e = 0; e < cmd.ElemCount; e += 3)
            {
                var v = list->IdxBuffer.Data[cmd.IdxOffset + e] + cmd.VtxOffset;
                if (v == was)
                    continue;
                was = v;
                if (at.TryGetValue((list->VtxBuffer.Data[v].Uv.X, list->VtxBuffer.Data[v].Uv.Y), out var c))
                    found.Add((c, list->VtxBuffer.Data[v].Pos));
            }
        }

        return found;
    }

    // The middle of what was drawn in white from there on. A pixel that is half as bright counts for half.
    public static Vector2 Middle(ImDrawListPtr list, int from, int w, int h)
    {
        var px = new Vector3[w * h];
        Draw(px, w, h, list.Handle, from);
        var (across, down) = (new float[w], new float[h]);
        for (var i = 0; i < px.Length; i++)
            (across[i % w], down[i / w]) = (Math.Max(across[i % w], px[i].X), Math.Max(down[i / w], px[i].X));
        return new Vector2(Of(across), Of(down));

        static float Of(float[] v)
        {
            var (a, b) = (Array.FindIndex(v, x => x > 0.16f), Array.FindLastIndex(v, x => x > 0.16f));
            return a < 0 ? -1000 : (a + 1 - v[a] + b + v[b]) / 2;
        }
    }

    public static void SaveList(string file, int w, int h, ImDrawListPtr list)
    {
        var px = new Vector3[w * h];
        Draw(px, w, h, list.Handle);
        Write(file, px, w, h);
    }

    // What is on the screen, over black.
    public static Vector3[] Pixels(int w, int h)
    {
        var px = new Vector3[w * h];
        var dd = ImGui.GetDrawData();
        for (var n = 0; n < dd.CmdListsCount; n++)
            Draw(px, w, h, dd.Handle->CmdLists[n]);
        return px;
    }

    public static void Save(string file, int w, int h, Func<int, int, Vector3> back)
    {
        var px = new Vector3[w * h];
        for (var i = 0; i < px.Length; i++)
            px[i] = back(i % w, i / w);
        var dd = ImGui.GetDrawData();
        for (var n = 0; n < dd.CmdListsCount; n++)
            Draw(px, w, h, dd.Handle->CmdLists[n]);
        Write(file, px, w, h);
    }

    private static void Draw(Vector3[] px, int w, int h, ImDrawList* list, int from = 0)
    {
        {
            for (var c = 0; c < list->CmdBuffer.Size; c++)
            {
                var cmd = list->CmdBuffer.Data[c];
                if (cmd.ElemCount == 0)
                    continue;
                if (cmd.TextureId.Handle == 0)
                {
                    Untextured++;
                    continue;
                }
                var tex = Texture.Get(cmd.TextureId.Handle);
                for (var e = 0; e < cmd.ElemCount; e += 3)
                {
                    if (cmd.IdxOffset + e < from)
                        continue;
                    ImDrawVert V(int k) => list->VtxBuffer.Data[list->IdxBuffer.Data[cmd.IdxOffset + e + k] + cmd.VtxOffset];
                    Tri(px, w, h, V(0), V(1), V(2), cmd.ClipRect, tex);
                }
            }
        }
    }

    private static void Write(string file, Vector3[] px, int w, int h)
    {
        using var o = new BinaryWriter(File.Create(file));
        o.Write("BM"u8);
        o.Write(54 + (w * h * 4));
        o.Write(0);
        o.Write(54);
        o.Write(40);
        o.Write(w);
        o.Write(-h);
        o.Write((short)1);
        o.Write((short)32);
        o.Write(0);
        o.Write(w * h * 4);
        o.Write(0L);
        o.Write(0L);
        foreach (var p in px)
        {
            o.Write((byte)(p.Z * 255));
            o.Write((byte)(p.Y * 255));
            o.Write((byte)(p.X * 255));
            o.Write((byte)255);
        }
    }

    private static void Tri(Vector3[] px, int w, int h, ImDrawVert a, ImDrawVert b, ImDrawVert c, Vector4 clip, Texture tex)
    {
        // In doubles, or a pixel on the line between two triangles can end up in neither.
        double Edge(Vector2 p, Vector2 q, Vector2 r) =>
            (((double)q.X - p.X) * ((double)r.Y - p.Y)) - (((double)q.Y - p.Y) * ((double)r.X - p.X));
        var area = Edge(a.Pos, b.Pos, c.Pos);
        if (area == 0)
            return;
        if (area < 0)
        {
            (b, c) = (c, b);
            area = -area;
        }
        int x0 = (int)Math.Max(Math.Max(0, clip.X), MathF.Floor(Math.Min(a.Pos.X, Math.Min(b.Pos.X, c.Pos.X)))),
            x1 = (int)Math.Min(Math.Min(w, clip.Z), MathF.Ceiling(Math.Max(a.Pos.X, Math.Max(b.Pos.X, c.Pos.X))));
        int y0 = (int)Math.Max(Math.Max(0, clip.Y), MathF.Floor(Math.Min(a.Pos.Y, Math.Min(b.Pos.Y, c.Pos.Y)))),
            y1 = (int)Math.Min(Math.Min(h, clip.W), MathF.Ceiling(Math.Max(a.Pos.Y, Math.Max(b.Pos.Y, c.Pos.Y))));
        Vector4 ca = Col(a.Col),
            cb = Col(b.Col),
            cc = Col(c.Col);
        bool Own(Vector2 p, Vector2 q) => (p.Y == q.Y && q.X > p.X) || q.Y < p.Y;
        for (var y = y0; y < y1; y++)
        for (var x = x0; x < x1; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            double ea = Edge(b.Pos, c.Pos, p),
                eb = Edge(c.Pos, a.Pos, p),
                ec = Edge(a.Pos, b.Pos, p);
            if (ea < 0 || eb < 0 || ec < 0)
                continue;
            if ((ea == 0 && !Own(b.Pos, c.Pos)) || (eb == 0 && !Own(c.Pos, a.Pos)) || (ec == 0 && !Own(a.Pos, b.Pos)))
                continue;
            var (wa, wb, wc) = ((float)(ea / area), (float)(eb / area), (float)(ec / area));
            var uv = (a.Uv * wa) + (b.Uv * wb) + (c.Uv * wc);
            var s = tex.Sample(uv.X, uv.Y) * ((ca * wa) + (cb * wb) + (cc * wc));
            ref var d = ref px[(y * w) + x];
            d = Vector3.Clamp((d * (1 - s.W)) + (new Vector3(s.X, s.Y, s.Z) * s.W), Vector3.Zero, Vector3.One);
        }
    }

    private static Vector4 Col(uint c) => new Vector4(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF, c >> 24) / 255f;
}
