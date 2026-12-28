---
title: Drawing a web page
---
# Drawing a web page

Once your HTML view has placed the boxes and lines, record the parts that move together as [pictures](drawing.md).

```csharp
static void DrawPage(PictureRecorder frame, Picture article, Picture toolbar, double scroll)
{
    frame.Clear();
    frame.FillRect(new RectF64(0, 0, 800, 600), Colors.White);
    using (frame.Clip(new RectF64(0, 48, 800, 600)))
    {
        frame.Draw(article, Matrix3x2F64.CreateTranslation(0, 48 - scroll));
    }
    frame.Draw(toolbar);
}
```

Here the article starts at the top left of its own picture. To scroll it, move that picture. The clip and the toolbar stay where they are.

![A page of cabins with a photo, a search bar, cards with shadows and a fixed toolbar](../img/gallery/web-page.png)

Your engine resolves styles, lays out the page and decides what to paint first. [CSS, SVG and canvas](web-reference.md) lists the calls for each part.

## What to keep

Start with one picture for the article and one for the toolbar. Give the button under the mouse its own picture if you want to change its color without recording the whole bar again.

| When this changes | What to keep |
| :--- | :--- |
| Scroll position or zoom | The pictures. Change the matrices that place them |
| Opacity or blur | The contents. Change the layer around them |
| Text or available width | The pictures outside the affected paragraphs. Place them again if a paragraph grew |
| Rows of a long table | One picture per group of rows. Replace the groups that changed |
| A photo finishes loading | The picture with its `ImageSlot`, if the box keeps its size |

Keep the coordinates in CSS pixels. Apply the zoom and the scale of the screen once when you [render](rendering.md).

```csharp
double zoom = 1.25;
var options = new RenderOptions
{
    Transform = Matrix3x2F64.CreateScale(zoom * scaleOfTheScreen),
    BlendSpace = BlendSpace.EncodedSrgb,
    Background = Colors.White,
};
```

For [steady text](text.md#text-that-scrolls), round the scroll offset to whole screen pixels. Use the same offset for hit tests.

A `PictureImage` keeps a drawing at a fixed resolution. Try it for a row of photos that stays at one scale. Text can go soft when you zoom. Keep effects that need the page behind them outside the image.

## Stacking contexts

Walk each stacking context in painting order. Draw a child context where it belongs in that order. A `Picture` lets you reuse those calls. A [layer](layers.md) controls how the group blends with the page.

```csharp
using (recorder.Layer(0.6))
{
    recorder.FillRoundedRect(new RoundedRectF64(card, 8), Colors.Teal);
    layout.Draw(recorder, card.TopLeft, Colors.White);
}
```

Here the letters cover the card before both fade together. Setting the opacity on each paint would let the card show through the letters.

- For `isolation: isolate`, draw the group in `Layer(1)`. For `mix-blend-mode`, set `LayerOptions.BlendMode` on the group.
- For `background-blend-mode`, group the backgrounds together. Draw the color first, then the images from last to first.
- For `overflow: hidden` with round corners, put an `IsCutOnce` layer inside the clip. This cuts the finished group once where several shapes meet the same edge.

### Filter, clip, mask and opacity

Nest the scopes so that the innermost effect happens first. Here a blur stops at a sharp edge. The mask then takes away part of the result, and the rest fades together.

```csharp
using (recorder.Layer(0.8))
{
    using (recorder.Clip(new RoundedRectF64(card, 12)))
    using (recorder.Layer(new LayerOptions { Blur = 8 })) // blur(4px)
    {
        recorder.Draw(picture);
    }
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
    {
        recorder.Draw(mask);
    }
}
```

For glass over the article, draw the article first. Give the bar a `BackdropFilter` and a `BackdropArea`. To let the glass see the article through a group around the bar, set `IsOpenToBackdrops` on that group. An opacity below one or a filter on the group stops the view there.

## Colors as in a browser

`BlendSpace.EncodedSrgb` mixes transparent colors as on a usual web page. Draw the page background into the picture, as in the first example. Blend modes cannot see `RenderOptions.Background`.

Choose the color space of each gradient and filter separately.

- **Gradients** with legacy sRGB stops use `ColorSpace.EncodedSrgb`. For modern colors the default is `Oklab`. An explicit space such as `in oklch` takes precedence.
- **Filters** have a `BlendSpace` on each step. CSS functions use `EncodedSrgb`. SVG filter primitives default to `Linear`.

Image filters still mix pixels in linear light. Enlarged edges can differ from those in a browser that mixes encoded colors.

## Text and hit tests

For a control, use [TextLayout](text.md). For paragraphs that wrap around floats, [make the lines yourself](text-lines.md). Keep a mapping from the displayed text to the original offsets in the document, especially when you collapse spaces or change case.

Match `@font-face` rules with `FontStyleRange.FindBest` before you load a file. When a [web font](fonts.md) replaces a temporary font, measure the affected lines again. A word can now fall on the next line.

Hit-test the frontmost box first and check its enclosing clips. Invert the same transform that placed the box on screen, including scroll, zoom and screen scale.

```csharp
static bool HitLink(GeometryPath link, Matrix3x2F64 toScreen, PointF64 mouse)
    => toScreen.TryInvert(out var inverse) && link.Touches(inverse.Transform(mouse));
```

For text, give the point in the layout to `HitTest`. With your own lines, use `ShapedText.GetOffset` for the ends of the selection in each run. Fill the rectangles, then draw the letters. To change the color of half a ligature, clip the second color to the selection.

## Images that arrive later

Give the image an [`ImageSlot`](live-images.md#replace-an-image) of its size when you make the page. Then change only the content of the slot: first a thumbnail, later the photo. The page stays as it is.

- For lazy loading, call `VisibleImages.Update` with the viewport and a margin. If `IsComplete` is false, check your layout too.
- As [more bytes arrive](image-files.md#files-that-arrive-in-parts), show [the part that is there](live-images.md#show-an-image-while-it-loads). A CSS background that repeats waits for all pixels.
- For an animation, choose the next frame by its delay. Change the [slot](live-images.md) at that time.

## A canvas

Keep the current path, matrix, clips and saved states in your engine. Give each canvas a [surface](surfaces.md) for its pixels.

```csharp
var cpu = new BitmapRenderer();
var settings = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb };
using var canvas = cpu.CreateSurface(new Size32(300, 150), settings);
var batch = new PictureRecorder();
batch.FillRect(new RectF64(0, 0, 40, 40), Colors.Teal);
if (canvas.Render(batch).IsComplete)
{
    batch.Clear();
    recorder.DrawImage(canvas.View, card);
    recorder.ToBitmap(new(800, 600)).Save("page.png");
}
```

Send only new commands to `Render`. Finish each layer in the same batch and reopen active clips in the next one. The view shows later writes. Use `Snapshot()` when the canvas draws itself. Keep the snapshot alive until the last draw that reads it.

## What to draw again

Compare the whole page with a [`RedrawHistory`](redraw.md), which finds the pixels to draw again:

- A move changes both the old and the new place. A change below glass can change the glass too.
- Pass the history to `Render`, so that images from other threads stay as you compared them.
- Call `EndFrame` only for a frame you showed, and `Invalidate` when a resize discards the pixels.

[A window with a swapchain](redraw.md#a-window-with-a-swapchain) has the whole loop.

For a page from [another process](reading.md), limit its work with `Draw(picture, maxWork)`. Give an embedded page its own layer so its backdrops see only that page. Check `RenderResult.OmittedBy` for anything the renderer left out.
