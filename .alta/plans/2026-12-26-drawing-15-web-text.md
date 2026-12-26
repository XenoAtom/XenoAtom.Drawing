---
title: "Drawing 15: text for a web engine"
status: ready
created: 2026-12-26
summary: The parts below TextLayout as a public API - shaping, analysis, fallback - and what web pages add - WOFF and WOFF2, synthetic styles, changed metrics, gaps in underlines, vertical text, and words of Thai, Lao, Khmer and Burmese.
---

# Drawing 15: text for a web engine

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). It needs [plan 11](2026-12-26-drawing-11-contracts.md), and otherwise only touches `XenoAtom.Drawing.Text`, so it can be built beside the plans of the renderer.

A web engine has a layout of its own and does not use `TextLayout`. What it needs below that exists and is tested, but is `internal`. So the largest part of this plan is an API and not an algorithm. **`TextLayout` must use the same public types**, as the proof that they are enough.

## The types

| Type | For |
| :--- | :--- |
| `TextShaper` | A piece of a paragraph with its font, direction, script, language and features. The whole paragraph is given, so letters that join see their neighbors |
| `ShapedText` | Advances along the line, places where a cut changes nothing, carets inside of ligatures, characters that the font lacks, and a `GlyphRun` for a range |
| `TextAnalysis` | Directions, scripts, clusters, words, sentences and line breaks, into memory of the caller |
| `LineBreakOptions` | `line-break` and `word-break` of CSS, the language, and a source of words |
| `IWordSegmenter` | Words of languages without spaces. The data is in a package of its own |

- **An advance is along the line**, and an offset is a point. Then vertical text needs no second type.
- **Not each place is a cut.** A range that begins inside of a ligature, or where letters join, has no glyphs of its own. `ShapedText` says which ranges are safe. For another one, it gives the glyphs of the whole clusters and where to clip them, or the caller shapes again.
- **Features have a range of the text**, so kerning works across elements where the look does not change. This is a type of its own for the shaper. The `FontFeature` of a font stays without a range.
- **What changes the look of existing text is asked for:** synthetic styles, words from a list, another way to find a face. The defaults stay.
- **A hit in the cache allocates nothing.** A new `GlyphRun` is made when a line changes, and not in each frame.

## Steps

**The API below the layout**

- [ ] The shaper and the shaped text.
- [ ] The analysis. The Unicode files pass through the public API. The options of CSS follow the tables of `css/css-text` in [web-platform-tests](https://github.com/web-platform-tests/wpt).
- [ ] Fallback for one cluster, with the language and the look of an emoji. Finding the best face among styles that a caller gives, because the rules of `@font-face` belong to the engine, also for files that are not loaded yet.
- [ ] `FontFace` gives the bytes of a table, so an engine can read what we do not, such as `MATH`.

**Fonts.** None of these holds back the API above or the drawing below.

- [ ] **WOFF2 and WOFF**, unpacked by `FontFace.Load`. .NET has both decompressors, but WOFF2 also stores the outlines and the widths in [another form](https://www.w3.org/TR/WOFF2/#table_format-0), which is built back. The size in a header is not trusted, the limit is 128 MB by default. A fuzzer runs against the new decoder. WOFF2 is 65 % of the font files of the web.
- [ ] **A newer HarfBuzz.** 15.0.0 lacks fixes for flags on which breaking a line without shaping again rests, and for crashes and hangs with broken fonts. XenoAtom ships no native builds of its own, so this step waits for a newer version in Alpine and in the packages `HarfBuzzSharp.NativeAssets`, and the other steps do not wait for it. Until then, a test compares lines broken with these flags with lines that are shaped again, and where 15.0.0 is wrong, the line is shaped again.
- [ ] **Synthetic bold and slant**, for a page that has only the regular face. HarfBuzz changes outlines, advances and the places of marks.
- [ ] **Changed metrics** (`ascent-override` and others), vertical metrics, baselines, the numbers for sub- and superscript.
- [ ] Own colors of a palette.
- [ ] Broken fonts of the test files of [OTS](https://github.com/khaledhosny/ots) and HarfBuzz: no crash, no hang, and a limit for a font that makes a short text very long.

**Drawing**

- [ ] **The look of a run**: without LCD, and at its exact place without fitting. Today both are options of the whole frame, and small glyphs lie on quarters of a pixel also without fitting. The exact place needs a way without the atlas, or finer places in it. Test: two runs that are less than a quarter apart. The rest is a few bits in the command and in the key of the atlas, and no change of a shader.
- [ ] **`DrawGlyphs` with spans** of glyphs, positions and rotations, which the recorder copies. A text that is new in each frame, such as a counter or a label on a canvas, then needs no `GlyphRun`.
- [ ] **Gaps for `text-decoration-skip-ink`:** where the ink of a run lies between two heights. This is the default for each underlined link.
- [ ] **Vertical text:** shaping from top to bottom, and which characters stay upright. In the atlas, places are rounded along the line, so a run says where its line goes: upright glyphs in a vertical line have the same matrix as in a horizontal one.
- [ ] **One paint for a whole `TextLayout`, and the outline of all its glyphs.** Both are a loop over the runs today, which must know the runs without glyphs, and the lines below and through the text.
- [ ] **Text that zooms:** first a benchmark of a page that grows in each frame, with new images of the glyphs and with tiles. Only if neither is fast enough, a design.

**Languages without spaces**

- [ ] Words of Thai, Lao, Khmer and Burmese in `XenoAtom.Drawing.Text.Words`, from the lists of ICU in a compact form. The licenses of the lists are read first, because two of them have terms of their own. `TextLayout` takes them too.

## Left to the engine

Hyphenation, `letter-spacing`, justification, small capitals, emphasis marks, the styles of decorations, the names of features and generic families, loading. A hook for glyphs in SVG can come when an engine asks for it: Chrome does not draw them.

**Tests.** `hb-shape` as the reference for shaping in all directions, the files of Unicode, the exact outlines for gaps, turned and synthetic glyphs.

**Zero allocations:** analysis of any text, shaping of text that is in the cache, all measurements of a `ShapedText`, and drawing glyphs that change in each frame.
