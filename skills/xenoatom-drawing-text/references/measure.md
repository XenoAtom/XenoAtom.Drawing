# Measure and place

`Width` is the longest line without the spaces at its end. `Height` has all lines.

```csharp
// Center in a rectangle
layout.Draw(recorder, new PointF64(
    card.Center.X - layout.Width / 2,
    card.Center.Y - layout.Height / 2));

// On a baseline at y = 60
layout.Draw(recorder, new PointF64(20, 60 - layout.Lines[0].Baseline));

// Right aligned at x = 300
layout.Draw(recorder, new PointF64(300 - layout.Width, 20));
```

With `MaxWidth` and `Alignment = TextAlignment.Center`, the lines are centered inside `MaxWidth`: draw at the **left** of the space, not at a centered position.

Labels of different sizes beside each other belong on one baseline: subtract `Lines[0].Baseline` of each one from the same y.

## Optically centered

The height of a line has room for descenders, so capitals look too high. Center the capitals instead:

```csharp
static double GetTopForCenteredCapitals(TextLayout layout, Font font, double centerY)
    => centerY + font.Metrics.CapHeight / 2 - layout.Lines[0].Baseline;
```

## Measure several widths

`Measure` of a builder is cheaper than a layout, and `Build` gives the same size:

```csharp
using var builder = new TextLayoutBuilder();
builder.Append("Some longer text that has to fit.", new TextStyle(font));
SizeF64 natural = builder.Measure();
SizeF64 narrow = builder.Measure(new TextLayoutOptions { MaxWidth = 120 });
TextLayout result = builder.Build(new TextLayoutOptions { MaxWidth = Math.Min(natural.Width, 300) });
```

After a build with `MaxWidth = w`, `Width` can be smaller than w. To fit a bubble around the text, use `layout.Width`, and `Alignment = TextAlignment.Start`.

## Fit the size of the font

```csharp
static TextLayout Fit(string text, Font font, Color color, double width, double minimum)
{
    var layout = TextLayout.Create(text, new TextStyle(font, color));
    if (layout.Width <= width)
    {
        return layout;
    }
    double size = Math.Max(minimum, font.Size * width / layout.Width);
    return TextLayout.Create(text, new TextStyle(font.WithSize(size), color),
        new TextLayoutOptions { MaxWidth = width, Wrapping = TextWrapping.NoWrap, Ellipsis = "…" });
}
```

## Of a font

`font.Metrics` has `Ascent`, `Descent`, `LineGap`, `LineHeight`, `CapHeight`, `XHeight`, `UnderlinePosition` and `UnderlineThickness`, for its size. `Ascent` and `Descent` are both positive.

The ink can reach over the box of the layout, for example with an italic f. For a tight box use `GlyphRun.Bounds` of each run, or `Bounds` of a recorder that has only the text.
