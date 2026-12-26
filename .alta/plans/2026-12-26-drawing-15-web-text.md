---
title: "Drawing 15: text for a web engine"
status: in-progress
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
| `ShapedText` | A small struct: the glyphs that the cache shares, the font, and the range in the paragraph. It has the advances along the line, carets inside of ligatures, what the font lacks, and a `GlyphRun` |
| `TextAnalysis` | Directions, scripts, characters, words, sentences and line breaks, into memory of the caller |
| `LineBreakOptions` | `line-break` and `word-break` of CSS, the language, and a source of words. A paragraph can have several, as `LineBreakPart` |
| `FontStyleRange` | What a face can do. `FindBest` chooses among several with the rules of CSS, also for files that are not loaded |
| `IWordSegmenter` | Words of languages without spaces. The data is in a package of its own |

- **An advance is along the line**, and an offset is a point. Then vertical text needs no second type.
- **`ShapedText` is a struct with the places of the paragraph.** The cache shares one result between all sizes and all places of a word, so a class could know neither, and each caller would add a start and pass a size. As a struct it knows both, and shaping, cutting and measuring allocate nothing.
- **`TextShaper.Cut` always gives the right glyphs for a line that ends there.** If both places are safe, they are the same glyphs. If not, the part is shaped again with what the glyphs remember: font, features, language and the letters around. So nobody has to ask first, and nobody can pass other options by mistake.
- **Another color is not a cut.** `GetGlyphs(part)` gives the indices for `GlyphRun.Slice`. A ligature belongs to the part where it starts.
- **A fallback is an order of faces** for a script, a language, a style and a look, and then the question which face has the character. `FontCollection` remembers the orders. So neither a new size nor thousands of different characters search again, and an answer never depends on earlier questions. `TryGetFallback` also gives the length of the text that the font has, or that no font has: then the loop of an engine always goes on, also with a damaged font.
- **Each character asks for its font alone**, or each word where letters join. So the answer depends neither on what comes after it nor on the direction, and a layout and an engine get the same one.
- **HarfBuzz gets one character on each side of a piece: the one that joins it.** It looks at five characters only, and an Arabic letter joins the one before it over any number of marks. So our own table has `Joining_Type`, and a test compares it with HarfBuzz for each character. The key of the cache has these two characters and nothing else around the piece, so a word between spaces is there once. A piece that cannot join does not search, so many pieces of a long row of marks take time for its length only.
- **Scripts are one value for each unit**, as the levels are, and `UnicodeScript` is public with numbers that never change.
- **Features have a range of the text**, so kerning works across elements where the look does not change. This is a type of its own for the shaper. The `FontFeature` of a font stays without a range.
- **What changes the look of existing text is asked for:** synthetic styles, words from a list, another way to find a face. The defaults stay.
- **A hit in the cache allocates nothing.** A new `GlyphRun` is made when a line changes, and not in each frame.

## Steps

**The API below the layout**

- [x] The shaper and the shaped text.
- [x] The analysis. The Unicode files pass through the public API. The options of CSS follow the tables of `css/css-text` in [web-platform-tests](https://github.com/web-platform-tests/wpt).
- [x] Fallback for one cluster, with the language and the look of an emoji. Finding the best face among styles that a caller gives, because the rules of `@font-face` belong to the engine, also for files that are not loaded yet.
- [x] `FontFace` gives the bytes of a table, so an engine can read what we do not, such as `MATH`.

How it is proven:

- **A small engine on the public types makes the lines of `TextLayout`:** 4,000 random texts with four fonts, in all directions, with the same line ends, glyphs, carets and selections. The engine follows [`doc/text-lines.md`](../../doc/text-lines.md), and another test runs the code of that page itself with texts where engines go wrong.
- **`Cut` gives the glyphs of the part shaped alone**, for random parts of all test texts with all test fonts. The flags of HarfBuzz 15.0.0 are wrong in three cases, and there a cut always shapes the part again: a text against the direction of its script that is not only a number, a text with many syllables of which some are broken, and half a flag with a variation selector. A newer HarfBuzz that passes the test without this removes it (`TextShaper.HasWrongFlags`).
- **`TextLayout` did not get slower.** Instructions without a profile of the JIT, against `86e3438f`:

  | | Label | English | Arabic | Text with fallback |
  | :--- | ---: | ---: | ---: | ---: |
  | `Build` | +0.9 % | −2.7 % | −2.6 % | +2.2 % |
  | Lines for a new width | −8.1 % | −8.1 % | −9.8 % | −0.6 % |
  | `Measure` | −4.3 % | −1.2 % | −1.2 % | −1.0 % |

  With a profile, all are faster, by 1 to 10 %.
- **The tables of Unicode** have 61,538 bytes, with the new properties for sentences, vertical text, letters that join and emoji.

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

**The options of CSS** follow the text of CSS Text 4, with these exceptions, where the text, the tests and the browsers disagree:

- `normal` lets a line start with small kana. The text forbids it, but the web-platform-tests, ICU, UAX #14 and all three browsers allow it.
- The tests `*-ja-pr-normal`, `*-zh-pr-normal` and their strict forms contradict other tests and fail in all browsers. We do not follow them.
- `loose` also lets a line start with an ellipsis after an ideograph, as the tests and Firefox do.
- `keep-all` keeps letters, digits and ideographs together, and nothing else. The tests `word-break-keep-all-001` and `-002` want more.
- `Loose`, `Normal` and `Strict` keep `!important`, `23/Jan` and `a|b` together, and break after the hyphen of `ABCD-1234`, as all browsers do. `Default` is UAX #14 as `TextLayout` has it.

**Zero allocations:** analysis of any text, shaping of text that is in the cache, all measurements of a `ShapedText`, and drawing glyphs that change in each frame.
