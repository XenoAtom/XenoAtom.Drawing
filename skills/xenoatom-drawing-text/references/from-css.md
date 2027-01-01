# CSS text properties

| CSS | Here |
| :--- | :--- |
| `font-family: A, B, sans-serif` | `GetFont(["A", "B", "sans-serif"], size)` |
| `font-size: 16px` | Size 16. `1pt` is 4/3 |
| `font-weight`, `font-style`, `font-stretch` | `new FontStyle(weight, slant, widthPercent)` |
| `oblique 10deg` | `FontStyle.CreateOblique(weight, 10)` |
| `font-feature-settings`, `font-variation-settings` | `FontOptions.Features`, `Variations` |
| `font-variant-numeric: tabular-nums` | `Features = [new("tnum")]` |
| `font-synthesis` | `face.StyleRange.GetSynthesis(style)` |
| `font-palette` | `font.WithPalette(i)`, `FontOptions.PaletteColors` |
| `@font-face` | `FontFace.Load`, and `FontStyleRange.FindBest` to choose before loading |
| `color` | `TextStyle.Color` |
| `line-height: 1.5` | `LineHeight = 1.5 * font.Size` |
| `text-align` | `TextLayoutOptions.Alignment` with `MaxWidth` |
| `direction` | `Direction` |
| `white-space: nowrap` | `Wrapping = TextWrapping.NoWrap` |
| `white-space: normal` | Collapse spaces in the string yourself. The layout keeps them |
| `text-overflow: ellipsis` | `Ellipsis = "…"` with `NoWrap` or `MaxLines` |
| `-webkit-line-clamp: 2` | `MaxLines = 2, Ellipsis = "…"` |
| `overflow-wrap: normal` | `WrapWholeWords` |
| `letter-spacing`, `word-spacing` | `TextStyle.LetterSpacing`, `WordSpacing` |
| `text-decoration` | `TextStyle.Decorations` |
| `text-decoration-skip-ink` | `GlyphRun.GetInk`, and draw the line yourself |
| `text-transform` | `ToUpper(culture)` on the string. Keep a map of the indices |
| `tab-size` | `TabWidth`, in units |
| `lang` | `TextStyle.Language` |
| `vertical-align` | `font.GetBaseline(FontBaseline, script)` |
| `line-break`, `word-break` | `LineBreakOptions` with an engine of your own |
| `writing-mode: vertical-rl` | See [vertical.md](vertical.md) |
| `background-clip: text` | `recorder.CreateTextTarget(paint)` |
| `-webkit-text-stroke` | Stroke the path of `AddOutline` |
| `text-shadow: x y blur` | A layer with `new DropShadowFilter(new(x, y), blur, color)`, the same numbers |
| `::selection`, `caret-color` | `GetSelection`, `GetCaret` |

## Where lines sit

CSS puts half of the extra line height above the text and half below. `LineHeight` here does the same, so `Lines[i].Baseline` agrees with a browser for one font and the same font file.

Without `line-height`, browsers use ascent, descent and gap of the font. So does the layout. Widths agree within a fraction of a pixel. A difference that is larger comes from another font: look at `layout.Runs`.

For weight and blending of text as in a browser set `BlendSpace = BlendSpace.EncodedSrgb` in the `RenderOptions`.
