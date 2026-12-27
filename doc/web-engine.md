# Drawing a web page

A browser engine resolves CSS, lays out boxes and lines, orders stacking contexts and runs the clocks. In painting order, give the shapes, paints, glyphs and images to a [`PictureRecorder`](drawing.md). Its `Finish()` returns a `Picture` that a renderer can draw [with Vulkan](vulkan.md) or [in memory](cpu.md).

[Find a CSS property, SVG feature or canvas call](#from-a-specification-to-a-call).

## What to keep

Give a box its own picture when it moves or changes independently of its neighbors. An article can keep a heading and its paragraphs together while the fixed toolbar has a picture of its own. In a long table, group rows so that the renderer can skip the ones outside the viewport without visiting every cell.

Record the parts once, including both appearances of a button that changes color on hover. Each frame needs only a short recording to put those pictures together.

```csharp
static void Arrange(PictureRecorder frame, Picture article, Picture toolbar,
    Picture normal, Picture hot, double scrollY, bool isOver, double opacity)
{
    frame.Clear();
    using (frame.Clip(new RectF64(0, 48, 800, 600)))
    {
        frame.Draw(article, Matrix3x2F64.CreateTranslation(0, 48 - scrollY));
    }
    frame.Draw(toolbar);
    using (frame.Layer(opacity))
    {
        frame.Draw(isOver ? hot : normal, Matrix3x2F64.CreateTranslation(740, 8));
    }
}
```

Record in CSS pixels and put the device scale and page zoom in `RenderOptions.Transform`. In the example the clip stays in place while the article moves. A [layer](layers.md) gives the button as a whole its opacity, even where its parts overlap. `Draw` alone shares the destination with the rest of the frame.

Keep a picture through a change in transform, opacity or [filter parameters](effects.md#numbers-that-move). Record it again when the contents change, for instance when a different line break changes the glyphs.

[`RedrawHistory.Update`](redraw.md) compares whole frames. Moving a picture changes both its old and new bounds, while replacing it in place can change just a few draws. A blur extends the affected area and a backdrop can change when something below it changes.

Skip the frame if `HasChanges` is false. For a retained target use a `Background` and ask `GetArea` for the changes since that target was last shown. Pass `Area` to `Render`, along with `History` if another thread replaces images. Call `EndFrame(result)` only after showing the frame, and `Invalidate` when a resize or device loss discards its pixels.

### When to keep pixels

Drawing visible pictures again is a good starting point because whole-pixel moves reuse prepared paths. For a costly section that stays at one scale, try a [`PictureImage`](images.md#a-picture-as-an-image). Its fixed resolution can soften text as it moves. Keep glass and blends that depend on the page behind them outside the image because the image starts on transparent pixels.

**Three pages that scroll**, with 3072 × 2048 pixels on an Apple M4 Pro:

- **With a GPU,** drawing all visible pictures again took 0.5 to 0.8 ms for the processor and the GPU together. Rows of kept pixels needed 30 MiB and saved half a millisecond at most.
- **Without a GPU,** drawing again took 0.4 to 3.5 ms with 8 threads, and 2 to 25 ms with one. Kept rows made a shop with many scaled photos almost seven times as fast. They made an article take more than twice as long, and gained nothing for a feed under a glass bar.

So keep pixels only without a GPU, and only for parts with many scaled images.

## Colors and ordering

Use `BlendSpace.EncodedSrgb` for the usual web page. Draw the page ground first so that a blend can see it, since `RenderOptions.Background` clears old pixels outside the picture's blend group. For `background-blend-mode`, draw the backgrounds together in an isolated layer, starting with the last one listed.

[Colors](primitives.md#colors) still hold linear light. Both enlargement and reduction of images filter linear light multiplied by alpha. Browsers often filter the encoded numbers, so colors along enlarged edges differ. [CSS Images](https://drafts.csswg.org/css-images-3/#the-image-rendering) leaves the smooth filter open.

Apply an element’s effects in [CSS order](https://www.w3.org/TR/css-masking-1/#placement). Filter the painted group, clip the result, apply the mask, then set the opacity of the whole. For example, put a circular `Clip` **around** the blurred layer so that the edge of the circle stays sharp.

Choose `BlendSpace` on each [filter step](effects.md#several-steps) because CSS functions work in encoded sRGB while SVG primitives default to linear light.

Choose [gradient interpolation](paints.md#how-colors-are-mixed) independently of blending. In the absence of an explicit space use `ColorSpace.EncodedSrgb` when all stops use legacy sRGB colors, and `Oklab` otherwise. Set [`Gamut`](paints.md#fitting-the-colors-to-a-screen) for the destination.

Give `MiddleOffset` the absolute position of the hint. A hint one quarter of the way between two stops puts the half mix there. For a relative hint $0<h<1$, the fraction $p$ of the distance between the stops gives the second color a weight of $p^{\log(0.5)/\log(h)}$.

### Inputs that need a translation

| Input | What to draw |
| --- | --- |
| `box-shadow`, `text-shadow` or canvas `shadowBlur` of 8 | Pass 8 to get a standard deviation of 4. Use `ClipOut` to hide the outer shadow under a transparent box. |
| CSS `blur(8px)`, `drop-shadow` with blur 8 or SVG `stdDeviation="8"` | Pass 16 because these lengths already name the standard deviation. |
| CSS `conic-gradient` with no angle | Start at $-\pi/2$ because a sweep and canvas `createConicGradient` start on the right at zero. |
| `radial-gradient(ellipse closest-side at left center, red, blue 20px)` | Passing a zero radius gives solid blue and loses the red band along the left edge. Use horizontal distance from the center, mirrored on the other side, so the band still runs for 20 pixels. |
| Canvas line of length zero | Remove empty segments before stroking or `Stroke` can draw a cap, as SVG requires. Keep zero dashes in a dotted line. |
| Canvas gradient with identical endpoints or circles, or a radial gradient under a singular transform | Use transparent black because the direct gradient would give its last stop. Still composite it for `copy`. |
| Canvas `no-repeat` or one-axis repetition | `ImageTile.None` alone can give the wrong edge color because even a single tile samples the opposite edge when filtered. Use `Repeat` on both axes and clip the source to one tile on each nonrepeating axis before applying filters and shadows. |
| Canvas `NaN` | Ignore a path command with a nonfinite unrestricted argument or one bad point can hide the whole path. Restricted numbers such as gradient coordinates throw at Web IDL conversion. |

A zero-radius circle still uses radial distance for absolute stops. An ellipse with only its height zero takes the last color, or the mean for a repeating gradient.

When a linear or radial gradient repeats within less than one pixel, Drawing takes the mean along the curve in the blend space. With a hint or another interpolation space this can differ from [the CSS mean](https://drafts.csswg.org/css-images-3/#repeating-gradients). For zero period, space the stops evenly first and draw a solid fill using that mean. For positions $x_i$ and premultiplied sRGBA vectors $c_i$, the CSS mean is

$$
\frac{\sum_{i=0}^{n-1} (x_{i+1}-x_i)(c_i+c_{i+1})}{2(x_n-x_0)}.
$$

Red, white and blue at the same offset give 75% red, 50% green and 75% blue. A gradient of length zero by itself would give blue.

## Borders and decorations

CSS lets the engine choose dash lengths, dot spacing, relief colors and the shape of a wave.

For a raised border, shade the bottom and right by mixing a third of black into the base color in encoded sRGB. For a dark base, lighten the top and left with white instead so that even a black border shows relief. Reverse the shading for a sunken border, or draw two bands with opposite shading for a ridge or groove.

To center a dash at each corner, fit a whole number of periods to the path between the corner bisectors. Start with a dash and a gap of three widths each, or a dot every two widths. Keep the stroke because it copies the array.

```csharp
// A side of length 150, with the centers of dashes at its ends
double length = 150;
double width = 4;
double period = length / Math.Max(1, Math.Round(length / (6 * width)));
var dashes = new Stroke(width) { Dashes = [period / 2, period / 2], DashOffset = period / 4 };
recorder.StrokeLine(new(0, 2), new(length, 2), dashes, Colors.Teal);

period = length / Math.Max(1, Math.Round(length / (2 * width)));
var dots = new Stroke(width) { Cap = LineCap.Round, Dashes = [0, period] };
recorder.StrokeLine(new(0, 12), new(length, 12), dots, Colors.Teal);
```

Build one wave from pairs of quadratic curves and reuse it across lines. Clip the last period to the run and cut out the [ink of descenders](text-lines.md#lines-below-the-text) so the wave continues in phase across each gap.

```csharp
var builder = new PathBuilder().MoveTo(new(0, 0));
for (var x = 0; x < 320; x += 8)
{
    builder.QuadraticTo(new(x + 2, -3), new(x + 4, 0));
    builder.QuadraticTo(new(x + 6, 3), new(x + 8, 0));
}
var wave = builder.Build();
using (recorder.Clip(new RectF64(0, 16, 317, 24)))
{
    recorder.Stroke(wave, new Stroke(1), Colors.Teal, Matrix3x2F64.CreateTranslation(0, 20));
}
```

These are median times for 15 warm frames on one Apple M4 Pro thread at 1600 × 1000 in encoded sRGB. Check the edges when choosing a faster method because the two can draw them differently.

| Case | What to try |
| --- | --- |
| 10,000 table cells | Join solid rules where the table model allows. A shared grid took 2.61 ms, separate outlines 7.86 ms and dashed outlines 17.78 ms. |
| 50 `round` border image strips | One `ImagePattern` per strip took 3.53 ms, compared with 5.71 ms for drawing 193 separate tiles per strip. |
| 50 lines with a gradient | Painting the glyphs directly took 4.30 ms, compared with 15.60 ms for clipping by their outlines. |
| 50 waves of 1600 pixels | Reuse one path and skip invisible lines. Recording took 0.002 ms but drawing took 9.56 ms. |
| 50 isolated rows | With no blend the rows took 0.30 ms, the same as flat rows. A multiply in each row brought this to 4.13 ms. |

## Fonts and lines

Use `FontStyleRange.FindBest` to match `@font-face` rules before loading the files. Load each [web font](fonts.md#fonts-of-web-pages) once with a bound on unpacked bytes. If a font arrives after fallback text was shown, check line breaks again before replacing the affected pictures.

Use [lines of your own](text-lines.md) to apply CSS rules to the break opportunities from `TextAnalysis`. Give `TextShaper.Shape` enough context for letters to stay joined across a soft wrap. Break that context at [shaping boundaries](https://drafts.csswg.org/css-text-3/#boundary-shaping) such as bidi isolation or a nonzero inline border, margin or padding. Choose fallback fonts for missing clusters and check the width again after `TextShaper.Cut` because it can reshape a ligature.

Keep the mapping from transformed text to DOM offsets for selection. Divide the selected range among visual runs and fill a rectangle for each part. Drawing the same glyphs in the selection color inside those clips works even when a selection ends inside a ligature. At a change of direction, keep both caret positions for the same offset. For simple controls [`TextLayout`](text.md#an-editor) gives the rectangles and carets directly.

On macOS, the weight of Inter matched Edge with `-webkit-font-smoothing: antialiased`, while the system default gave [thicker stems](known-issues.md#what-can-be-added).

## Images and video

Record an [`ImageSlot`](images.md#images-that-are-replaced) of the expected size so a preview can give way to the full image without a new picture. Record the affected boxes again if the natural size changes layout.

- For `loading=lazy` ask [`VisibleImages`](images.md#loading-only-what-is-visible) about the viewport plus a margin. It can include covered images, and when `IsComplete` is false the engine should fall back to layout bounds.
- Feed chunks to [`BitmapDecoder.Update`](image-files.md#files-that-arrive-in-parts) and publish the available pixels with `slot.SetContent(target, result.Available)`. Patterns and nine slices need a complete tile.
- Schedule animated frames using the file's delays and loop count. Alternate two buffers so the decoder can write one while the renderer reads the other.
- Give [`VideoImage`](images.md#video) the decoder's planes and use `VideoConverter` for a CPU fallback. When the size or format changes, replace the image in the slot. The engine sets playback time and honors the display aspect and orientation.
- For HDR use [`GainMapImage` or a bitmap with a known peak](images.md#gain-maps-and-hdr-roll-off). Set [`OutputColor`](rendering.md#wide-gamut-and-hdr) for the actual screen. Its headroom is a ratio, so two stops above white give a ratio of four. `MaxHeadroom` can lower the limit for an image.

## A canvas in a window or a worker

The default HTML canvas has 300 by 150 pixels even if CSS stretches it to another size. Give each 2D context a [`DrawingSurface`](surfaces.md) and keep the path, transform, clip and saved states in the engine.

Send only new commands on a flush, keeping each group together. After a successful flush, clear the recorder and reopen active clips for the next batch.

```csharp
var cpu = new BitmapRenderer();
var settings = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb };
using var canvas = cpu.CreateSurface(new Size32(300, 150), settings);
var page = new PictureRecorder();
page.DrawImage(canvas.View, new RectF64(0, 0, 300, 150));
var content = page.Finish();

var batch = new PictureRecorder();
batch.FillRect(new RectF64(0, 0, 40, 40), Colors.Teal);
var result = canvas.Render(batch);
if (result.IsComplete)
{
    batch.Clear();
    var target = new WritableBitmap(canvas.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
    cpu.Render(target, content, new RenderOptions { Background = Colors.White });
}
```

Draw the live view to see later writes, or take `Snapshot()` to keep a copy, including when a canvas draws itself. A worker can hand off a snapshot for a compatible renderer on the same device, or copy pixels with `BeginRead`. Keep the snapshot alive until the last render that reads it and use each renderer and surface on only one thread at a time. Check the canvas's origin-clean flag before exposing pixels.

## Threads, processes and limits

Record separate subtrees on separate threads, with a recorder and shaper per thread. Share finished pictures and immutable resources, and coordinate writes to live pixels through slots.

To [send pictures to another process](processes.md), keep one `PictureWriter` and `PictureLoader` per page. The loader checks commands, resource references, sizes and nesting. It keeps the same objects across frames so that scrolling can reuse textures and paths. The engine frames the messages and decides which external images each page can use.

Draw each page, and each frame of another site in it, [with a limit for its work](rendering.md#pictures-of-strangers). Even a small picture can take a long time to draw if it draws the same child twice at every level. What the engine itself draws after the page is always there. What it draws below a picture with a limit is not counted. In a layer of its own, the backdrops of the picture only see the picture, as a frame of another site must.

Set `PictureLoader.MaxBytes` to limit memory while loading. Also limit [image decoding](image-files.md#files-that-you-do-not-trust) and font expansion. The host can end an unresponsive process that runs untrusted page code or [shapes untrusted fonts](known-issues.md#fonts-and-text).

Check [`RenderResult`](rendering.md#when-something-is-missing) for omissions and reduced quality. When [a device is lost](vulkan.md#when-the-device-is-lost), stop all windows and workers that use it before replacing the device and its resources. Restore canvas content or signal context loss, then invalidate each redraw history. Pictures backed by CPU resources survive. A page can trigger the same loss again. On the first retry, lower `maxWork` for that page in `PictureRecorder.Draw`. If it loses the device a second time, stop drawing the page.

## Printing

Lay out the print style with the printer's available area and page breaks. Render an opaque bitmap per page at printer density, within [bitmap limits](images.md#pixels). A CSS inch has 96 units, so a US Letter page at 300 dots per inch takes 2550 by 3300 pixels.

```csharp
var print = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(300.0 / 96),
    BlendSpace = BlendSpace.EncodedSrgb,
};
var letter = picture.ToBitmap(new(2550, 3300), print);
```

## From a specification to a call

**Call** means one operation once the engine has resolved the values. **Few** gives a recipe. **Engine** means the decision belongs to layout, style or timing. **Missing** names a limitation. The last column links to tests of the drawing operations. Draft features can change.

[Boxes and images](#backgrounds-borders-and-images) · [Colors](#color-and-light) · [Masks and blending](#shapes-masks-and-compositing) · [Filters](#filters) · [Transforms](#transforms-and-motion) · [Text](#fonts-text-and-writing) · [Decorations](#inline-layout-decorations-ruby-and-lists) · [Interaction](#interaction-and-overflow) · [Animation and pages](#animation-containment-and-pages) · [SVG](#svg-2) · [Canvas](#canvas-2d-and-path2d) · [Offscreen and HTML](#offscreen-canvas-bitmaps-and-html)


### Backgrounds, borders and images

[css-backgrounds-3](https://drafts.csswg.org/css-backgrounds-3/) · [css-backgrounds-4](https://drafts.csswg.org/css-backgrounds-4/) · [css-borders-4](https://drafts.csswg.org/css-borders-4/) · [css-images-3](https://drafts.csswg.org/css-images-3/) · [css-images-4](https://drafts.csswg.org/css-images-4/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `background-color`, `background-image`, `background` | Few | `FillRect` or `FillRoundedRect`, then `DrawImage` or a gradient. Draw the last layer first and clip the color to the same edge. | [ImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ImageRenderingTests.cs) |
| `background-attachment`, `background-position`, `background-origin`, `background-size`, `background-position-x`, `background-position-y`, `background-position-inline`, `background-position-block` | Engine | Choose the positioning box, size and scroll matrix. A percentage moves through the space left after sizing. | — |
| `background-clip`, rounded overflow | Few | For `border-area`, mask with the painted border including its gaps, ignoring border color transparency. Use `Clip` and `IsCutOnce` for overlapping draws at a round edge. | [ClipRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ClipRenderingTests.cs), [LayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerRenderingTests.cs) |
| `background-clip: text` | Few | Use `DrawGlyphs` with a paint for one simple run. Otherwise mask with `DestinationIn` inside the border box, including decorations, emphasis and eligible descendants. Combine with `border-area` by union. | [GlyphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GlyphRenderingTests.cs), [ColorGlyph](../src/XenoAtom.Drawing.Vulkan.Tests/ColorGlyphTests.cs) |
| `background-repeat`, `background-repeat-x`, `background-repeat-y`, `background-repeat-block`, `background-repeat-inline` | Few | For `round`, fit the nearest positive number of tiles with `ImagePattern.Transform` and repeat on `TileX` or `TileY`. When only one axis rounds, rescale an `auto` size on the other to preserve aspect ratio. For `space`, pin the end tiles if two fit, otherwise use `background-position`. | [ImagePattern](../src/XenoAtom.Drawing.Tests/Paints/ImagePatternTests.cs) |
| `border`, `border-color`, `border-width`, `border-style`, `border-radius` and their physical and logical longhands | Few | `RoundedRectF64` reduces all radii by one factor to fit the box. Use `ClipOut` on the inner box and fill the outer one. Divide unequal sides at corners in an `IsSeamless` layer. | [ShapeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ShapeRenderingTests.cs), [SeamlessLayer](../src/XenoAtom.Drawing.Vulkan.Tests/SeamlessLayerTests.cs) |
| `solid`, `double`, `inset`, `outset`, `groove`, `ridge`, `none`, `hidden` | Few | Fill one ring or two with a gap for `double`. Use [opposite shades](#borders-and-decorations) for relief and omit hidden edges. | [ShapeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ShapeRenderingTests.cs) |
| `dotted`, `dashed` | Few | Measure each side to the corner bisectors with `PathMeasure`. Set `DashOffset` to half a dash, or use round caps on zero dashes for [dots](#borders-and-decorations). | [PathMeasure](../src/XenoAtom.Drawing.Primitives.Tests/PathMeasureTests.cs), [PathStroker](../src/XenoAtom.Drawing.Primitives.Tests/PathStrokerTests.cs) |
| `corner-shape`, `corner`, `border-shape`, `border-limit`, `border-clip` and their longhands | Few | Build corner curves or cut segments in a `PathBuilder`. Use `Fill`, `Clip` and `Stroke`. The engine fits the curves and decides which edges meet. | [PathBuilder](../src/XenoAtom.Drawing.Primitives.Tests/PathBuilderTests.cs), [PathRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PathRenderingTests.cs) |
| `border-image-source`, `border-image-slice`, `border-image-width`, `border-image-outset`, `border-image-repeat`, `border-image` | Few | Use `DrawImage` for corners and stretched slices, and `ImagePattern.Source` on repeated edges. Center `repeat` and fit `round` as above. For `space`, include equal gaps at both ends. Paint the center only for `fill`. | [ImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ImageRenderingTests.cs), [ImagePattern](../src/XenoAtom.Drawing.Tests/Paints/ImagePatternTests.cs) |
| `box-shadow`, `box-shadow-color`, `box-shadow-offset`, `box-shadow-blur`, `box-shadow-spread`, `box-shadow-position` | Few | Paint shadows back to front with `DrawShadow`, using `ClipOut` on the border box for outer shadows. For inset shadows use `IsInner` on the padding box after the background. | [ShadowRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ShadowRenderingTests.cs), [ShadowRecording](../src/XenoAtom.Drawing.Tests/Pictures/ShadowRecordingTests.cs) |
| `image()`, `image-set()`, `element()`, `image-resolution`, `object-fit`, `object-position` | Engine | Choose a source and density. Resolve intrinsic size, aspect ratio, crop and position. Render an element to a `PictureImage`. | [PictureImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PictureImageRenderingTests.cs) |
| `image-orientation`, `image-rendering` | Few | Use the decoder orientation or `IgnoreOrientation`. Apply a matrix for turns and flips. `DrawImage` with `ImageFilter.Pixelated` for the nearest whole multiple then smoothing, `Nearest` for sharp sampling. | [ImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ImageRenderingTests.cs), [BitmapDecoder](../src/XenoAtom.Drawing.Tests/Bitmaps/BitmapDecoderTests.cs) |
| `cross-fade()` | Few | Isolate in `Layer(1)`. Give each image its share of opacity and add the contributions with `BlendMode.Plus`. | [BlendModeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/BlendModeRenderingTests.cs) |
| `linear-gradient`, `radial-gradient` | Few | `LinearGradient` from projected extreme corners. `RadialGradient` from center to radius, scaled by `Transform` for an ellipse. Resolve stop lengths in that space. | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| `closest-side` with zero radius | Engine | Resolve absolute lengths before applying the [zero-radius rules](#inputs-that-need-a-translation). | — |
| `conic-gradient` | Call | `SweepGradient` starts on the right, clockwise. Subtract a quarter turn from the CSS angle. Keep the effects of stops outside the turn. | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| `repeating-linear-gradient`, `repeating-radial-gradient`, `repeating-conic-gradient` | Few | Scale to one period, normalize the stops and use `GradientSpread.Repeat`. Preserve the start phase. Expand conic stops across the original turn if the period leaves a partial copy. | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| Color stops, hints | Call | `GradientStop.MiddleOffset` is the absolute position of the half mix. Expand double stops, fix decreasing positions and distribute omitted ones first. | [GradientPieces](../src/XenoAtom.Drawing.Tests/Rendering/GradientPiecesTests.cs) |

### Color and light

[css-color-4](https://drafts.csswg.org/css-color-4/) · [css-color-5](https://drafts.csswg.org/css-color-5/) · [css-color-hdr-1](https://drafts.csswg.org/css-color-hdr-1/) · [css-color-adjust-1](https://drafts.csswg.org/css-color-adjust-1/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `color`, `currentColor`, `light-dark()`, `contrast-color()`, relative colors, `color-scheme`, `forced-color-adjust`, `print-color-adjust` | Engine | Resolve inheritance, palette, contrast and preferences before painting. When forcing colors, suppress shadows and non-URL backgrounds. | — |
| `rgb`, `hsl`, `hwb`, `lab`, `lch`, `oklab`, `oklch`, `color()`, `color-mix()`, `none` | Few | Use `ColorComponents.ConvertTo` and `Lerp` with `HueDirection`, then `Color.FitTo` when required. Normalize percentages and apply any alpha multiplier. Use `EncodedSrgb` for legacy stops, `Oklab` for modern defaults. | [ColorComponents](../src/XenoAtom.Drawing.Primitives.Tests/ColorComponentsTests.cs) |
| `xyz`, `xyz-d50`, `xyz-d65`, `display-p3-linear` | Engine | Convert endpoints to linear sRGB with the color matrices after resolving missing components. Linear changes of basis commute with premultiplied interpolation. | — |
| Gamut of the mix | Call | Set `Gradient.Gamut` for the screen. It fits the mix, including colors the screen lacks even when both ends fit. | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| `@color-profile`, `src`, `rendering-intent`, `components`, `device-cmyk()` | Engine | Use a color service or the specified fallback. `ColorProfile.FromIcc` covers supported image profiles. | [IccTable](../src/XenoAtom.Drawing.Tests/Colors/IccTableTests.cs) |
| `hdr-color()`, `dynamic-range-limit`, `dynamic-range-limit-mix()`, `PQ`, `HLG` | Few | Mix limits in stops above reference white. The `standard` limit is zero stops. Convert the result to a ratio for `OutputColor.Headroom` and `ImageOptions.MaxHeadroom`. Map CSS solid colors before drawing. | [GainMapRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GainMapRenderingTests.cs), [OutputColorRendering](../src/XenoAtom.Drawing.Vulkan.Tests/OutputColorRenderingTests.cs) |

### Shapes, masks and compositing

[css-shapes-1](https://drafts.csswg.org/css-shapes-1/) · [css-masking-1](https://www.w3.org/TR/css-masking-1/) · [compositing-1](https://www.w3.org/TR/compositing-1/) · [compositing-2](https://drafts.csswg.org/compositing-2/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `shape-outside`, `shape-image-threshold`, `shape-margin` | Engine | Find line exclusions from the shape or alpha strictly above threshold. Expand by the margin. | — |
| `clip-path`, `clipPath`, `clip-rule`, `clip` | Call | `Clip` a box, path or span of `ClipShape` values. Children form a union, nested scopes intersect. Use each child’s `FillRule`. | [ClipShape](../src/XenoAtom.Drawing.Tests/Pictures/ClipShapeTests.cs), [PathClipRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PathClipRenderingTests.cs) |
| `mask`, `mask-image`, `mask-mode`, `mask-type`, `mask-origin`, `mask-clip`, `mask-size`, `mask-repeat`, `mask-position`, `mask-border` and its longhands | Few | Build the mask like a background or border image. End an isolated group with a `DestinationIn` layer. Use `IsLuminanceMask` when the frame uses the desired space. In another space use `LuminanceToAlpha` and multiply by the original alpha with `DestinationIn`. | [LayerKernels](../src/XenoAtom.Drawing.Tests/Rendering/LayerKernelsTests.cs), [LayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerRenderingTests.cs) |
| `mask-composite` | Few | Starting at the bottom, combine each higher source with `SourceOver`, `SourceOut`, `SourceIn` or `Xor` for add, subtract, intersect or exclude. | [BlendModeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/BlendModeRenderingTests.cs) |
| `opacity`, `mix-blend-mode`, `isolation`, `background-blend-mode` | Few | `LayerOptions.Opacity` and `BlendMode` apply once to a group. Use `Plus` for `plus-lighter`. Isolate backgrounds together with `Layer(1)`. Keep the page ground inside the drawing. | [BlendModeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/BlendModeRenderingTests.cs), [OpenLayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/OpenLayerRenderingTests.cs) |

### Filters

[filter-effects-1](https://www.w3.org/TR/filter-effects-1/) · [filter-effects-2](https://drafts.csswg.org/filter-effects-2/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `filter`, `color-interpolation-filters` | Few | Chain `Input` from `LayerFilter.Source`, then set `LayerOptions.Filter`. CSS functions use `EncodedSrgb`. SVG primitives default to `Linear`. Set `BlendSpace` per step and bound output with `Region`. | [WebFilter](../src/XenoAtom.Drawing.Vulkan.Tests/WebFilterTests.cs), [FilterGraphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/FilterGraphRenderingTests.cs) |
| `blur()`, `drop-shadow()`, `feGaussianBlur`, `feDropShadow` | Call | `BlurFilter` or `DropShadowFilter` takes twice the standard deviation. Give both axes for SVG. | [WebFilter](../src/XenoAtom.Drawing.Vulkan.Tests/WebFilterTests.cs), [ShadowKernels](../src/XenoAtom.Drawing.Tests/Rendering/ShadowKernelsTests.cs) |
| `brightness`, `contrast`, `grayscale`, `hue-rotate`, `invert`, `opacity`, `saturate`, `sepia`, `feColorMatrix` | Call | `ColorMatrixFilter` with the matching `ColorMatrix` factory or 20 coefficients. `CreateHueRotationDegrees` takes degrees. | [WebFilter](../src/XenoAtom.Drawing.Vulkan.Tests/WebFilterTests.cs) |
| `backdrop-filter` | Few | Set `BackdropFilter` and `BackdropArea`. Use `ImageTile.Mirror` for blur edges. `IsOpenToBackdrops` lets glass see through groups that do not form a backdrop root. | [LayerBackdropRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerBackdropRenderingTests.cs), [OpenLayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/OpenLayerRenderingTests.cs) |
| `SourceAlpha`, `FillPaint`, `StrokePaint`, `feImage`, `filterUnits`, `primitiveUnits` | Few | Resolve units and crop the source with `CropFilter`. Use `ColorMatrix.AlphaOnly` for alpha and `PictureFilter` for paints and images. | [PictureFilter](../src/XenoAtom.Drawing.Vulkan.Tests/PictureFilterTests.cs), [FilterGraphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/FilterGraphRenderingTests.cs) |
| `BackgroundImage`, `BackgroundAlpha` with `SourceGraphic` | Few | Keep what was drawn earlier in the group as a picture. Use `PictureFilter` and optionally `AlphaOnly`. Use `BackdropFilter` for a live backdrop alone. | [PictureFilter](../src/XenoAtom.Drawing.Vulkan.Tests/PictureFilterTests.cs), [LayerBackdropRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerBackdropRenderingTests.cs) |
| `feBlend`, `feComposite`, `feMerge`, `feOffset`, `feFlood`, `flood-color`, `flood-opacity` | Call | `BlendFilter` with `in2` as `Below`, `ArithmeticFilter`, `MergeFilter`, `OffsetFilter` or `FloodFilter`. | [FilterGraphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/FilterGraphRenderingTests.cs) |
| `feBlend no-composite` | Few | For a color blend, force the source opaque with a `ColorMatrixFilter`, blend against the original backdrop, then restore source alpha with `DestinationIn`. | [FilterGraphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/FilterGraphRenderingTests.cs) |
| `feComponentTransfer`, `feFuncR`, `feFuncG`, `feFuncB`, `feFuncA`, `feMorphology`, `feTile` | Call | `ColorCurveFilter` per-channel curves, `MorphologyFilter` for dilation or erosion, `TileFilter` on a bounded input. | [FilterReference](../src/XenoAtom.Drawing.Tests/Rendering/FilterReferenceTests.cs) |
| `feConvolveMatrix`, `feDisplacementMap`, `feTurbulence` | Call | Use `ConvolutionFilter` in SVG order up to 32 by 32 and `NoiseFilter` with its seed and `IsStitched`. For displacement, `new DisplacementFilter(map, scale) { Input = image }` takes SVG `in2` first. Only the map uses the step’s color space. | [FilterReference](../src/XenoAtom.Drawing.Tests/Rendering/FilterReferenceTests.cs) |
| `feDiffuseLighting`, `feSpecularLighting`, `feDistantLight`, `fePointLight`, `feSpotLight`, `lighting-color` | Few | `DiffuseLightFilter` or `SpecularLightFilter` with `LightSource.CreateDistant`, `CreatePoint` or `CreateSpot`. | [FilterReference](../src/XenoAtom.Drawing.Tests/Rendering/FilterReferenceTests.cs) |
| `kernelUnitLength` | Missing | For an explicit [sample grid](known-issues.md#what-can-be-added), put the filter in a `PictureImage` rendered at the grid resolution. | — |

### Transforms and motion

[css-transforms-1](https://www.w3.org/TR/css-transforms-1/) · [css-transforms-2](https://www.w3.org/TR/css-transforms-2/) · [motion-1](https://www.w3.org/TR/motion-1/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `transform`, `transform-origin`, `transform-box`, `translate`, `rotate`, `scale` | Few | Resolve the reference box and pivot. For row-vector products reverse the CSS transform list, then append the motion path transform, individual scale, rotate and translate. Skip singular subtrees. | [Matrix](../src/XenoAtom.Drawing.Primitives.Tests/MatrixTests.cs) |
| `perspective`, `perspective-origin`, `backface-visibility`, `transform-style: flat` | Few | Combine `Matrix4x4F64` values around the origins. Clamp used perspective to at least one CSS pixel. Give a [`Plane`](planes.md) the accumulated matrix and set `PlaneOptions.IsBackHidden` for `hidden` so the renderer tests the back face. | [PlaneRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PlaneRenderingTests.cs), [WebTransform](../src/XenoAtom.Drawing.Vulkan.Tests/WebTransformTests.cs) |
| `transform-style: preserve-3d` | Few | Put sibling `Plane` scopes directly inside one [`Space()`](planes.md#mapping-css-3d-transforms) for depth sorting and intersections. Use the [used value](https://drafts.csswg.org/css-transforms-2/#grouping-property-values). Opacity below one and `overflow: hidden` force flattening, while `overflow: clip` alone does not. | [SpaceRendering](../src/XenoAtom.Drawing.Vulkan.Tests/SpaceRenderingTests.cs), [WebTransform](../src/XenoAtom.Drawing.Vulkan.Tests/WebTransformTests.cs) |
| `offset-path`, `offset-distance`, `offset-position`, `offset-anchor`, `offset-rotate`, `offset` | Few | Wrap closed distances and clamp open ones, except that an unbounded `ray()` allows negative distances and values beyond 100%. For a finite path, turn and translate around the anchor using the point and tangent from `PathMeasure.TryGetPoint`. | [PathMeasure](../src/XenoAtom.Drawing.Primitives.Tests/PathMeasureTests.cs) |

### Fonts, text and writing

[css-fonts-4](https://drafts.csswg.org/css-fonts-4/) · [css-fonts-5](https://drafts.csswg.org/css-fonts-5/) · [css-text-3](https://drafts.csswg.org/css-text-3/) · [css-text-4](https://drafts.csswg.org/css-text-4/) · [css-writing-modes-4](https://drafts.csswg.org/css-writing-modes-4/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `@font-face`, `src`, `unicode-range`, `font-display`, `font-family`, `font` | Engine | Match the family and code points. Choose the load and swap policy. `FontFace.Load` reads web fonts. | [WebFont](../src/XenoAtom.Drawing.Text.Tests/WebFonts/WebFontTests.cs) |
| `font-weight`, `font-width`, `font-stretch`, `font-style`, `font-synthesis` and its longhands | Few | `FontStyleRange.FindBest` matches width, slant then weight. `GetVariations` and `GetSynthesis` supply `FontOptions`. If synthesis is allowed, use smaller uppercase glyphs for missing small caps and synthesize superscripts consistently across the run. | [StyleMatcher](../src/XenoAtom.Drawing.Text.Tests/Matching/StyleMatcherTests.cs), [SyntheticStyle](../src/XenoAtom.Drawing.Text.Tests/SyntheticStyleTests.cs) |
| `font-size`, `font-size-adjust`, `size-adjust`, `ascent-override`, `descent-override`, `line-gap-override`, subscript and superscript overrides | Few | Measure the chosen face. Use `Font.WithSize` and use `FontOptions` overrides for horizontal metrics. Place scripts with `FontMetrics`. | [Font](../src/XenoAtom.Drawing.Text.Tests/FontTests.cs) |
| `font-optical-sizing`, `font-variation-settings`, `font-named-instance`, `font-palette`, `@font-palette-values`, `base-palette`, `override-colors` | Few | Map instance names to axis values. Use `FontVariation`, `Palette` and `PaletteColors`. Pin `opsz` when automatic sizing is off. | [FontFace](../src/XenoAtom.Drawing.Text.Tests/FontFaceTests.cs), [Font](../src/XenoAtom.Drawing.Text.Tests/FontTests.cs), [ColorGlyph](../src/XenoAtom.Drawing.Vulkan.Tests/ColorGlyphTests.cs) |
| `font-feature-settings`, `font-language-override`, `font-kerning`, `font-variant-ligatures`, `font-variant-position`, `font-variant-caps`, `font-variant-numeric`, `font-variant-alternates`, `font-variant-east-asian`, `font-variant` | Few | Resolve ligatures, position, caps, numeric, alternates and East Asian values to `FontFeature` tags. Set `ShapingOptions.Language` for the language. Map explicit OpenType overrides in the engine. | [TextShaper](../src/XenoAtom.Drawing.Text.Tests/Shaping/TextShaperTests.cs) |
| `font-variant-emoji`, fallback | Few | Choose presentation and variation selectors. `TextAnalysis.IsEmoji` and `FontCollection.TryGetFallback` help choose a color face. | [FontCollection](../src/XenoAtom.Drawing.Text.Tests/FontCollectionTests.cs) |
| `text-transform`, `white-space`, `word-space-transform`, `white-space-collapse`, `white-space-trim`, `tab-size` | Engine | Transform text, collapse or trim spaces, keep source offsets and advance to tab stops. | — |
| `word-break`, `line-break`, `hyphens`, `overflow-wrap`, `text-wrap-mode`, `wrap-inside`, `wrap-before`, `wrap-after`, `text-wrap-style`, `text-wrap`, `hyphenate-character`, `hyphenate-limit-zone`, `hyphenate-limit-chars`, `hyphenate-limit-lines`, `hyphenate-limit-last` | Few | `TextAnalysis` with `LineBreakOptions` gives opportunities. Choose breaks and hyphens by width. Cut shaped text and remeasure. Use grapheme breaks for emergency wraps. | [TextAnalysis](../src/XenoAtom.Drawing.Text.Tests/TextAnalysisTests.cs), [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs) |
| `text-align`, `text-align-all`, `text-align-last`, `text-justify`, `word-spacing`, `letter-spacing`, `text-indent`, `hanging-punctuation`, `text-group-align`, `line-padding`, `text-autospace`, `text-spacing-trim`, `text-spacing`, `text-autospace-size` | Few | For letter spacing, normally disable optional ligatures before shaping unless explicitly enabled. Preserve cursive joins. Pass adjusted advances from `CopyAdvances` to `CreateRun`. | [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs) |
| `direction`, `unicode-bidi`, `writing-mode`, `text-orientation`, `glyph-orientation-vertical`, `text-combine-upright` | Few | Supply bidi controls, apply line rules and reorder runs. `GetUprights` and `IsVertical` shape upright ranges. Rotate sideways text. Fit combined digits in one cell. | [TextAnalysis](../src/XenoAtom.Drawing.Text.Tests/TextAnalysisTests.cs), [VerticalText](../src/XenoAtom.Drawing.Text.Tests/Shaping/VerticalTextTests.cs) |

### Inline layout, decorations, ruby and lists

[css-inline-3](https://drafts.csswg.org/css-inline-3/) · [css-text-decor-4](https://drafts.csswg.org/css-text-decor-4/) · [css-ruby-1](https://drafts.csswg.org/css-ruby-1/) · [css-lists-3](https://drafts.csswg.org/css-lists-3/) · [css-counter-styles-3](https://drafts.csswg.org/css-counter-styles-3/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `dominant-baseline`, `vertical-align`, `baseline-source`, `alignment-baseline`, `baseline-shift`, `line-height`, `line-fit-edge`, `text-box`, `text-box-trim`, `text-box-edge`, `inline-sizing` | Engine | Place inline boxes using `Font.GetBaseline`, `Metrics` and `VerticalMetrics`. Resolve trims and shifts. | [Font](../src/XenoAtom.Drawing.Text.Tests/FontTests.cs) |
| `initial-letter`, `initial-letter-align`, `initial-letter-wrap`, `ruby-position`, `ruby-merge`, `ruby-align`, `ruby-overhang` | Engine | Align a Latin initial with the cap height of the first line and the baseline of the last. Wrap beside its ink. Place ruby runs around their base. | — |
| `text-decoration-line`, `text-decoration-style`, `text-decoration-color`, `text-decoration-thickness`, `text-decoration`, `text-underline-position`, `text-underline-offset`, `text-decoration-inset`, `text-decoration-skip`, `text-decoration-skip-self`, `text-decoration-skip-box`, `text-decoration-skip-spaces`, `text-decoration-skip-ink` | Few | Choose bands from font metrics. `GetInk` finds gaps. Draw straight or double strokes, dashes, dots or a repeated quadratic wave. `Clip` gaps without restarting the pattern. | [Glyph](../src/XenoAtom.Drawing.Primitives.Tests/GlyphTests.cs), [PathRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PathRenderingTests.cs) |
| `text-emphasis-style`, `text-emphasis-color`, `text-emphasis`, `text-emphasis-position`, `text-emphasis-skip` | Few | Shape marks, place one at each eligible base and `DrawGlyphs`. | [VerticalText](../src/XenoAtom.Drawing.Text.Tests/Shaping/VerticalTextTests.cs) |
| `text-shadow` | Few | Set `Blur` and `TintColor` on a layer of combined glyphs and decorations, last shadow first. Use round outline strokes twice the spread width. Inset uses the inverse mask blurred and cut to the ink after painting. | [LayerFilterRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerFilterRenderingTests.cs) |
| `::marker`, `list-style`, `list-style-type`, `list-style-image`, `list-style-position`, `marker-side`, `counter-reset`, `counter-set`, `counter-increment`, `@counter-style` | Engine | Resolve systems, symbols, range, pad, negative form and fallback. Add prefix and suffix only to markers. Place the marker as text or an image. | — |

### Interaction and overflow

[css-ui-4](https://drafts.csswg.org/css-ui-4/) · [css-overflow-3](https://drafts.csswg.org/css-overflow-3/) · [css-overflow-4](https://drafts.csswg.org/css-overflow-4/) · [css-scrollbars-1](https://drafts.csswg.org/css-scrollbars-1/) · [css-pseudo-4](https://drafts.csswg.org/css-pseudo-4/) · [css-highlight-api-1](https://drafts.csswg.org/css-highlight-api-1/) · [interaction](https://html.spec.whatwg.org/multipage/interaction.html)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `outline`, `outline-width`, `outline-style`, `outline-color`, `outline-offset` | Few | `Stroke` the offset perimeter above the box. Trace a single outer path around split inline boxes. | [PathStroker](../src/XenoAtom.Drawing.Primitives.Tests/PathStrokerTests.cs) |
| `caret-color`, `caret-animation`, `caret-shape`, `caret` | Few | Use `ShapedText.GetOffset` and line metrics. `FillRect` a bar, block or underscore. The engine blinks it. | [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs) |
| `resize`, `cursor`, `nav-up`, `nav-right`, `nav-down`, `nav-left`, `user-select`, `pointer-events`, `interactivity`, `interest-delay-start`, `interest-delay-end`, `interest-delay`, `accent-color`, `appearance`, `window-drag` | Engine | Route events, choose native theme and controls, apply hit and selection policy. | — |
| `overflow-x`, `overflow-y`, `overflow-block`, `overflow-inline`, `overflow`, `overflow-clip-margin`, `scroll-behavior`, `overflow-clip-margin-inline`, `overflow-clip-margin-block` | Few | Compute the clip edge and scroll offset. Clip then `Draw` with a translation. Use `IsCutOnce` at shared round edges. | [ClipRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ClipRenderingTests.cs), [RedrawRendering](../src/XenoAtom.Drawing.Vulkan.Tests/RedrawRenderingTests.cs) |
| `text-overflow`, `block-ellipsis`, `line-clamp`, `-webkit-line-clamp`, `continue`, `max-lines` | Engine | Choose truncation, shape the marker and clip. Use a fading mask where needed. | — |
| `scrollbar-gutter`, `scrollbar-color`, `scrollbar-width` | Engine | Reserve space, size the thumb and fill the track and thumb. | — |
| `::selection`, `::spelling-error`, `::grammar-error`, `::target-text`, `::search-text`, `::highlight()` | Few | Order ranges by highlight priority. `GetSelection` for a layout or use cluster offsets. Fill backgrounds and clip recolored runs, including partial ligatures. | [TextLayout](../src/XenoAtom.Drawing.Text.Tests/Layout/TextLayoutTests.cs), [GlyphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GlyphRenderingTests.cs) |

### Animation, containment and pages

[css-animations-1](https://drafts.csswg.org/css-animations-1/) · [css-animations-2](https://drafts.csswg.org/css-animations-2/) · [web-animations-1](https://drafts.csswg.org/web-animations-1/) · [css-transitions-2](https://drafts.csswg.org/css-transitions-2/) · [scroll-animations-1](https://drafts.csswg.org/scroll-animations-1/) · [css-view-transitions-1](https://drafts.csswg.org/css-view-transitions-1/) · [css-view-transitions-2](https://drafts.csswg.org/css-view-transitions-2/) · [css-contain-2](https://drafts.csswg.org/css-contain-2/) · [css-page-3](https://drafts.csswg.org/css-page-3/)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `animation` and its longhands, `animation-composition`, `@keyframes`, `transition`, `transition-behavior`, Web Animations | Engine | Sample keyframes, interpolate and combine values. Change `Draw` matrices, `Layer` opacity or `FilterChange` numbers. | [FilterGraphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/FilterGraphRenderingTests.cs) |
| `animation-timeline`, `scroll-timeline`, `view-timeline`, `view-timeline-inset`, `timeline-scope`, `animation-range` and their longhands | Engine | Map scroll offset, axis, inset and visibility to progress. | — |
| `view-transition-name`, `view-transition-class`, `view-transition-scope`, `view-transition-group`, `@view-transition`, `navigation`, `types` | Few | Capture old pixels with `Snapshot`, keep new content live. Animate isolated image pairs with `Plus` and complementary opacities. | [DrawingSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DrawingSurfaceTests.cs), [BlendModeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/BlendModeRenderingTests.cs) |
| `contain`, `content-visibility` | Engine | Skip hidden subtrees. Clip paint to the overflow clip edge and create stacking contexts where required. | — |
| `@page`, `size`, `page-orientation`, `marks`, `bleed`, `page-margin-safety`, `page`, printing | Engine | Paginate with margin boxes and bleed. Draw marks, rotate and render at printer density. | — |

### SVG 2

[paths](https://www.w3.org/TR/SVG2/paths.html) · [coords](https://www.w3.org/TR/SVG2/coords.html) · [painting](https://www.w3.org/TR/SVG2/painting.html) · [pservers](https://www.w3.org/TR/SVG2/pservers.html) · [text](https://www.w3.org/TR/SVG2/text.html)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `d`, `viewBox`, `preserveAspectRatio`, `pathLength` | Few | Use `GeometryPath.TryParse` for the valid prefix and a matrix for the viewport. Calibrate non-percentage distances with `PathMeasure.Length`. A zero [pathLength](https://www.w3.org/TR/SVG2/paths.html#PathLengthAttribute) leaves zero at zero and makes positive absolute distances infinite. | [SvgPath](../src/XenoAtom.Drawing.Primitives.Tests/SvgPathTests.cs), [PathMeasure](../src/XenoAtom.Drawing.Primitives.Tests/PathMeasureTests.cs) |
| `fill`, `fill-rule`, `fill-opacity`, `stroke`, `stroke-opacity`, `paint-order` | Few | Order `Fill`, `Stroke` and marker `Draw` as requested. Append omitted operations in that order. `MultiplyOpacity` per paint. Use `Layer` for element opacity. | [PathRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PathRenderingTests.cs), [LayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerRenderingTests.cs) |
| `stroke-width`, `stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`, `stroke-dasharray`, `stroke-dashoffset` | Call | `Stroke` uses absolute lengths, repeats odd dash lists and defaults to miter limit 4. Reject negative lists in CSS. A lone move draws nothing, but round and square caps paint zero-length lines. | [PathStroker](../src/XenoAtom.Drawing.Primitives.Tests/PathStrokerTests.cs) |
| `vector-effect: non-scaling-size`, `non-rotation`, `fixed-position` | Engine | Constrain the transform relative to the outermost SVG viewport using the [SVG formulas](https://www.w3.org/TR/SVG2/coords.html#VectorEffectsCalculation). Vector effects do not constrain transforms performed in a 3D rendering context. | — |
| `vector-effect`, `shape-rendering`, `text-rendering` | Few | For `non-scaling-stroke`, transform only the path and adjust the paint coordinates. `SharpEdges` requests crisp shapes. `GlyphOptions.IsExact` avoids snapping. | [PathRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PathRenderingTests.cs), [SharpEdgeRendering](../src/XenoAtom.Drawing.Vulkan.Tests/SharpEdgeRenderingTests.cs), [GlyphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GlyphRenderingTests.cs) |
| `marker-start`, `marker-mid`, `marker-end`, `orient`, `markerUnits`, `context-fill` and `context-stroke` | Few | Keep original vertices. Bisect incoming and outgoing directions at joins. Reverse `auto-start-reverse` only at the start. `Draw` the marker picture with viewport, scale and rotation. | [Matrix](../src/XenoAtom.Drawing.Primitives.Tests/MatrixTests.cs), [PathExamples](../src/XenoAtom.Drawing.Primitives.Tests/PathExamplesTests.cs) |
| `linearGradient`, `radialGradient`, `color-interpolation`, `spreadMethod`, `stop-color`, `stop-opacity` | Few | Clamp stop offsets, multiply stop alphas and use `IsAlphaSeparate` with `EncodedSrgb` or `Linear`. Equal linear endpoints take the last stop. Identical radial circles give no paint. For `repeat` with a focal point on the circumference, fill the [uncovered region](https://www.w3.org/TR/SVG2/pservers.html#RadialGradientNotes) with the offset-weighted average in the interpolation space. | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| `pattern`, `clipPath`, `mask`, `filters` | Few | Use a `PictureImage` as the tile and set both axes of `ImagePattern` to `ImageTile.Repeat`. A `viewBox` overrides `patternContentUnits`. Use the clips, mask and filter calls above. | [PictureImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/PictureImageRenderingTests.cs), [ClipShape](../src/XenoAtom.Drawing.Tests/Pictures/ClipShapeTests.cs) |
| `text`, `inline-size`, `text-anchor`, `textLength`, `lengthAdjust`, `x`/`y`/`dx`/`dy`/`rotate` | Few | Map addressable characters to glyphs before applying positions and `GlyphRotation`, since a ligature can consume several entries. For auto-wrapped text retain only the initial position. Adjust advances or scale outlines before anchoring each chunk. | [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs), [GlyphRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GlyphRenderingTests.cs) |
| `textPath`, `startOffset`, `side`, `spacing`, `method` | Few | Orient by the chord through the glyph ends. On an open path skip midpoints beyond the ends and extend the endpoint tangents for the chord because `PathMeasure.TryGetPoint` clamps. A single closed path wraps for at most one circuit according to anchor and direction. For `stretch`, map flattened outlines along path normals. | [PathMeasure](../src/XenoAtom.Drawing.Primitives.Tests/PathMeasureTests.cs), [PathFlattener](../src/XenoAtom.Drawing.Primitives.Tests/PathFlattenerTests.cs) |
| OpenType SVG glyphs | Missing | The font reader uses the [plain outline](known-issues.md#fonts-and-text). An engine can supply a `GlyphSource` of its own. | [GlyphSource](../src/XenoAtom.Drawing.Text.Tests/GlyphSourceTests.cs) |

### Canvas 2D and Path2D

[canvas](https://html.spec.whatwg.org/multipage/canvas.html)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `alpha`, `desynchronized`, `willReadFrequently`, `toneMapping` | Engine | Set `SurfaceOptions.IsOpaque` for `alpha: false`. Use the hints to choose a renderer and presentation policy and apply the requested tone mapping at display time. | [DrawingSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DrawingSurfaceTests.cs) |
| `colorSpace: "display-p3"`, `colorType: "float16"` | Call | Set `SurfaceOptions.BlendSpace` to `BlendSpace.EncodedDisplayP3` and `SurfaceOptions.IsFloat16` to `true`. | [DisplayP3AndFloatSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DisplayP3AndFloatSurfaceTests.cs) |
| `canvas`, `getContextAttributes()`, `save()`, `restore()`, `reset()`, `isContextLost()` | Engine | Save drawing state including the clip and transform, leaving the current path out of the stack. Reset clears the pixels, stack and path. | — |
| `scale()`, `rotate()`, `translate()`, `transform()`, `getTransform()`, `setTransform()`, `resetTransform()` | Engine | Prepend changes to a `Matrix3x2F64` after validating the matrix arguments. Transform the default path as it is built and `Path2D` at use. Stroke both with the current pen. | [Matrix](../src/XenoAtom.Drawing.Primitives.Tests/MatrixTests.cs) |
| `beginPath()`, `closePath()`, `moveTo()`, `lineTo()`, `quadraticCurveTo()`, `bezierCurveTo()` | Few | Use `PathBuilder.Clear`, `Close`, `MoveTo`, `LineTo`, `QuadraticTo` and `CubicTo`. Start an absent subpath at the first point or control. After closing an existing contour, call `MoveTo` at its start so a following arc gets its connecting line. | [PathBuilder](../src/XenoAtom.Drawing.Primitives.Tests/PathBuilderTests.cs) |
| `arc()`, `ellipse()`, `arcTo()` | Few | Check finiteness before rejecting negative radii. Use `ArcAround` with a signed sweep of at most one turn and keep the connecting line even at zero radius. For `arcTo`, join the tangencies or draw to the corner for zero radius or collinear points. | [PathBuilder](../src/XenoAtom.Drawing.Primitives.Tests/PathBuilderTests.cs) |
| `rect()`, `roundRect()` | Few | Use `AddRect` or `AddRoundedRect` for positive boxes. Reject negative radii or counts outside 1 to 4. For flips, swap corners and preserve winding. Start the next subpath at the original x and y. | [PathBuilder](../src/XenoAtom.Drawing.Primitives.Tests/PathBuilderTests.cs) |
| `new Path2D()`, `addPath()` | Few | Copy a path as is. For an SVG string use `GeometryPath.TryParse`. For `addPath`, copy before self-add and pass the matrix to `AddPath`. After either import start a fresh subpath at the imported last point, if any. | [SvgPath](../src/XenoAtom.Drawing.Primitives.Tests/SvgPathTests.cs), [PathBuilder](../src/XenoAtom.Drawing.Primitives.Tests/PathBuilderTests.cs) |
| `fill()`, `stroke()`, `clip()`, `isPointInPath()`, `isPointInStroke()` | Few | Use `Fill` with `FillRule`, `Stroke` and nested `Clip`. Prune empty segments before stroking. Map the test point once into path space. The boundary tests include nearby points within a millionth of the longer bound for `Touches` and a thousandth of the width for `StrokeTouches`. | [HitTest](../src/XenoAtom.Drawing.Primitives.Tests/HitTestTests.cs), [PathStroker](../src/XenoAtom.Drawing.Primitives.Tests/PathStrokerTests.cs) |
| `lineWidth`, `lineCap`, `lineJoin`, `miterLimit`, `setLineDash()`, `getLineDash()`, `lineDashOffset` | Few | Start `Stroke` with miter limit 10 and ignore invalid assignments. Double an odd dash list and treat all zeros as solid. | [PathStroker](../src/XenoAtom.Drawing.Primitives.Tests/PathStrokerTests.cs) |
| `clearRect()`, `fillRect()`, `strokeRect()` | Call | `ClearRect` ignores paint, shadow and composition. Use `FillRect` or `StrokeRect` for positive sizes. For a dashed stroke preserve the starting corner and direction. One zero dimension strokes a line with caps and two give nothing. | [CanvasRendering](../src/XenoAtom.Drawing.Vulkan.Tests/CanvasRenderingTests.cs) |
| `fillStyle`, `strokeStyle`, `createLinearGradient()`, `createRadialGradient()`, `createConicGradient()`, `addColorStop()` | Few | For a gradient `Paint`, set `IsAlphaSeparate` and interpolate in the context space. Reject negative radii, offsets outside 0 to 1 and nonfinite restricted doubles. Sort stops stably and handle [degenerate gradients](#inputs-that-need-a-translation). | [GradientRendering](../src/XenoAtom.Drawing.Vulkan.Tests/GradientRenderingTests.cs) |
| `createPattern()`, `CanvasPattern.setTransform()` | Few | Freeze the source and set `ImagePattern.Transform` before [limiting repetition](#inputs-that-need-a-translation). A singular pattern gives transparent black. | [ImagePattern](../src/XenoAtom.Drawing.Tests/Paints/ImagePatternTests.cs), [DrawingSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DrawingSurfaceTests.cs) |
| `globalAlpha`, `globalCompositeOperation`, `filter`, `shadowColor`, `shadowBlur`, `shadowOffsetX`, `shadowOffsetY` | Few | Apply alpha before the filter. Composite the shadow of that result first, then the result with the same operator. Use bitmap units. Map `copy` to `Source` and `lighter` to `Plus`. | [CanvasRendering](../src/XenoAtom.Drawing.Vulkan.Tests/CanvasRenderingTests.cs), [WebFilter](../src/XenoAtom.Drawing.Vulkan.Tests/WebFilterTests.cs) |
| `drawImage()`, `imageSmoothingEnabled`, `imageSmoothingQuality` | Call | Use `DrawImage` with `ReadsBesideSource` and choose `ImageFilter.Nearest` for unsmoothed enlargement. Skip a zero source size and clip both rectangles proportionally. Negative sizes grow backwards without flipping. Use `Snapshot` for self-copies. | [ImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ImageRenderingTests.cs), [CanvasRendering](../src/XenoAtom.Drawing.Vulkan.Tests/CanvasRenderingTests.cs) |
| `lang`, `font`, `fontKerning`, `fontStretch`, `fontVariantCaps`, `direction`, `letterSpacing`, `wordSpacing`, `textRendering` | Engine | Resolve inherited values, normalize spaces, pick fonts and shape a single line. | — |
| `textAlign`, `textBaseline`, `fillText()`, `strokeText()`, `measureText()` | Few | Align runs with measurements and `GetBaseline`. Skip nonfinite coordinates and any supplied `maxWidth` that is nonfinite or nonpositive. Condense to fit, then use `DrawGlyphs` or stroke the outlines from `AddGlyphs`. | [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs), [Glyph](../src/XenoAtom.Drawing.Primitives.Tests/GlyphTests.cs) |
| `TextMetrics.width`, `actualBoundingBoxLeft`, `actualBoundingBoxRight`, `actualBoundingBoxAscent`, `actualBoundingBoxDescent` | Few | Sum advances. Measure `GlyphRun.Bounds` relative to the alignment point and the requested baseline. | [Glyph](../src/XenoAtom.Drawing.Primitives.Tests/GlyphTests.cs), [ShapedText](../src/XenoAtom.Drawing.Text.Tests/ShapedTextTests.cs) |
| `fontBoundingBoxAscent`, `fontBoundingBoxDescent`, `emHeightAscent`, `emHeightDescent`, `hangingBaseline`, `alphabeticBaseline`, `ideographicBaseline` | Engine | Translate font and em metrics to the same baseline. Use `GetBaseline` with the script. | [Font](../src/XenoAtom.Drawing.Text.Tests/FontTests.cs) |
| `drawFocusIfNeeded()` | Engine | For a focused descendant of the canvas, draw the platform ring under the clip, ignoring ordinary paint, shadow and composition. Report its location to accessibility. | — |
| `createImageData()`, `getImageData()`, `putImageData()` | Few | Use straight channels and reject zero dimensions on creation or read. Intersect dirty writes and pad outside reads with transparent black. `BeginRead`, `CopyTo` and `Write` bypass transforms and clips. For a `Float16Array`, read `RgbaF16Linear` with straight alpha, convert each color to the space of the canvas, and apply the mirrored sRGB curve. This is as exact as the pixels that the canvas stores. | [SurfacePixel](../src/XenoAtom.Drawing.Vulkan.Tests/SurfacePixelTests.cs), [EncodedSurface](../src/XenoAtom.Drawing.Vulkan.Tests/EncodedSurfaceTests.cs), [DisplayP3AndFloatSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DisplayP3AndFloatSurfaceTests.cs) |
| `beginLayer()`, `endLayer()` proposal | Few | Use `Layer` and keep a separate stack for paired scopes. Enforce restrictions on reads in the engine. | [LayerRendering](../src/XenoAtom.Drawing.Vulkan.Tests/LayerRenderingTests.cs) |

### Offscreen canvas, bitmaps and HTML

[canvas](https://html.spec.whatwg.org/multipage/canvas.html) · [imagebitmap-and-animations](https://html.spec.whatwg.org/multipage/imagebitmap-and-animations.html) · [embedded-content](https://html.spec.whatwg.org/multipage/embedded-content.html) · [images](https://html.spec.whatwg.org/multipage/images.html) · [media](https://html.spec.whatwg.org/multipage/media.html) · [rendering](https://html.spec.whatwg.org/multipage/rendering.html)

| Feature | Route | How | Tests |
| --- | --- | --- | --- |
| `OffscreenCanvas` constructor, `width`, `height`, `getContext()`, `transferControlToOffscreen()`, `oncontextlost`, `oncontextrestored` | Engine | Track ownership, resize resets, settings, placeholder updates and events. Use `CreateSurface` on the owning thread. | — |
| `transferToImageBitmap()`, `transferFromImageBitmap()`, `ImageBitmap.width`, `ImageBitmap.height`, `close()` | Few | Transfer out with `Snapshot` and replace the canvas with a blank one. Transfer in by consuming the bitmap. After detachment expose zero dimensions and retain resources until outstanding draws finish. | [DrawingSurface](../src/XenoAtom.Drawing.Vulkan.Tests/DrawingSurfaceTests.cs) |
| `createImageBitmap()` | Few | Crop with transparent padding and resize. For `imageOrientation: "flipY"`, ignore orientation metadata and flip the result. Honor `premultiplyAlpha`. For `colorSpaceConversion: "none"`, supply pixels decoded without profile conversion. | [BitmapDecoder](../src/XenoAtom.Drawing.Tests/Bitmaps/BitmapDecoderTests.cs), [ImageRendering](../src/XenoAtom.Drawing.Vulkan.Tests/ImageRenderingTests.cs) |
| `convertToBlob()`, `toBlob()`, `toDataURL()` | Few | Check origin-clean and size before reading the surface. For JPEG, composite over opaque black before `Bitmap.Encode`. Fall back to PNG for unsupported types. The engine adds [96 dpi metadata](https://html.spec.whatwg.org/multipage/canvas.html#serialising-bitmaps-to-a-file) where supported. | [SurfacePixel](../src/XenoAtom.Drawing.Vulkan.Tests/SurfacePixelTests.cs), [JpegEncoder](../src/XenoAtom.Drawing.Tests/Codecs/JpegEncoderTests.cs) |
| `img`, `picture`, `srcset`, `sizes`, `loading`, `decoding`, `video`, `poster` | Few | Select source and size, honor orientation and density. Reserve an `ImageSlot`. Use `VisibleImages`, `BitmapDecoder` and `DrawImage`. Switch to `VideoImage` or `VideoConverter` when frames arrive. | [VisibleImages](../src/XenoAtom.Drawing.Tests/Rendering/VisibleImagesTests.cs), [BitmapDecoder](../src/XenoAtom.Drawing.Tests/Bitmaps/BitmapDecoderTests.cs), [VideoImage](../src/XenoAtom.Drawing.Vulkan.Tests/VideoImageTests.cs) |
