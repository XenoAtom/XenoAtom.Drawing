# Bitmaps from bytes

```csharp
byte[] bytes = new byte[256 * 64 * 4]; // row 0 is the top one
var bitmap = new Bitmap(new Size32(256, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, bytes);
```

It copies the bytes. For rows with gaps pass the stride in bytes as the last argument.

To compute pixels without an array of your own:

```csharp
Bitmap ramp = Bitmap.Create(new Size32(256, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (span, _) =>
{
    for (var x = 0; x < span.Length; x++)
    {
        span[x] = (byte)x;
    }
});
```

| `BitmapFormat` | A pixel |
| :--- | :--- |
| `Rgba8Srgb` | 4 bytes: red, green, blue, alpha |
| `Bgra8Srgb` | 4 bytes: blue, green, red, alpha. Windows, GDI, WPF, Cairo |
| `Gray8Srgb` | 1 byte, always opaque |
| `Rgba8DisplayP3` | 4 bytes, wide gamut |
| `Rgb10Srgb` | A `uint` with 10 bits per color, always opaque |
| `RgbaF16Linear` | 4 `Half`, linear light, HDR |

`format.BytesPerPixel`, `format.HasAlpha` and `format.IsLinear` tell more.

## Which alpha

Nothing in the bytes says it, and nothing throws when it is wrong.

| `BitmapAlpha` | Data from |
| :--- | :--- |
| `Opaque` | Anything without an alpha. Also the fastest to draw |
| `Straight` | PNG, `getImageData`, WPF `Bgra32`, Skia `kUnpremul`, `System.Drawing` `Format32bppArgb` |
| `PremultipliedEncoded` | WPF `Pbgra32`, Skia `kPremul`, Cairo, GDI layered windows, CoreGraphics, and most others that say "premultiplied" |
| `PremultipliedLinear` | Your own renderer, if it multiplied in linear light |

Too dark edges: you said `Straight`, but the data are premultiplied. Too bright ones: the other way around.

## Read the pixels

```csharp
Bitmap known = photo.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
for (var y = 0; y < known.Height; y++)
{
    ReadOnlySpan<ColorRgba8> row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ColorRgba8>(known.GetRow(y));
    ColorRgba8 first = row[0];
}
```

Convert first: a loaded file can have another format. `Pixels` is the whole block, with `Stride` bytes per row. There is no `GetPixel`.

A `Bitmap` never changes. To edit one: `new WritableBitmap(bitmap)` copies it, see [writable.md](writable.md).
