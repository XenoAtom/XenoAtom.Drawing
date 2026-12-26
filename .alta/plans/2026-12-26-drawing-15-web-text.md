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
  | `Build` | +1.1 % | −3.4 % | −3.1 % | +2.0 % |
  | Lines for a new width | −8.7 % | −9.4 % | −11.0 % | −1.3 % |
  | `Measure` | −7.1 % | −6.2 % | −6.5 % | −4.3 % |

  With a profile, all are faster, by 0.5 to 11 %. The numbers are the ones after the steps for drawing, fonts and words, which are in the same code.
- **The tables of Unicode** have 61,538 bytes, with the new properties for sentences, vertical text, letters that join and emoji.

**Fonts.** None of these holds back the API above or the drawing below.

- [x] **WOFF2 and WOFF**, unpacked by `FontFace.Load`. .NET has both decompressors, but WOFF2 also stores the outlines and the widths in [another form](https://www.w3.org/TR/WOFF2/#table_format-0), which is built back. WOFF2 is 65 % of the font files of the web.
  - **No size in a file is trusted.** Memory grows with the data that is really there, up to `FontLoadOptions.MaxUnpackedBytes`, 128 MB by default. The readers are safe code on spans, so a read outside of the data always throws.
  - **The conformance tests of the W3C:** all 298 files of [`css/WOFF2`](https://github.com/web-platform-tests/wpt/tree/632168c8/css/WOFF2) give a font or an `InvalidDataException`, as they should, and 291 of the 292 files for WOFF. The last one, `directory-4-byte-002.woff`, lacks the padding after its last table, and browsers accept it too.
  - **Against other tools:** 11 fonts packed by fonttools and by [Google's encoder](https://github.com/google/woff2/tree/116d85ce) come back with the same outlines, bounds and other tables. 50,000 damaged files give the same outlines as Google's decoder, or an exception where one of the two is stricter: we refuse a tag that is there twice, an unknown kind of font, a missing `head`, index formats that contradict each other, and fonts of a collection that share a table and describe it in different ways. We accept what browsers accept too: bytes behind the compressed data, and steps of an outline that are too large for a font.
  - Unpacking takes 1.4 ms at most for a font of 95 KB. The repository has its own small fonts from both tools (`eng/fonts/pack.py`), and a test with 3,000 damaged files.
- [ ] **A newer HarfBuzz.** 15.0.0 lacks fixes for flags on which breaking a line without shaping again rests, and for crashes and hangs with broken fonts. XenoAtom ships no native builds of its own, so this step waits for a newer version in Alpine and in the packages `HarfBuzzSharp.NativeAssets`, and the other steps do not wait for it. Alpine has 15.1.0 now, NuGet still 15.0.0 (2026-12-26). Until then, a test compares lines broken with these flags with lines that are shaped again, and where 15.0.0 is wrong, the line is shaped again. What the new version makes unnecessary is listed beside its number, in `src/Directory.Packages.props`.
  - **A font of 816 bytes can hang the process** (`cb6c536a0446aa9772672f0e1f872e47e9cb3915.ttf` of the tests of HarfBuzz, with the text `ABCD`): two cursive lookups with different flags tie the letters into a circle, and a mark on one of them makes HarfBuzz walk it forever. Fixed in 15.1.0 (`703509a9d9`). We cannot see such a circle before HarfBuzz makes it, so `doc/fonts.md` warns about fonts of strangers. `ShapingLoopTests` has the same rules in a font of its own, in a process of its own, and is skipped until the new version is there.
  - `gdef-mark-glyph-sets-aliased-all-glyphs.ttf` (262 KB) takes 8 seconds, once for each face. Also fixed after 15.0.0.
- [x] **Synthetic bold and slant**, for a page that has only the regular face: `FontOptions.SyntheticBold` and `SyntheticSlant`, and `FontStyleRange.GetSynthesis`, which says when a browser does it and by how much. Nothing does it by itself.
  - As in the web-platform-tests, a bold text keeps its advances, and a face with a range of slants is never slanted. HarfBuzz makes a bold font higher, and its vertical advances longer, so measures and shaping use the instance with the strokes of the font.
  - Pictures in color are slanted, and never bolder. An upright text in a vertical line is slanted by a matrix of the engine.
- [x] **Changed metrics:** `AscentOverride`, `DescentOverride` and `LineGapOverride`. `size-adjust` is another size. `Font.VerticalMetrics`, `Font.GetBaseline`, and the numbers for sub- and superscript in `FontMetrics`.
- [x] **Own colors of a palette:** `FontOptions.PaletteColors`, and `FontPalette.Colors` to read those of the font.
- [x] **Broken fonts:** all 1,922 test fonts of [OTS](https://github.com/khaledhosny/ots) (`a87547d3`) and HarfBuzz (`bf542403`), in memory that ends at a page without access. Each one was asked for all that the library reads, shaped in three directions, cut, measured and drawn. No crash, no read outside of the memory, and no exception but `InvalidDataException`, which 392 of them give.
  - One font makes HarfBuzz 15.0.0 hang, see the step above.
  - **A limit for a font that makes a short text very long:** with more than 64 glyphs for one character, the text counts as missing in it. HarfBuzz itself only stops at 65,536.

**Drawing**

- [x] **The look of a run**: `GlyphOptions` with `IsGray` and `IsExact`, two bits in the command. The exact place needs no way without the atlas, because the key of an image has 1/16 of a pixel in both directions already. `antialiased` of CSS is `IsGray` and nothing else: the weight of text stays a value of the frame.
- [x] **`DrawGlyphs` with spans** of glyphs, positions and rotations, which the recorder copies: `GlyphSpan`. A text that is new in each frame, such as a counter or a label on a canvas, then needs no `GlyphRun` and allocates nothing.
  - The images of its glyphs stay in the atlas as for any other text. Only the work for each run is done again, and a finished `Picture` has a `GlyphRun` for each copy.
  - The five scenes do not pay for it: `Board` needs 0.5 % fewer instructions than before, the others the same within 0.05 %.
- [x] **Gaps for `text-decoration-skip-ink`:** `GlyphRun.GetInk` gives where the ink lies between two heights. This is the default for each underlined link. Each glyph gives one part, as in the browsers, so a line does not go on inside of a letter. The margin and the gaps belong to the engine.
- [x] **Vertical text:** `ShapingOptions.IsVertical` and `TextAnalysis.GetUprights`. In the atlas, places are rounded along the line, so a run says where its line goes: upright glyphs in a vertical line have the same matrix as in a horizontal one.
  - **The shaper turns what has no glyph for vertical text**, such as `ー` with a font without `vert`. An engine that had to ask for this would forget it, and see it only with some fonts. The glyph takes its horizontal advance and lies across the middle of the line, as sideways text beside it does. Its run is drawn with tiles, which is rare enough.
  - `RightToLeft` goes up, so pieces with an odd level keep their order without a rule of their own. `Auto` goes down.
- [x] **One paint for a whole `TextLayout`, and the outline of all its glyphs:** `PictureRecorder.CreateTextTarget(paint)`, because the library for text does not know `Paint`, and `TextLayout.AddOutline`. `PathBuilder.AddGlyphs` now makes the outer contours clockwise for each font. Before, a line through a text with a TrueType font cut holes into its letters.
- [x] **Text that zooms:** new images of the glyphs in each frame are fast enough, so there is no other design. `scenes --zoom` measures a page that grows by 0.3 % or 2 % with each frame. These are the milliseconds of a frame at 3072 × 2048 on an Apple M4 Pro, in the middle and for the longest one, with the slower of the two speeds:

    | | The processor | The GPU | The same page without zoom | With tiles in place of images |
    | :--- | ---: | ---: | ---: | ---: |
    | Page | 1.2, at most 3.6 | 0.5, at most 4.9 | 0.3 + 0.4 | 3.8 + 5.1 |
    | Editor | 0.5, at most 3.3 | 0.8, at most 1.8 | 0.4 + 0.6 | 0.7 + 0.9 |
    | Web article | 0.4, at most 3.8 | 1.0, at most 2.3 | 0.1 + 0.2 | 0.3 + 0.9 |

    A screen with 120 Hz has 8.3 ms. Without a GPU and with 8 threads, `Page` takes 2.1 ms, at most 5.3 ms.

**Languages without spaces**

- [x] Words of Thai, Lao, Khmer and Burmese in `XenoAtom.Drawing.Text.Words`, from the lists of ICU 79.1 in a compact form: 179,081 words in 647 KB. `TextLayout` takes them too, with `TextLayoutOptions.Segmenter`.
  - **The licenses** allow it, and ask for their text in the package. So `eng/words` writes the notices together with the lists, and no package is made without them.
  - **How a text is divided:** with the fewest unknown letters, then with the fewest words. ICU takes the longest word that lets two more words follow. The result is nearly the same. This is the part of our starts of words that the ICU 78.1 of macOS has too, in articles and in the Universal Declaration of Human Rights:

    | Thai | Lao | Khmer | Burmese |
    | ---: | ---: | ---: | ---: |
    | 99.4 % | 99.8 % | 99.6 % | 99.9 % |
  - **Unknown letters:** up to 12 stay together, because a line that ends inside of a name is wrong. A longer row is another language with the same letters, and can end anywhere.
  - **The lists are automata**, in which equal ends of words are there once. The first text in a language takes 4 to 8 ms, and a letter then 13 to 26 ns.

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
