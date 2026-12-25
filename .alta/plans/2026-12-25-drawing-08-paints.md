---
title: "Drawing 8: paints, clips, layers and effects"
status: in-progress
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

Two different shapes that share an edge leave a line of the background between them: half covered twice shows a quarter of it. Clips do not help, and neither does a better coverage. For drawings of documents and maps, a group can be drawn with joined edges: `recorder.Layer` with an option that gives it a target with 8 or 16 samples, where each shape writes only the samples it covers. The default stays without. The test moves a shared edge over a background with a strong contrast.

## Layers

`recorder.Layer(bounds, options)` with opacity, blend mode, mask and filters. Removed when it changes nothing: one shape with an opacity multiplies its paint. Layers come from a pool of textures, and one texture holds several small layers. The schedule draws layers before the target that uses them, so the target is not left and entered again. The exception is a layer that reads what is below it: it needs the draws before it, and nothing that comes after. Gradients get their pattern against bands only in the last target: in a layer that is blurred or scaled, they would get it twice.

## Blend modes

The type is `BlendMode` of the primitives: the paintings of glyphs have the same modes. They always blend in linear light, whatever a layer chooses. `ReferenceGlyphPainter` in the test helpers has the Porter-Duff modes, `Plus`, `Multiply` and `SoftLight`, and gets the others here.

Coverage and blending are two things: with a coverage $c$, a source $S$ and the pixels below $D$, the result is $(1-c)\,D + c\,B(S,D)$. For source-over this is the same as a paint with less alpha, for others it is not: `Clear` with half coverage leaves half of the pixels below. The docs say for each mode whether it also acts outside of the shape. Porter-Duff modes use the hardware where factors for this exist (with two sources if needed). The 16 modes of CSS need the pixels below: copy only the area of the layer first. Not every target can be copied, a swapchain image may not. The schedule knows this before it records, and draws such a frame into a working target. `VK_KHR_dynamic_rendering_local_read` is a later improvement, if the measurement asks for it. In linear light, the CSS modes look different from a browser: the docs show it, and encoded blending gives the look of the web.

## Effects

- **Shadows** of rectangles and rounded rectangles by a formula, without a layer, outside and inside. This is most of the shadows of an interface.
- **Blur** of a layer, with a quality that does not flicker when the radius is animated: a chain of smaller sizes. Blur of what is below (backdrop): it takes a copy of what was drawn before it, never of what comes later, although opaque parts are drawn first.
- Drop shadow of any shape, color matrix, opacity masks by alpha and by luminance.

## Steps

- [x] **The base for paints that are not one color**, first and on its own, because plan 7 builds `ImagePattern` on it. A `Paint` stays a small value: a color, or a reference to an object that never changes. A frame has a table of paints beside the one of draws, and the shader gets the color of a pixel from the paint and its matrix. A shape with one color costs no more than before, on the CPU and on the GPU: the scenes of plan 4 prove it. The linear gradient with two stops is the first user. Merge it before the other gradients.
- [x] Gradients, with golden images of the reference and a comparison with Skia.
- [x] Dithering of gradients against bands on targets with 8 bits.
- [ ] Clips by a path, with the case of the shared edge first as a test.
- [ ] The schedule for layers, the pool, opacity. A layer is only removed when the result is proven to be the same.
- [ ] Groups with joined edges.
- [ ] Blend modes and masks, each with half-covered edges.
- [ ] The other 12 blend modes in `ReferenceGlyphPainter`. The list `Graphs` in `PaintingTests` of `XenoAtom.Drawing.Text.Tests` leaves them out until then: remove that condition, so that the graphs of fonts are compared with all modes.
- [ ] Shadows by formula, blur, backdrop blur, color matrix.
- [ ] Scenes with many clips and many layers join the scenes of plan 4. The number of changes of the render target per frame is part of their result.
- [ ] A list of the features of Skia (the readme of Strike2D has one): each is there, or refused with a reason in the docs.
- [ ] `doc/paints.md` and `doc/layers.md` with pictures, and the review.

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
- **What it costs** on an Apple M4 Pro, in ns per pixel (`paints --time`, two rounds that differ by 0.001 at most, with the pattern against bands): one color 0.021, two colors 0.055, 8 stops 0.069, 32 stops 0.078, 256 stops 0.089. With 8 stops, a radial gradient takes 0.084 and a sweep 0.083. So 8 stops on a whole target of 1920 × 1080 take 0.14 ms.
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
- **It costs** 6 to 15 % of the pixels of a gradient (two rounds in turns, alone on the computer): two colors take 0.055 ns instead of 0.048, 8 stops 0.069 instead of 0.064, and a radial gradient with 8 stops 0.084 instead of 0.074. One color costs the same as before.
- **Stops are one list and no `params`**, because `new(0, a), new(1, b)` could also be the two colors or the two angles of another constructor.

## Not in this plan

Shaders written by users, 3D transforms with perspective, meshes. Leave no trap for them, but build nothing.
