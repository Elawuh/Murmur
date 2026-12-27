using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

public sealed class Texture(int w, int h, byte[] rgba) : IDalamudTextureWrap
{
    private static readonly List<Texture> All = [];
    public static int Live;

    public ImTextureID Handle => new((ulong)All.IndexOf(this) + 1);

    public int Width => w;

    public int Height => h;

    public byte[] Rgba => rgba;

    public static Texture Add(int w, int h, byte[] rgba)
    {
        var t = new Texture(w, h, rgba);
        All.Add(t);
        Live++;
        return t;
    }

    public static Texture Get(ulong id) => All[(int)id - 1];

    public void Dispose() => Live--;

    public Vector4 Sample(float u, float v)
    {
        float x = (u * w) - 0.5f,
            y = (v * h) - 0.5f;
        int x0 = (int)MathF.Floor(x),
            y0 = (int)MathF.Floor(y);
        float fx = x - x0,
            fy = y - y0;
        return Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x0 + 1, y0), fx), Vector4.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), fx), fy);
    }

    private Vector4 At(int x, int y)
    {
        var i = ((Math.Clamp(y, 0, h - 1) * w) + Math.Clamp(x, 0, w - 1)) * 4;
        return new Vector4(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) / 255f;
    }
}
