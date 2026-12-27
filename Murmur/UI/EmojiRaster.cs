using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.CLSCTX;
using static TerraFX.Interop.Windows.WICBitmapDitherType;
using static TerraFX.Interop.Windows.WICBitmapInterpolationMode;
using static TerraFX.Interop.Windows.WICBitmapPaletteType;
using static TerraFX.Interop.Windows.WICDecodeOptions;
using static TerraFX.Interop.Windows.Windows;

namespace Murmur.UI;

public sealed unsafe class EmojiRaster : IDisposable
{
    private ComPtr<IWICImagingFactory> wic;

    public EmojiRaster()
    {
        // Harmless if this thread already has COM running, which the game's main thread does.
        _ = CoInitializeEx(null, (uint)COINIT.COINIT_MULTITHREADED);
        var clsid = CLSID.CLSID_WICImagingFactory;
        Check(CoCreateInstance(&clsid, null, (uint)CLSCTX_INPROC_SERVER, __uuidof<IWICImagingFactory>(), (void**)wic.GetAddressOf()));
    }

    public byte[] Load(string file, int size)
    {
        using ComPtr<IWICBitmapDecoder> decoder = default;
        fixed (char* f = file)
            Check(
                wic.Get()
                    ->CreateDecoderFromFilename(
                        f,
                        null,
                        0x80000000 /* read */
                        ,
                        WICDecodeMetadataCacheOnDemand,
                        decoder.GetAddressOf()
                    )
            );
        using ComPtr<IWICBitmapFrameDecode> frame = default;
        Check(decoder.Get()->GetFrame(0, frame.GetAddressOf()));

        // Scaling has to happen on premultiplied pixels, or the edges pick up a dark fringe.
        using ComPtr<IWICFormatConverter> pre = default;
        Check(wic.Get()->CreateFormatConverter(pre.GetAddressOf()));
        var fmt = GUID.GUID_WICPixelFormat32bppPBGRA;
        Check(pre.Get()->Initialize((IWICBitmapSource*)frame.Get(), &fmt, WICBitmapDitherTypeNone, null, 0, WICBitmapPaletteTypeCustom));
        using ComPtr<IWICBitmapScaler> scaler = default;
        Check(wic.Get()->CreateBitmapScaler(scaler.GetAddressOf()));
        Check(scaler.Get()->Initialize((IWICBitmapSource*)pre.Get(), (uint)size, (uint)size, WICBitmapInterpolationModeFant));

        var px = new byte[size * size * 4];
        fixed (byte* p = px)
            Check(scaler.Get()->CopyPixels(null, (uint)size * 4, (uint)px.Length, p));
        for (var i = 0; i < px.Length; i += 4)
        {
            var a = px[i + 3];
            if (a is 0 or 255)
                continue;
            for (var c = 0; c < 3; c++)
                px[i + c] = (byte)Math.Min(255, px[i + c] * 255 / a);
        }

        return px;
    }

    private static void Check(HRESULT hr)
    {
        if (hr.FAILED)
            System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(hr);
    }

    public void Dispose() => wic.Dispose();
}
