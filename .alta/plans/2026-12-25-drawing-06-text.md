---
title: "Drawing 6: text"
status: done
created: 2026-12-25
summary: Fonts and fallback, shaping with HarfBuzz, line breaking and mixed directions, paragraphs with hit testing, a glyph atlas with grayscale and LCD coverage, color glyphs.
---

# Drawing 6: text

Read [the overview](2026-12-25-drawing-00-overview.md) first. This is the largest plan. Its first part creates `src/XenoAtom.Drawing.Text/`, draws nothing, and needs plans 2 and 5. Its second part draws glyphs in `src/XenoAtom.Drawing.Vulkan/` and needs plans 3 and 4. Its last step, the color glyphs, needs the gradients of plan 8 and the bitmaps of plan 7.

## The types

| Type | Notes |
| :--- | :--- |
| `FontFace` | A font of a file, a stream or memory. Immutable and shared: names, metrics, coverage, axes of variation |
| `Font` | A face with a size, values of the axes and OpenType features |
| `FontCollection` | The fonts of the system, of a folder or of memory. Finds a face by family, weight, width and style, as CSS does, and a fallback for a piece of text, its language, its script and its look (text or emoji) |
| `TextShaper` | Text with what stands around it, font, direction, script, language, features → `ShapedText`. The only place that knows HarfBuzz |
| `ShapedText` | The `GlyphRun` to draw, and what a paragraph needs beside it: the place in the UTF-16 text of each cluster, advances that are not rounded, where the text may be cut without shaping again, carets inside of ligatures |
| `TextLayout` | An immutable paragraph: lines, runs, baselines, size. Hit testing, caret positions with both sides of a change of direction, rectangles of a selection |
| `ReusableTextLayout` | The same lines in memory that a builder fills again, for a text that changes often. It has no `GlyphRun`, so nobody can keep glyphs that change |
| `TextLayoutBuilder` | Text with styles for ranges: font, size, color, spacing, underline, inline boxes. Width, alignment, wrapping, line height, ellipsis, maximum of lines |

`XenoAtom.Drawing.Text` does not reference `XenoAtom.Drawing`: measuring text works without a renderer. The two meet in `GlyphRun` of the primitives.

**The native library.** The package works after `dotnet add package` on Windows, macOS and Linux, with the binaries of `HarfBuzzSharp.NativeAssets.*` if plan 5 found that they export what is needed. The docs say how to leave the binaries out.

## First part: from a string to a paragraph

- [x] Data of Unicode 18 as compact tables, written by a generator in `eng/`: every property that the rules of the pinned versions of UAX #9, #14, #24 and #29 name. Beside the obvious ones, these are the paired brackets and their type, `Indic_Conjunct_Break` for rule GB9c, East Asian width and general category for line breaks, and the defaults of characters that are not assigned. The tables have a test of their own, against the source files. Their size is part of the review.
- [x] Bidirectional algorithm (UAX #9). All 582,553 test lines of Unicode pass.
- [x] Line breaking (UAX #14), with all 19,346 test lines. Grapheme and word boundaries (UAX #29), with their tests. Thai, Lao, Khmer and Burmese need a dictionary: until there is one, they break between clusters, and the docs say it.
- [x] `FontFace`, `Font` and `TextShaper`. Shaped texts are kept in a cache with a budget. Its key has everything that changes the result: the font instance, the features, the language, and the text around.
- [x] `FontCollection`: Fontconfig-free reading of the font folders on Linux, DirectWrite or the registry on Windows, Core Text on macOS. Fallback chooses for a whole sequence, never for a single character: base and marks, letters that join, variation selectors, emoji joined with ZWJ. A font can have every character of a sequence and still not the sequence, so shaping has the last word. A way to run without system fonts, which the tests use.
- [x] Breaking lines: a cut at an unsafe place shapes both sides again. That can change the width, so the line is fitted again, also with an ellipsis, and each round makes progress. The order of the runs is found for each line.
- [x] `TextLayout`: lines, alignment, justification, tabs, ellipsis, decorations with the metrics of the font, mixed directions, caret and selection.
- [x] Fonts for the tests: small free fonts in the repository with their licenses, for Latin, Arabic, Hebrew, Devanagari, Thai, Han, emoji (COLRv1 and bitmaps) and a variable font.

### Results: Unicode

The code is in `src/XenoAtom.Drawing.Text/Unicode/`, all internal. The generator and the files of Unicode are in `eng/unicode/`, whose readme says how to go to the next version.

**Tables: 56,778 bytes.** One lookup gives all properties of a character, in 8 bytes: 1014 different records, found through three stages. One table for each property would need 94 KB. A test compares every code point with the files. Where Unicode has a property in two files, the generator reads one and the test the other.

**Tests:** all 582,553 lines for directions, 19,346 for lines, 1944 for words and 853 for clusters. The lines for directions also run with characters of two UTF-16 units. Long random texts were compared once with the ICU of macOS, which differs only where a rule or a test line of Unicode says that ICU is wrong: a mark after a bracket that closes, and characters under an override beside an embedding.

**Speed**, nanoseconds for one UTF-16 unit of a text of 4096, on an Apple M4 Pro, without allocations after the first text. Shaping takes about 34 for each character (plan 5), so nothing was tuned here:

| Step | English | Arabic | Japanese |
| :--- | ---: | ---: | ---: |
| Properties | 0.99 | 1.01 | 0.99 |
| Clusters | 2.32 | 2.58 | 2.26 |
| Lines | 3.82 | 4.01 | 11.5 |
| Scripts | 1.32 | 1.45 | 3.69 |
| Directions | 0.26 | 11.4 | 0.27 |
| Words, only for a caret and a selection | 2.53 | 2.55 | 2.19 |

The time grows with the length only. Tests check it with a million characters of the kinds that make a simple implementation read a text again and again.

**Deviations**

- `Bidi_Mirrored` (rule L4) is not in the tables, although a rule names it: HarfBuzz turns the glyphs, with data of its own.
- Without a dictionary, a line can end between two clusters of Thai, Lao, Khmer or Burmese, but not after a vowel that is written before its consonant (`Logical_Order_Exception`), such as เ. A vowel after its consonant can still start a line, as า does.
- UAX #24 gives advice and no rules. A run follows `Script_Extensions`, a cluster is never cut, and a bracket that closes has the script of the one that opened.

### Results: fonts and shaping

`FontFace` and `Font` are public. `TextShaper` and `ShapedText` are internal, in `src/XenoAtom.Drawing.Text/Shaping/`.

**How it works**

- A `Font` points to an **instance**: the face at one place on its axes. Fonts of all sizes share it, because the shaper counts in 1/64 of a unit of the font. So one entry of the cache serves all sizes. Only a face with a table `trak` (fonts of Apple) or an axis `opsz` has other instances for other sizes.
- `ShapedText` has an advance for each UTF-16 unit. The width of any piece of a text is a sum, and so is the place of a caret, also inside of a ligature: the table `GDEF` says where, otherwise the ligature is divided evenly.
- The cache holds 4 MB by default. Its key is all that HarfBuzz gets, so a hit is always right. For scripts whose letters join, that includes up to five characters on each side. For the others, HarfBuzz does not look at them, so a word is there only once.
- The cache uses the `HashSet` of .NET and not `XenoAtom.Collections`: it finds a piece of a text without a string for the key.
- Nothing is disposable except the shaper. The garbage collector frees faces and instances, and with them the memory or the mapped file.

**Tests:** 56 texts in all scripts of the test fonts give the glyphs, places and safe cuts of `hb-shape`. Random texts are cut at every safe place, and both sides give the glyphs of the whole. Damaged fonts, a font that makes 16 million glyphs of one letter, and random UTF-16 do not crash. The packed library works in a new application, also with NativeAOT, with the binaries of the package and with the HarfBuzz of the system.

**Speed**, nanoseconds for one UTF-16 unit of lines of 40, on an Apple M4 Pro. A text in the cache does not allocate. A new one allocates its result, about 32 bytes for each unit, and its place in the cache.

| | Latin | Arabic | Devanagari | Japanese |
| :--- | ---: | ---: | ---: | ---: |
| Shaped | 54 | 108 | 347 | 27 |
| From the cache | 1.2 | 1.2 | 1.1 | 1.1 |

**What HarfBuzz does not do**

- When letters that join are forced into the other direction, HarfBuzz turns the text around, but not the characters around it. The shaper gives them on the other side.
- A place can be marked as safe although it is not, in text that nobody writes: broken syllables of Devanagari that are exactly 15 apart, and half a flag before a variation selector and another half. So `TextLayout` takes the width of what it cut, and does not assume it.

**What the review found.** The first round, by `gpt-6.3-astra`, had ten findings. All were right and are fixed, each with a test where one is possible. The ones to remember:

- `Memory.Pin` of an array that is already pinned gives a pointer that keeps nothing alive. Whoever hands it to native code must keep the memory too.
- One cluster can be wider than 32 bits have room for: a letter with 60,000 marks. So advances have 64 bits.
- HarfBuzz gives the numbers of glyphs in a damaged `cmap` as they are, also when the font has no such glyph.

**HarfBuzz of the system** must be version 7.0 or later, because `FontCollection` asks for color glyphs.

**Deviation:** Alpine needs no HarfBuzz of the system. The package `HarfBuzzSharp.NativeAssets.Linux` has binaries for musl too.

### Results: finding fonts

`FontCollection` is public: `System`, `FromFolder`, `FromFaces`, `Combine`, `Empty`, `GetFamilyNames` and `TryGetFont`. `FindFallback` is internal: `TextLayoutBuilder` uses it. The code is in `src/XenoAtom.Drawing.Text/Matching/`.

**Where the fonts of the system come from**

- **Linux:** the folders `fonts` of the XDG base directories, and `~/.fonts`. A relative path in a variable is ignored, as the specification says, and a variable without an absolute path counts as not set: its default is used.
- **Windows:** the folders of the system and of the user, and the files that the registry names elsewhere.
- **macOS:** three folders and Core Text together. Core Text does not name the fonts of the user interface, and the folders do not have the fonts that macOS downloads.

A font without outlines or bitmaps that HarfBuzz reads is left out, such as the PingFang of macOS 27 with its table `hvgl`. So is the font of last resort, which claims to have every character. Files are sorted, so that the same fonts give the same answers. A font of a file is only in memory while somebody uses it.

**How a fallback is chosen**

1. The look comes first, with the rules of UTS #51: text or emoji.
2. Then come lists of families that the systems have for each script. For Han, the language chooses between Chinese (simplified, traditional, Hong Kong), Japanese and Korean. Without a language it is simplified Chinese.
3. Then come all fonts that have the characters, those with the nearest style first. At most eight of them are shaped.
4. A font is only taken when the shaped text has no missing glyph, and when an emoji sequence is one glyph. When no font has the sequence, one that shows its parts is taken.

A character for private use gets no fallback, as in CSS: each font has another picture for it.

**Speed** on an Apple M4 Pro with 455 families: the first use of the system takes 48 ms, and 36 ms with NativeAOT, for 480 files. It takes longer when macOS has not read the files lately. All fonts of a file share one mapping: a mapping for each font took 11 ms more. Four threads would save another 16 to 17 ms and eight 17 to 20 ms, which is not worth the code. A fallback from the lists takes up to about 1 ms for the first text of a script. The first one that has to look at all fonts takes about 60 ms, because it reads their characters. `TextLayoutBuilder` remembers the answers.

**Tests of the systems:** Windows and macOS must find four families that each of them has, the generic names, and a fallback. A Linux can be without fonts, so there the search gets temporary folders, with folders in folders and links that lead back, and must give the exact files.

**Not in it:** bold and italic are not imitated, and fonts that are installed later are not seen.

### Results: paragraphs

`TextLayoutBuilder` and `TextLayout` are public, with the small types around them. The code is in `src/XenoAtom.Drawing.Text/Layout/`: `TextAnalysis` does what does not depend on the width, `LineComposer` the rest. So another width does not shape or analyze the text again.

**How it works**

- An **item** is a text with one font, script, direction and language. Its width is known for each UTF-16 unit. Styles that differ only in color or spacing do not cut it, so a kerning or a ligature goes across them.
- **The end of a line** is first found with the widths of the whole items. When glyphs depend on each other there, both sides are shaped again, and the end moves when the width has changed: eight times by one step, then by steps that double. So no text and no font makes a line take long.
- **`GlyphRun`:** `FontInstance` is the `GlyphSource`. Glyphs have their places in the layout, so runs with the same font are slices of one `GlyphRun`, also over several lines. The kind and the bounds of a glyph come from its outline, not from the font, because a damaged font can say something else. They are kept after the first time.
- **Fallback** is per character, and per word for scripts whose letters join. The builder keeps the answers in a `Dictionary` of .NET and not of `XenoAtom.Collections`, because it finds a piece of a text without a string for the key.

**Tests:** 9000 random layouts keep the rules that hold for every layout, such as: the lines have the whole text, a line ends only where it may, what is too wide cannot be cut, and a click on a caret gives the same caret. Each feature has tests of its own, and seven layouts are compared with a file that a person has read. The layouts were also drawn once and looked at.

**Speed** on an Apple M4 Pro, for a text whose words are in the cache. A layout allocates only itself, about 35 bytes for each unit.

| | English | Arabic | Three scripts with fallback |
| :--- | ---: | ---: | ---: |
| 1000 units from the start | 24 µs | 31 µs | 69 µs |
| 1000 units with another width | 9.5 µs | 9.6 µs | 22 µs |

A label of 20 units takes 0.59 µs. 23 kinds of hostile texts of 131,072 units take at most 0.16 s for a layout.

**Decisions**

- A line does not end inside of what a reader takes for one character, although UAX #14 allows it between a space and a mark.
- Letter spacing is as in CSS: a half on each side of a character, but none at both sides of a line, as one sees them, and none beside a tab. An added hyphen or ellipsis is one character more. Scripts whose letters join get none. At first, it came after each character, also after the last one: a file of resvg showed that a word on the right side then ended too early.
- A soft hyphen is shown as U+2010 where a line ends at it.

**Deviations**

- `TextShaper` and `ShapedText` stay internal. `TextLayout` gives the runs, and nobody needs the shaper alone yet.

**What the review found.** The second round, on the layout and `FontCollection`, had 17 findings. All were right and are fixed with tests. The ones to remember:

- U+001C to U+001E end a paragraph for UAX #9, but not a line for UAX #14. They end both now. Before, a layout repeated the rest of the text for each of them.
- A font can have the parts of an emoji sequence and not its picture. So each sequence is checked, not the text as a whole.
- The ellipsis has the style of the last character that is shown, so its width changes while the line is fitted.
- A damaged first font of a collection file hid the others.
- Oblique fonts are matched by their angle, as in CSS: from 14 degrees for `Oblique` and from 11 for `Italic`, first the steeper ones.

Two of its fixes went further here:

- **Tabs.** A place just before a stop, by rounding, goes to the next stop too, not only the exact stop.
- **Equal places.** Where two runs meet, both sides are different sums, and their rounding grows with the number of characters. The tolerance follows that. Four rounding steps were too few, and a part of the distance from the origin is too much for a line that is far away.

### Results: color glyphs

- [x] `TryPaint` of a font: COLRv0, COLRv1 and bitmaps (`sbix`, `CBDT`), with palettes. It needs only the contracts of plan 2, so it is in the first part.

HarfBuzz walks through the graphs. `PaintingReader` turns its calls into those of `IGlyphPainter`:

- It leaves out what a painter cannot draw: transforms that have no inverse together, with everything inside, and a gradient without a length or without colors.
- The axes of a variable font can make the radius of a gradient negative. Two other circles of the same cone replace it then.
- A sweep that starts and ends at the same angle is a hard change of color with `Pad`, and nothing with the other two.
- A fill without a clip is drawn when a group gives it an end, as the specification says for each blend mode. The painter gets a clip around the glyph for it.
- A glyph whose painting draws nothing, has no bounds or is over a limit is its outline or empty.
- The bounds of a painting are those of its clips, measured once for each glyph.
- SVG is not read.

**Palettes.** `FontFace.Palettes` has the names and the flags for light and dark backgrounds, `Font.WithPalette` chooses one. A palette is a part of the key of a `FontInstance`, so it is another `GlyphSource`. Colors of one's own instead of those of a palette are left out until somebody needs them.

**Limits.** HarfBuzz 15 cuts a graph off after 16,384 steps, but a step can have several calls, a large outline and many colors. The limits here come from all 4,012 emoji of the color font of Noto:

| | Median | Largest glyph | Limit |
| :--- | ---: | ---: | ---: |
| Calls of the painter | 135 | 16,603 | 32,768 |
| Depth of transforms, clips and groups | 6 | 10 | 64 |
| Points of the outlines | 726 | 80,582 | 262,144 |
| Color stops, counted before they are read | 3 | 203 | 8,192 |

Two more limits are for work that these numbers do not show:

- **Time for the outlines: 100 ms.** A glyph of a few kilobytes with 1,023 parts and thousands of variations takes 25 ms and can end without a point. HarfBuzz stops a single one there, but a painting can clip with it thousands of times. The time only counts when a glyph is measured, and the answer is kept.

  Only time that repeats counts, because the first read of an outline can wait for the disk, and a busy computer can pause it. So an outline that takes more than 6 µs is read again at once, and the shorter time counts. The 6 µs are the limit divided by the number of clips that the calls allow: shorter outlines cannot reach it together, however many there are. The most for one emoji of Noto is 1.1 ms, its longest outline takes 0.14 ms, and 1 of 1,000 outlines is read twice. Apple Color Emoji has only bitmaps, without outlines.
- **Regions of the axes: 1,024 numbers for one value** (regions times axes). HarfBuzz reads all of them again for each value of a graph that changes with the axes, and nothing can stop it on the way. A table with 65,535 regions took 2.8 s for 2,000 transforms. A font over the limit has no paintings. The variable fonts of macOS need at most 128.

**The slowest glyphs** that were found inside of all limits, on an M4 Pro, for fonts of 70 to 350 KB:

| Glyph | Time |
| :--- | ---: |
| Thousands of clips with an outline that takes 25 ms: cut off, no painting | 240 ms |
| 16,000 transforms that change with the axes, in 1,024 regions | 184 ms |
| 4,000 gradients with two stops that change with the axes, in 1,024 regions | 147 ms |
| 8,000 stops in the wrong order | 3 ms |
| 250,000 points in 2,500 clips | 7 ms |

They share the limit of the steps, so a glyph with all of it needs less than half a second.

A first limit of 10,000 calls dropped two of them. 262 of their groups use `SoftLight`, 313 `SourceIn`, and the others `SourceOver`. So `ReferenceGlyphPainter` has `SoftLight` now, with a test of numbers computed by hand.

**Speed** on an M4 Pro, for one emoji and a painter that draws nothing. A renderer does this once for each emoji and records it:

| 😀 as | Calls | Outlines | Points | Time | Allocated |
| :--- | ---: | ---: | ---: | ---: | ---: |
| Layers (COLRv0) | 32 | 10 | 649 | 7.7 µs | 20.9 KB |
| Graph (COLRv1) | 68 | 10 | 296 | 4.7 µs | 8.6 KB |
| Bitmap | 1 | 0 | 0 | 0.12 µs | 0 |

Every call of `TryPaint` allocates this, mostly the paths that the painter gets. The layers are other outlines of the same font, with more points. With one `PathBuilder` for a painting instead of one for each outline, it is less than half of what it was.

**Review** (the third round, only for the paintings, without damaged files). What it found and what is fixed with tests:

- Fills without a clip that a group limits were left out, and transforms that have no inverse only together were drawn.
- The limits did not count the transform into the space of the font, and a refused painting did not get its last pops.
- A fallback for an emoji could go back to the first palette when the font of the text itself was the best one.
- A blend mode that does not exist is `Clear`, as the specification says. A palette with the name 0xFFFF has none.
- `ReferenceGlyphPainter` painted circles without a radius, and the end of a repeated gradient had the color of its start. `InventedFont` went over its own limit.

Left out of it:

- A glyph whose bitmap is only in a smaller size of the font has none. Apple Color Emoji has nine sizes, and the largest one has all glyphs of the others. The search would read the two tables itself for a font that nobody knows.
- HarfBuzz gives angles as `float`, so 90° is not exact by 4e-8. Only a point exactly on the ray could show it.

**Tests.** Graphs of `InventedFont` are written as real tables. Read through HarfBuzz, they give the same pictures as `InventedFont` itself: all gradients and spreads, and the blend modes that `ReferenceGlyphPainter` has. The emoji of the test fonts look the same as layers and as bitmaps. 400 damaged fonts keep the rules of a painter.

## Second part: from glyphs to pixels

- [x] Drawing of a `GlyphRun` in `PictureRecorder`, with the rules for a renderer in `doc/glyphs.md`.
- [x] The atlas: coverage of glyphs, filled by the GPU with the shader of the tiles. The key of an entry is everything that changes its pixels: the `GlyphSource` by its reference, held weakly, the matrix with the size of the run and without its translation, the position between pixels, the mode (gray, LCD). Four horizontal positions, and one vertical position for text that stands still; decide with pictures of slow scrolling and zooming what happens in motion. Large glyphs, and glyphs with a rotation that changes, are tiles. The atlas has a budget and gives back what is not used. A clip that cuts a glyph uses its edges, as plan 4 has it.
- [x] **Weight in linear light.** Black text gets thinner and white text bolder than with encoded blending, which users see as wrong. A correction of the coverage in the shader brings back most of the weight that people know. It is an approximation: the right value depends on the background too, which the shader does not know. To match encoded blending, half-covered black needs a coverage of 0.786 on white, but 0.641 on dark gray. So choose the background for which it is calibrated, and say it in the docs. Look at `EnhanceContrast` and the gamma ratios of DirectWrite (in Windows Terminal), and at the mask gamma of Skia. Compare the width of stems, the contrast and the darkness of a page with encoded blending, for black on white, white on black and gray. Keep the strength as an option, with 0 for none.
- [x] **LCD text.** Coverage per channel from three times the horizontal samples, the filter of FreeType or DirectWrite, blending with two sources. Orders RGB and BGR. The first output is the color times its three coverages, the second one the three coverages; the factors are `One` and `InverseSource1Color`, and the alpha of the target stays 1. It is only right when these pixels reach the screen as they are, over something opaque. So it falls back to grayscale by itself: in any layer that is moved by a part of a pixel, scaled, filtered or transparent, over a target without opaque content, with rotation, or without the feature of the device. The caller says what the screen is; the default is grayscale.
- [x] **Small sizes.** Compare 11 to 14 pixels at 100 % with FreeType and with the text of the system, in pictures. When horizontal stems are visibly blurred, add an automatic vertical fit: baseline, x-height and cap height on whole pixels.
- [x] Color glyphs: the paintings of `TryPaint`, recorded once as pictures.
  - [x] Bitmaps, and layers with one color each (`COLR` version 0). They need the images of plan 7.
  - [x] The graphs of `COLR` version 1 without layers: gradients, and outlines in outlines with the clips by a path of plan 8. A gradient of a font starts at its first color and ends at its last one, wherever these are. If a circle would get a radius below 0 there, the gradient starts where the radius is 0, or one repetition later. 70 of the 71 color glyphs of the test font need no more than this.
  - [x] Groups with a blend mode, and groups inside of an outline, whose edge has to cut the whole group once. They are layers of plan 8. The recorder leaves out a layer that changes nothing, but not one that an outline cuts. The modes mix the numbers of the frame, and the gradients of a font change in linear light in every frame.
  - [x] Transparent text: a glyph with several parts is drawn in a layer with the opacity of the text, so its parts are not seen through each other. The painting is recorded once and opaque, and a single command, such as a bitmap, gets the opacity itself. So a text that fades records and decodes nothing again. The tests compare transparent glyphs whose parts overlap with `ReferenceGlyphPainter`.
- [x] The scene of a text editor and of a page of text join the scenes of plan 4, with the comparison with Skia.
- [x] **Bands of edges**, after these scenes: tried in two versions and not kept, see [the results](#results-the-bands-of-edges). The CPU sorts the edges of a tile into four bands of rows, and a pixel only reads the ones of its band, in tiles with many edges. Plan 4 measured why: in `Dashboard`, where all changed, the edges take 0.21 of 0.57 ms, and Skia with 4 samples needs 0.33 ms for the whole frame. They had to help both `Dashboard` and a scene of text, and to cost no other scene anything.
- [x] `doc/text.md` with pictures, and the review.

### Results: the atlas

**What is an image.** A glyph is an image in the atlas if the size of its font on the screen is 64 pixels at most and the text is upright or turned by quarters. The others are tiles at their exact place. The images share the texture of the tiles: these take it from the beginning, and shelves of images from the end. If an image finds no place, the glyph is drawn with tiles at the same rounded place, so nobody sees a difference.

**Positions.** Along the line, the place of an image is rounded to quarters of a pixel, and across it to whole pixels. This is the largest change of one pixel between two frames, for a text that moves slowly:

| Rounding | Scrolls by parts of a pixel | Zooms |
| :--- | ---: | ---: |
| None | 6 % | 11 % |
| Quarters along the line, whole pixels across it | 100 % | 26 % |
| Quarters in both directions | 25 % | 26 % |

Zooming looks nearly as without rounding. In a text that scrolls by parts of a pixel, the lines jump by a whole pixel, each at another moment. Quarters in both directions would need four times the images, and the lines of a text that stands still would no longer look the same. So the program rounds its scroll position, as `doc/text.md` shows.

**Runs that come back.** Looking up 10,000 glyphs took most of the time of an unchanged frame. So the second frame with the same `GlyphRun`, matrix and place within a pixel keeps the list of its images, and later frames copy it. The time of `FrameBuilder` for an unchanged frame, on an Apple M4 Pro:

| Scene | Each glyph looked up | List of the run |
| :--- | ---: | ---: |
| `Page` | 1.55 ms | 0.038 ms |
| `Editor` | 0.181 ms | 0.022 ms |

A run that is new in each frame is never kept, so a program that makes all of them again does not fill the memory.

**Very long lines.** A line of 100,000 letters, as in a log file or a minified script, is mostly outside of the window. A letter is skipped by its position alone, unless the run has a glyph that draws far away from its origin, which no common font has. The run finds this out once, together with its bounds. When each letter outside of the window was looked at instead, a frame took 0.58 ms of the CPU, and now 0.15 to 0.16 ms (`LongLineBenchmarks`). Runs that are drawn only once do not pay for it: recording 10,000 new ones of 10 letters takes 1.05 instead of 1.04 ms (`ShortRunBenchmarks`).

**Compared with Skia.** `Editor` shows two files of code side by side with 26 pixels, for a screen with a scale of 2, and `Page` four columns of text with 14 pixels. The numbers are those of [plan 4](2026-12-25-drawing-04-renderer.md#the-comparison-with-skia): the time of the CPU, and in bold the time until both processors are done, in ms, on an Apple M4 Pro. This is the atlas of `42a10c0`:

| Scene | Renderer | First | Unchanged | Scroll | All changed |
| :--- | :--- | ---: | ---: | ---: | ---: |
| `Editor` | XenoAtom | 0.16 / **0.26** | 0.05 / **0.21** | 0.06 / **0.23** | 0.36 / **0.41** |
| `Editor` | Skia Ganesh | 0.50 / **0.53** | 0.28 / **0.29** | 0.29 / **0.30** | 3.95 / **3.96** |
| `Editor` | Skia Graphite, 4 samples | 0.74 / **0.78** | 0.52 / **0.53** | 0.58 / **0.59** | 2.09 / **2.11** |
| `Page` | XenoAtom | 0.76 / **0.83** | 0.09 / **0.29** | 0.08 / **0.29** | 0.67 / **0.70** |
| `Page` | Skia Ganesh | 0.88 / **0.93** | 0.26 / **0.28** | 0.26 / **0.27** | 2.90 / **2.92** |
| `Page` | Skia Graphite, 4 samples | 0.97 / **1.01** | 0.37 / **0.38** | 0.39 / **0.41** | 1.38 / **1.40** |

An unchanged `Page` takes as long as with Ganesh, but a third of the time of the CPU. The five scenes of plan 4 did not get slower.

### Results: the look of text

**Weight.** `TextWeight.glsl` changes the coverage of a glyph so that the result is at most 5 steps of 255 away from encoded blending, if the background is the opposite of the text. The strength is 1 by default, `TextWeightCorrection` in the `RenderOptions`. The ink of small text against encoded blending:

| Text | Not corrected | Corrected | Skia | Core Text |
| :--- | ---: | ---: | ---: | ---: |
| Black on white | 68 % | 100 % | 80 % | 100 % |
| White on black | 132 % | 100 % | 131 % | 100 % |
| `#d4d4d4` on `#1e1e1e` | 125 % | 103 % | 123 % | 99 % |
| Black on gray | 71 % | 104 % | 80 % | 100 % |
| Blue link on white | 77 % | 83 % | 92 % | 100 % |
| Gray on white | 88 % | 88 % | 106 % | 100 % |
| Gray on black | 129 % | 129 % | 106 % | 99 % |

Nothing helps a gray in the middle, whose background can be either.

The shader pays 1 to 5 % for it, also in scenes without text, because the code is there for every pixel. The time of the GPU in ms on an Apple M4 Pro, in two rounds with a steady clock:

| Scene | Unchanged, without | Unchanged, with | All changed, without | All changed, with | No depth, without | No depth, with |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| `Dashboard` | 0.246 / 0.247 | 0.252 / 0.252 | 0.453 / 0.450 | 0.457 / 0.457 | 0.347 / 0.344 | 0.354 / 0.352 |
| `List` | 0.214 / 0.214 | 0.218 / 0.218 | 0.292 / 0.293 | 0.294 / 0.296 | 0.601 / 0.602 | 0.627 / 0.626 |
| `Icons` | 0.248 / 0.247 | 0.252 / 0.251 | 0.585 / 0.584 | 0.595 / 0.589 | 0.292 / 0.294 | 0.303 / 0.305 |
| `Map` | 0.582 / 0.584 | 0.609 / 0.613 | 0.890 / 0.890 | 0.935 / 0.921 | 0.720 / 0.719 | 0.753 / 0.754 |
| `Moving shapes` | 0.398 / 0.403 | 0.416 / 0.416 | 0.476 / 0.473 | 0.486 / 0.490 | 0.457 / 0.457 | 0.474 / 0.475 |
| `Editor` | 0.137 / 0.140 | 0.141 / 0.140 | 0.151 / 0.152 | 0.155 / 0.156 | 0.182 / 0.181 | 0.187 / 0.184 |
| `Page` | 0.235 / 0.236 | 0.242 / 0.239 | 0.241 / 0.240 | 0.246 / 0.246 | 0.272 / 0.272 | 0.287 / 0.287 |

- An unchanged `Map` and `Moving shapes` take 3 to 5 % longer, and the others 1 to 3 %. Without a depth it is 2 to 5 %.
- The scenes with layers show no difference.
- A pipeline without text would only help frames without any text, and a user interface has nearly none of those.
- The code for LCD text costs a frame without it nothing that can be measured.

**LCD.** Each color has the coverage of a pixel around its own place, a third of a pixel beside the next color. So its image is a gray image that is moved, and three of them side by side are the image of a glyph. This filter looks almost the same as the five taps of FreeType. The images of DirectWrite were not compared.

*Deviation:* the renderer cannot see whether a target is opaque. The program says so by its choice of a `SubpixelOrder`, and the docs name the conditions. Text is gray by itself where the renderer knows it: in its own targets, turned or large, cut by a clip in the middle of a pixel, and without the feature of the device.

**Small sizes.** `GlyphFit` moves the heights of x and H to whole pixels, and flattens round letters to them. Then the tops of small letters are nearly as sharp as with FreeType light, and no width changes.

- A glyph only changes if its outline has one of these heights and stands on the baseline. So Arabic, Devanagari, Japanese, Korean, Thai and Hebrew glyphs stay as they are, and in pictures from 11 to 14 pixels no script looks worse. `e`, `a` and `s` keep their openings, and accents stay apart, also in bold.
- The fit is complete from 8 to 14 pixels and fades out until 4 and 20. If it ended at 14, a text that grows would jump there. The last jumps, at 19 pixels, are 0.2 pixels and less. Without an end below, a page that is drawn very small would get too dark, because each letter would be at least a pixel high.

**Curves.** The lines of a glyph are 0.05 pixels away from its curves at most, and not 0.2 as for paths then. In Noto Sans Mono with 14 pixels, the largest error of a pixel falls from 0.19 to 0.04, with 1.5 times as many lines. An image of a glyph is made once and seen for a long time.

- The tolerance only depends on the size on the screen: 0.05 pixels up to 64, then it grows with the size to the one of paths: first 0.2 at 256 pixels, and 0.1 at 128 since plan 10. Whether a glyph is an image or has tiles does not matter, so nothing jumps where the one follows the other.
- The first frame of `Page` and `Editor` with fonts that the renderer has not seen (`scenes --glyphs`), as the range of three rounds. The medians of `Editor` go from 0.4 to 1.8 ms with each tolerance, so only the fastest tenth of its frames can be compared.

| Fastest tenth of the frames, in ms | CPU, 0.2 | CPU, 0.1 | CPU, 0.05 | GPU, 0.2 | GPU, 0.1 | GPU, 0.05 |
|---|--:|--:|--:|--:|--:|--:|
| `Editor` | 0.303-0.336 | 0.302-0.312 | 0.295-0.312 | 0.163-0.185 | 0.174-0.183 | 0.157-0.172 |
| `Page` | 0.633-0.698 | 0.619-0.652 | 0.615-0.650 | 0.268-0.282 | 0.261-0.272 | 0.265-0.268 |

### Results: the bands of edges

They are not in the code. No version helped `Dashboard` and a scene of text without a loss elsewhere.

- **First version:** after the edges of a tile are four numbers with a bit for each edge that crosses the band. The shader visits the bits of its band. It helped `Icons` by 7 %, but made `Dashboard` and `Map` 4 % slower. These numbers are from before the clock of the GPU was steady.
- **Second version:** each band has a list of its own edges, one after the other, so the shader reads them like a small tile.

The time of the GPU for the second version in ms, on an Apple M4 Pro, in two rounds with a steady clock:

| Scene | Frame | No bands | From 3 edges on | From 6 edges on |
| :--- | :--- | ---: | ---: | ---: |
| `Dashboard` | all changed | 0.457 / 0.456 | 0.422 / 0.422 | 0.426 / 0.425 |
| `Icons` | all changed | 0.591 / 0.594 | 0.504 / 0.505 | 0.513 / 0.512 |
| `Map` | all changed | 0.918 / 0.913 | 0.936 / 0.939 | 0.945 / 0.944 |
| `Editor` | all changed | 0.154 / 0.152 | 0.155 / 0.153 | 0.152 / 0.154 |
| `Page` | all changed | 0.245 / 0.244 | 0.248 / 0.248 | 0.250 / 0.249 |
| `Dashboard` | unchanged | 0.251 / 0.252 | 0.259 / 0.259 | 0.259 / 0.259 |
| `Map` | unchanged | 0.607 / 0.608 | 0.643 / 0.647 | 0.642 / 0.645 |
| `Moving shapes` | unchanged | 0.417 / 0.417 | 0.429 / 0.428 | 0.428 / 0.436 |
| `List` | no depth | 0.627 / 0.627 | 0.659 / 0.659 | 0.659 / 0.660 |
| `Map` | no depth | 0.753 / 0.753 | 0.792 / 0.794 | 0.793 / 0.793 |

- **It helps** `Dashboard` by 7 to 8 % and `Icons` by 14 to 15 % when everything changes. That is far from the half of the 0.21 ms that plan 4 had hoped for.
- **It costs** frames that use no bands at all: an unchanged `Map` 6 %, and `List` and `Map` 5 % without a depth. Most frames of a program are unchanged ones.
- **Text gains nothing.** Small glyphs are images in the atlas, and a new image is made once.

## Tests

The shaping results against `hb-shape` for a list of texts in all scripts of the test fonts. Layouts as readable text snapshots: lines, positions, runs, the place in the text. Texts that need several fonts in one sequence, or that no font has. Text in color on color for LCD, in both orders. Golden images for glyphs, LCD and color glyphs. A layout of a long text does not allocate per glyph. Broken fonts from a small set of damaged files never crash the process: HarfBuzz checks its tables, our own code too.

## Not in this plan

Editing of text, vertical writing (leave the place in the types), hyphenation, a managed shaper, Slug for text in 3D.
