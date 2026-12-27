# Drawing: from shapes to a picture

A `PictureRecorder` takes shapes, text and images. A renderer turns them into pixels. This program needs only the package `XenoAtom.Drawing`, and no GPU:

```csharp
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
recorder.FillRoundedRect(new RoundedRectF64(new RectF64(left: 20, top: 20, right: 220, bottom: 120), radius: 12), Colors.SteelBlue);
recorder.StrokeLine(new(40, 70), new(200, 70), new Stroke(4) { Cap = LineCap.Round }, Colors.White);
recorder.FillEllipse(new RectF64(150, 50, 190, 90), Colors.Gold);

recorder.ToBitmap(new(240, 140), new RenderOptions { Background = Colors.White }).Save("card.png");
```

![A blue card with round corners, a white line, and a golden circle on it](img/card.png)

- **What comes later is drawn over what came before.**
- **x goes to the right and y goes down**, from the top left corner of the target.
- **The four numbers of a `RectF64` are its edges**, not a width and a height: left, top, right, bottom. `RectF64.FromSize(left, top, width, height)` takes a size.
- **A unit has no fixed size.** By default, it is a pixel. `RenderOptions.Transform` draws the same picture larger, for example for a screen with a scale of 2.
- **The background belongs to the options.** Without one, the bitmap is transparent where nothing is drawn.

[From a picture to pixels](rendering.md) has the other options, and [Drawing with the GPU](vulkan.md) has a window.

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

![Ten small drawings, each one made with one of these methods: houses with FillRect, a planet with FillEllipse, an atom with StrokeEllipse](img/gallery/shapes.png)

Each call says everything: the shape, its paint, and a matrix if the shape is not already where it belongs. There is no current color and no current matrix, so there is nothing to save and to restore.

```csharp
recorder.Fill(heart, Colors.Crimson);
recorder.Fill(heart, Colors.Teal, Matrix3x2F64.CreateRotation(0.1) * Matrix3x2F64.CreateTranslation(100, 0)); // first turned, then moved
recorder.Stroke(heart, new Stroke(2) { Join = LineJoin.Round }, Colors.Black);
```

- **A [`Paint`](paints.md)** is a color, a gradient or an image. Each of them can be given directly.
- **A matrix changes everything of the call**: the shape, the width of its outline, and its paint. With a scale of 3, a stroke of 2 is 6 units wide. Angles are in radians.
- **`Fill` takes a [`FillRule`](paths.md#what-is-inside)** for a path that crosses itself.

**A path that is new in each frame** can stay in its `PathBuilder`. `Fill`, `Stroke`, `Clip` and `ClipOut` copy its points, so no `GeometryPath` has to be created, and the builder can be used again at once:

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

A path that stays the same belongs into a `GeometryPath`. A renderer with a GPU then prepares it only once.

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

A border of CSS can have another width at each side. It is what a rounded rectangle has more than a smaller one in it:

```csharp
// border: solid teal; border-width: 4px 4px 4px 18px; border-radius: 12px
var outside = new RoundedRectF64(new RectF64(0, 0, 200, 80), 12);
var inside = outside.Deflate(new InsetsF64(18, 4, 4, 4)); // left, top, right, bottom
using (recorder.ClipOut(inside))
{
    recorder.FillRoundedRect(outside, Colors.Teal);
}
```

If all sides have the same width, `StrokeRoundedRect` is faster.

![A photo in a rounded rectangle, a flower, a turned card, a leaf, a star, a stamp and the word SEA, and the shadow of a pane of glass](img/gallery/clips.png)

- Clips can be in each other, and then only what is inside of all of them can be seen. [Several shapes in one clip](#a-clip-by-several-shapes) show what is inside of any of them.
- The edges of a clip are smooth. A shape in a clip of the same shape stays as it is, and what `Clip` and `ClipOut` show of a shape is together the whole shape.
- To clip by a text, take the outlines of its glyphs: `recorder.Clip(new PathBuilder().AddGlyphs(run).Build())`. `TextLayout.AddOutline` adds those of a whole text.
- A clip that changes in each frame can stay in its [`PathBuilder`](#shapes), like any other path.

**`ClearRect` erases inside a rectangle and the current clip.** It uses the [blend mode](layers.md#blend-modes) `Clear`, so it cuts a hole in what the picture or layer has drawn. The background shows through. The erase adds nothing to `Bounds`. Unlike `Clear`, it does not forget the recording.

```csharp
recorder.FillRect(new RectF64(0, 0, 100, 100), Colors.Red);
recorder.ClearRect(new RectF64(10, 10, 90, 90)); // leaves a red frame
```

A [layer](layers.md) is a scope too. It draws what is in it as one picture, for example with an opacity.

### A clip by several shapes

A `clipPath` of SVG can have several children, each with a rule and a matrix of its own:

```xml
<clipPath id="c"><path d="…" clip-rule="evenodd"/><path d="…" transform="rotate(30)"/></clipPath>
```

`Clip` takes them as `ClipShape` values:

```csharp
using (recorder.Clip([new(ring) { FillRule = FillRule.EvenOdd }, new(leaf) { Transform = Matrix3x2F64.CreateRotation(Math.PI / 6) }]))
{
    recorder.DrawImage(photo, new RectF64(0, 0, 300, 200));
}
```

- Where edges meet in a pixel, the renderer uses 16 samples. Very narrow strips can fall between them. A tile with more than 255 edges keeps only the coverage of each pixel. The renderer then estimates the overlap by multiplying the two coverages.
- Do not put the same joined clip inside itself. Where only the coverage of a pixel is left, the edge can count twice. A half-covered pixel can then have a quarter of its color. The two renderers can differ there.
- Without any shape, nothing can be seen. A shape without an area covers nothing, and neither does one whose matrix is not finite or cannot be inverted.
- To hide what is in several shapes, put one `ClipOut` into the other.
- A renderer makes the tiles of such a clip in each frame. For shapes that stay the same and do not overlap, one `GeometryPath` with all contours is faster.

## Sharp edges

Where a shape covers only a part of a pixel, the pixel gets a part of its color. In SVG, `shape-rendering="crispEdges"` prevents this:

```xml
<path d="…" stroke="black" shape-rendering="crispEdges"/>
```

`SharpEdges` is a scope for it. Every pixel then has the whole color of a shape or nothing of it:

```csharp
using (recorder.SharpEdges())
{
    for (var y = 0.0; y <= 300; y += 17.3)
    {
        recorder.StrokeLine(new(0, y), new(400, y), new Stroke(1), Colors.LightGray); // one row of pixels each
    }
}
```

- The middle of a pixel decides. If it is on an edge, the pixel belongs to the shape at the left of the edge or above it. So shapes with a common edge cover each pixel once.
- The pen of a stroke is at least one pixel wide. A widened corner or cap stops at the pixel bounds of the recorded stroke. A filled shape without the middle of a pixel in it is not drawn.
- If the pen needs widening in only one direction, dashes and gaps can get longer in that direction. For exact lengths, cut the path into dashes before drawing it.
- A smooth clip around the scope can hide a shape that only reaches the clip after rounding. Put the clip inside the scope to round both.
- It counts for the shapes, strokes, images and clips that are recorded in the scope, also in its layers. The edges of a backdrop, of an inner shadow and of a shadow without a blur are sharp too, so they fit to a box with the same shape. Text, a blur and a finished `Picture` stay as they are, and so do the clips around the scope.
- In a plane, the renderer draws sharp shapes before it filters the page for perspective.
- Rectangles, images, and lines that are horizontal or vertical cost less than smooth ones. A renderer makes the tiles of all others in each frame.

The boxes of a user interface need no scope. Move their edges to whole pixels, and their corners and their text stay smooth, here for a renderer that scales by `scaleOfTheScreen`, such as 1.25:

```csharp
RectF64 pixels = (box * scaleOfTheScreen).Round();
recorder.FillRect(pixels / scaleOfTheScreen, Colors.Teal);
```

Boxes side by side stay side by side. A box that is narrower than a pixel can become empty.

## Pictures

`Finish` gives a `Picture`: a drawing that never changes, and that all threads can use. Draw it as often as you want, also into other pictures:

```csharp
Picture picture = recorder.Finish(); // the recorder is empty again

recorder.Draw(picture);
recorder.Draw(picture, Matrix3x2F64.CreateScale(0.5) * Matrix3x2F64.CreateTranslation(300, 0));
```

![A swarm of fish from one picture of a fish, a tree whose branches are smaller trees, and a kaleidoscope](img/gallery/pictures.png)

So a part that stays the same, such as the content of a list that scrolls, is recorded only once. Only the pixels of a [`WritableBitmap`](images.md#pictures-with-a-writablebitmap) or of a [texture](vulkan.md#textures-of-the-application) in a picture can still change, and what an [`ImageSlot`](images.md#images-that-are-replaced) shows.

[`picture.Read()`](reading.md) gives each draw and scope in order. A [mark](reading.md#marks) can identify the draws of a link or an element.

A picture that is drawn very often, or a large one that turns or grows, can be [kept as pixels](images.md#a-picture-as-an-image).

Pictures can be 64 deep in each other (`Picture.MaxDepth`). A deeper one is not drawn, and the [result of each frame](rendering.md#when-something-is-missing) with this picture says so.

A picture that comes from somebody else can be made to be slow. `Draw` takes [a limit for its work](rendering.md#pictures-of-strangers).

**A frame that changes each time needs no `Picture`.** All renderers also take the recorder itself. Keep it, and empty it with `Clear` for the next frame. It keeps its memory, so later frames allocate nothing. A [`RedrawHistory`](redraw.md) finds out what has to be drawn again:

```csharp
recorder.Clear();
DrawFrame(recorder);
```

`recorder.RecordedBytes` says how many bytes the recording uses. It counts open layers, copied paths and copied glyphs, but not spare room or the pictures, images and fonts the recorder refers to. The number can go down when a layer ends. After `Clear` or `Finish` it is zero.

One thread at a time can use a recorder. Several threads record with one each, and one of them draws the pictures into the picture of the frame.

## What draws nothing

A wrong number in a file or in a layout does not end a program. These draw nothing, and throw nothing:

- a shape with a number that is infinite or `NaN` in its points, its paint, its matrix or the width of its stroke,
- an empty rectangle, a stroke without a width, and a paint without alpha,
- everything in a `Clip` that is empty or not finite. Such a `ClipOut` hides nothing,
- a path or a stroke with more than 4 million edges in the view, such as very short dashes along a very long path. The [result of the frame](rendering.md#when-something-is-missing) says this one.

A line without a length has its caps, if they are round or square. The dashes and the miter limit of a [stroke](paths.md#strokes) never hide it. [Images](images.md#what-draws-nothing) and [gradients](paints.md#special-cases) have some rules of their own.

An argument that is `null` throws an `ArgumentNullException`.
