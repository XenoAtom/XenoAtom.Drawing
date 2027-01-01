---
name: xenoatom-drawing-effects
description: Adds effects to 2D drawings in .NET with XenoAtom.Drawing (Layer, LayerOptions, Shadow, Backdrop, LayerFilter, Plane). Use for group opacity, blend modes, masks, fade-out edges, drop shadows, glows, blur, frosted glass, grayscale or tinting, SVG or CSS filters, noise textures, and cards tilted in 3D perspective. Plain shapes and gradients are in xenoatom-drawing.
---
# Effects with XenoAtom.Drawing

Most effects are a **layer**: what you draw inside becomes one group, and its options say how the finished group is drawn.

```csharp
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
var card = new RoundedRectF64(new RectF64(40, 40, 260, 160), 12);

// The shadow alone, then the card over it
recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new SizeF64(0, 4), Blur = 16 });
recorder.FillRoundedRect(card, Colors.White);

// Two shapes that fade as one
using (recorder.Layer(0.5))
{
    recorder.FillEllipse(new RectF64(70, 60, 150, 140), Colors.Crimson);
    recorder.FillEllipse(new RectF64(120, 60, 200, 140), Colors.RoyalBlue);
}
recorder.ToBitmap(new(300, 200), new RenderOptions { Background = Color.Parse("#e8ecf2") }).Save("effects.png");
```

## Which call

| For | Use | Cost |
| :--- | :--- | :--- |
| Shadow of a box | `DrawShadow` | Very small, also with a large blur |
| Shadow or glow of any content | `Layer` with a `DropShadowFilter` | A layer and a blur |
| One shape more transparent | Alpha of its color, `Paint.MultiplyOpacity` | None |
| A group more transparent | `Layer(opacity)` | A layer |
| Blurred content | `LayerOptions.Blur` | A layer and a blur |
| Blur of what lies **behind** | `DrawBackdrop` | A copy and a blur |
| Gray, brighter, one color | `LayerOptions.ColorMatrix`, `TintColor` | A layer |
| Soft edges, text as a window | A `DestinationIn` layer as a mask | Two layers |
| Several steps | `LayerOptions.Filter` | Each blur counts |
| Perspective | `Plane` | An image per plane |

## What goes wrong most often

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- **`Blur` is twice the standard deviation.** `filter: blur(8px)` of CSS, `stdDeviation="8"` of SVG and a sigma of 8 in Skia are `Blur = 16` here. `box-shadow` of CSS has the same numbers as `Shadow`.
- `Shadow.Color` is transparent by default. Without a color nothing shows.
- `DrawShadow` draws only the shadow, also **under** the shape. Draw the shape after it. For a transparent shape put a `ClipOut` of the shape around the shadow.
- Blend modes and backdrops see only what was drawn **before in the same layer**, never `RenderOptions.Background`. Draw the paper as a rectangle if the effect needs it.
- `Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn` and `DestinationAtop` also clear pixels **beside** your shape. Put a `Clip` or a `Layer(1)` around them.
- `recorder.Draw(picture)` is not a group. Put a layer around it.
- A layer has no size. Put a `Clip` around a large one, and around every blur.
- Colors mix as linear light. For the look of a browser or Photoshop use `BlendSpace.EncodedSrgb`, in the `RenderOptions` or in the layer.
- Filters never change. Keep them in fields, and animate with `FilterChange`.

## You want to

| To | Read |
| :--- | :--- |
| Fade a group, move a layer, avoid seams and dirty corners | [references/layers.md](references/layers.md) |
| Multiply, screen, erase, add light | [references/blend-modes.md](references/blend-modes.md) |
| Fade edges, cut by a picture or by text | [references/masks.md](references/masks.md) |
| Shadows: soft, inner, of any shape; glow | [references/shadows.md](references/shadows.md) |
| Blur content, choose quality | [references/blur.md](references/blur.md) |
| Frosted glass | [references/glass.md](references/glass.md) |
| Grayscale, tint, color matrices, curves | [references/colors.md](references/colors.md) |
| Chain filters, build a graph as in SVG | [references/filters.md](references/filters.md) |
| Find the step for an `fe…` element or a CSS function | [references/filter-steps.md](references/filter-steps.md) |
| Paper, clouds, waves, outlines | [references/recipes.md](references/recipes.md) |
| Animate blur, color or light | [references/animate.md](references/animate.md) |
| Tilt and flip cards, perspective | [references/planes.md](references/planes.md) |
| See a complete program with a dialog on glass | [references/example-dialog.md](references/example-dialog.md) |

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/effects.md`, `layers.md` and `planes.md` beside it.
