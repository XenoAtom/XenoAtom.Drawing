# Thumbnails, resizing, cropping, converting

A JPEG can be decoded at 1/2, 1/4 or 1/8 of its size. Ask for the size you need, then draw it to the exact one:

```csharp
using XenoAtom.Drawing;

MakeThumbnail("photo.jpg", "thumb.jpg", 320);

static void MakeThumbnail(string source, string destination, int longSide)
{
    Size32 full = BitmapInfo.Read(source).Size;
    double scale = Math.Min(1, longSide / (double)Math.Max(full.Width, full.Height));
    var size = new Size32(
        Math.Max(1, (int)Math.Round(full.Width * scale)),
        Math.Max(1, (int)Math.Round(full.Height * scale)));

    Bitmap image = Bitmap.Load(source, new BitmapDecodeOptions { MinSize = size });
    var recorder = new PictureRecorder();
    recorder.DrawImage(image, new RectF64(0, 0, size.Width, size.Height));
    recorder
        .ToBitmap(size, new RenderOptions { Background = Colors.White }) // JPEG has no alpha
        .Save(destination, new JpegEncodeOptions { Quality = 82 });
}
```

- `MinSize` gives an image **at least** as large, and never enlarges. A 0 leaves that side open.
- The default filter is right for any reduction. For an enlargement try `ImageFilter.Cubic`.
- Scaling mixes linear light, so thin bright lines keep their brightness.

## Crop

To exact pixels, without mixing:

```csharp
static Bitmap Crop(Bitmap image, Rect32 area)
{
    var recorder = new PictureRecorder();
    recorder.DrawImage(image, new RectF64(0, 0, area.Width, area.Height), new ImageOptions { Source = area });
    return recorder.ToBitmap(area.Size);
}
```

Fill a rectangle and cut what is too much, as `object-fit: cover`:

```csharp
static RectF64 GetCover(Size32 image, RectF64 place)
{
    double scale = Math.Max(place.Width / image.Width, place.Height / image.Height);
    var part = new SizeF64(place.Width / scale, place.Height / scale);
    return RectF64.FromSize((image.Width - part.Width) / 2, (image.Height - part.Height) / 2, part.Width, part.Height);
}
```

Use it as the source: `recorder.DrawImage(photo, place, new ImageOptions { Source = GetCover(photo.Size, place) })`.

## Turn, mirror, convert

```csharp
// A quarter turn clockwise
var turn = Matrix3x2F64.CreateRotation(Math.PI / 2) * Matrix3x2F64.CreateTranslation(photo.Height, 0);
recorder.DrawImage(photo, new RectF64(0, 0, photo.Width, photo.Height), turn);
Bitmap turned = recorder.ToBitmap(new Size32(photo.Height, photo.Width));

Bitmap gray = photo.ConvertTo(BitmapFormat.Gray8Srgb);
Bitmap bgra = photo.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded);
```

For many files, use `Parallel.ForEach` with one recorder per file. To draw with `BitmapRenderer` there, give each thread its own, with `MaxThreads = 1`.
