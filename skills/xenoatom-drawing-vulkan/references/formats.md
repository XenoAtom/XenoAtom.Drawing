# Formats

The fast pairs, where the GPU mixes directly in the target:

| `PixelFormat` | `BlendSpace` | The same as bitmap |
| :--- | :--- | :--- |
| `R8_G8_B8_A8_UNorm_SRgb`, `B8_G8_R8_A8_UNorm_SRgb` | `Linear` (default) | `Rgba8Srgb`, `Bgra8Srgb` |
| `R8_G8_B8_A8_UNorm`, `B8_G8_R8_A8_UNorm` | `EncodedSrgb` | `Rgba8Srgb`, `Bgra8Srgb` |
| `R10_G10_B10_A2_UNorm`, `B10_G10_R10_A2_UNorm` | `EncodedSrgb` | `Rgb10Srgb`, opaque |
| `R16_G16_B16_A16_UNorm`, `R5_G6_B5_UNorm` | `EncodedSrgb` | |
| `R16_G16_B16_A16_Float` | `Linear` | `RgbaF16Linear` |
| `R32_G32_B32_A32_Float`, `R11_G11_B10_Float` | `Linear` | |

Another pair gives the right colors too, but goes through a texture in between: slower, and text gets gray edges.

```csharp
var likeABrowser = new SwapchainDescription(
    SwapchainSource.CreateWin32(windowHandle, 0), 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true)
{
    ColorSrgb = false, // and BlendSpace = BlendSpace.EncodedSrgb in the options
};
```

- Both 8 bit formats hold the same bytes. The name only says whether the GPU converts when it mixes.
- `R8_G8_B8_A8_UNorm_SRgb` has enough steps for normal colors. Take `R16_G16_B16_A16_Float` for light above white, wide gamut, and many passes over each other.
- `IsPrecise` mixes in 16 bit floats also for a target with 8 or 10 bits. It avoids bands in long transparent gradients, and needs the texture in between.
- Alpha in a target is premultiplied, in the blend space of the frame.

## Premultiplied alpha for who reads it

| Who reads the texture | Draw with | Read as |
| :--- | :--- | :--- |
| A shader that works in linear light | An `_SRgb` format, `Linear` | `PremultipliedLinear` |
| A window system, a browser, most UI libraries | A format without `_SRgb`, `EncodedSrgb` | `PremultipliedEncoded` |
| This library | Either | The same value as `BitmapAlpha` of the `TextureImage` |

Multisampled textures are never needed: edges are computed exactly.
