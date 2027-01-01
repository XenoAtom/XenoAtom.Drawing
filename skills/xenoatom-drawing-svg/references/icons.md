# Icons in the colors of a theme

## `currentColor`

Most icon sets (Lucide, Feather, Heroicons, Tabler) draw with `currentColor`. It is a choice of the loading:

```csharp
SvgPicture bell = SvgPicture.Load("bell.svg", new SvgOptions { CurrentColor = Colors.White });
```

For several colors load once per color, or draw any icon in one color with a layer. Only its alpha stays:

```csharp
void DrawIcon(SvgPicture icon, RectF64 place, Color color)
{
    using (recorder.Layer(new LayerOptions { TintColor = color }))
    {
        recorder.Draw(icon.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, icon.Size), place));
    }
}
```

`CurrentColor` is faster to draw, because it needs no layer.

## A small cache

```csharp
public sealed class IconSet(string folder)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Name, ColorRgba8 Color), SvgPicture> _icons = new();

    public void Draw(PictureRecorder recorder, string name, RectF64 place, Color color)
    {
        SvgPicture icon = _icons.GetOrAdd((name, (ColorRgba8)color), key => SvgPicture.Load(
            Path.Combine(folder, key.Name + ".svg"),
            new SvgOptions { CurrentColor = key.Color }));
        recorder.Draw(icon.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, icon.Size), place));
    }
}
```

While a color is animated, do not load for each step: tint with a layer.

## Sharp icons

- Draw at the size that they were made for, or a multiple, at whole pixels of the screen. An icon of 24 units at 16 has soft lines in any program.
- Use `Math.Round(x * scaleOfTheScreen) / scaleOfTheScreen` for the place.

## Single paths

If an icon is one path, `GeometryPath.Parse(d)` needs no SVG package, and can be filled with any color directly:

```csharp
private static readonly GeometryPath s_check = GeometryPath.Parse("M20 6 9 17l-5-5");

void DrawCheck(Color color) => recorder.Stroke(
    s_check,
    new Stroke(2) { Cap = LineCap.Round, Join = LineJoin.Round },
    color,
    Matrix3x2F64.CreateTranslation(10, 10));
```
