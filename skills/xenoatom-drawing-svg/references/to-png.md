# SVG to PNG

A complete program: `svg2png logo.svg 512`.

```csharp
using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Svg;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: svg2png <file.svg> [longest side in pixels]");
    return 1;
}

SvgPicture svg;
try
{
    svg = SvgPicture.Load(args[0]);
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine($"{args[0]}: {error.Message}");
    return 1;
}
foreach (SvgOmission omission in svg.Omissions)
{
    Console.Error.WriteLine($"{args[0]}: left out: {omission}");
}

double longest = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : Math.Max(svg.Size.Width, svg.Size.Height);
double scale = longest / Math.Max(svg.Size.Width, svg.Size.Height);
var size = new Size32(
    Math.Max(1, (int)Math.Round(svg.Size.Width * scale)),
    Math.Max(1, (int)Math.Round(svg.Size.Height * scale)));

Bitmap bitmap = svg.Picture.ToBitmap(size, new RenderOptions
{
    Transform = Matrix3x2F64.CreateScale(size.Width / svg.Size.Width, size.Height / svg.Size.Height),
    BlendSpace = BlendSpace.EncodedSrgb, // as browsers mix colors
});
bitmap.Save(Path.ChangeExtension(args[0], ".png"));
return 0;
```

- Without a `Background` the PNG is transparent. For JPEG set one.
- Scale with `Transform`. Do not render small and enlarge the bitmap.
- Many files: `Parallel.ForEach`. All methods here can run on several threads.
- An icon set: the same picture with sizes 16, 24, 32, 48, 256. There is no writer for `.ico`.
- The sizes 16 and 24 look best when the lines of the file lie on whole pixels at that size. No renderer can repair that.
- `ToBitmap(size, options, out RenderResult result)` tells whether everything was drawn.
