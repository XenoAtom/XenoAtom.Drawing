# Weight, axes and features

`FontStyle(weight, slant, widthPercent)` asks a collection for a face. `FontWeight` goes from `Thin` (100) over `Regular` (400) to `Black` (900), and any number between works: `(FontWeight)450`.

`FontOptions` change one font:

```csharp
var prices = new Font(face, 18, new FontOptions
{
    Variations = [new("wght", 650)],                  // axes of a variable font
    Features = [new("tnum"), new("ss01"), new("liga", 0)], // OpenType features, 0 switches one off
});
```

| Feature | |
| :--- | :--- |
| `tnum` | Digits of equal width, for tables and counters |
| `zero`, `frac`, `sups`, `subs` | Slashed zero, fractions, small figures |
| `smcp`, `c2sc` | Small capitals |
| `liga`, `calt`, `kern` | On by default. 0 switches them off |
| `ss01` … `ss20` | Other forms of letters |

## Variable fonts

- A collection sets weight, width and slant from the `FontStyle` by itself. Set `Variations` only for other axes or exact values.
- `face.Axes` lists `Tag`, `Name`, `Minimum`, `Default` and `Maximum`.
- For a face that you loaded: `new Font(face, 16, new FontOptions { Variations = face.GetVariations(new FontStyle(FontWeight.Bold)) })`.
- `opsz` follows the size of the font on its own.

## A face without bold or italic

The library does not fake a style unless you ask. To do it as browsers do:

```csharp
static Font CreateLikeABrowser(FontFace face, double size, FontStyle style)
{
    var (bold, slant) = face.StyleRange.GetSynthesis(style); // 0 if the face has the style
    return new Font(face, size, new FontOptions
    {
        Variations = face.GetVariations(style),
        SyntheticBoldEm = bold,
        SyntheticSlantDegrees = slant,
    });
}
```

## Color fonts

Emoji with `COLR`, `sbix` or `CBDT` keep their colors. Fonts that have colors only as SVG show in one color. `font.WithPalette(1)` takes another palette, and single colors can be replaced:

```csharp
var fox = new Font(face, 48, new FontOptions { PaletteColors = [new(0, Colors.OrangeRed)] });
```

## The height of lines

`AscentOverrideEm`, `DescentOverrideEm` and `LineGapOverrideEm` replace the measures of the font, as `ascent-override` of CSS. Use them when two fonts in one line have very different heights. For one fixed height use `TextLayoutOptions.LineHeight`.
