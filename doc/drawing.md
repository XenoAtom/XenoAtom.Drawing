# Drawing: pictures and their recorder

A `PictureRecorder` in `XenoAtom.Drawing` takes shapes, and gives a `Picture`: a drawing without a size in pixels, that never changes and that any thread can use. Only the pixels of a [`WritableBitmap`](images.md#pictures-with-a-writablebitmap) or of a [texture of the application](vulkan.md#textures-of-the-application) in it can change. A renderer draws it: see [Drawing with the GPU](vulkan.md).

```csharp
var recorder = new PictureRecorder();
recorder.FillRect(new RectF64(0, 0, 800, 600), Colors.White);
recorder.FillRoundedRect(new RoundedRectF64(new RectF64(20, 20, 220, 120), 8), Colors.SteelBlue);
recorder.Fill(path, Colors.Teal, Matrix3x2F64.CreateRotation(0.1));
recorder.Stroke(path, new Stroke(2) { Join = LineJoin.Round }, Colors.Black);

Picture picture = recorder.Finish();
```

What comes later is drawn over what came before. To clear the target before that, set `RenderOptions.Background`: `PictureRecorder.Clear` only removes what was recorded. +x goes to the right and +y down. The four numbers of a `RectF64` are its edges: left, top, right and bottom. `RectF64.FromSize` takes a corner, a width and a height instead.

## Each call says everything

There is no current color, no current matrix, and nothing to save and to restore. A call has the shape, its paint, and a matrix if the shape is not already where it belongs.

| Shape | Inside | Outline |
| :--- | :--- | :--- |
| Rectangle | `FillRect` | `StrokeRect` |
| Rounded rectangle | `FillRoundedRect` | `StrokeRoundedRect` |
| Ellipse in a rectangle | `FillEllipse` | `StrokeEllipse` |
| Line | | `StrokeLine` |
| Any path | `Fill` | `Stroke` |
| Glyphs of a text | `DrawGlyphs` | |
| Image in a rectangle | `DrawImage` | |

- A `Paint` is what fills a shape: a color, a [gradient](paints.md), or an [`ImagePattern`](images.md#patterns-and-images-in-other-shapes). All of them become a paint by themselves.
- A matrix applies to the shape, to its outline **and** to its paint: a stroke of 2 with a scale of 3 is 6 pixels wide, and a gradient or an image stays where it is on the shape.
- `Fill` takes a `FillRule` for a path that crosses itself. Without one, it is `NonZero`.
- A path that is a rectangle, a rounded rectangle, an ellipse or a line is recorded as such, so it does not matter how you made it.

## Text

`XenoAtom.Drawing.Text` makes a `TextLayout` from a string, and [its page](text.md) shows how. It draws itself to a recorder:

```csharp
layout.Draw(recorder, new PointF64(20, 40));
```

`DrawGlyphs` draws one [`GlyphRun`](glyphs.md) of it, or of your own: the glyphs of a font at their places. It takes any paint, for example for a [text with a gradient](text.md#text-with-a-gradient).

- A gradient or an image goes over the whole run, not over each glyph.
- The glyphs are drawn one after the other. Where two of them overlap, a transparent paint is there twice.
- A renderer can round the places of small glyphs to parts of a pixel. [The one for Vulkan](vulkan.md#what-stays-on-the-gpu) does.
- Glyphs with colors of their own, such as emoji, are drawn with them: bitmaps, layers, and graphs with gradients and blend modes. A mode in a glyph never changes what is below the glyph. If a bitmap is damaged, the glyph is its outline in the paint of the text, if it has one.

## Clips

What is recorded between `Clip` and the end of its scope is only visible inside of a rectangle, a rounded rectangle or any path:

```csharp
using (recorder.Clip(new RectF64(0, 40, 300, 600)))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(0, 40 - scroll));
}
```

`ClipOut` is the opposite: it hides what is inside. So a [shadow](effects.md) does not lie below a card that is transparent:

```csharp
using (recorder.ClipOut(card))
{
    recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.2), Blur = 12 });
}
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.8));
```

- Clips can be in each other, and then all of them count. A clip can have a matrix too, and a path has a `FillRule`.
- The edges of a clip are as smooth as the ones of a shape. A shape in a clip of the same shape stays as it is: the pixels at its edge are not cut twice.
- What `Clip` shows of a shape and what `ClipOut` shows of it are together the whole shape.
- A clip by a text is a clip by the outlines of its glyphs: `recorder.Clip(new PathBuilder().AddGlyphs(run).Build())`. Keep the path if the text stays, as every path.

A [layer](layers.md) is a scope too: it draws what is in it as one picture, for example with an opacity.

## Pictures in pictures

`Draw` puts a picture into another one, with a matrix. So a part that stays the same and moves as one, such as the content of a list, needs to be recorded only once.

What a renderer keeps on the GPU are the paths, not the pictures. It finds them again if the `GeometryPath` objects are the same and have moved by whole pixels, whether the frame is recorded again or not. A picture that stays keeps its paths, so this comes by itself.

Pictures can be 64 deep in each other (`Picture.MaxDepth`). A deeper one is not drawn. On a thread with a small stack, fewer of them fit, and what is too deep for it is not drawn either.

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

## Memory

Keep the recorder. After `Finish` it is empty and can record the next picture in the same memory, so that only the picture itself is allocated. If nobody needs a picture, because the frame changes each time, give the recorder itself to the renderer, and then call `Clear`. That allocates nothing.

One thread at a time can use a recorder. Several threads record with one each, and one of them draws the pictures into the picture of the frame.

## What draws nothing

Nothing throws because of what is drawn, so that a wrong number in a file or in a layout does not end a program:

- A shape with a number that is infinite or `NaN` in its points, its paint, its matrix or the width of its stroke is not drawn. The other numbers of a stroke do not hide it: a line with such a dash is solid, and a corner whose `MiterLimit` is `NaN` is a bevel.
- An empty rectangle, a stroke without a width and a paint without alpha are not drawn. A line without a length has its caps, if they are round or square.
- Nothing is visible through a `Clip` that is empty or not finite. Such a `ClipOut` hides nothing.
- An [image](images.md#what-draws-nothing) has some more rules for its rectangles.
- A `FillRule` that does not exist counts as `NonZero`.
- A path or a stroke with more than 4 million edges in the view is not drawn. Its curves count as the short lines that they become, and a line counts again for each square of 16 × 16 pixels that it enters. A stroke with very short dashes along a very long path can get there.

A missing argument, such as a path that is `null`, throws an `ArgumentNullException`.
