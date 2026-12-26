---
title: "Drawing 11: what must be right before the first packages"
status: done
created: 2026-12-26
summary: The few changes of the API and of pixels that a web engine needs and that would break callers after 0.1.0 - a complete color matrix, a result of Render, glyphs with a rotation and their text, options of a font, shadows and gradient stops as in CSS.
---

# Drawing 11: what must be right before the first packages

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web).

Nobody uses the packages yet, so a change costs nothing today. This plan has only what would later break a caller, or change the pixels of a picture without an error of the compiler. All else that a web engine needs is an addition, and has a plan of its own. **0.1.0 waits for this plan.**

## What changes

| Today | Then | Why not later |
| :--- | :--- | :--- |
| `ColorMatrix` has rows of three factors and a constant, and its last row is a factor for the alpha | Rows of four factors for red, green, blue and alpha, and a constant for each | The meaning of a public constructor. SVG, CSS and Skia read the alpha in each row, and set it |
| `Render` returns nothing, and the docs say what is left out at a limit | `RenderResult`, which says whether something was left out or has a lower quality, and by which limit | From `void` to a value breaks compiled callers. An engine cannot show a frame as right that lacks a part |
| `Shadow.Spread` is added to each radius | Small corners grow less than the spread, by [the formula of CSS](https://drafts.csswg.org/css-backgrounds-3/#corner-shaping) | Pixels. Our docs already say "as `box-shadow` of CSS" |
| Offsets of gradient stops are clipped to 0 to 1 | Each finite offset counts | Pixels. `linear-gradient(red -20%, blue 130%)` is valid |
| A `GlyphRun` has a position for each glyph | It can also have a rotation for each glyph, the text it came from, and the cluster of each glyph | Who reads a run without knowing the rotations draws them upright, without an error. A PDF of a picture without the text cannot be searched, and nothing can repair that after recording |
| `FontSlant` is upright, italic or oblique | `FontStyle` also has the angle of an oblique style | It is part of equality and of finding a face |
| Each part of a `Font` is one more constructor | One `FontOptions` with variations, features and palette, which later gets synthetic styles, own colors and changed metrics | Four additions in four versions would be a bad set of overloads |
| `LayerOptions` and `RenderOptions` have no field with a reference | Both have one, which nobody uses yet | The first one would break `stackalloc` and `where T : unmanaged` in the code of callers. Plan 13 needs one |
| `Font` and `GlyphRun` refuse the size 0 | It draws nothing and has no width | Common in style sheets. From an exception to a result is a change of behavior |

## Decisions

- **A matrix reads and sets the alpha.** A constant in the row of the alpha can make a color where the layer has none. Such a layer reaches as far as its clip, like the blend modes that do. The luminance as a mask (`mask-type: luminance`) multiplies by the alpha that is there, and `feColorMatrix` with `luminanceToAlpha` replaces it. Both are needed, and their names must say which is which.
- **The numbers of a matrix stay those of the frame** by default. Plan 13 adds a fixed space as an option, so nothing changes for who does not set it.
- **`RenderResult` is a small struct**, the same for both renderers. It costs a frame nothing, because each limit already knows.
  - It keeps two things apart: `OmittedBy` has the limits because of which something is missing, and `ReducedBy` those because of which something has a lower quality, such as a stroke with too many dashes that is solid. The enum is `RenderLimitKinds`, because plan 19 uses `RenderLimits` for the limits that a caller can set.
  - It has properties and no positional constructor, so members and kinds can come.
  - What a recorder leaves out is in the picture: also after `Finish`, in a picture in a picture, in open layers, and in a picture that is otherwise empty. `Clear` resets it. In a layer that nobody can see, nothing is missing.
  - A failure that a second try in the same frame repairs is not in the result. Nothing that is incomplete stays in a cache as complete.
  - `RedrawHistory.EndFrame(RenderResult)` draws again what was missing. The history cannot see it in the pictures: other shapes can leave their place, or the memory is there again, and nothing changes where something is missing. With the docs alone, a caller would need one rule for `Memory` and another one for all other limits.
  - Too many edges of paths in a frame are the same in the next frame, so they are `Shapes`. The edges of images of small glyphs are only needed once, so a lack of them is `Memory`.
  - A clip that has no place, or too many lines, hides all that is in it, also a `ClipOut`: nobody knows what it would have hidden.
- **The stops of a gradient give a color $f(t)$ for each finite $t$**: before the first stop and after the last one, it is the color of this stop. `Pad` shows $f(t)$, also outside of 0 to 1. `Repeat` and `Reflect` repeat what $f$ has between 0 and 1, as today, so a stop outside only counts through the mix. The period stays the one of the geometry.
  - `GlyphPainter` moves the ends of a gradient to its first and last stop. This is right for color fonts only, because their format says so. `repeating-linear-gradient` of CSS needs the same, and the docs say how an engine does it.
  - A radial gradient takes $f$ at the smallest valid $t$, in the interpolation of the gradient. It gets no extra stop that is mixed in linear light.
  - What a period below one pixel gives is not promised. Plan 14 builds the mean color.
- **A glyph is turned around the origin of its place, before the matrix of the call, and the paint does not turn with it.** The reference is the turned outlines under one common paint. The same glyph drawn alone with a matrix would turn a gradient too.
- **A run has the immutable text of its whole part of the paragraph, and the part of it that each glyph shows.** `Slice` keeps the text and these parts, and copies nothing. So a cluster can be in two slices, and who extracts the text joins them by their place.
  - It is a part with a start and an end, and not one index. With an index only, nobody knows where the last cluster of a slice ends: the next one can be in another slice, or in a run with another font.
  - `TextRange` is in the primitives for this. A glyph that is not in the text has a part without a length.
- **The angle of an oblique style has a sign.** It counts when a face is found, in the order of CSS Fonts 4, which is another one for negative angles and for those below 11 degrees. The axis `slnt` has the opposite sign.
- **The size 0 returns before it touches a path or the glyphs of a font**, so a stroke with round caps makes no dots. A tab without a width does not divide by 0. The spacing of letters and words that the caller sets stays.
- **The spread of a shadow follows CSS only for the box that casts an outer shadow.** `RoundedRectF64.Inflate` and `Deflate`, and the hole of an inner shadow, keep their meaning.
- **`ITextTarget` and `IGlyphPainter` stay interfaces.** Their docs say that new members with a default body can come.
- **`ImageSource` and `PaintSource` stay closed.** A picture with a class of somebody else could never be sent to another process or written to a file.
- **The matrix of a call stays 2D, for ever.** Perspective belongs to a flat picture as a whole (plan 18). A matrix of 4 × 4 numbers for shapes would change all formulas, tiles and glyphs.

## Steps

- [x] `ColorMatrix` with 20 numbers, in both renderers, with `CreateOpacity`. The files of resvg that need the alpha column agree, such as `feColorMatrix/without-a-type`.
  - The names: `ColorMatrix.LuminanceToAlpha` replaces the alpha, and `LayerOptions.IsLuminanceMask` multiplies it. The layer can have both, first the matrix.
  - A matrix that fills what is empty adds one transparent rectangle to its layer. So the bounds, the comparison of redraws and both renderers need no rule for it.
  - The color of a pixel with an alpha below 1/255 counts in proportion for the new alpha. Otherwise the invisible end of a blur would become opaque.
  - The files of `feColorMatrix` ask for linear light, so the test draws them in a frame that mixes linear light. Six of them differ from resvg, which rounds to 8 bits between its steps: an exact calculation gives our pictures.
- [x] `RenderResult` of `VulkanRenderer.Render`, `BitmapRenderer.Render` and what calls them. A test for each limit in the docs: what is reported, and that a frame below it reports nothing.
- [x] The spread of an outer shadow. The cases of the formula are in `box-shadow-radius-generated.html` of [web-platform-tests](https://github.com/web-platform-tests/wpt).
- [x] Offsets of stops outside of 0 to 1, for all gradients and ways to repeat. The start of a radial gradient has no negative radius, so its color there is computed. The tests: stops at 0.25 and 0.75 with `Repeat` as today, negative ones and ones beyond 1, equal ones, a cone that shrinks, a transparent colored tip, and offsets whose difference is too large for a `float`.
- [x] `GlyphRun` with rotations: `Bounds`, `Slice`, the comparison of redraws, `PathBuilder.AddGlyphs`, both renderers, painted glyphs. A run without rotations costs one test. A turned glyph equals its turned outline, under the paint of the whole run.
  - A `GlyphRotation` comes from an angle, or from a direction as `PathMeasure` gives it. It has no scale, so its sine and cosine are always right.
  - `GetGlyphTransform` gives the whole matrix of a glyph, so that a reader of a run cannot forget the rotation.
  - A run that turns one glyph draws all of them as exact outlines. Images of small glyphs only have a few places within a pixel, and no angles.
- [x] The text and the clusters of a run. `TextLayout` gives them only if an option asks for it, so a screen never pays. The tests: right to left, where the indices fall, two marks in one cluster, a ligature, an added hyphen, and an ellipsis.
- [x] `FontOptions`, the angle of `FontStyle`, the size 0. `FontMetrics` is documented as numbers for the layout, and never as the box of the ink. The tests of the angle: a font with only negative angles, 0, both sides of 11 degrees, and that `WithSize`, `WithPalette` and the fallback keep it.
- [x] A field with a reference in `LayerOptions` and `RenderOptions`, with a test that code of a caller for the later versions already compiles today.
- [x] What the docs promise is read once more: a `Bitmap` can get other primaries than sRGB, a target can get other colors, new kinds of things can appear in a picture, and caches know an object by its reference. Also: a color profile that is refused today can be read later, an image that is reduced today because it is too large can be sharp later, shaping can change with the version of HarfBuzz and of Unicode, and a `RenderResult` can have new kinds of limits.
- [x] The review of the API and the docs for these types. It found ten points, which are corrected. One detail stays on purpose: while a stroke with too many dashes is kept, each frame looks for it among all kept shapes. Without such a stroke, no frame does.

The two renderers should need no more instructions in the five scenes of the benchmarks. Counted on an Apple M4 Pro without a profile, all are within 0.1 % of before, except `Map` with a GPU. It needs 0.18 % more, about one instruction for each command, and takes the same time. Nearly all of this comes with `RenderResult`. Three other ways to note a limit in the loop over the commands need as many, so the simple one stays.
