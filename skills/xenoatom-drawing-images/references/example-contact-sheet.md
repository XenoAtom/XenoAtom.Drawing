# Example: a contact sheet of a folder

A complete program. It needs `XenoAtom.Drawing` and `XenoAtom.Drawing.Text`, and writes one PNG with all photos of a folder.

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

const int Columns = 4;
const double Cell = 220, Gap = 20, Label = 28;
string folder = args.Length > 0 ? args[0] : ".";
string[] files = [.. Directory.EnumerateFiles(folder)
    .Where(static file => BitmapCodecs.All.Any(codec => codec.FileExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
    .Order(StringComparer.Ordinal)];

// Decode in parallel. MinSize lets a JPEG be decoded smaller, and is enough for a 2x sheet
var images = new Bitmap?[files.Length];
var options = new BitmapDecodeOptions { MinSize = new Size32((int)Cell * 2, (int)Cell * 2) };
Parallel.For(0, files.Length, i =>
{
    images[i] = Bitmap.TryDecode(File.ReadAllBytes(files[i]), options, out Bitmap? image, out _) ? image : null;
});

var recorder = new PictureRecorder();
var style = new TextStyle(FontCollection.System.GetFont("sans-serif", 13), Color.Parse("#445"));
var oneLine = new TextLayoutOptions
{
    MaxWidth = Cell,
    Wrapping = TextWrapping.NoWrap,
    Ellipsis = "…",
    Alignment = TextAlignment.Center,
};
for (var i = 0; i < files.Length; i++)
{
    var place = RectF64.FromSize(
        Gap + i % Columns * (Cell + Gap),
        Gap + i / Columns * (Cell + Label + Gap),
        Cell,
        Cell);
    var frame = new RoundedRectF64(place, 10);
    recorder.DrawShadow(frame, new Shadow { Color = Colors.Black.WithAlpha(0.25), Offset = new(0, 2), Blur = 10 });
    recorder.FillRoundedRect(frame, Color.Parse("#dde1e8"));
    if (images[i] is { } image)
    {
        using (recorder.Clip(frame))
        {
            recorder.DrawImage(image, place, new ImageOptions { Source = GetCover(image.Size, place) });
        }
    }
    TextLayout.Create(Path.GetFileName(files[i]), style, oneLine)
        .Draw(recorder, new PointF64(place.Left, place.Bottom + 6));
}

int rows = (files.Length + Columns - 1) / Columns;
double width = Gap + Columns * (Cell + Gap);
double height = Gap + Math.Max(1, rows) * (Cell + Label + Gap);
recorder.ToBitmap(new Size32((int)width * 2, (int)height * 2), new RenderOptions
{
    Background = Color.Parse("#f4f5f8"),
    Transform = Matrix3x2F64.CreateScale(2),
}).Save("contact-sheet.png");

// The middle part of the image with the aspect ratio of the place
static RectF64 GetCover(Size32 image, RectF64 place)
{
    double scale = Math.Max(place.Width / image.Width, place.Height / image.Height);
    var part = new SizeF64(place.Width / scale, place.Height / scale);
    return RectF64.FromSize((image.Width - part.Width) / 2, (image.Height - part.Height) / 2, part.Width, part.Height);
}
```

With `Alignment`, the layout needs `MaxWidth`: the text is then placed inside that width.
