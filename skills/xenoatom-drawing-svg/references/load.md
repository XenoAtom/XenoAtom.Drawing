# Load

```csharp
SvgPicture fromFile = SvgPicture.Load("logo.svg");                     // or a Stream
SvgPicture fromText = SvgPicture.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><circle cx='5' cy='5' r='4'/></svg>");
SvgPicture fromBytes = SvgPicture.Parse(File.ReadAllBytes("logo.svg"));
```

A damaged file throws `InvalidDataException`. To avoid the exception:

```csharp
if (!SvgPicture.TryParse(File.ReadAllBytes("logo.svg"), out SvgPicture? svg, out string? error))
{
    Console.WriteLine(error); // says what and where
    return;
}
```

- Unknown elements are no error. They are left out, as in a browser, and `svg.Omissions` has each one with its line.
- All methods have an overload with `SvgOptions` as the last argument. Options never change: keep them.

| `SvgPicture` | |
| :--- | :--- |
| `Picture` | What to draw |
| `Size` | The size in CSS pixels, from `width` and `height`, or from the `viewBox` |
| `ViewBox` | The attribute, or `null`. For information only |
| `Omissions` | What was left out, as a `ReadOnlySpan<SvgOmission>` with `Feature` and `Line` |

## Compressed, embedded, in the background

```csharp
static SvgPicture LoadCompressed(string path)
{
    using var file = File.OpenRead(path);
    using var unpacked = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
    return SvgPicture.Load(unpacked);
}

static SvgPicture LoadEmbedded(System.Reflection.Assembly assembly, string name)
{
    using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
    return SvgPicture.Load(stream);
}

static Task<SvgPicture> LoadInBackground(string path) => Task.Run(() => SvgPicture.Load(path));
```

## Draw it

Keep the aspect ratio, centered in a place:

```csharp
static void DrawInside(PictureRecorder recorder, SvgPicture svg, RectF64 place)
{
    double scale = Math.Min(place.Width / svg.Size.Width, place.Height / svg.Size.Height);
    SizeF64 rest = place.Size - svg.Size * scale;
    recorder.Draw(svg.Picture, Matrix3x2F64.CreateScale(scale)
        * Matrix3x2F64.CreateTranslation(place.Left + rest.Width / 2, place.Top + rest.Height / 2));
}
```

- Shapes are sharp at each scale. Photos in the file and the tiles of a `<pattern>` are pixels. For more than 200 %, with the scale of the screen, raise `SvgOptions.PatternScale` from its default of 2.
- To fade or tint it, put a layer around the draw.
- A file that is slow to draw (many blurs) belongs into a `PictureImage` of the size on the screen.
