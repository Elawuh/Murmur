using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.UI;
using Lumina;
using Lumina.Data.Files;

public static unsafe class GameIcons
{
    private static byte* atk,
        uiModule;
    private static nint* view;
    public static Texture Sheet = null!;

    public static void Install(byte** frameworkPointer)
    {
        const int Size = 1 << 20;
        byte* Zero() => (byte*)NativeMemory.AllocZeroed(Size);
        byte* framework = Zero(),
            ui = Zero(),
            texture = Zero(),
            gfd = Zero();
        atk = Zero();
        view = (nint*)Zero();
        var table = (nint*)Zero();
        for (var i = 0; i < 400; i++)
            table[i] = (nint)(delegate* unmanaged<void*, void*>)&None;
        ((UIModule.UIModuleVirtualTable*)table)->GetRaptureAtkModule = (delegate* unmanaged<UIModule*, RaptureAtkModule*>)
            (delegate* unmanaged<void*, void*>)&Atk;
        *(nint**)ui = table;
        ((FFXIVClientStructs.FFXIV.Client.System.Framework.Framework*)framework)->UIModule = (UIModule*)ui;
        ref var manager = ref ((RaptureAtkModule*)atk)->AtkModule.AtkFontManager;
        fixed (void* p = &manager.Gfd)
            *(byte**)p = gfd;
        manager.Gfd->Texture = (FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture*)texture;
        view = (nint*)&manager.Gfd->Texture->D3D11ShaderResourceView;
        uiModule = ui;
        FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Addresses.GetUIModule.Value = (nint)
            (delegate* unmanaged<void*, void*>)&Ui;
        *frameworkPointer = framework;
    }

    [UnmanagedCallersOnly]
    private static void* Atk(void* self) => atk;

    [UnmanagedCallersOnly]
    private static void* Ui(void* self) => uiModule;

    [UnmanagedCallersOnly]
    private static void* None(void* self) => null;

    public static void Load(GameData game)
    {
        var tex = game.GetFile<TexFile>("common/font/fonticon_ps5.tex")!;
        var px = tex.ImageData.ToArray();
        for (var i = 0; i < px.Length; i += 4)
            (px[i], px[i + 2]) = (px[i + 2], px[i]);
        Sheet = Texture.Add(tex.Header.Width, tex.Header.Height, px);
        *view = (nint)Sheet.Handle.Handle;
    }
}
