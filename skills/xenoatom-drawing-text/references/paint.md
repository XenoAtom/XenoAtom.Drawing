# Colors, gradients, outlines

Another color for the whole text, without a new layout. Emoji keep their own:

```csharp
layout.Draw(recorder, new PointF64(20, 40), Colors.Gray);
```

A gradient or an image, in the coordinates **of the layout**:

```csharp
var sunset = new LinearGradient(new(0, 0), new(layout.Width, 0), Colors.DeepPink, Colors.Orange);
layout.Draw(recorder.CreateTextTarget(sunset), new PointF64(20, 40));
```

`CreateTextTarget` replaces the colors of all styles.

## Outline

```csharp
var letters = new PathBuilder();
layout.AddOutline(letters);
GeometryPath outline = letters.Build(); // keep it with the layout
var place = Matrix3x2F64.CreateTranslation(20, 40);
recorder.Stroke(outline, new Stroke(6) { Join = LineJoin.Round }, Colors.Black, place); // below, twice as wide as it shows
layout.Draw(recorder, place, Colors.White);                                             // over it
```

- Join `Round` avoids spikes at sharp corners.
- Glyphs that are only bitmaps, such as some emoji, have no outline.
- Draw text with `Draw`, not by filling its outline: only then it is sharp at small sizes and cached.

## Clip by text

```csharp
var outline = new PathBuilder();
layout.AddOutline(outline);
using (recorder.Clip(outline.Build(), Matrix3x2F64.CreateTranslation(20, 40)))
{
    recorder.DrawImage(photo, card);
}
```

To fill letters with an image, a target with an `ImagePattern` is faster.

## Shadow and glow

A layer with a `DropShadowFilter` around `Draw`: see the skill `xenoatom-drawing-effects`. For a hard shadow draw twice:

```csharp
layout.Draw(recorder, new PointF64(21, 41), Colors.Black.WithAlpha(0.4));
layout.Draw(recorder, new PointF64(20, 40));
```

## Parts in another color

For a syntax highlighter use several styles in one layout. To change colors without a new layout, draw it again inside a `Clip` of the rectangles of `GetSelection(range)`:

```csharp
var place = Matrix3x2F64.CreateTranslation(20, 40);
foreach (RectF64 part in layout.GetSelection(new TextRange(0, 5)))
{
    using (recorder.Clip(part, place))
    {
        layout.Draw(recorder, place, Colors.White); // selected text
    }
}
```
