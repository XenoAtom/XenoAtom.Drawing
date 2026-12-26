---
title: "Drawing 11: what must be right before the first packages"
status: in-progress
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
| `Render` returns nothing, and the docs say what is left out at a limit | `RenderResult`, which says whether something was left out, and by which limit | From `void` to a value breaks compiled callers. An engine cannot show a frame as right that lacks a part |
| `Shadow.Spread` is added to each radius | Small corners grow less than the spread, by [the formula of CSS](https://drafts.csswg.org/css-backgrounds-3/#corner-shaping) | Pixels. Our docs already say "as `box-shadow` of CSS" |
| Offsets of gradient stops are clipped to 0 to 1 | Each finite offset counts | Pixels. `linear-gradient(red -20%, blue 130%)` is valid. `GlyphPainter` has the code for color fonts already |
| A `GlyphRun` has a position for each glyph | It can also have a rotation for each glyph, the text it came from, and the cluster of each glyph | Who reads a run without knowing the rotations draws them upright, without an error. A PDF of a picture without the text cannot be searched, and nothing can repair that after recording |
| `FontSlant` is upright, italic or oblique | `FontStyle` also has the angle of an oblique style | It is part of equality and of finding a face |
| Each part of a `Font` is one more constructor | One `FontOptions` with variations, features and palette, which later gets synthetic styles, own colors and changed metrics | Four additions in four versions would be a bad set of overloads |
| `Font` and `GlyphRun` refuse the size 0 | It draws nothing and has no width | Common in style sheets. From an exception to a result is a change of behavior |

## Decisions

- **A matrix reads and sets the alpha.** A constant in the row of the alpha can make a color where the layer has none. Such a layer reaches as far as its clip, like the blend modes that do. The luminance as a mask (`mask-type: luminance`) multiplies by the alpha that is there, and `feColorMatrix` with `luminanceToAlpha` replaces it. Both are needed, and their names must say which is which.
- **The numbers of a matrix stay those of the frame** by default. Plan 13 adds a fixed space as an option, so nothing changes for who does not set it.
- **`RenderResult` is a small struct**, the same for both renderers. It names the kinds of limits that were reached. It costs a frame nothing, because each limit already knows.
- **`ITextTarget` and `IGlyphPainter` stay interfaces.** Their docs say that new members with a default body can come.
- **`ImageSource` and `PaintSource` stay closed.** A picture with a class of somebody else could never be sent to another process or written to a file.
- **The matrix of a call stays 2D, for ever.** Perspective belongs to a flat picture as a whole (plan 18). A matrix of 4 × 4 numbers for shapes would change all formulas, tiles and glyphs.

## Steps

- [x] `ColorMatrix` with 20 numbers, in both renderers, with `CreateOpacity`. The files of resvg that need the alpha column agree, such as `feColorMatrix/without-a-type`.
  - The names: `ColorMatrix.LuminanceToAlpha` replaces the alpha, and `LayerOptions.IsLuminanceMask` multiplies it. The layer can have both, first the matrix.
  - A matrix that fills what is empty adds one transparent rectangle to its layer. So the bounds, the comparison of redraws and both renderers need no rule for it.
  - The color of a pixel with an alpha below 1/255 counts in proportion for the new alpha. Otherwise the invisible end of a blur would become opaque.
  - The files of `feColorMatrix` ask for linear light, so the test draws them in a frame that mixes linear light. Six of them differ from resvg, which rounds to 8 bits between its steps: an exact calculation gives our pictures.
- [ ] `RenderResult` of `VulkanRenderer.Render`, `BitmapRenderer.Render` and what calls them. A test for each limit in the docs: what is reported, and that a frame below it reports nothing.
- [ ] The spread of an outer shadow. The cases of the formula are in `box-shadow-radius-generated.html` of [web-platform-tests](https://github.com/web-platform-tests/wpt).
- [ ] Offsets of stops outside of 0 to 1, for all gradients and ways to repeat, with the code that color fonts use. The start of a radial gradient has no negative radius, so its color there is computed.
- [ ] `GlyphRun` with rotations: `Bounds`, `Slice`, the comparison of redraws, `PathBuilder.AddGlyphs`, both renderers, painted glyphs. A run without rotations costs one test. A turned glyph equals the same glyph drawn alone with a matrix.
- [ ] The text and the clusters of a run. `TextLayout` gives them only if an option asks for it, so a screen never pays.
- [ ] `FontOptions`, the angle of `FontStyle`, the size 0. `FontMetrics` is documented as numbers for the layout, and never as the box of the ink.
- [ ] What the docs promise is read once more: a `Bitmap` can get other primaries than sRGB, a target can get other colors, new kinds of things can appear in a picture, and caches know an object by its reference.
- [ ] The review of the API and the docs for these types.

The two renderers must need no more instructions in the five scenes of the benchmarks.
