---
title: "Drawing 8: paints, clips, layers and effects"
status: done
created: 2026-12-25
summary: Gradients, clips by any path without seams, layers with opacity and all CSS blend modes, masks, shadows, blur and color filters, scheduled over the whole frame.
---

# Drawing 8: paints, clips, layers and effects

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs plan 4, and works beside plans 6 and 7: merge often.

## Gradients

Linear, radial (two circles, as SVG and Canvas have them), sweep. Any number of stops, spread modes pad, repeat and reflect (`GradientSpread` of the primitives, which paintings of glyphs use too), a transform of their own. Interpolation in linear light, encoded sRGB or Oklab: the paint says which one, and **the default is Oklab or encoded sRGB, not linear light**, because a gradient in linear light looks uneven. Decide with pictures, and write the reason into the docs. Dithering against bands on 8-bit targets.

Colors are multiplied by their alpha before they are interpolated, in the chosen space, so a transparent stop leaves no edge. Two stops at the same place are a hard change, in the order given. Two stops are computed in the shader, more stops come from rows in one texture that is shared by all gradients. A row has a fixed number of texels: when stops are too close for it, or make a hard change, the shader reads the stops themselves. A gradient without a length has a defined result.

## Clips

- A rectangle and a rounded rectangle cost no extra surface (plan 4 has them).
- **Any path:** compare the tiles of the clip and of the shape on the CPU. Outside is dropped, inside needs no clip. Only where both have edges in a tile does the shader look at both.
- **The trap:** multiplying the coverage of a shape with that of its clip is wrong where they share an edge. Measured on a circle that is clipped by itself: 33 of 255 wrong on average. So: drop the clip when it has the same outline or contains the shape, and use masks of samples with a bitwise AND where two outlines really meet. "The same outline" means the same path, fill rule and matrix. Shape and clips are sampled at the same places of the pixel, also glyphs, formula shapes and what comes from the atlas.
- **How good:** the AND removes the error between the outlines, not the one of the samples. With 8 and 16 samples the worst pixel was wrong by 32 and 29 of 255. The budget for clipped edges is a number of its own, and a moving edge that goes from area to samples must not jump visibly.
- Nested clips, clips that exclude a shape, clips by text.

## Shapes that touch

Two different shapes that share an edge leave a seam between them, a line of the background: half covered twice shows a quarter of it. Clips do not help, and neither does a better coverage. For drawings of documents and maps, a group can be drawn without these seams: `recorder.Layer` with `LayerOptions.IsSeamless`. Each pixel has 16 samples there, and a shape writes only the ones it covers. The default stays without. The test moves a shared edge over a background with a strong contrast.

## Layers

`recorder.Layer(options)` with opacity, blend mode, mask and filters. Removed when it changes nothing: one shape with an opacity multiplies its paint. Layers come from a pool of textures, and one texture holds several small layers. The schedule draws layers before the target that uses them, so the target is not left and entered again. The exception is a layer that reads what is below it: it needs the draws before it, and nothing that comes after. Gradients get their pattern against bands only in the last target: in a layer that is blurred or scaled, they would get it twice.

## Blend modes

The type is `BlendMode` of the primitives: the paintings of glyphs have the same modes. They work on the numbers that the frame mixes: linear light, or the numbers of sRGB with `BlendSpace.EncodedSrgb`. The paintings of glyphs blend as the frame does, all of them: the specification of COLR names Compositing and Blending Level 1 and no space for it. Only their gradients always change in linear light, which CPAL asks for. `ReferenceGlyphPainter` in the test helpers has the Porter-Duff modes, `Plus`, `Multiply` and `SoftLight`, and gets the others here.

Coverage and blending are two things: with a coverage $c$, a source $S$ and the pixels below $D$, the result is $(1-c)\,D + c\,B(S,D)$. For source-over this is the same as a paint with less alpha, for others it is not: `Clear` with half coverage leaves half of the pixels below. The docs say for each mode whether it also acts outside of the shape. Porter-Duff modes use the hardware where factors for this exist (with two sources if needed). The 16 modes of CSS need the pixels below: copy only the area of the layer first. Not every target can be copied, a swapchain image may not. The schedule knows this before it records, and draws such a frame into a working target. `VK_KHR_dynamic_rendering_local_read` is a later improvement, if the measurement asks for it. In linear light, the CSS modes look different from a browser: the docs show it, and encoded blending gives the look of the web.

## Effects

- **Shadows** of rectangles and rounded rectangles by a formula, without a layer, outside and inside. This is most of the shadows of an interface.
- **Blur** of a layer, with a quality that does not flicker when the radius is animated: a chain of smaller sizes. Blur of what is below (backdrop): it takes a copy of what was drawn before it, never of what comes later, although opaque parts are drawn first.
- Drop shadow of any shape, color matrix, opacity masks by alpha and by luminance.

## The design of the layers

Approved, with the changes that were asked for. Each step is merged on its own.

### For the user

```csharp
using (recorder.Layer(0.5f)) { ... }
using (recorder.Layer(new LayerOptions { Opacity = 0.5f, BlendMode = BlendMode.Multiply })) { ... }
```

- **A layer is a scope like a clip.** What is recorded in it is one picture, which is then drawn as a whole. `LayerOptions` is a small struct, whose default value changes nothing: an opacity of 1 and `SourceOver`. `IsSeamless` is for [shapes that touch](#shapes-that-touch). [Effects](#the-design-of-the-effects) add a blur and a color matrix.
- **There are no `bounds`.** The recorder knows what is in the layer, and a `Clip` around it cuts it. Bounds given by the user would do the same as a clip, or be wrong.
- **A clip around a layer counts once**, for the finished layer, and never for its content too: a half covered pixel would become a quarter.
- **The area of a layer** is what is in it. For the modes that change pixels where the layer is empty (`Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn`, `DestinationAtop`), it is everything that the clip around it shows.
- **A mask is a layer** with `DestinationIn` as the last thing in another layer. For a mask by luminance, it has a filter that turns the luminance into the alpha. So a mask needs no type of its own, and `doc/layers.md` shows both. A mask that is one shape and covers every pixel of the area, such as a gradient that fades out a list, needs no page: it is drawn directly with this mode.
- **A picture is a group of its own:** blend modes see what the picture has drawn, and not what was in the target before. Only this gives the same result with and without a working target. A program that wants to blend with a 3D scene draws the scene as a `TextureImage`.
- **`recorder.Draw(picture)` is no group.** It gives the same pixels as its commands at that place. Who wants a group puts a layer around it.
- **Text for LCDs is gray in a layer**, because each color of a pixel would need an alpha of its own. A layer that is removed keeps it.

### What the recorder keeps

- One command for each layer. Its options, its bounds and the commands and clips in it are in lists of their own (`PictureLayers`), so what goes over the commands of a picture never has to skip the ones of a layer. The bounds are the outer ones, as `Picture.OuterBounds`: they have room for small text, which a renderer can move up to 2 pixels. A clip in the layer has no parent outside.
- A layer without content is removed, unless its mode changes empty pixels. A picture knows whether it has layers, so a frame without them pays nothing.

### The frame

- **A layer is a rectangle of whole pixels in a page**, a texture with 16-bit floats and a depth. Many small layers share a page. The content is recorded with a matrix that is moved by whole pixels to this place. So tiles, clips, paints and the depth work as they do now, the tiles are found again in the cache, and all layers of a page are one draw call.
- **A page belongs to a depth of nesting.** A layer only reads layers that are one level deeper, so no page is read and written at once.
- **A target is drawn in segments.** It has one, unless something reads what is below it. Each segment has a range of draws, and says what it reads: layers, and the segment before it.
- **The time of a segment** is counted back from the end: one before the earliest segment that reads it. Segments of the same page and time are one pass. Without blend modes that read the target, a frame has as many passes as layers are nested, plus one, however many layers there are. The target is entered once, at the end.
- **Modes beside each other share their segments.** While the frame is built, each mode that reads what is below it starts a segment, so 20 cards with a mode give 20 segments in a row. When the frame is complete, [`LayerPlan.Moves.cs`](../../src/XenoAtom.Drawing.Vulkan/LayerPlan.Moves.cs) gives each draw the first of these segments that is not before anything it touches, in cells of 32 × 32 pixels. No draw moves across a segment that a backdrop reads, a seamless one, or the end of pages. The segments stay as they were if they would not be fewer, if more would follow each other than before, or if a frame has more than 512 draws for each segment that it could save.
- **Instances stay in the order of their draws.** A pass writes its ranges one after the other into its buffer. A frame without layers has one range, as now.
- **A finished layer is a draw like all others:** a rectangle of whole pixels, whose paint is a layer. So all clips work for it, and it has no code in the shader for colors. Its place in the page is read without a filter.
- **The pattern against bands** is added when a layer with a gradient or a blur reaches the last target. Less than half a step does not change colors that the target has exactly.

### When a layer is removed

Only when the result is the same. The first version has one case: the layer has one command, a shape or an image, and its mode is one where a shape with less coverage is the same as a paint with less alpha. Then the opacity goes to the paint. This is so for all modes that are linear in the alpha of the source, also for those that read the pixels below, and a test compares each of them with the page. Runs of glyphs stay, because glyphs can overlap. Shapes whose pixels do not touch come next, if a scene shows that they are worth it.

### Blend modes

| Modes | How |
| :--- | :--- |
| `SourceOver`, `SourceAtop`, `Xor`, `DestinationOver`, `DestinationOut`, `Plus`, `Screen`, `Exclusion` | The GPU blends, and the coverage multiplies the source. |
| `Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn`, `DestinationAtop`, `Multiply` | The GPU blends with two sources: the second one is $1 - c + c\,F_b$ for the coverage $c$ and the factor $F_b$ of the pixels below. For `Multiply`, $F_b = 1 - \alpha_s + S$ for each color. A device without this reads the pixels below. |
| The others | The shader reads a copy of the pixels below and computes the complete result $(1-c)\,D + c\,B(S,D)$. Nothing is blended after it. |

- **A mode that reads what is below ends the segment** of its target, and copies only its own pixels. If nothing was drawn over these pixels since the last end, it takes part in that one. A grid with cells of 32 × 32 pixels remembers where something was drawn, and is only filled when a mode asks for it. So twenty cards of frosted glass beside each other need one end and not twenty.
- **A frame with a mode at its root** is drawn into a working target. This is known before the first command is recorded, so a swapchain image that cannot be copied is no problem.
- **`Plus` in a target with floats** can go above 1. A second draw with the smaller of two numbers limits the sum at once, so what is drawn later in the same layer sees the limited colors. The coverage multiplies the source before the sum, and the sum is clipped after it, as in Skia. If the last target has floats, only the alpha is limited.
- **A frame has a limit of 256 ends**, because copies of a picture could need any number. Each one costs a copy, and a target that begins again.

### Large transparent areas

A rectangle of whole pixels that no clip cuts, and that is not opaque, gets a pipeline without the code for shapes when its area is above a threshold. Finished layers are such rectangles. Each one splits the draw call of its pass. The threshold is 512 × 512 pixels: from there on, the GPU saves more time than the CPU needs for another draw call. A test draws areas above and below the threshold on top of each other, transparent and opaque, and compares them with the same frame without the threshold.

### Memory and limits

- **Pages come from a pool.** Their coordinates are pixels, so a page can be larger than needed, and its size is only known when the frame is built. A page is used again in the same frame after its last reader. [When a scale comes back](#when-a-scale-comes-back) explains which sizes stay.
- **If the layers beside each other need more than four times the area of the target**, the segment of their parent ends, and their pages are free again. This is the other case in which a target is entered twice.
- **A frame has a limit for the area of all its layers** (64 times the target, or 67,108,864 pixels if this is more), and one for their nesting (64). What is above is not drawn. Pictures that draw copies of each other make this necessary. The smallest number is the one of the renderer without a GPU. Until December 26 there was none, and a target of 128 × 96 pixels lost its later layers after a few large blurs, because the steps of a blur are as large as its reach. A page counts as 65,536 pixels at least, so that a tiny target cannot have hundreds of thousands of passes.
- **The reach of a filter**, such as the radius of a blur, is known to `FrameBuilder`. Plan 10 redraws only what changed, and has to grow that area by it.
- XenoAtom.Graphics always stores the depth at the end of a pass. On GPUs that work in tiles, this costs 4 bytes per pixel for nothing. If the measurement shows it, an option there is a proposal for that library.

### Tests

- Random trees of nested layers with modes, opacities and half covered edges, against a reference in `double`: with and without a working target, in both blend spaces.
- The same trees with tiny limits, so that segments that are split and pages that are full give the same picture.

### What is measured

The scenes of plan 4 before and after, because they must not get slower, and a frame without layers does not pay for them. The memory of a layer over a whole 4K target, and whether a page needs its depth. New scenes: a list whose rows have an opacity, a page with 200 small groups, nested layers over the whole target, cards with a backdrop. Each with its number of passes, and against Skia.

### When a scale comes back

A zoom needs the large textures again after hundreds of frames at smaller sizes. A growing window can leave a different size behind in every frame. The pools of layers and planes use two rules.

1. When a new texture is ready, free the ones unused for eight frames that it can replace. It must be at least as wide and as high, have at most four times as many pixels, and have the same format and depth. An exact size needs another exact size. A plane needs at least as many levels. This way, making a small texture never throws out the large ones.
2. Free other textures after 600 frames without use, even if the rest of the pool is busy. If a texture cannot be made, the pool drops spares unused in this frame and the previous one to make room for the next attempt. The last complete frame and the last large area still count, and a plane stays while a recording can read it. [Budgets and Trim](../../site/docs/performance.md) can release memory sooner.

Counting the share of the pool used by recent frames kept some large pages indefinitely and still created five layer targets on the third zoom from 10 % to 100 % and back.

On an Apple M4 Pro with KosmicKrisp, at 3072 × 2048 pixels, against `e9c67cd6`. Each scene ran for 45 seconds. The table leaves out the first eight. The first two scenes change, the next two scroll. The zoom scales Blurred window from 10 % to 100 % in 250 frames and back in 250. Memory counts targets at the end of each frame, including shared depth once.

| Scene | New targets | Targets kept, median / peak | MB kept, median / peak |
| :--- | ---: | ---: | ---: |
| Web animations | 821 → 0 | 10 / 12 → 17 / 17 | 177.9 / 223.7 → 228.9 / 228.9 |
| Blurred window | 580 → 0 | 6 / 8 → 11 / 11 | 127.4 / 342.9 → 285.1 / 285.1 |
| Glass cards | 0 → 0 | 5 / 5 → 5 / 5 | 101.3 / 101.3 → 101.3 / 101.3 |
| Web feed | 0 → 0 | 6 / 6 → 6 / 6 | 80.9 / 80.9 → 80.9 / 80.9 |
| Zoom | 889 → 0 | 7 / 11 → 9 / 9 | 110.9 / 245.7 → 223 / 223 |

- All 821 missing targets of Web animations had gone after eight frames. Its atlas also made 392 textures as it went between 4,096 and 8,192 slots. Its two spares can have different sizes now. This keeps 5.2 MB instead of 3.1 to 4.2 MB, beside the targets in the table.
- In Blurred window 232 targets had gone after eight frames and 348 after 120. A blur that reaches past the target gets room to grow by 1/16 in both dimensions before rounding to exact lengths. One texture then covers both 3072 × 2049 and 3073 × 2049.
- One layer grew with a window from 1024 × 768 to 2048 × 1536 in 256 steps. The peak went from nine targets and 334.5 MB to ten and 354.4 MB. After 600 frames at the final size only one remained in both cases, 37.7 MB.
- The layer pool allocated nothing after warm-up in all five runs. The whole frame can still allocate, especially during the wide zoom. Tests of the pools alone zoom a layer, five steps of a blur and a plane. Each allocates nothing in the third cycle.

Time per frame in ms, median of three runs of 2,500 submissions and 250 GPU measurements each. The pass counts stayed the same. Eight frames of Web animations and 23 frames each of the layer, blur and plane zooms gave the same pixels.

| Scene | CPU median | CPU 95th percentile | GPU median |
| :--- | ---: | ---: | ---: |
| Web animations | 0.3541 → 0.3502 | 0.4827 → 0.4346 | 1.4896 → 1.4896 |
| Blurred window | 0.3420 → 0.3398 | 0.4693 → 0.3916 | 1.2042 → 1.1899 |
| Glass cards | 0.1377 → 0.1398 | 0.1829 → 0.1951 | 1.2084 → 1.2076 |

Instructions of `FrameBenchmarks.Build` against `5ec03446`, two rounds in opposite orders without PGO. Dashboard +0.0008 %, Moving shapes −0.0012 %, Map +0.0007 %, Board −0.0038 % and Icons −0.0002 %.

## The design of the effects

### For the user

```csharp
// The shadow of a card, without a layer
recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25f), Offset = new SizeF64(0, 4), Blur = 16 });

// A layer that is blurred when it is finished, and one without its colors
using (recorder.Layer(new LayerOptions { Blur = 16 })) { ... }
using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0) })) { ... }

// Frosted glass: what the picture has drawn until now, blurred, inside of the card
recorder.DrawBackdrop(card, new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8f) });
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6f));
```

- **`Blur` is the same length everywhere:** twice the standard deviation, as `box-shadow` of CSS. `blur(8px)` of CSS is a `Blur` of 16, and the docs say so.
- **A layer has at most one blur, one color matrix and one color, in this order.** Other chains are layers in each other, so there is no type for a list of filters.
- **The drop shadow of any shape** is the picture in a layer with a blur and a `Color`, moved, and then the picture itself. The docs show it. At first, a matrix was planned for it. But a color is easier to write, has a color space, and its alpha is multiplied by the one of the layer.
- **The last row of a color matrix is a factor of the alpha.** So its constant is no alpha that is added everywhere, and a pixel without alpha stays empty.
- **A mask by luminance** is a layer with `DestinationIn` and `ColorMatrix.LuminanceToAlpha`.
- **A color matrix works on colors that are not multiplied by their alpha**, in the numbers that the frame mixes, as the blend modes do. A pixel without alpha stays empty, or a matrix could color everything around the layer.
- **The backdrop is a draw call and no option of a layer**, other than the plan for layers said. Below a layer with an opacity, nothing of the frame can be seen, so an option there would need rules of its own. As a call, it is simple: it reads what the picture, or the layer around it, has drawn before, and replaces it inside of a rounded rectangle. A clip gives it any other shape.
- **At the edge of the target**, or where a clip cuts the layer around it, a backdrop repeats the last pixels, because nobody has drawn the ones behind them. Where a layer only ends because its content does, nothing is behind it, so such a layer has one more transparent pixel on each side. Beside the card, it does see the pixels, as real glass does.
- **A matrix that turns or scales** changes the blur with the shape. If it skews, or scales a turned layer in one direction, the blur is the closest one along the axes of the pixels.

### The blur

A blur with a standard deviation $\sigma$ in pixels goes through smaller copies, each with half the size of the one before it. The smallest one is blurred along x and then along y, and the last draw makes it large again.

- **How many copies:** as many as leave a standard deviation of at least 1.4 pixels in the smallest one. So the kernel has 11 to 23 pixels, which are 6 to 12 reads of the texture, however large the blur is.
- **The kernels:** the weights 1 3 3 1 to make a copy, a normal distribution up to 3.5 standard deviations, and a cubic B-spline to make it large. Each of them adds its variance, and the normal distribution gets what is left of $\sigma^2$. So nothing jumps when an animation goes from one number of copies to the next.
- **How exact it is**, computed for standard deviations from 1 to 70 pixels and each place on the grid of the smallest copy, as the largest error in one direction, in steps of 255:

| Kernels to make smaller and larger | A sharp edge | Any picture |
| :--- | --: | --: |
| 1 3 3 1 and B-spline | 0.14 | 0.7 |
| 1 3 3 1 and linear | 1.5 | 2.9 |
| the mean of 2 × 2 pixels and linear, as usual | 3.5 | 16.4 |

The last column is what can flicker when small bright points move.

- **The content is as large as the target.** Graphics programs often draw it at half or a quarter of the size when the blur is wide. This would save the largest passes, but a content is more than its finished pixels: an edge between two pixels of the target can be inside of a larger one. Then two shapes that share the edge let a quarter of the background through, and a color that is read at one place stands for the ones beside it. The largest error in steps of 255, for standard deviations of 12.8, 18 and 25.6 pixels, with the content once or twice halved so that two halvings are left after it:

| Content | As large as the target | Smaller |
| :--- | --: | --: |
| Rows of a table, 23 pixels high | 0.02 | 4.0, 3.1, 8.1 |
| A white rectangle that covers a black one | 0.35 | 4.6, 3.5, 3.9 |
| Stripes of one pixel | 0.16 | 2.0, 1.4, 12.1 |
| An image with `Nearest`, stripes of a gradient | 0.37 | 78 to 128 |

A renderer cannot see in a content that it has such edges, and tables and lists behind a blur are the usual case. Only a content with more pixels than twice the target is drawn smaller, as before. `FineParts` in `XenoAtom.Drawing.Testing` has these pictures for the tests of both renderers.

### In the frame

- **Each step of a blur is a layer around the one before it**, with a single draw that reads it. So the plan of the layers finds the passes and the memory, and a frame without memory leaves the layer out, without new code. All blurs of a frame that are equally deep share their passes.
- **The steps have a pipeline of their own**, without blending and a depth. The code for the last draw is in the pipelines for frames with effects, the ones of the shadows, so other frames do not pay.
- **A blurred layer is larger than what can be seen of it**: what is outside of the window, or of the clip around it, also reaches in. If this gives a layer more than twice the pixels of the target, it is drawn with half the size, or less.
- **A part of a frame has the pixels of the whole one**, because plan 10 draws only what has changed. With shapes on whole pixels, they have the same bytes. With other shapes, the numbers of a curve or a gradient are rounded at another place, and a pixel can differ by one step of 255. So nothing may depend on the clip or on the place of a layer in its page:
  - The smaller copies begin at the pixels of the target, also for a layer in a layer.
  - Whether the content is drawn smaller depends on its size, the blur and the size of the target, and not on what is visible.
  - Whether a layer gets the pattern against bands depends on what its picture has: a gradient, a shadow or a blur. The gradients of colored glyphs do not count, because the recorder does not know them.
  - A place in a page is divided by the size of the page in the shader and multiplied by it again in the device, which can change its last bit. Two things protect the colors from it, and both are needed:
    - **1/1024 of a pixel is added to a place between two pixels**, for GPUs. They round it to 1/256 of a pixel, and Vulkan lets their division be off by 2.5 units in the last place. All places that a blur reads are multiples of 1/256, so an error cannot reach another one.
    - **A page that a filter reads has a width and a height of $2^i + 2^j$**, for drivers on the CPU, such as Lavapipe. They mix with all bits of the place, but their division is rounded exactly. With such a divisor, the product is exactly the same place again (a theorem of Kahan).
  - With all bits, the 1/1024 is a little of the next pixel, and a part of a frame has only the pixels that it needs. So it stays within the first and the last pixel, and is not added in a direction in which a step does not mix. And a blur reads an odd number of pixels on each side, so that its last tap has two of them: with an even number, this tap was exactly on the last pixel.
- **Each step rounds its colors to 16 bits itself**, and so does the last draw, because a backdrop can read it again. Vulkan does not say how a 32-bit float is rounded when it is written to a texture with 16 bits, and Lavapipe cuts off. There, a blur got darker with each step: hundreds of backdrops over each other lost a third of the light, and still an eighth when only the last draw did not round. For the same reason, the last draw gives a color exactly where all pixels that it reads have this one.
- **A backdrop ends the segment of its target**, as a blend mode does that reads it. Its first step reads the target itself, and needs no copy. Several backdrops beside each other wait for one end. The builder knows what was drawn in cells of 32 × 32 pixels, so two that nearly touch count as on top of each other.
- **Without a blur, a pixel is read with `texelFetch`.** The filter of the GPU gives up to 1/256 of the pixels beside it, also for a place in the middle of a pixel. Tests of the color matrix found it.
- **The reach.** Nothing is drawn farther away than 3.5 standard deviations from the content. The steps read more, up to 7 deviations, because of the grid of the smaller copies. `PictureLayerFilter.GetReach` says how many pixels, for plan 10 and for the renderer on the CPU. The formulas are in `BlurFormula` of `XenoAtom.Drawing`, so both renderers can use them.

### Tests

- The blur of random pictures against a convolution in `double`: sizes, places on the grid, matrices, clips, and what is outside of the window.
- An animation of the size, and a layer that moves by a part of a pixel: no pixel changes by more than the exact result does, and one step.
- Random pictures with blurs and backdrops in layers, once whole and once in a clip: the same bytes for shapes on whole pixels, and at most one step of 255 for all others.
- Tiny limits, no memory, wrong numbers, and no allocations.

## The design of seamless layers

**No target has samples.** From the front to the back, a pixel only has to know how much light each of its 16 samples still lets through. So one fragment shader looks at all shapes of a pixel, from the last to the first:

1. It begins with 16 shares of 1, and with no color.
2. For each shape, it finds the mask of the samples that the shape and its clips cover, and the color of the paint.
3. The color counts with the sum of the shares in the mask, divided by 16. Then each of these shares is multiplied by 1 − alpha.
4. If no share is left, it stops. What is behind opaque shapes costs nothing, as with a depth.

The 16 shares stay in the registers, and each pixel of the page is written once.

**Which shapes a pixel looks at:** the processor sorts the instances of the layer into lists.
- A cell has 16 × 16 pixels, the size of the tiles of paths, so most instances are in one list. A large instance is in the lists of blocks of 256 × 256 pixels. The shader goes through the list of its cell and the one of its block together, by the number of the instance.
- The lists are filled from the last instance to the first. Behind an opaque rectangle that covers a whole cell or block, nothing is added any more.
- Each cell with a list is a quad. Empty cells draw nothing.
- The lists stay as long as the instances, the clips and the shapes of the frame are the same, byte for byte.

**The limits:** all lists of a frame have at most 4,194,304 entries. A layer whose lists do not fit is drawn like any other one, so with seams. If a layer has more images than one draw call can have, each batch of images is drawn alone, and there can be a seam between two of them.

## Steps

- [x] **The base for paints that are not one color**, first and on its own, because plan 7 builds `ImagePattern` on it. A `Paint` stays a small value: a color, or a reference to an object that never changes. A frame has a table of paints beside the one of draws, and the shader gets the color of a pixel from the paint and its matrix. A shape with one color costs no more than before, on the CPU and on the GPU: the scenes of plan 4 prove it. The linear gradient with two stops is the first user. Merge it before the other gradients.
- [x] Gradients, with golden images of the reference and a comparison with Skia.
- [x] Dithering of gradients against bands on targets with 8 bits.
- [x] Clips by a path, with the case of the shared edge first as a test.
- [x] The schedule for layers, the pool, opacity. A layer is only removed when the result is proven to be the same.
- [x] Seamless groups.
- [x] Blend modes and masks, each with half-covered edges.
- [x] Fewer pipelines in the background, because each kind of content and each format of a page adds some.
- [x] The paintings of glyphs with these modes, through layers, as a part of plan 6. `GlyphPainter` knows the mode only at the end of a group, so `PictureRecorder.ChangeLayer` gives it to the open layer.
- [x] The other 12 blend modes in `ReferenceGlyphPainter`. The list `Graphs` in `PaintingTests` of `XenoAtom.Drawing.Text.Tests` leaves them out until then: remove that condition, so that the graphs of fonts are compared with all modes.
- [x] Large transparent areas with a pipeline of their own.
- [x] Shadows by a formula.
- [x] Seamless layers without a target for samples: the shapes of each square of 16 × 16 pixels are in a list, and one shader goes through it.
- [x] Blur and color matrix of a layer.
- [x] The backdrop.
- [x] Filters that the SVG files of resvg need. 385 of the 1,184 files have a filter. Blur, matrix, flood, offset, drop shadow, merge, blend modes, and masks by luminance (`ColorMatrix.LuminanceToAlpha`) are there. **Decided: none of the others.** Light (51 files), convolution (25), noise (19), tables and powers for colors (up to 19), erosion and dilation (17), tiles of a filter (7) and displacement (2) are effects of image editors, not of an interface or a chart. `doc/skia.md` refuses them.
- [x] Times of Skia just above 8.33 ms, one frame at 120 Hz: work or a wait? It is work of the processor, so the tables here and in plan 4 stay as they are. The numbers are at [the end](#blur-colors-and-backdrops).
- [x] The blur against Graphite with 4 samples. The goal was at most 1.2 times its time on this Mac, with no loss of quality. **It takes 1.6 to 2.2 times as long**, its largest errors are 3 to 12 times smaller, and nothing that would save much time leaves the picture as it is. The numbers and the reasons are in [a part of their own](#the-blur-next-to-graphite).
- [x] Scenes with many clips and many layers join the scenes of plan 4. The number of changes of the render target per frame is part of their result.
- [x] A list of the features of Skia (the readme of Strike2D has one): each is there, or refused with a reason in the docs. It is `doc/skia.md`.
- [x] `doc/paints.md` and `doc/layers.md` with pictures, and the review. What it found is at [the end](#the-review).

## Results

### The base for paints that are not one color

- **`Paint`** has 24 bytes: a color, and a reference to a `PaintSource` or `null`. With a source, the color is white and its alpha is the opacity (`Paint.MultiplyOpacity`), which layers can use later. `Gradient` and `LinearGradient` are sources, and so will be the `ImagePattern` of plan 7. A source has two answers for the recorder and the renderer: whether it leaves a mark, and whether it is opaque.
- **A command** still has 36 bytes. The source is one of the objects of the picture, as a path is. Its index and the opacity are in the place of the color, and a negative alpha says so.
- **The space** of a source is the one of the shape, so the matrix of a call moves both. A gradient has a matrix of its own before that.
- **On the GPU**, a frame has a table of paints beside the one of draws (`PaintTable`, `GpuPaint`, 64 bytes): the matrix from pixels to the space of the paint, the flags, and two vectors that each kind uses as it likes. The code is in files of its own: a new kind needs a case in `PaintTable.Add` and one in `GetColorOfPaint` of `Paint.glsl`. `ToTarget` there brings a color from linear light, sRGB or Oklab to what the target gets, with its clipping.
- **A draw** has the index of its paint and the opacity inside of its color, with a negative alpha as the mark. A number of its own went from the vertex to the fragment shader first, and this made every pixel slower, also the ones with one color: 10 % in `Map`, 5 % in `Icons`.
- **A frame with colors only** has pipelines without the code of the paints (`HasPaints`, a constant of the pipeline). Without them, 1 to 5 % of the time on the GPU remained in the scenes where everything changes. Both kinds are created with the first frame of a target, because the first gradient of an animation took 58 ms when its pipelines came later.
- **The opacity is never a subnormal number.** A GPU can take such a number as 0, and then the index of the paint was drawn as red light. A paint with an alpha below 2^-126 is not recorded, and the shader does not divide by a smaller one.
- **An opaque gradient uses the depth** like an opaque color: its whole pixels are drawn first, from front to back, and hide what is below. A gradient is opaque if all its colors are, and its opacity is 1.
- **The place in a gradient** is computed for each pixel from its coordinates in the target, not interpolated over a quad, so tiles of the same shape cannot differ. A gradient that repeats far away from its start counts again from a near one, because a `float` has too few digits.

What scenes with colors only pay for it, on an Apple M4 Pro, `main` without paints and then with them, in turns:

| | Dashboard | List | Icons | Map | Moving shapes |
| :--- | --: | --: | --: | --: | --: |
| Building a frame where nothing changed, in µs (`FrameBenchmarks`) | 30.6 → 30.9 | 29.8 → 29.8 | 181 → 179 | 256 → 238 | 522 → 547, then 559 → 540 |
| The GPU, with a depth, all changed, in ms (`scenes --gpu`) | 0.504 → 0.501 | 0.298 → 0.298 | 0.593 → 0.592 | 0.898 → 0.900 | 0.485 → 0.484 |
| The GPU, without a depth, in ms | 0.532 → 0.531 | 0.661 → 0.661 | 0.386 → 0.387 | 0.908 → 0.905 | 0.540 → 0.539 |

- `Icons` and `Map` on the CPU are from the last version. The other numbers are from the steps just before it: the CPU before the draws of paths were written only once, the GPU before the fixes for tiny opacities.
- The numbers of the CPU are the mean of 2 to 4 processes, those of the GPU of 3. On the CPU, they differ by up to 5 % from one process to the next in the last two scenes, in both directions, so a smaller change cannot be seen there.
- A struct with the color and the source of a command made a frame 4 % slower in `Dashboard` and `List`, because it went through memory. The command itself is passed now, with its picture and its matrix.

### Gradients

- **Stops are in a buffer of the frame**, and the shader finds the right two with a binary search. The plan had rows of one shared texture, and the stops themselves only where they are too close for it. The buffer is always exact, and needs no cache, no upload before the frame and no second way for close stops.
- **What it costs** is in [the time per pixel](#the-time-per-pixel): with 8 stops on a whole target of 1920 × 1080, a transparent linear gradient took 0.12 ms. Since gradients are [pieces](2026-12-25-drawing-10-ready.md#the-pieces-in-the-renderer), it takes 0.07 ms.
- **Two circles** are one quadratic equation. In the space of the paint, the first center is the origin, the second one is on the axis of x, and the larger one of their distance and the difference of the radii is 1. The discriminant is $(gx + dr)^2 - (d^2 - g^2)\,y^2$ with the distance $d$, the difference $g$ and the first radius $r$: this form subtracts no large numbers from each other when the circles are in each other.
- **A radial gradient is only opaque** if one circle is inside of the other, because otherwise there are points without a color. Circles that touch have such points too, and rounding made some of them look as if they did not touch. So opaque circles are at least $10^{-6}$ of the difference of their radii apart, and the shader takes circles for touching ones only below a tenth of that.
- **A gradient has its stops once in a frame**, also if several take turns, as in the rows of a list. A dictionary with the references finds them. Only gradients with stops use it.
- **What a frame costs on the CPU**, for 1000 rectangles (`PaintBenchmarks`, in ns for each): 31 with two gradients of 16 stops in turns, and 62 when each draw had its own copy. Two colors and one color need the same number of instructions as before the dictionary. With `DOTNET_TieredCompilation=0`, one color also needs the same number of cycles, and so do the scenes `List` and `Dashboard` with the default settings. With these settings, the benchmark of one color alone varies between 13 and 50 ns with the same instructions, depending on the build: do not decide anything with it.
- **`Repeat` and `Reflect`** repeat from 0 to 1, as in SVG and CSS. The fonts repeat from the first to the last stop: the text of plan 6 moves the start and the end of the gradient there.
- **The default is Oklab**, because of the pictures in `doc/paints.md`: sRGB goes through gray from blue to yellow, and linear light is almost white for half of the way from white to blue. `paints --images doc/img` writes them again.
- **The golden images are not files.** 400 random gradients of all kinds are compared with a reference in `double`, pixel by pixel, which a file could not do better.
- **Skia has the same colors.** The reference and the shader could share a mistake, so the command `paints` of the benchmarks also compares the reference with Skia on the CPU: 800 random gradients of all kinds and spreads, mixed in linear light and in sRGB. Of 15.4 million pixels, 537 are more than one step of 255 away, 508 of them in sweeps. SkiaSharp cannot mix in Oklab.
- **Against bands**, a gradient adds an ordered pattern of 8 × 8 pixels with less than half a step of the final target, also if a working target is between them. Only pixels whose color changes get it, so a plain color and the ends of a gradient keep their exact numbers. A pattern in the final conversion would reach shadows and blur too, but it would also change plain colors that are mixed.
- **The pattern comes after the opacity** and does not shrink with the alpha, because a shadow that is almost transparent has the widest bands. Black has nothing to take away, and in linear light a bright ground has larger steps than the color itself. So a part of the pattern goes into the alpha. The mean of a block of 8 × 8 pixels is at most 0.3 steps wrong for a transparent gradient over a gray ground, and 0.06 for a black shadow on white. Without the pattern it is 0.5.
- **On a transparent target, the pattern can move a color one step above its alpha**, and that stays so. A white that is never above its alpha, with the right mean for both, must be equal to it in each pixel. Over a background $g$, only the share $1 - g$ of the pattern is then left. So "never above" and "no bands over an opaque background" exclude each other, and the renderer does not know whether the target is opaque. Simulated for a slow gradient of white: with `min(color, alpha)`, the mean of a block over black is 0.48 steps wrong, and 3.6 in linear light. If the alpha follows the color, it is 0.02 over black, but 0.24 to 0.48 over gray and white.
- **It costs** 6 to 15 % of the pixels of a gradient (two rounds in turns, alone on the computer): two colors take 0.055 ns instead of 0.048, 8 stops 0.069 instead of 0.064, and a radial gradient with 8 stops 0.084 instead of 0.074. One color costs the same as before.
- **Stops are one list and no `params`**, because `new(0, a), new(1, b)` could also be the two colors or the two angles of another constructor.

### The time per pixel

`gpu Layers` in the benchmark project gives the time of the GPU for one layer over 3072 × 2048 pixels, alone and on top of others ([how to run it](../../doc/benchmarks.md)). On an Apple M4 Pro with commit `ffc3c2a`, in ns per pixel, for the first layer / each further one, as the mean of two runs. The two runs differ by at most 3 % for a further layer:

| | Ours | Skia Ganesh | Skia Graphite, 4 samples |
| :--- | --: | --: | --: |
| Alpha 0.5: a shader that only writes a color (the least that is possible) | 0.010 / 0.0075 | | |
| Alpha 0.5: one color | 0.011 / 0.0082 | 0.006 / 0.0071 | 0.007 / 0.0060 |
| Alpha 0.5: two colors, `Oklab` for ours | 0.045 / 0.0444 | 0.008 / 0.0074 | 0.031 / 0.0315 |
| Alpha 0.5: 8 stops | 0.057 / 0.0564 | 0.010 / 0.0111 | 0.039 / 0.0393 |
| Alpha 0.5: radial, 8 stops | 0.072 / 0.0722 | 0.013 / 0.0136 | 0.050 / 0.0485 |
| Alpha 0.5: sweep, 8 stops | 0.073 / 0.0727 | 0.017 / 0.0188 | 0.055 / 0.0557 |
| Alpha 0.5: 256 stops | 0.077 / 0.0764 | 0.027 / 0.0267 | 0.048 / 0.0478 |
| Alpha 0.5: an image with its own size | 0.046 / 0.0439 | 0.011 / 0.0094 | 0.013 / 0.0106 |
| Alpha 0.5: an image reduced to 2/3 | 0.078 / 0.0759 | 0.018 / 0.0083 | 0.018 / 0.0109 |
| Opaque: one color | 0.007 / 0.0003 | 0 / 0 | 0 / 0 |
| Opaque: two colors, `Oklab` for ours | 0.039 / 0.0003 | 0.007 / 0.0072 | 0.028 / 0 |
| Opaque: 8 stops | 0.052 / 0.0003 | 0.011 / 0.0109 | 0.036 / 0 |

- **Opaque layers that are hidden cost nothing** with a depth target, for a gradient too. Graphite does the same, Ganesh draws each gradient.
- **One transparent color takes 1.1 times the least that is possible**, in both runs. Before the [pipeline for large areas](#large-transparent-areas-1), it took 1.4 times as long, with 0.0108 ns. What it saves is the code for shapes in `Shape.frag`.
- **Gradients and images did not get faster by that pipeline alone.** Measured in the same two turns, two colors and two circles took 2 to 3 % longer with it, the other gradients the same time within 1 %, and images 3 to 7 % less. So their cost is the code of the paints. They do get faster since a large area [pushes its color](2026-12-25-drawing-10-ready.md#the-pushed-color-in-the-renderer), and since its gradients are [pieces](2026-12-25-drawing-10-ready.md#the-pieces-in-the-renderer). Both came after this table. In the table, a further layer takes 2.9 to 6.5 times as long as with Ganesh for a gradient, and 4.7 to 9.2 times for an image. With Graphite it is 1.0 to 1.6 times and 4.1 to 7.0 times. [Plan 10](2026-12-25-drawing-10-ready.md) arranges the shader anew as a whole.
- **The place in an image is rounded to 1/256 of a pixel** with `Linear` and `LinearMipmap`, so that a color does not depend on where the image is in its texture. This came after the table. On `e3ce57e`, in ns for a further layer with alpha 0.5, without → with it, as the mean of two runs that differ by at most 1 %: an image with its own size 0.0427 → 0.0439, enlarged 3 times 0.0540 → 0.0560, reduced to 2/3 0.0754 → 0.0787, and tiled 0.2301 → 0.2318. So it is 1 to 4 %, or up to 0.02 ms for an image over the whole target.
- **Whole pixels leave the shader early**, before the code for edges. See below.

**Older numbers of this table were wrong for one color**: 0.017 to 0.022 ns for a further layer, which is 2 to 3 times the least. A GPU lowers its clock when it has little to do. The frames with one color are light, and the least was measured in a loop of its own, so the two had different clocks. The GPU now works right before each measured frame. The clock for Skia on Metal also started too early, before Skia had recorded its frame. This gave at most 3 % too much for a further layer, except for 256 stops with Ganesh (0.032 in place of 0.027), and up to 0.003 ns too much for the first one. So Skia is a little faster than the old table said, and the factors against ours are a little higher.

What the early exit gives, in ms of the GPU for a frame: without it → decided for each pixel → decided in the vertex shader, once for each rectangle. The fastest of 6 rounds in turns:

| | Icons | Moving shapes |
| :--- | --: | --: |
| With a depth, nothing changed | 0.266 → 0.272 → 0.263 | 0.415 → 0.416 → 0.414 |
| With a depth, all changed | 0.594 → 0.598 → 0.592 | 0.484 → 0.485 → 0.482 |
| Without a depth | 0.384 → 0.328 → 0.306 | 0.533 → 0.485 → 0.468 |

So the vertex shader decides. The version for each pixel was measured in more scenes: without a depth, `List` went from 0.657 to 0.601 and `Editor` from 0.295 to 0.215, and with a depth both stayed within 1 %. All gradients took 14 to 26 % less time for each pixel.

### Clips by a path

- **A clip has tiles like a path**, and a grid over its bounds inside of the clip around it. For each square of 16 × 16 pixels, the grid says whether it is hidden, inside, or cut by edges. It lies behind the edges in the same buffer, so a frame in which nothing changes uploads nothing.
- **The CPU compares each draw with the grid.** What is hidden is dropped, what is completely inside gets the clip around it, and only the rest looks at two outlines in the shader. A text that is inside keeps its images, and of one that is cut only the glyphs at the edge get tiles.
- **Two edges in one pixel:** both areas $a$ and $b$ are exact, and the 16 samples only say which part of the one is in the other. With $n_a$ and $n_b$ samples in each and $n$ in both, the area is $\frac{(1-a)\,a\,n/n_a + (1-b)\,b\,n/n_b}{(1-a) + (1-b)}$, never less than $a + b - 1$ and never more than the smaller one. For the same edge this is exact, and when one of them gets to 1, the result gets to the other one without a jump.
- **Lines and corners that no sample hits:** if that is so for both, the smaller area counts, because it is nearly always the same corner twice. If it is so for one, the product counts.
- **`ClipOut` takes away the same number** that `Clip` leaves. So both parts of a shape are together the shape, up to the 8 bits of the atlas.
- **Limits:** a clip by a path counts as one of the 64 clips in each other. All new grids of a frame have 32 MB, which is 4 million squares. What needs more is not drawn.
- **A frame without such a clip** has pipelines without the code for grids (`HasTileClips`, a constant). Before that, it paid up to 10 %, although no pixel ran this code. `Dashboard` without a depth varies by 20 % from run to run, so only its fastest runs say something. The times of the GPU in ms on an Apple M4 Pro, the fastest of 4 rounds in turns, without any code for grids → with it → with the constant:

| | Dashboard | List | Icons | Map | Moving shapes | Editor | Page |
| :--- | --: | --: | --: | --: | --: | --: | --: |
| With a depth, all changed | 0.463 → 0.481 → 0.472 | 0.303 → 0.324 → 0.307 | 0.604 → 0.616 → 0.609 | 0.930 → 0.947 → 0.934 | 0.498 → 0.511 → 0.500 | 0.172 → 0.170 → 0.169 | 0.270 → 0.262 → 0.259 |
| Without a depth | 0.371 → 0.435 → 0.373 | 0.623 → 0.681 → 0.643 | 0.317 → 0.320 → 0.319 | 0.743 → 0.790 → 0.754 | 0.483 → 0.495 → 0.488 | 0.202 → 0.205 → 0.202 | 0.301 → 0.303 → 0.302 |

What remains, most in `List`, comes from the better formula for two edges in one pixel. Clips without a grid have it too, and `List` has a rounded one.

**The scene with many clips.** `Cut pictures` has 120 small pictures, each in a clip by a path, and every third one has a second clip in it. The GPU needs one pass and 0.74 ms when nothing changes, 0.85 when all changed, and 0.85 without a depth. The whole frame in ms until the GPU is done, as the median and the range of its rounds:

| | First | Same | Scroll | Changed |
| :--- | --: | --: | --: | --: |
| XenoAtom | 0.94 (0.93-0.95) | 0.81 (0.80-0.82) | 0.84 (0.83-0.85) | 0.97 (0.95-0.98) |
| XenoAtom, no depth | 1.07 (1.06-1.09) | 0.92 (0.92-1.03) | 0.95 (0.94-0.96) | 1.07 (1.06-1.09) |
| Skia Ganesh | 2.43 (2.37-2.58) | 2.25 (2.23-2.40) | 2.44 (2.40-2.52) | 2.44 (2.36-2.59) |
| Skia Graphite, 4 samples | 1.10 (1.09-1.11) | 1.04 (1.03-1.07) | 1.17 (1.16-1.20) | 1.27 (1.21-1.31) |
| Skia Graphite, exact edges | 2.47 (2.41-2.77) | 2.38 (2.28-2.76) | 2.70 (2.53-2.81) | 3.66 (3.58-3.77) |

### Layers

**Frames without layers do not pay on the GPU.** The time in ms, before and after the layers, as the fastest of 4 rounds in turns. `Dashboard` ran alone in 10 rounds, with the old version twice, because it varies the most: without a depth, its two old versions already are 0.378 and 0.373.

| | Dashboard | List | Icons | Map | Moving shapes | Editor | Page |
| :--- | --: | --: | --: | --: | --: | --: | --: |
| With a depth, all changed | 0.482 → 0.474 | 0.307 → 0.308 | 0.609 → 0.609 | 0.935 → 0.936 | 0.502 → 0.502 | 0.172 → 0.171 | 0.270 → 0.265 |
| Without a depth | 0.378 → 0.390 | 0.644 → 0.640 | 0.319 → 0.319 | 0.752 → 0.754 | 0.485 → 0.488 | 0.201 → 0.203 | 0.300 → 0.302 |

**On the CPU they pay a few instructions for each shape.** This is one frame that is built again, without layers in the code → with layers and seamless ones, in a process of its own for each case, as the better of 2 rounds:

| | Instructions without a profile | Cycles | Instructions with a profile | Cycles |
| :--- | --: | --: | --: | --: |
| Dashboard | +0.7 % | +0.4 % | +0.8 % | −0.6 % |
| List | +0.8 % | −0.7 % | +0.9 % | −0.3 % |
| Icons | +0.9 % | −2.9 % | −0.2 % | +1.8 % |
| Map | +0.8 % | +1.3 % | +0.6 % | −0.3 % |
| Moving shapes | +0.7 % | +4.1 % | +0.6 % | −0.8 % |
| Board | +1.1 % | −0.2 % | +1.2 % | +0.7 % |

Without a profile, the cycles of two rounds are within 1 %, with one within 2 %, except for one round of `Icons` that was 17 % slower. The 4 % of `Moving shapes` are 7 cycles for a shape. An earlier measurement of the same code had 0 and 3 % there.

**The scenes with layers**, 3072 × 2048 pixels, the time of the GPU in ms with the number of passes:

| | Fading rows | Small groups | Nested layers |
| :--- | --: | --: | --: |
| Passes | 2 | 2 | 5 |
| With a depth, nothing changed | 0.528 | 0.511 | 1.044 |
| With a depth, all changed | 0.480 | 0.494 | 1.007 |
| Without a depth | 0.669 | 0.600 | 1.118 |

**Against Skia**, a frame in which nothing changes, in ms until the GPU is done (a target without a depth in brackets):

| | XenoAtom | Skia Ganesh | Skia Graphite, 4 samples |
| :--- | --: | --: | --: |
| Fading rows | 0.45 (0.45) | 0.58 | 0.59 |
| Small groups | 0.50 (0.50) | 2.98 | 2.85 |
| Nested layers | 1.10 (1.17) | 0.52 | 0.47 |

The first two rows are from 29 December, with the bounds of each layer for Skia. Without them, it took 5 and 30 ms. Skia draws each layer into a target of its own, so 200 small groups cost it 6 times as much. Four layers over the whole target take us twice as long as Skia, which draws the same four layers: its pages have 8 bits for a color and no depth, ours have 16-bit floats and a depth. [Large transparent areas](#large-transparent-areas-1) has what is known about the rest.

**A page keeps its depth.** Without one, the three scenes are 8 to 15 % slower. A depth that is not stored is not faster than one that is, so XenoAtom.Graphics needs no change for it. The times with a depth in the target and everything changed, as the fastest of 3 rounds:

| Depth of the pages | Fading rows | Small groups | Nested layers |
| :--- | --: | --: | --: |
| Stored | 0.467 | 0.490 | 1.004 |
| Not stored | 0.469 | 0.487 | 1.004 |
| None | 0.522 | 0.531 | 1.152 |

**The partial redraws of plan 10 cost a complete frame about 200 instructions, or 13 ns, for each layer.** That is 3 % of `Small groups`, which has 200 of them, and it stays: a second way only for complete frames would be more code to keep right.

**Without SIMD, 63 layers in each other can need more stack than a thread has**, and then the deepest ones are left out. With a blend mode, and each one in a picture of its own, they need 942 KB on this Mac and 1,155 KB on Windows, where a thread can have 1 MB. With SIMD it is 266 KB. A loop of its own for the levels below the fourth needed only 414 KB in place of the 942, but up to 1.9 % more instructions for a frame, so it was dropped.

**Memory:** a layer over 3840 × 2160 pixels needs 99 MB, 66 MB for the color and 33 MB for the depth. This is calculated, not measured.

### Seamless layers

- **The first version drew the content four times**, into a target with 4 samples for each pixel, with an average after each time. Vulkan guarantees no more than 4, and this Mac has no more. The target took 2 GB of memory traffic in a frame of the map, and 13.3 ms. The version with lists replaced it completely.
- **The samples are those of the tiles**, so a shape and a clip by a path decide at the same places. What is visible of a shape is larger by 1/1024 of a pixel, and what a clip hides is smaller. This is two steps of the coordinates in a tile, so the same edge cannot be rounded into a gap.
- **Curves have no formula there.** A rounded rectangle, an ellipse or a clip by one has tiles in such a layer, because the lines of the same curve in a path are up to a tenth of a pixel away from the formula.
- **Without a depth and without the atlas:** the atlas has a coverage for each pixel and no samples.
- **A layer in such a layer** is a finished picture with a coverage. If a seamless layer is interrupted, because the ones in it need more pages than there are, there are seams between the shapes before and after it. This needs more than 4 pages for one depth.

**How exact it is**, against 16 samples for each pixel in `double`, in steps of 255. Up to 20,000 random pixels of each picture are those in which the two versions differ. In the table are the ones without a sample at an edge, because there the rounding of the edge decides and not the version:

| | Pixels that differ | First version, mean | Lists, mean | Lists, largest |
| :--- | --: | --: | --: | --: |
| The map of plan 4 | 125,186 | 0.57 | 0.45 | 0.57 |
| A map of Paris, 50,620 shapes | 178,478 | 0.57 | 0.44 | 0.63 |
| 10,000 transparent shapes in one cell | 215 | 23.45 | 0.48 | 0.48 |
| 300 transparent shapes as large as the target | 6,288,046 | 4.75 | 0.42 | 0.61 |
| 2,000 long lines | 835,676 | 0.56 | 0.48 | 0.81 |
| A large transparent shape before 20,000 small ones | 515,844 | 0.55 | 0.46 | 0.58 |
| A large opaque shape before 20,000 small ones | 6,291,456 | 0.56 | 0.45 | 0.45 |
| 300 images | 0 | 0 | 0 | 0 |

A target with 8 bits cannot be nearer than half a step. The first version rounded to 16-bit floats after each shape, and with many transparent shapes these errors add up. Where a sample is at an edge, both versions are equally far from the exact picture.

**What it takes**, in ms on an Apple M4 Pro with a target of 3072 × 2048 pixels, first version → lists. In a frame with a change, everything is sorted again:

| | GPU, nothing changed | GPU, all changed | CPU, nothing changed | CPU, all changed |
| :--- | --: | --: | --: | --: |
| The map of plan 4 | 13.31 → 3.27 | 13.62 → 3.33 | 0.71 → 0.33 | 1.86 → 3.21 |
| A map of Paris, 50,620 shapes | 57.8 → 8.99 | 58.4 → 9.11 | 6.9 → 5.6 | 18.1 → 17.1 |
| 10,000 transparent shapes in one cell | 165.3 → 33.5 | 164.3 → 33.6 | 1.30 → 1.08 | 4.30 → 3.33 |
| 300 transparent shapes as large as the target | 1215 → 288 | 1132 → 274 | 0.30 → 0.12 | 0.29 → 0.56 |
| 2,000 long lines | 33.70 → 11.15 | 30.98 → 10.59 | 0.46 → 0.15 | 0.45 → 1.82 |
| A large transparent shape before 20,000 small ones | 28.56 → 5.25 | 27.44 → 5.07 | 4.44 → 3.14 | 11.21 → 8.95 |
| A large opaque shape before 20,000 small ones | 27.89 → 0.65 | 26.83 → 0.79 | 5.72 → 3.10 | 11.73 → 7.89 |
| 300 images | 3.53 → 1.31 | 4.47 → 1.56 | 0.31 → 0.10 | 0.29 → 0.38 |

- **The GPU is faster in all of them**, by 2.7 to 43 times. Without the layer, the map takes 0.61 ms and Paris 3.25 ms.
- **The CPU takes up to 1.4 ms more for a frame with a change** (the map and the long lines), because it sorts the shapes into the lists. This is accepted: the slower side of a changed map goes from 13.6 ms to 3.3 ms. Threads could share this work, which plan 10 looks at together with many small paths.
- **The lists** have about 182,000 entries for the map and 521,000 for Paris. The limit is 4,194,304.
- **A frame has 2 passes** in place of 25 (9 for the shapes in one cell).

**Frames without such layers do not pay on the GPU.** The time in ms, before the lists and with them, as the fastest of 4 rounds in turns:

| | Dashboard | List | Icons | Map | Moving shapes | Editor | Page | Fading rows | Small groups | Shadows |
| :--- | --: | --: | --: | --: | --: | --: | --: | --: | --: | --: |
| With a depth, nothing changed | 0.252 → 0.251 | 0.217 → 0.217 | 0.252 → 0.252 | 0.608 → 0.609 | 0.417 → 0.417 | 0.140 → 0.139 | 0.240 → 0.239 | 0.426 → 0.423 | 0.483 → 0.483 | 0.853 → 0.856 |
| With a depth, all changed | 0.454 → 0.455 | 0.290 → 0.292 | 0.589 → 0.592 | 0.928 → 0.924 | 0.487 → 0.488 | 0.154 → 0.152 | 0.243 → 0.243 | 0.494 → 0.497 | 0.502 → 0.507 | 0.813 → 0.814 |
| Without a depth | 0.329 → 0.327 | 0.614 → 0.613 | 0.273 → 0.273 | 0.737 → 0.737 | 0.452 → 0.453 | 0.166 → 0.165 | 0.258 → 0.259 | 0.498 → 0.498 | 0.549 → 0.550 | 1.728 → 1.733 |

**And not on the CPU.** The instructions of a frame, before → after, each case in a process of its own, as the better of 2 rounds:

| | Without a profile | With a profile |
| :--- | --: | --: |
| Dashboard | 766,146 → 766,145 | 710,340 → 710,387 |
| List | 812,553 → 812,624 | 730,968 → 730,099 |
| Icons | 4,802,257 → 4,803,391 | 4,173,229 → 4,174,727 |
| Map | 4,656,140 → 4,656,187 | 4,290,376 → 4,322,437 |
| Moving shapes | 9,342,249 → 9,342,310 | 8,663,905 → 8,664,589 |
| Board | 5,303,857 → 5,305,941 | 4,842,989 → 4,842,684 |

`Map` with a profile takes 0.7 % more. Two rounds of the same version differ by 0.5 % there, and without a profile there is no difference, so this is most likely the profile and not the code.

### Blend modes

**Frames without modes do not pay on the GPU.** The time in ms, before and after, as the fastest of 4 rounds in turns:

| | Dashboard | List | Icons | Map | Moving shapes | Editor | Page | Fading rows | Small groups |
| :--- | --: | --: | --: | --: | --: | --: | --: | --: | --: |
| With a depth, all changed | 0.471 → 0.470 | 0.307 → 0.306 | 0.609 → 0.607 | 0.934 → 0.935 | 0.502 → 0.502 | 0.176 → 0.176 | 0.268 → 0.268 | 0.469 → 0.469 | 0.487 → 0.490 |
| Without a depth | 0.373 → 0.370 | 0.645 → 0.641 | 0.320 → 0.318 | 0.754 → 0.755 | 0.488 → 0.490 | 0.203 → 0.204 | 0.302 → 0.303 | 0.482 → 0.481 | 0.562 → 0.557 |

**On the CPU, `Board` paid**, because most of its objects are outside of the window, and for each of them the frame asked whether a mode of theirs reaches out of its bounds. Now it asks only in a picture that has such a mode. The instructions of a frame, before → with modes → with this fix, each case in a process of its own, as the better of 2 rounds:

| | Without a profile | With a profile |
| :--- | --: | --: |
| Dashboard | 763,366 → 763,676 → 763,684 | 707,918 → 708,190 → 708,208 |
| Icons | 4,792,446 → 4,808,419 → 4,792,678 | 4,165,596 → 4,161,776 → 4,164,150 |
| Map | 4,651,077 → 4,651,337 → 4,650,721 | 4,285,564 → 4,285,549 → 4,315,344 |
| Moving shapes | 9,299,420 → 9,307,730 → 9,307,782 | 8,585,805 → 8,587,974 → 8,586,095 |
| Board | 5,268,053 → 5,382,165 → 5,278,802 | 4,807,243 → 4,857,168 → 4,817,410 |

**`Blended cards`**, a scene with many small modes that read what is below them, 3072 × 2048 pixels, in ms until the GPU is done, for a frame in which nothing changes: 0.84, and 0.38 for the processor. The frame has 4 passes. Before cards beside each other shared them, it had 73, and took 3.67 and 1.01. Skia Ganesh takes 2.79 and Skia Graphite 1.30, when they know the bounds of the layers. An earlier comparison did not give them, and showed 13.11 and 11.16.

### Pipelines

A renderer had started to create the pipelines for all kinds of content after its first frame, all at once, and `Dispose` waited for them. Now `PipelineSet` creates one in the background: the last one, which can draw everything. A frame whose own pipelines are missing takes these, and gets its own ones, which are faster, some frames later. So nothing is created that no frame needs, except for the last one. A failure in the background no longer makes a frame fail.

`dotnet run -c Release -- pipelines` in the benchmark project measures it, as the median of 12 rounds with a new device each, in ms, before → after:

| New content 100 ms after the first frame | The frame with it | The longest frame after the first one |
| :--- | --: | --: |
| nothing new | 0.6 → 0.6 | 0.9 → 1.2 |
| a gradient | 0.6 → 0.9 | 0.8 → 0.9 |
| an image | 1.1 → 1.1 | 1.1 → 1.1 |
| a clip by a path | 0.7 → 0.7 | 0.8 → 0.9 |
| all three | 1.2 → 1.2 | 1.2 → 1.2 |

In a new process, where the code for it also has to be compiled, the frame with a gradient takes 3.2 → 3.7, with an image 11.8 → 11.7 and with a clip by a path 16.5 → 16.6, as the median of 5 processes.

| One small picture on a new device | Until it is drawn | From the new renderer to the end of its `Dispose` |
| :--- | --: | --: |
| only colors | 36 → 37 | 104 → 51 |
| a gradient | 42 → 43 | 109 → 57 |
| an image | 67 → 68 | 137 → 84 |
| a clip by a path | 77 → 76 | 135 → 76 |
| all three | 74 → 73 | 137 → 73 |

- **The first version** created all pipelines in the background, one after the other. The first clip by a path then stopped an animation for 57 ms, because its pipelines were the last ones.
- **The first layer and the first use of a blend mode** create their pipelines in their frame, as before.
- **The next renderer on the same device** takes 0.7 ms for its picture, from the cache of the driver, before and after.

### Large transparent areas

A rectangle of whole pixels that is blended has a pipeline of its own from 512 × 512 pixels on. Its fragment shader is the one of opaque rectangles, which only has the paints. The inside of a rectangle with round or cut edges counts too, and so does a finished layer. The pipelines come from the background: until they are there, the ones for shapes draw the same pixels.

**The threshold** comes from `dotnet run -c Release -- areas` in the benchmark project. It draws 100 transparent rectangles with a small one after each, so that each large one interrupts a draw call. The time for one of them in µs:

| Size | The GPU saves, with a depth | without | The CPU pays, with a depth | without |
| :--- | --: | --: | --: | --: |
| 128 × 128 | 0.0 | −0.1 | 1.2 | 0.4 |
| 256 × 256 | 0.8 | 0.1 | 0.4 | 0.4 |
| 384 × 384 | 1.0 | 0.3 | 0.4 | 0.4 |
| 512 × 512 | 1.0 | 0.7 | 0.4 | 0.4 |
| 768 × 768 | 1.4 | 1.4 | 0.6 | 0.4 |
| 1024 × 1024 | 2.5 | 2.5 | 0.6 | 0.6 |
| 2048 × 2048 | 10.2 | 10.2 | 0.7 | 0.6 |

The GPU then needs 22 % less time for the largest ones: 47.1 → 36.9.

**`Nested layers`**, the four layers over the whole target, in ms of the GPU, before → after, as the fastest of 3 rounds: 1.043 → 0.960 if nothing changes, 1.011 → 0.937 if everything does, and 1.119 → 1.013 without a depth.

**The other scenes with a target of 3072 × 2048 pixels**, in ms of the GPU, before → after, as the median of 4 rounds in turns, with a steady clock:

| | With a depth, nothing changed | All changed | Without a depth |
| :--- | --: | --: | --: |
| Dashboard | 0.252 → 0.253 | 0.457 → 0.459 | 0.352 → 0.329 |
| List | 0.218 → 0.218 | 0.294 → 0.295 | 0.627 → 0.607 |
| Icons | 0.253 → 0.253 | 0.595 → 0.595 | 0.303 → 0.273 |
| Map | 0.607 → 0.609 | 0.922 → 0.923 | 0.752 → 0.738 |
| Moving shapes | 0.418 → 0.419 | 0.488 → 0.489 | 0.475 → 0.453 |
| Editor | 0.140 → 0.140 | 0.154 → 0.153 | 0.185 → 0.168 |
| Page | 0.240 → 0.241 | 0.246 → 0.244 | 0.285 → 0.263 |
| Fading rows | 0.382 → 0.383 | 0.463 → 0.464 | 0.471 → 0.463 |
| Small groups | 0.459 → 0.460 | 0.479 → 0.480 | 0.551 → 0.530 |

With a depth, the step changes nothing in these scenes: the opaque rectangles were already drawn this way. Without a depth, they are now too, and every round shows the gain.

**What is left of the gap in `Nested layers`:** pages with 8 bits for a color in place of 16-bit floats are not faster on this Mac: 0.98 against 0.96 if nothing changes, 0.95 against 0.93 if everything does, and 1.04 against 1.01 without a depth. On the RTX 4070 and the RX 7600 XT the scene takes 0.87 and 1.70 ms, against 0.32 to 0.38 and 0.47 to 0.74 with Skia, before this step. These GPUs may blend 16-bit floats at half the speed, so the test with 8 bits has to be repeated there.

**The CPU pays at most 0.4 % more instructions** in the scenes that have no such area, for the question how large each rectangle is. This is less than the noise of the time. The instructions of a frame, before → after, as the better of 2 rounds:

| | Without a profile | With a profile |
| :--- | --: | --: |
| Dashboard | 763,819 → 765,373 | 708,275 → 709,548 |
| List | 808,001 → 811,260 | 726,545 → 728,882 |
| Icons | 4,793,902 → 4,798,422 | 4,163,009 → 4,171,172 |
| Map | 4,652,388 → 4,654,702 | 4,286,271 → 4,288,905 |
| Moving shapes | 9,301,413 → 9,332,240 | 8,621,345 → 8,643,174 |
| Board | 5,386,992 → 5,405,636 | 4,857,166 → 4,876,395 |

### Shadows

- **A shadow is a paint** on a rectangle of whole pixels, so clips, blend modes, layers and the pattern against bands need nothing new for it. Its middle, where the color no longer changes, is a rectangle of one color, which uses the depth or the pipeline for large areas.
- **The formula:** the rows of the rectangle are parts of a normal distribution, and a sum of Gauss and Legendre with 7 nodes goes over the rows with corners. Beside a flat corner it goes over the columns. A pixel shows the average of its area, which is one more small blur.
- **A shadow reaches 3 standard deviations.** What is left there, 0.2 %, is taken from the whole curve, so that no edge can be seen.
- **An inner shadow** is what the shadow leaves of the color, in a clip with the shape.
- **Shadows have a pipeline of their own**, the one that can draw everything (`BlendWay.Effect`). A menu or a card in nearly every frame has a shadow, and its code must not make the shader of all other shapes larger. Only the edge of a shadow needs it, not its middle.

**Frames without shadows do not pay on the CPU.** The instructions of a frame, before → after, each case in a process of its own, as the better of 2 rounds:

| | Without a profile | With a profile |
| :--- | --: | --: |
| Dashboard | 765,380 → 765,399 | 709,861 → 709,778 |
| List | 811,258 → 811,303 | 729,087 → 729,177 |
| Icons | 4,798,159 → 4,800,467 | 4,186,073 → 4,171,836 |
| Map | 4,654,587 → 4,655,427 | 4,293,349 → 4,319,884 |
| Moving shapes | 9,330,959 → 9,324,817 | 8,610,273 → 8,644,108 |
| Board | 5,298,653 → 5,302,472 | 4,838,169 → 4,839,410 |

**One small shadow does not make the other shapes slower.** The time of the GPU in ms, as the median of 4 rounds in turns: without a shadow, with one of 200 × 100 pixels and the shader with shadows for all shapes, and with the pipeline of its own.

| | Without | One shader | Own pipeline | No depth: without | One shader | Own pipeline |
| :--- | --: | --: | --: | --: | --: | --: |
| Dashboard | 0.252 | 0.270 | 0.264 | 0.328 | 0.370 | 0.342 |
| List | 0.218 | 0.238 | 0.230 | 0.608 | 0.660 | 0.621 |
| Icons | 0.253 | 0.269 | 0.264 | 0.276 | 0.304 | 0.286 |
| Map | 0.610 | 0.654 | 0.619 | 0.737 | 0.806 | 0.753 |
| Editor | 0.141 | 0.163 | 0.162 | 0.168 | 0.196 | 0.189 |
| Page | 0.242 | 0.256 | 0.253 | 0.262 | 0.292 | 0.274 |

What is left of the difference is the shadow itself, with its change of the pipeline: 0.01 to 0.02 ms. `Editor` and `Page` with a depth take the same time both ways. All others gain in each round, and a frame without a shadow loses nothing.

**Skia is faster with many shadows on this Mac.** `Shadows` has 48 cards of 330 × 290 with two shadows each, and one of 1,472 × 1,050 pixels with a wide shadow, at 3,072 × 2,048 pixels. It takes 0.83 ms of the GPU in one pass, in three rounds that differ by 0.002. The whole frame, in ms, as the median and the range of its rounds:

| | First | Same | Scroll | Changed |
| :--- | --: | --: | --: | --: |
| XenoAtom | 0.92 (0.92-0.94) | 0.90 (0.89-0.91) | 0.89 (0.88-0.89) | 0.87 (0.85-0.89) |
| Skia Ganesh | 0.30 (0.29-0.35) | 0.25 (0.25-0.27) | 0.25 (0.25-0.27) | 5.66 (5.29-6.59) |
| Skia Graphite, 4 samples | 0.27 (0.26-0.27) | 0.23 (0.23-0.24) | 0.24 (0.24-0.24) | 0.24 (0.23-0.25) |

Skia keeps the blurred corners of a rounded rectangle in a texture and stretches what is between them, so a pixel is one read. Ours is exact for any radii and any matrix, and needs no texture. The step "The shader as a whole" of plan 10 does the same for the common case: a shadow with four equal corners and without a turn keeps one blurred corner in the atlas, and what is between is stretched. All others keep the formula.

### Blur, colors and backdrops

**Frames without them do not pay on the CPU.** The instructions of a frame, before → after, each case in a process of its own, as the better of 2 rounds:

| | Without a profile | With a profile |
| :--- | --: | --: |
| Dashboard | 765,235 → 766,177 | 708,794 → 710,511 |
| List | 811,155 → 812,492 | 728,420 → 730,899 |
| Icons | 4,797,148 → 4,802,003 | 4,180,855 → 4,190,692 |
| Map | 4,653,685 → 4,656,055 | 4,288,002 → 4,321,133 |
| Moving shapes | 9,322,735 → 9,342,810 | 8,642,585 → 8,664,522 |
| Board | 5,302,809 → 5,303,855 | 4,837,386 → 4,842,986 |

These are at most 0.8 % more. The cycles are between 2.8 % less and 1.6 % more, which is no more than two rounds of the same version differ by.

**Nor on the GPU.** The time in ms, before → after, as the fastest of 4 rounds in turns:

| | Dashboard | List | Icons | Map | Moving shapes | Editor | Page | Shadows |
| :--- | --: | --: | --: | --: | --: | --: | --: | --: |
| With a depth, nothing changed | 0.251 → 0.252 | 0.217 → 0.217 | 0.252 → 0.253 | 0.609 → 0.609 | 0.415 → 0.416 | 0.140 → 0.140 | 0.241 → 0.240 | 0.862 → 0.857 |
| With a depth, all changed | 0.456 → 0.455 | 0.295 → 0.294 | 0.594 → 0.595 | 0.921 → 0.930 | 0.487 → 0.489 | 0.155 → 0.151 | 0.244 → 0.243 | 0.821 → 0.815 |
| Without a depth | 0.327 → 0.327 | 0.610 → 0.613 | 0.276 → 0.273 | 0.739 → 0.738 | 0.455 → 0.454 | 0.166 → 0.167 | 0.261 → 0.261 | 1.731 → 1.727 |

**Plain layers took up to 11 % longer at first**, though they have no filter. The shader asked for `kind >= PaintLayer`, and the compiler did not see that the code before it had already asked for `kind == PaintLayer`. Now only the pipeline of the effects asks for a layer with a filter. The time in ms, before the blur → now, as the fastest of 5 rounds in turns:

| | Fading rows | Small groups |
| :--- | --: | --: |
| With a depth, nothing changed | 0.378 → 0.378 | 0.454 → 0.449 |
| With a depth, all changed | 0.461 → 0.463 | 0.479 → 0.478 |
| Without a depth | 0.460 → 0.460 | 0.517 → 0.525 |

**The scenes with a blur.** `Soft icons` has 200 icons, each with a soft shadow of its shape. In `Blurred window`, the dashboard behind a dialog has a wide blur, and in `Glass cards` it lies behind 6 cards of frosted glass. The time of the GPU in ms, as the fastest of 3 rounds:

| | Soft icons | Blurred window | Glass cards |
| :--- | --: | --: | --: |
| Passes | 5 | 7 | 7 |
| With a depth, nothing changed | 0.582 | 0.952 | 1.149 |
| With a depth, all changed | 0.648 | 1.094 | 1.359 |
| Without a depth | 0.643 | 1.075 | 1.152 |

The whole frame in ms until the GPU is done, as the median and the range of its rounds:

| | Blurred window, same | Blurred window, changed | Glass cards, same | Glass cards, changed |
| :--- | --: | --: | --: | --: |
| XenoAtom | 1.02 (1.01-1.02) | 1.24 (1.23-1.25) | 1.21 (1.20-1.22) | 1.47 (1.43-1.52) |
| Skia Graphite, 4 samples | 0.48 (0.47-0.48) | 0.49 (0.48-0.50) | 0.66 (0.65-0.69) | 0.69 (0.67-0.70) |

Graphite with 4 samples needs about half of our time, for [reasons below](#the-blur-next-to-graphite). Ganesh takes 0.85 and 1.11 ms when nothing changes, and 8.38 and 8.63 ms when all changed. Graphite with exact edges takes 8.35 to 8.80 ms in all four cases. `Soft icons` has no numbers of Skia: it did not finish in a minute.

**These 8.4 to 8.8 ms are work of the processor, not a wait for the display**, though a frame at 120 Hz takes nearly as long. The threads are busy for the whole time, the GPU needs a small part of it, and half the size takes less. The dashboard, which is in both scenes, costs the same alone. In ms for a frame, of 10 in a row without a wait between them:

| | Until the GPU is done | Processor, all threads | GPU alone | At half the size |
| :--- | --: | --: | --: | --: |
| Ganesh, all changed: Dashboard | 8.19 | 8.39 | 1.02 | 1.42 |
| Ganesh, all changed: Blurred window | 8.20 | 8.41 | 1.22 | 1.51 |
| Ganesh, all changed: Glass cards | 8.42 | 8.88 | 1.28 | 1.67 |
| Graphite with exact edges, nothing changed: Dashboard | 8.93 | 9.13 | 0.61 | 5.66 |
| Graphite with exact edges, nothing changed: Blurred window | 8.45 | 8.40 | 1.42 | 5.62 |
| Graphite with exact edges, nothing changed: Glass cards | 8.97 | 9.15 | 1.13 | 5.80 |

A profiler finds the thread at work in all samples, mostly in the same few loops of the library for both. It has no names of functions, but this is most likely where Skia fills the coverage of paths on the processor: Ganesh for paths that have changed, and Graphite with exact edges for all of them in each frame.

### The blur next to Graphite

Graphite with 4 samples is faster, and ours is more exact. The time of a frame on the GPU in ms, as the median of 4 rounds in turns, and the largest mean error of a block of 8 × 8 pixels, in steps of 255:

| Time | XenoAtom | Graphite |
| :--- | --: | --: |
| Blurred window | 1.04 | 0.67 |
| Dashboard, blurred as a whole | 1.23 | 0.67 |
| Glass cards | 1.49 | 0.83 |
| One color, blurred as a whole | 0.94 | 0.42 |

| Error, for a standard deviation of | 3 | 10 | 24 | 40 |
| :--- | --: | --: | --: | --: |
| Sharp edges, XenoAtom | 0.19 | 0.37 | 0.38 | 0.35 |
| Sharp edges, Graphite | 0.80 | 2.71 | 3.76 | 2.97 |
| Dashboard, XenoAtom | 0.23 | 0.25 | 0.30 | 0.30 |
| Dashboard, Graphite | 0.65 | 2.61 | 3.48 | 3.32 |

Both draw the same area with the same deviation. The reference is an exact normal distribution over the picture without a blur, which has floats for ours. Skia only gave us 8 bits, so on the dashboard, a part of its error can come from them: ours seemed to have 0.9 with such a reference. The mean error of all pixels is about the same for both.

These are the passes of `Blurred window`: 0.32 ms for the content, 0.15, 0.08 and 0.06 for three halvings, 0.06 for the rows, 0.07 for the columns, and about 0.30 for the last one, which covers the whole target. What was tried to save time, each in turns with the version of today:

| | Blurred window | One color | |
| :--- | --: | --: | :--- |
| Content with half the size | 1.04 → 0.74 | 0.94 → 0.77 | [Shapes that share an edge](#the-blur) let the background through |
| One read for a pixel of the last pass | 1.04 → 0.97 | 0.94 → 0.84 | A detail of one pixel is wrong by up to 3.2 steps, with a kink at each pixel of the small copy |
| No pattern against bands | 1.04 → 0.98 | 0.94 → 0.87 | Bands |
| Pages with 8 bits | 1.04 → 1.00 | 0.94 → 0.92 | Too few steps for dark colors in linear light |
| Passes without a depth | 1.04 → 1.04 | 0.94 → 0.92 | No gain |
| Two halvings in one pass | 1.04 → 1.17 | 0.94 → 1.05 | Slower: 0.31 ms in place of 0.23 |
| Only the used part of a page as the area of a pass | 1.04 → 1.08 | 0.94 → 1.03 | Slower |
| Pages of the exact size, 3074 × 2050 in place of 4096 × 2560 | 1.04 → 1.00 | 0.92 → 0.88 | [Lavapipe needs lengths of $2^i + 2^j$](#in-the-frame), and a window that changes its size would need new pages all the time |

**So the blur stays as it is.** What saves much can be seen in the picture. The one gain that cannot be seen is the exact size of the pages: 4 % in these two scenes, 10 % for the blurred dashboard, and none in all rounds for `Glass cards`. That is too little for what it costs. All this was measured on an Apple M4 Pro, where Vulkan runs over Metal and Skia uses Metal itself. The run on Windows checks it.

### The review

A second model reviewed the code in a worktree of its own, and wrote a failing test for each fault that it found. I checked each one: all ten were right, and none was in the design.

- **Partial redraws:** an empty `ClipOut` and a clip by an empty path have no shape, but the comparison of two frames read one. It threw, or compared the numbers of another shape.
- **The recorder:** a layer that is not drawn left its data in the picture. Its images stayed alive, and its depth could make a later picture too deep to be drawn.
- **Extreme numbers:** radial gradients, blurs and shadows used squares, which are 0 or infinite for very small or large numbers. They use `double.Hypot` now.
- **Colors outside of sRGB:** in a target with floats, `Multiply` gave other numbers below 0 where the GPU blends with two sources than in the shader and on the CPU. `Multiply`, `Darken`, `Lighten` and `Difference` keep such numbers now on all ways, and one test compares all 28 modes. In targets from 0 to 1, the bytes of 640 random pictures stayed the same.
- **The color of a layer:** an alpha above 1 made transparent pixels opaque. It counts as 1.
- **The largest target:** a color matrix without a blur lost the last pixels to a border that it does not need.
- **Clips:** a clip by a path counted all shapes around it, also those that cannot cut its pixels. So the 65th clip hid everything, even if it changed nothing.
- **Seamless layers:** after a backdrop without room for its steps, the shapes had seams.
- **Memory:** the page of a layer that is one pixel wide or high was created again in each frame.

The second round read these fixes, and found two more faults:

- **`Multiply`** divided both colors by their alphas, so a huge color that is nearly transparent became infinite. The alphas cancel out, so now it works without them, as the blending with two sources does.
- **A layer without pixels** still kept the numbers of its color matrix in the picture.

What I changed in its solutions:

- **Colors outside of sRGB:** it only changed `Multiply`. The other three modes need the same.
- **Shadows:** it added a second formula for extreme numbers. Now one formula is there for all.

A frame is built with the same number of instructions as before the review, in all 11 scenes that were counted (within 1.1 %, and 0.1 % without the optimizations by a profile). To record a layer takes up to 3 ns more, 8 ns with an opacity of 1, and 11 ns if nobody sees it, because the recorder remembers what it had before the layer. Without layers, nothing changed.

## Not in this plan

Shaders written by users, 3D transforms with perspective, meshes. Leave no trap for them, but build nothing.
