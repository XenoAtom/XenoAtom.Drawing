# Formats and colors

The target is a 2D texture with one level, one sample and `MTLTextureUsageRenderTarget`. No depth is needed.

| `MTLPixelFormat` | `BlendSpace` without a conversion |
| :--- | :--- |
| `BGRA8Unorm_sRGB`, `RGBA8Unorm_sRGB`, `RGBA16Float`, `RGBA32Float`, `RG11B10Float` | `Linear` (default) |
| `BGRA8Unorm`, `RGBA8Unorm`, `BGR10A2Unorm`, `RGB10A2Unorm`, `RGBA16Unorm`, `B5G6R5Unorm` | `EncodedSrgb` |

Another pair is right too, but slower, and text gets gray edges.

In C# the names have the prefix of the enum: `MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB`.

## Wide gamut and HDR

The format, the color space of the layer and `RenderOptions.Output` must agree:

| Window | Layer | `Output` |
| :--- | :--- | :--- |
| sRGB | `BGRA8Unorm_sRGB`, `kCGColorSpaceSRGB` | Not set |
| Display P3 | `BGRA8Unorm_sRGB`, `kCGColorSpaceDisplayP3` | `Primaries = ColorPrimaries.DisplayP3` |
| HDR, linear | `RGBA16Float`, `kCGColorSpaceExtendedLinearSRGB` | `Curve = OutputCurve.Linear`, `Headroom` |
| HDR, PQ | `BGR10A2Unorm`, `kCGColorSpaceITUR_2100_PQ` | `ColorPrimaries.Rec2020`, `OutputCurve.Pq` |

```csharp
RenderOptions UseHdr(double headroom)
{
    layer.SetPixelFormat(MTLPixelFormat.MTLPixelFormatRGBA16Float);
    layer.SetWantsExtendedDynamicRangeContent(true); // also for PQ
    var space = CGColorSpaceCreateWithName(kCGColorSpaceExtendedLinearSRGB);
    layer.SetColorspace(space);
    CGColorSpaceRelease(space); // the layer keeps it
    return new RenderOptions
    {
        Background = Colors.White,
        Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = headroom },
    };
}
```

- `headroom` is `maximumExtendedDynamicRangeColorComponentValue` of the `NSScreen`. It changes with the brightness: ask again when the screen parameters change, and call `history.Invalidate()`.
- Colors brighter than white: `Color.FromLinear` with values above 1. Photos with a gain map get brighter by themselves.
- Every Mac screen of today shows Display P3. Without the color space on the layer, colors are not managed.
