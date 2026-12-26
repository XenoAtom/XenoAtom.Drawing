# Drawing: from shapes to a picture

A `PictureRecorder` takes shapes, text and images. A renderer turns them into pixels. This program needs only the package `XenoAtom.Drawing`, and no GPU:

```csharp
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
recorder.FillRoundedRect(new RoundedRectF64(new RectF64(left: 20, top: 20, right: 220, bottom: 120), radius: 12), Colors.SteelBlue);
recorder.StrokeLine(new(40, 70), new(200, 70), new Stroke(4) { Cap = LineCap.Round }, Colors.White);
recorder.FillEllipse(new RectF64(150, 50, 190, 90), Colors.Gold);

recorder.ToBitmap(240, 140, new RenderOptions { Background = Colors.White }).Save("card.png");
```

![A blue card with round corners, a white line, and a golden circle on it](img/card.png)

- **What comes later is drawn over what came before.**
- **x goes to the right and y goes down**, from the top left corner of the target.
- **The four numbers of a `RectF64` are its edges**, not a width and a height: left, top, right, bottom. `RectF64.FromSize(left, top, width, height)` takes a size.
- **A unit has no fixed size.** By default, it is a pixel. `RenderOptions.Transform` draws the same picture larger, for example for a screen with a scale of 2.
- **The background belongs to the options.** Without one, the bitmap is transparent where nothing is drawn.

To draw with the GPU, into a window or a file, see [Drawing with the GPU](vulkan.md).

## Shapes

| Shape | Inside | Outline |
| :--- | :--- | :--- |
| Rectangle | `FillRect` | `StrokeRect` |
| Rounded rectangle | `FillRoundedRect` | `StrokeRoundedRect` |
| Ellipse in a rectangle | `FillEllipse` | `StrokeEllipse` |
| Line | | `StrokeLine` |
| Any [path](paths.md) | `Fill` | `Stroke` |
| [Image](images.md#drawing) in a rectangle | `DrawImage` | |
| [Text](text.md) | `layout.Draw(recorder, place)` | |
| [Shadow](effects.md#shadows-of-rectangles) of a rectangle | `DrawShadow` | |

Each call says everything: the shape, its paint, and a matrix if the shape is not already where it belongs. There is no current color and no current matrix, so there is nothing to save and to restore.

```csharp
recorder.Fill(heart, Colors.Crimson);
recorder.Fill(heart, Colors.Teal, Matrix3x2F64.CreateRotation(0.1) * Matrix3x2F64.CreateTranslation(100, 0)); // first turned, then moved
recorder.Stroke(heart, new Stroke(2) { Join = LineJoin.Round }, Colors.Black);
```

- **A [`Paint`](paints.md)** is a color, a gradient or an image. Each of them can be given directly.
- **A matrix changes everything of the call**: the shape, the width of its outline, and its paint. With a scale of 3, a stroke of 2 is 6 units wide. Angles are in radians.
- **`Fill` takes a [`FillRule`](paths.md#what-is-inside)** for a path that crosses itself.

## Clips

Between `Clip` and the end of its `using`, only what is inside of a rectangle, a rounded rectangle or a path can be seen:

```csharp
using (recorder.Clip(new RectF64(0, 40, 300, 600)))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(0, 40 - scroll));
}
```

`ClipOut` hides what is inside. For example, a shadow must not be seen through a transparent card:

```csharp
using (recorder.ClipOut(card))
{
    recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.2), Blur = 12 });
}
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.8));
```

- Clips can be in each other, and then all of them count.
- The edges of a clip are smooth. A shape in a clip of the same shape stays as it is, and what `Clip` and `ClipOut` show of a shape is together the whole shape.
- To clip by a text, take the outlines of its glyphs: `recorder.Clip(new PathBuilder().AddGlyphs(run).Build())`.

A [layer](layers.md) is a scope too. It draws what is in it as one picture, for example with an opacity.

## Pictures

`Finish` gives a `Picture`: a drawing that never changes, and that all threads can use. Draw it as often as you want, also into other pictures:

```csharp
Picture picture = recorder.Finish(); // the recorder is empty again

recorder.Draw(picture);
recorder.Draw(picture, Matrix3x2F64.CreateScale(0.5) * Matrix3x2F64.CreateTranslation(300, 0));
```

So a part that stays the same, such as the content of a list that scrolls, is recorded only once. Only the pixels of a [`WritableBitmap`](images.md#pictures-with-a-writablebitmap) or of a [texture](vulkan.md#textures-of-the-application) in a picture can still change.

Pictures can be 64 deep in each other (`Picture.MaxDepth`). A deeper one is not drawn.

**A frame that changes each time needs no `Picture`.** All renderers also take the recorder itself. Keep it, and empty it with `Clear` for the next frame. This allocates nothing:

```csharp
recorder.Clear();
DrawFrame(recorder);
```

One thread at a time can use a recorder. Several threads record with one each, and one of them draws the pictures into the picture of the frame.

## What has changed

A `RedrawHistory` compares each frame with the one before, and says which pixels can differ. So a program finds out that a frame changes nothing, and need not draw it, or [draws only these pixels](vulkan.md#drawing-only-what-has-changed). Each window needs a history of its own.

```csharp
using XenoAtom.Drawing;

var history = new RedrawHistory();
var options = new RenderOptions { Background = Colors.White };
var size = new Size32(640, 480);

void DrawFrame(PictureRecorder recorder)
{
    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        return; // The window already shows this
    }
    // Render and present the recorder here
    history.EndFrame();
}
```

`HasChanges` says whether the frame differs from the last one. Call it before you draw, not between drawing and `EndFrame`. `GetArea` says where the frame differs, as a `PixelArea`: a few rectangles that do not overlap, or `PixelArea.Everything`. The images of a window are shown in turns, so its second argument says how many frames ago an image was shown. The area then has the changes of all frames since.

- **`Update` gets everything that the frame shows,** as one picture or one recorder. Draw several pictures into one first. If each of them had its own call, the second one would be compared with the first, and pixels would be missing.
- **What stays the same must be the same object:** a `GeometryPath`, a `GlyphRun`, a gradient or an image. For another object with the same content, its pixels count as changed. Rectangles, ellipses, lines, colors and strokes are compared by their values, so a frame can be recorded again.
- **Two pictures or two layers at the same place are compared with each other,** so a new picture for a control only changes the pixels that differ. If one was moved, both places count as a whole.
- Of a `WritableBitmap`, only the pixels that were written count. A texture of the application always counts as changed.
- A change in a [layer with a blur](effects.md) counts as far as the blur can bring it, and one below or beside a `Backdrop` also changes this one. If a blurred layer gets another size, all of it counts.
- Other `RenderOptions` change everything, except `Area`, and so does a [blend mode](layers.md#blend-modes) that reaches out of its layer, as far as its clip. If a frame has more than 1,024 changes in one picture, all of this picture counts.
- For changes that a program knows better, `Add` takes an area. `Invalidate` draws everything again, as a window needs it that [has lost its pixels](vulkan.md#drawing-only-what-has-changed).
- Call `EndFrame` only for a frame that was shown. The changes of a dropped one come again with the next.

The comparison allocates nothing in later frames, and the recorder can be cleared directly after `Update`.

## What draws nothing

A wrong number in a file or in a layout does not end a program. These draw nothing, and throw nothing:

- a shape with a number that is infinite or `NaN` in its points, its paint, its matrix or the width of its stroke,
- an empty rectangle, a stroke without a width, and a paint without alpha,
- everything in a `Clip` that is empty or not finite. Such a `ClipOut` hides nothing,
- a path or a stroke with more than 4 million edges in the view, such as very short dashes along a very long path.

A line without a length has its caps, if they are round or square. The dashes and the miter limit of a [stroke](paths.md#strokes) never hide it. [Images](images.md#what-draws-nothing) and [gradients](paints.md#special-cases) have some rules of their own.

An argument that is `null` throws an `ArgumentNullException`.
