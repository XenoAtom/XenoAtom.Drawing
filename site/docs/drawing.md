---
title: Shapes and pictures
---
# Shapes and pictures

A `PictureRecorder` takes shapes, images and text. You can draw it at once, or finish it as a `Picture` that you use again.

```csharp
recorder.FillRoundedRect(
    new RoundedRectF64(new RectF64(20, 20, 220, 120), 12),
    Colors.SteelBlue);
recorder.StrokeEllipse(new RectF64(60, 40, 120, 100), new Stroke(3), Colors.White);
```

## Shapes

| Shape | Inside | Outline |
| :--- | :--- | :--- |
| Rectangle | `FillRect` | `StrokeRect` |
| Rounded rectangle | `FillRoundedRect` | `StrokeRoundedRect` |
| Ellipse in a rectangle | `FillEllipse` | `StrokeEllipse` |
| Line | | `StrokeLine` |
| Any [path](paths.md) | `Fill` | `Stroke` |
| [Image](images.md) | `DrawImage` | |
| [Text](text.md) | `layout.Draw(recorder, place)` | |
| [Shadow](effects.md) of a rectangle | `DrawShadow` | |

![Ten small drawings, each one made with one of these methods: houses, a calculator, a penguin, a planet, a plant, and outlines below](../img/gallery/shapes.png)

Each call says everything: the shape, its [paint](paints.md), and a matrix if you want to move it.

```csharp
recorder.Fill(heart, Colors.Crimson);
// Turn, then move
recorder.Fill(
    heart,
    Colors.Teal,
    Matrix3x2F64.CreateRotation(0.1) * Matrix3x2F64.CreateTranslation(100, 0));
recorder.Stroke(heart, new Stroke(2) { Join = LineJoin.Round }, Colors.Black);
```

The matrix changes the whole call. With a scale of 3, a stroke of 2 becomes 6 units wide, and a gradient grows with its shape.

## Pictures

`Finish` gives you a `Picture`. It never changes, and all threads can draw it. Draw it as often as you like, including inside other pictures:

```csharp
Picture picture = recorder.Finish(); // the recorder is empty again

recorder.Draw(picture);
recorder.Draw(picture, Matrix3x2F64.CreateScale(0.5) * Matrix3x2F64.CreateTranslation(300, 0));
```

![A shoal of fish from one picture of a fish, a tree whose branches are smaller trees, and a kaleidoscope](../img/gallery/pictures.png)

Use a picture for each part that stays the same, such as the content of a list that scrolls. You record it once, and the GPU keeps its work.

A frame that is new each time needs no `Picture`. Keep one recorder, and give it to the renderer:

```csharp
recorder.Clear();
DrawFrame(recorder);
```

The recorder keeps its memory for the next frame. Only one thread at a time can use a recorder. To record on several threads, use one recorder for each, and draw their pictures into the frame.

A part that changes often, such as a button under the pointer, can have its own recorder. Draw that recorder into the frame:

```csharp
var button = new PictureRecorder(); // keep it for all frames

button.Clear();
button.FillRoundedRect(
    new RoundedRectF64(new RectF64(0, 0, 80, 24), 4),
    isHovered ? Colors.SkyBlue : Colors.SteelBlue);

recorder.Draw(button, Matrix3x2F64.CreateTranslation(20, 40));
```

This copies the content, so you can change `button` again at once. After the first few frames, it allocates nothing. For a part that stays the same, use a `Picture`: drawing it copies nothing.

If you do not know whether a part has changed, record it again and compare. This is far faster than recording:

```csharp
var (now, before) = (new PictureRecorder(), new PictureRecorder()); // keep both for all frames

now.Clear();
DrawFrame(now);
if (!now.HasSameContent(before))
{
    // Something has changed. The next recording is compared with this one.
    (now, before) = (before, now);
}
```

## Clips

Inside a `Clip`, you only see what is in its shape. The clip ends with its `using`:

```csharp
using (recorder.Clip(new RectF64(0, 40, 300, 600)))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(0, 40 - scroll));
}
```

The shape can be a rectangle, a rounded rectangle or a path. Nested clips show only the area inside all of them.

![Photos in a rounded rectangle, a flower, a turned card, a lens, a star, a stamp and the word SEA, and a pane of glass](../img/gallery/clips.png)

**`ClipOut` hides what is inside.** Here, it keeps the shadow from showing through a transparent card:

```csharp
using (recorder.ClipOut(card))
{
    recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.2), Blur = 12 });
}
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.8));
```

**Several shapes in one clip** show what is in any of them. Each can have its own rule and matrix, as the children of a `clipPath` in SVG:

```csharp
using (recorder.Clip([
    new(ring) { FillRule = FillRule.EvenOdd },
    new(leaf) { Transform = Matrix3x2F64.CreateRotation(Math.PI / 6) },
]))
{
    recorder.DrawImage(photo, new RectF64(0, 0, 300, 200));
}
```

To clip by text, add its letter outlines to a `PathBuilder` with `TextLayout.AddOutline`.

## Erase a part

`ClearRect` cuts a hole into what the picture has drawn so far. The background shows through:

```csharp
recorder.FillRect(new RectF64(0, 0, 100, 100), Colors.Red);
recorder.ClearRect(new RectF64(10, 10, 90, 90)); // leaves a red frame
```

## Sharp edges

Edges are smooth by default. In a `SharpEdges` scope, each pixel belongs to a shape or it does not, as with `shape-rendering="crispEdges"` in SVG:

```csharp
using (recorder.SharpEdges())
{
    for (var y = 0.0; y <= 300; y += 17.3)
    {
        // One row of pixels each
        recorder.StrokeLine(new(0, y), new(400, y), new Stroke(1), Colors.LightGray);
    }
}
```

The scope works for shapes, strokes, images and clips. Text stays smooth.

**For UI boxes, round their edges instead.** Corners and text stay smooth, and adjacent boxes still touch:

```csharp
RectF64 pixels = (box * scaleOfTheScreen).Round();
recorder.FillRect(pixels / scaleOfTheScreen, Colors.Teal);
```

## Paths that change

A path that is new in each frame can stay in its `PathBuilder`. The recorder copies its points, so you can use the builder again at once:

```csharp
var wave = new PathBuilder(); // keep it
var phase = 0.0;

// For each frame
phase += 0.1;
wave.Clear();
wave.MoveTo(new(0, 100));
for (var x = 0; x <= 300; x += 5)
{
    wave.LineTo(new(x, 50 + 20 * Math.Sin(x * 0.05 + phase)));
}
wave.LineTo(new(300, 100));
recorder.Fill(wave, Colors.SteelBlue);
```

Use a `GeometryPath` for a path that stays the same. The GPU can then keep its work, also when the path moves by whole pixels.

## Wrong numbers

Bad numbers in a file or layout do not crash your program. A shape with `NaN` or infinite coordinates draws nothing. An empty rectangle has no fill, but its outline can still be a line. A `null` argument throws an exception.

If the renderer skips part of a huge scene, such as a path with millions of edges, the [render result](rendering.md) tells you.
