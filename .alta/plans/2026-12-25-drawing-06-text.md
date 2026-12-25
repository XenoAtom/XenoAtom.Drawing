---
title: "Drawing 6: text"
status: draft
created: 2026-12-25
summary: Fonts and fallback, shaping with HarfBuzz, line breaking and mixed directions, paragraphs with hit testing, a glyph atlas with grayscale and LCD coverage, color glyphs.
---

# Drawing 6: text

Read [the overview](2026-12-25-drawing-00-overview.md) first. This is the largest plan. Its first part creates `src/XenoAtom.Drawing.Text/`, draws nothing, and needs plans 2 and 5. Its second part draws glyphs in `src/XenoAtom.Drawing.Vulkan/` and needs plans 3 and 4.

## The types

| Type | Notes |
| :--- | :--- |
| `FontFace` | A font of a file, a stream or memory. Immutable and shared: names, metrics, coverage, axes of variation |
| `Font` | A face with a size, values of the axes and OpenType features |
| `FontCollection` | The fonts of the system, of a folder or of memory. Finds a face by family, weight, width and style, as CSS does, and a fallback for a character and a language |
| `TextShaper` | Text, font, direction, script, language, features → `GlyphRun`. The only place that knows HarfBuzz |
| `TextLayout` | An immutable paragraph: lines, runs, baselines, size. Hit testing, caret positions, rectangles of a selection |
| `TextLayoutBuilder` | Text with styles for ranges: font, size, color, spacing, underline, inline boxes. Width, alignment, wrapping, line height, ellipsis, maximum of lines |

`XenoAtom.Drawing.Text` does not reference `XenoAtom.Drawing`: measuring text works without a renderer. The two meet in `GlyphRun` of the primitives.

**The native library.** The package works after `dotnet add package` on Windows, macOS and Linux, with the binaries of `HarfBuzzSharp.NativeAssets.*` if plan 5 found that they export what is needed. On Alpine and Melody it uses `libharfbuzz.so.0` of the system. The docs say how to leave the binaries out.

## First part: from a string to a paragraph

- [ ] Data of Unicode 18 as compact tables, written by a generator in `eng/`: script, bidirectional class, line break class, grapheme and word breaks, emoji properties, mirrored characters. The size of the tables is part of the review.
- [ ] Bidirectional algorithm (UAX #9). All 582,553 test lines of Unicode pass.
- [ ] Line breaking (UAX #14), with all 19,346 test lines. Grapheme and word boundaries (UAX #29), with their tests. Thai, Lao, Khmer and Burmese need a dictionary: until there is one, they break between clusters, and the docs say it.
- [ ] `FontFace`, `Font` and `TextShaper`. Shaped texts are kept in a cache with a budget. Shaping again at unsafe breaks after a line break.
- [ ] `FontCollection`: Fontconfig-free reading of the font folders on Linux, DirectWrite or the registry on Windows, Core Text on macOS. Fallback by script and coverage. A way to run without system fonts, which the tests use.
- [ ] `TextLayout`: lines, alignment, justification, tabs, ellipsis, decorations with the metrics of the font, mixed directions, caret and selection.
- [ ] Fonts for the tests: small free fonts in the repository with their licenses, for Latin, Arabic, Hebrew, Devanagari, Thai, Han, emoji (COLRv1 and bitmaps) and a variable font.

## Second part: from glyphs to pixels

- [ ] Drawing of a `GlyphRun` in `PictureRecorder`.
- [ ] The atlas: coverage of glyphs, filled by the GPU with the shader of the tiles. Four horizontal positions between pixels. Large glyphs are tiles. The atlas has a budget and gives back what is not used.
- [ ] **Weight in linear light.** Black text gets thinner and white text bolder than with encoded blending, which users see as wrong. A correction of the coverage, which depends on the brightness of the text color and is computed in the shader, brings back the weight that people know. Look at `EnhanceContrast` and the gamma ratios of DirectWrite (in Windows Terminal), and at the mask gamma of Skia. Compare the mean darkness of a page of text with encoded blending, for black on white, white on black and gray, and keep the strength as an option.
- [ ] **LCD text.** Coverage per channel from three times the horizontal samples, the filter of FreeType or DirectWrite, blending with two sources. Orders RGB and BGR. It falls back to grayscale by itself: in a layer that is not opaque, with rotation, or without the feature of the device. The caller says what the screen is; the default is grayscale.
- [ ] Color glyphs: COLRv0 and COLRv1 as recorded pictures (gradients need plan 8), bitmaps as images (plan 7).
- [ ] **Small sizes.** Compare 11 to 14 pixels at 100 % with FreeType and with the text of the system, in pictures. When horizontal stems are visibly blurred, add an automatic vertical fit: baseline, x-height and cap height on whole pixels.
- [ ] The scene of a text editor and of a page of text join the scenes of plan 4, with the comparison with Skia.
- [ ] `doc/text.md` with pictures, and the review.

## Tests

The shaping results against `hb-shape` for a list of texts in all scripts of the test fonts. Layouts as readable text snapshots: lines, positions, runs. Golden images for glyphs, LCD and color glyphs. A layout of a long text does not allocate per glyph. Broken fonts from a small set of damaged files never crash the process: HarfBuzz checks its tables, our own code too.

## Not in this plan

Editing of text, vertical writing (leave the place in the types), hyphenation, a managed shaper, Slug for text in 3D.
