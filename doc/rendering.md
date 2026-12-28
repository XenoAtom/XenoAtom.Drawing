# From a picture to pixels

Two renderers draw the same picture, with the same options:

| | Where | How |
| :--- | :--- | :--- |
| [Without a GPU](cpu.md) | `XenoAtom.Drawing` | `ToBitmap` of a recorder or a picture, or a `BitmapRenderer` for many frames |
| [With the GPU](vulkan.md) | `XenoAtom.Drawing.Vulkan` | `VulkanRenderer`, into a window, a texture or a bitmap |

```csharp
var options = new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(2) };

recorder.ToBitmap(new(1280, 720), options).Save("processor.png");
renderer.RenderToBitmap(recorder, new(1280, 720), options).Save("gpu.png");
```

The size is the one of the target in pixels. A new bitmap is transparent where nothing is drawn, unless there is a `Background`.

## Options

| `RenderOptions` | Meaning | Default |
| :--- | :--- | :--- |
| `Background` | The color that replaces what is in the target. `default(Color)` makes it transparent | None: the picture is drawn over what is there |
| `Transform` | The matrix from the picture to the pixels, such as the scale of the screen | A unit is a pixel |
| `BlendSpace` | How [transparent colors are mixed](#colors) | `Linear` |
| `Output` | How colors are converted for [wide-gamut and HDR displays](#wide-gamut-and-hdr) | `default`: the target format decides |
| `SubpixelOrder` | [Text for LCD screens](#text-for-lcd-screens). Ignored with `ContinuesTarget` | Gray text |
| `IsSmallTextFitted` | Whether [small text](#small-text) gets sharp edges | `true` |
| `TextWeightCorrection` | How much the [weight of text](#the-weight-of-text) is corrected, from 0 to 1 | 1 |
| `IsPrecise` | Whether colors are mixed with [more than 8 bits](#many-transparent-layers) | `false` |
| `ContinuesTarget` | Whether modes and backdrops see the [old pixels](#drawing-over-old-pixels) | `false` |
| `Area` | [The part of the target](redraw.md) that is drawn | Everything |
| `History` | The `RedrawHistory` whose contents [an `ImageSlot`](redraw.md#images-that-another-thread-replaces) shows | None: the ones of this moment |

## Drawing over old pixels

Without a background, a picture goes over what is already in the target. By default, its [blend modes](layers.md#blend-modes) and backdrops see only what the picture has drawn. To let them see the old pixels too, set `ContinuesTarget`:

```csharp
var target = new WritableBitmap(new Size32(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
var painter = new BitmapRenderer();
var options = new RenderOptions { ContinuesTarget = true };
recorder.FillRect(new RectF64(0, 0, 100, 100), Colors.Red.WithAlpha(0.5));
painter.Render(target, recorder, options);
painter.Render(target, recorder, options); // now three quarters red
recorder.Clear();
recorder.ClearRect(new RectF64(25, 25, 75, 75));
painter.Render(target, recorder, options); // a transparent hole
```

- **Every call draws again.** A layer still starts transparent. A backdrop at the start of the picture can read the pixels around it. A mode such as `Source` replaces its entire clip, also where its source is empty.
- **You can divide the draws between recordings.** Apart from rounding when the target stores the result, the pixels stay the same. Text always has gray edges, whatever the `SubpixelOrder`, so a later mode cannot change earlier text.
- **An opaque target stays opaque after each draw outside a layer.** The result goes over black. Erasing half of a white pixel leaves half the white, and a later `DestinationOver` cannot show through.
- Give an existing target. `ToBitmap`, `RenderToBitmap`, `RedrawHistory.Update`, a `Background` (even transparent), a smaller `Area` or a `History` with this option throw an `ArgumentException`. [Vulkan](vulkan.md#formats) also needs a readable target in the right format.
- A low-level `Render` can still omit draws. Check the [result](#when-something-is-missing) and do not play an incomplete recording over itself. The parts that were drawn would be mixed twice. A [drawing surface](surfaces.md) keeps its old pixels if anything is omitted.

## Colors

Transparent colors and the edges of shapes are mixed in **linear light**, because it is accurate: half of white over black gives half of the light, `#bcbcbc`. Browsers and most programs mix the numbers of sRGB instead, which gives `#808080` or `#7f7f7f` on a GPU that rounds the half step down. For content that must look as there, choose this too:

```csharp
var web = new RenderOptions { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb };
```

![The colors between blue and yellow, red and green, pink and white in three ways, two wheels of hues, and soft lights mixed in both spaces](img/gallery/color-mixing.png)

- An image is scaled in linear light in all blend spaces, and a gradient has its own [`Interpolation`](paints.md#how-colors-are-mixed).
- `BlendSpace.EncodedDisplayP3` mixes the encoded numbers of Display P3 instead, for wide-gamut [surfaces](surfaces.md) and Display P3 targets.
- Colors outside of sRGB, such as the ones of Display P3, stay as they are in a target with floats. Other targets clip each number to the range from 0 to 1.
- The primaries of a target are those of sRGB unless `Output` asks for another gamut. Without a GPU, a target can also be a bitmap in `Rgba8DisplayP3`, which clips to Display P3.
- **The colors of a transparent target are multiplied by their alpha**, in linear light. A number can be a little larger than the alpha because of rounding, so limit the result to 1 after you divide by it.

### Many transparent layers

When the GPU blends directly into an 8-bit or 10-bit UNORM target without sRGB conversion, it can skip a small share of the background. To keep the same pixels on a redraw, the shader drops a background share of half a color step or less. It keeps the whole background for a source alpha below half a step. A larger share stays large enough to count even when the blend unit can skip up to three quarters of a step on a 10-bit target. When alpha must move down to a safe value for a 16-bit export, each bounded product stays at or below it. An additive color keeps the light above its alpha. Targets with hardware sRGB conversion and floating-point layers keep their usual precision.

On the GPU, drawing directly into an 8-bit target rounds after each draw. With many almost transparent layers this can show. For example, 32 black layers with an opacity of 1/255 over white leave 255 or 254, where 241 is right. For an 8-bit target, `IsPrecise = true` mixes in 16-bit floats and rounds once at the end of each recording. This takes more time and memory. The renderer without a GPU always mixes in floats and rounds once at the end, whatever `IsPrecise` says.

### Wide gamut and HDR

By default, `RenderOptions.Output` is `default`: the target format decides, with sRGB primaries and no extra pass. Set `Output` to an `OutputColor` to convert the finished frame to another gamut or transfer curve for the display:

```csharp
var p3 = new RenderOptions
{
    Background = Colors.White,
    Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
};

var hdr = new RenderOptions
{
    Background = Colors.Black,
    Output = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = 4 },
};
```

| `OutputColor` | Meaning | Default |
| :--- | :--- | :--- |
| `Primaries` | Output gamut: `Automatic`, `Srgb`, `DisplayP3`, or `Rec2020` | `Automatic`: `Srgb` (or `DisplayP3` for `Rgba8DisplayP3`) |
| `Curve` | Output transfer curve: `Automatic`, `Srgb`, `Linear`, `ScRgb`, `Pq`, or `Hlg` | `Automatic`: `Linear` for floats, `Srgb` otherwise |
| `WhiteLevel` | Luminance of normal white (1, 1, 1) in cd/m². Must be finite and positive. Used by `ScRgb` (`WhiteLevel / 80`) and `Pq` (`WhiteLevel / 10000`) | 203 |
| `Headroom` | Peak white divided by normal white, when known (`>= 1`). Bounds extended `Linear` and `ScRgb` light inside Rec. 2020 and bounds `Pq` and `Hlg` | None: no headroom cap |

- **Format rule:** `Srgb` goes with every format except `R11_G11_B10_Float` (which holds linear light only). `Linear` and `ScRgb` need floats, and `ScRgb` uses `Srgb` primaries. `Pq` and `Hlg` need 10 bits or more without an `_SRgb` format.
- **`Pq` and `Hlg` need a `Background`.** The target must not be transparent: what is below cannot be mixed with the numbers of these curves.
- **Colors outside the output range:** `Srgb`, `Pq` and `Hlg` convert to the output primaries and clip each channel to `[0, 1]` (or `[0, Headroom]` before encoding). Extended `Linear` and `ScRgb` keep wide-gamut colors outside `[0, 1]`. When `Headroom` is set, they bound the color inside `[0, Headroom]` in Rec. 2020 and convert back.
- **Dithering:** 8-bit and 10-bit targets with `OutputCurve.Srgb` keep dithering active, including Display P3 and Rec. 2020, without clipping out-of-sRGB colors. `Pq`, `Hlg` and float curves do not dither.
- **Bitmaps and continued targets:** `ToBitmap`, `RenderToBitmap` and `ContinuesTarget` refuse non-sRGB `Output` values. Without a GPU, `Rgba8DisplayP3` with `default` and `Rgba8Srgb` with `ColorPrimaries.DisplayP3` produce the same bytes.
- **Transparent Display P3 windows.** For a `Bgra8Srgb` bitmap with `PremultipliedEncoded` or a `B8_G8_R8_A8_UNorm` framebuffer, set `Output.Primaries` to `DisplayP3`. Both renderers convert the color to Display P3, encode it, then multiply by alpha.
- **`RedrawHistory` and moving headroom:** only a value that changes pixels invalidates a `RedrawHistory`. A new `WhiteLevel` changes nothing for `Srgb`, `Linear` and `Hlg`, and a new `Headroom` changes nothing for `Srgb`. On macOS, the display headroom moves for about a second when the brightness changes; each frame with a new `Headroom` redraws the full window, with zero managed allocations.
- **Gain maps, HDR roll-off and `MaxHeadroom`:** `GainMapImage`, HDR bitmaps with `PeakLuminance`, and HDR videos adapt to `Output.Headroom`, and can be capped lower per draw with `ImageOptions.MaxHeadroom` or `ImagePattern.MaxHeadroom` (see [Gain maps and HDR roll-off](images.md#gain-maps-and-hdr-roll-off)).
- **Two screens with different headroom:** use one renderer per screen. A single renderer keeps one applied version per gain map or HDR image (apart from different `MaxHeadroom` caps within the same frame), so alternating between two headrooms recomputes the applied pixels on each switch.
- For swapchain setup, GPU timing, working-target memory, and where each platform reports `WhiteLevel` and `Headroom`, see [Wide gamut and HDR in Vulkan](vulkan.md#wide-gamut-and-hdr).

## Text

### Small text

At 12 pixels, an x of most fonts is between 6 and 7 pixels high, so its top edge would be gray and blurred. In upright text of 4 to 20 pixels, the renderer moves the heights of x and H to whole pixels. The widths stay as they are, so no line gets longer.

| Text with 12 pixels | Each pixel six times as large |
| :--- | :--- |
| As it is by default | ![The tops of small letters are sharp](img/text-small-fitted.png) |
| `IsSmallTextFitted = false` | ![The tops of small letters are gray](img/text-small-exact.png) |
| `SubpixelOrder = SubpixelOrder.Rgb` | ![The sides of the letters have colors](img/text-small-lcd.png) |

While a small text moves slowly or changes its size, it jumps by whole pixels. Draw it with [`GlyphOptions.IsExact`](text-lines.md#rules) until it stands still again: then its letters are exactly where they belong, without a fitted height. `IsSmallTextFitted` is for the whole frame, and only for the heights.

### Text for LCD screens

Each pixel of most screens has a red, a green and a blue part side by side. With `SubpixelOrder.Rgb` or `Bgr`, small text uses them, so it is sharper on a screen with few pixels, at the price of slightly colored edges. Only the program knows its screen, so the default is gray text. Choose an order if both is true:

- Everything below the text is opaque. With an opaque `Background`, a window is.
- The target goes to the screen as it is: not a texture that is drawn again at another size, or moved by parts of a pixel.

Text is still gray if it is turned, slanted or larger than 64 pixels, and in a [layer](layers.md). Where a path clip cuts a glyph, Vulkan draws the whole glyph in gray. The CPU keeps the colors in cells that the clip leaves whole. For one text over something else, such as a video, `GlyphOptions.IsGray` makes it gray everywhere.

### The weight of text

In linear light, black text on white would look thinner than in a browser, and white text on black bolder. So the renderer corrects the weight of glyphs:

| `TextWeightCorrection` | Black on white, and white on black |
| :--- | :--- |
| 1, the default | ![Both have the same weight](img/text-weight-1.png) |
| 0 | ![Black text is thin, and white text is bold](img/text-weight-0.png) |

The renderer does not know what is below a text, and assumes the opposite of its color. Only glyphs are corrected, and not a text that you convert to paths.

## How exact it is

![A banknote made of thousands of fine lines, and a lens that enlarges its tiny letters](img/gallery/fine-lines.png)

- **An edge has 256 levels.** The coverage of a pixel is the area of the shape in it. On a curve, it can be wrong by up to about 0.1, because a curve becomes lines that are a tenth of a pixel away at most.
- Where contours of a path overlap within one pixel, or the edge of a shape meets the edge of a clip, 16 samples decide. A clip that is a straight rectangle is exact.
- **Two shapes that share an edge** have a thin line of the background between them. Draw one a little below the other, put both into one path, or into a [seamless layer](layers.md#shapes-that-share-an-edge).
- A blur and a shadow differ from the real one by about one step of 255. Only a shadow of a rectangle whose corners are ellipses of clearly different sizes is less exact: by up to about 3 steps, and by up to about 9 in a long thin bar.
- The place in an image is rounded to 1/256 of a pixel.
- **A new version can change pixels a little**, for example because an edge is more exact. So compare pictures in a test with a tolerance.

## When something is missing

No picture is too large for `Render`. What goes over a limit is left out, or drawn in a lower quality, and the `RenderResult` says so:

```csharp
Bitmap bitmap = renderer.RenderToBitmap(recorder, new(1280, 720), options, out RenderResult result);
if (!result.IsComplete)
{
    Console.WriteLine($"Something is missing: {result.OmittedBy}"); // for example Nesting
}
```

`Render` returns it, and `ToBitmap` has the same overload. `OmittedBy` has the limits because of which something is missing, and `ReducedBy` those of a lower quality. Both are combinations of `RenderLimitKinds`:

| Kind | Too many of these | What happens |
| :--- | :--- | :--- |
| `Shapes` | Shapes, glyphs, clips or edges in a frame | The last ones are missing |
| `Nesting` | Clips, layers or pictures in each other. An `ImageSlot` or a `PictureImage` that contains itself | What is in the innermost ones is missing |
| `LayerPixels` | Pixels of all layers and blurs | The last ones are missing |
| `Paths` | Lines of one path, or dashes of one stroke | The path is missing, or the stroke is solid |
| `Blending` | Blend modes and backdrops on top of each other, with a GPU | The last ones are missing |
| `SeamlessLayers` | Overlapping shapes or textures in one seamless layer, with a GPU | The layer can have seams |
| `ImageSize` | Pixels of a [very large image](images.md#very-large-images), or of a `PictureImage` | The image is less sharp, or a slot has no valid pixel in the smaller copy and is left out |
| `Memory` | Images and layers for the memory of the GPU, or new glyphs in one frame | They are missing, and the next frame tries again. An image that only lacks its [smaller copies](images.md#smaller-copies) is drawn without them, and a very large one is less sharp |
| `Work` | Work for a picture that is drawn [with a limit](#pictures-of-strangers) | The last commands of this picture are missing. What is drawn after it is there |
| `Planes` | Visible planes or split pieces in a `PictureRecorder.Space()` | Planes are sorted without splitting where they cross |

- **A program does not reach the limits with what it draws itself.** Look at the result when you draw the pictures of somebody else, and in your tests. The numbers are on the pages of the renderers: [with a GPU](vulkan.md#limits) and [without one](cpu.md#memory-and-limits).
- **A limit can also be there when nobody sees a difference**, because what is missing is outside of the view or below an opaque shape.
- **Later versions can have more kinds.** So ask for the ones that you mean, as in `result.OmittedBy.HasFlag(RenderLimitKinds.Memory)`, and use `IsComplete` and `HasFullQuality` for all others.
- **An `Area` can lack other shapes than the complete frame**, because a part has fewer of them. Its pixels are the same as in the complete frame if nothing is missing in both.
- **With a `RedrawHistory`**, give the result to its [`EndFrame`](redraw.md#skipping-a-frame). It then draws again what was missing.

## Pictures of strangers

A picture from somebody else, such as a page of the web, can be made to be slow: with a million gradients over the whole window, or with 60 pictures that each draw the one before twice. The limits above are for the memory of a frame, and not for its time. So draw such a picture with a limit for its work:

```csharp
long maxWork = 4000L * size.Width * size.Height;
recorder.Draw(picture, maxWork, Matrix3x2F64.CreateTranslation(0, 80));
recorder.FillRect(new(0, 0, size.Width, 80), Colors.White); // what comes after the picture is always there
```

**The unit is a pixel that is filled once with one color.** So this picture can cost about as much as filling the window 4,000 times, which is more than normal pages need. Everything has a price in this unit:

| What | Price |
| :--- | ---: |
| A command, a clip or a glyph | 8,192 |
| A layer, a backdrop or a plane, and a piece of a plane that others in its space cut | 32,768 and 49,152 |
| An edge of a path, and a pixel of its length | 1,024 and 512 |
| A pixel of a rectangle, and of another shape | 1 and 4 |
| A pixel of the width and of the height of a rectangle, an image, a shadow, a layer or a clip | 64 |
| A pixel with a gradient or an image, and with `ImageFilter.Cubic` | 15 and 47 more |
| A pixel of a shadow | 16 |
| A pixel of a layer, and with a blend mode | 4 and 8 |
| A pixel of the page of a plane, and one of the window that shows it | 64 and 32 |
| An image of up to 256 pixels on each side, a larger one, and the page of a plane | 8,192, 524,288 and 1,048,576 |
| A pixel of an image, read once, and with a gain map or HDR for each `MaxHeadroom` | 16 and at least 80 |
| A pixel of a blur, of light and of a morphology | 64, 128 and 512 |
| A pixel of a convolution, for each of its factors | 4 |

The width and the height count because a renderer without a GPU works on cells of 16 × 16 pixels, and a line of one pixel touches as many of them as a bar. A [backdrop](effects.md#frosted-glass) also pays for what this picture and others with a limit have drawn below it, because such a renderer draws that again for each one. What your program itself draws below such a picture is not counted. In a layer of its own, `recorder.Layer(new LayerOptions())`, the backdrops of the picture only see the picture, as a page that you do not trust should.

These are some of the prices, and a later version can have others. They say what something costs at worst, so a picture has the same price whether the renderer still has its paths and images from the last frame or not. Only what can be seen in the window counts. Something hidden costs a little too, because a renderer has to look at it.

- **The first command that does not fit and all after it are left out,** also in the layers and the pictures of this picture. Then `OmittedBy` has `RenderLimitKinds.Work`.
- **Some things are complete or missing:** a picture that is used as an image, in a pattern or in a filter, a layer whose [blend mode](layers.md#blend-modes) changes what is around it, such as `DestinationIn`, and a space with its planes (`PictureRecorder.Space`). A filter, such a layer and a space are also missing if a picture in them reaches a limit of its own.
- **The same commands are missing** with a GPU, without one and for each `Area`. While a page scrolls, other parts of it are seen, so the cut can move.
- **A picture with a limit can draw others with one,** such as a frame in a page. Each gets its own limit, or what is left of the one around it if this is less.
- **What comes after the picture has room.** A frame also has limits for its memory, such as the pixels of all layers together. A picture with a limit leaves an eighth of what is left of each of them, so that it cannot take the last layer or the last gradient of a frame. Of the edges of all paths, many such pictures together leave a sixty-fourth. This does not hold for the memory of images. With a GPU, a picture can also fill the memory for small glyphs, and then new [text for LCD screens](#text-for-lcd-screens) after it is gray.
- **Without a limit, a picture can need any time and a lot of memory.** The limit is only for the frame. To record a picture, to load its images and to shape its text takes time before that.

The first time that a finished `Picture` is drawn with a limit, all of its commands get a price. It keeps the sum, so after that a limit costs next to nothing if all of the picture fits. Keep a page as a `Picture` for this reason, and do not record all of it again for each frame. In a long page, and in a picture with a backdrop or a plane, the renderer looks in each frame at what can be seen.

### How long is that?

A limit is not a time, because computers are not equally fast. These are the slowest of 72 pictures that were made to be slow, at 1920 × 1080 pixels with the limit above, on an Apple M4 Pro:

| | The slowest one | In the middle |
| :--- | ---: | ---: |
| With a GPU | 0.6 s | 0.15 s |
| Without a GPU, 14 threads | 1.6 s | 0.3 s |
| Without a GPU, one thread | 3.5 s | 0.5 s |

To find the number for another computer, draw a frame with a known price there: 250 half-transparent linear gradients over the whole window cost about as much as the limit above. Here such a frame takes 88 ms with a GPU, 190 ms with 14 threads and 1.4 s with one, so the slowest pictures take up to 8, 9 and 3 times as long.
