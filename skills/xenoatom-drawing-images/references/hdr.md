# Wide colors and HDR photos

## HDR photos of phones

They hold a normal photo and a gain map. `GainMapImage` uses both:

```csharp
ImageSource sunset = BitmapInfo.Read("sunset.jpg").HasGainMap
    ? GainMapImage.Load("sunset.jpg")
    : Bitmap.Load("sunset.jpg");
recorder.DrawImage(sunset, new RectF64(0, 0, 400, 300));
recorder.DrawImage(sunset, new RectF64(420, 0, 820, 300), new ImageOptions { MaxHeadroom = 2 }); // at most twice white
```

On a normal screen it shows the normal photo. It gets brighter only if the frame has `RenderOptions.Output` with a `Headroom` above 1, in a window with an HDR format. The skills for Vulkan and Metal have those formats.

`Load` of a file without a gain map throws, so ask first, as above.

## Keep colors beyond sRGB

`Bitmap.Load` converts to sRGB bytes by default. To keep what the file has:

```csharp
var keep = new BitmapDecodeOptions { Format = BitmapInfo.Read("photo-p3.jpg").BitmapFormat };
Bitmap wide = Bitmap.Load("photo-p3.jpg", keep);
```

| `BitmapFormat` | Keeps |
| :--- | :--- |
| `Rgba8Srgb` | sRGB, 8 bits. The default |
| `Rgba8DisplayP3` | Photos of phones and cameras |
| `RgbaF16Linear` | Everything, also 16-bit PNG and HDR. 8 bytes per pixel |

The renderer converts on its own. Images of all formats can be in one picture.

## Make a wide gamut file

```csharp
var output = new WritableBitmap(new Size32(800, 600), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
new BitmapRenderer().Render(output, picture, new RenderOptions { Background = Colors.White }); // leave Output unset
output.Save("wide.png");
```

`ToBitmap` always gives sRGB.

## HDR images without a gain map

Load a PNG with PQ or HLG with `Format = BitmapFormat.RgbaF16Linear`: 1 is white, and larger numbers are brighter. With the default format the bright parts are lost. `PeakLuminance` holds the brightest light, if the file says it. Draw it as a `Bitmap`: bright parts are rolled off to fit the screen. A `WritableBitmap` is cut instead, so take `ToBitmap()` of it first. `bitmap.WithPeakLuminance(1000)` sets a missing value.
