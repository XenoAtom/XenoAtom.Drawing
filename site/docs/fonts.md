---
title: Fonts
---
# Fonts

You can ask for a font by name or load one from a file.

```csharp
Font body = FontCollection.System.GetFont("sans-serif", 16);
Font title = FontCollection.System.GetFont("serif", 32, new FontStyle(FontWeight.Bold));
Font larger = body.WithSize(20);

var face = FontFace.Load("NotoSans.ttf");
var own = new Font(face, size: 16);
```

A `FontFace` is one face of a family, such as Noto Sans Regular. A `Font` gives it a size in the units of the picture. Pass the font to a [text style](text.md).

## Fonts by their name

Look in your own folder first, then among the fonts of the system.

```csharp
var fonts = FontCollection.Combine(FontCollection.FromFolder("fonts"), FontCollection.System);
var bold = new FontStyle(FontWeight.Bold);
Font code = fonts.GetFont(["Fira Code", "monospace"], 14, bold);
```

You get the first family of the list that is there, as with `font-family` in CSS. The first matching collection provides the font. Family names are case-insensitive. Generic names (`system-ui`, `sans-serif`, `serif`, `monospace` and `emoji`) also work.

| When you want to | Use |
| :--- | :--- |
| Show the user a list of families | `fonts.GetFamilyNames()` |
| Load a family you know is there | `GetFont`. It throws `KeyNotFoundException` if the family is missing |
| Try names in order | `GetFont` with a list that ends with a generic name |
| Find out whether a family is there | `TryGetFont`, with one name or a list |
| Use the same fonts on every computer | Ship them with your application. Use `FromFolder` or `FromFaces` |

The first search in `FontCollection.System` reads the font names. You can call `GetFamilyNames` on another thread at startup. Fonts installed later appear when you restart. A Linux container can have no fonts at all.

## Files

Load a face once. You can share it and its fonts between threads. Neither needs disposal.

```csharp
var face = FontFace.Load("Body.ttc", index: 0);
int count = face.FaceCount;
bool hasOmega = face.HasCharacter('Ω');
var body = new Font(face, 16);
double lineHeight = body.Metrics.LineHeight;
```

- `FromFolder` looks for TrueType and OpenType files (`.ttf`, `.otf`, `.ttc` and `.otc`). For WOFF and WOFF2, use `Load` and pass the faces to `FromFaces`.
- Keep a file or a buffer you give to `Load` unchanged while the face is in use. `Load(Stream)` copies the data.
- WOFF and WOFF2 are unpacked at once. You can release their original bytes after the call.

## Missing characters

A `TextLayout` falls back to `FontCollection.System` for missing characters. To control fallback fonts, pass your own collection to the builder.

```csharp
var fonts = FontCollection.FromFolder("fonts");
using var builder = new TextLayoutBuilder(fonts);
var style = new TextStyle(fonts.GetFont("Noto Sans", 16)) { Language = "ja" };
var layout = builder.Append("Tokyo 東京", style).Build();
```

`Language` helps choose the right shapes for Japanese, Chinese and Korean. `layout.Runs` tells you which font drew each part.

If no font has a character, the first font shows its missing glyph. To see which characters are missing in your font, give the builder `FontCollection.Empty`. Characters for private use always stay with their own font.

If you [make the lines yourself](text-lines.md), call `TryGetFallback` for the missing text.

## Styles

A collection chooses the closest style in the family. It matches width first, then slant, then weight, as in CSS. Check `font.Style` to see what you got.

If you have only a regular face, you can make its strokes thicker or slant its letters. `GetSynthesis` tells you how much to change for the style you want.

```csharp
static Font CreateLikeABrowser(FontFace face, double size, FontStyle style)
{
    var (bold, slant) = face.StyleRange.GetSynthesis(style);
    return new Font(face, size, new FontOptions
    {
        Variations = face.GetVariations(style),
        SyntheticBoldEm = bold,
        SyntheticSlantDegrees = slant,
    });
}
```

Both changes leave the space for each letter alone. A real bold or italic face can give the letters more room.

## Variable fonts and features

```csharp
var prices = new Font(face, 18, new FontOptions
{
    Variations = [new("wght", 650)],
    Features = [new("tnum")],
});
```

The axis `wght` chooses the weight. The OpenType feature `tnum` gives all digits the same width, so prices line up in a column.

![Font measures, changes in weight, width and slant, and pairs of letters and digits with and without OpenType features](../img/gallery/fonts.png)

- `face.Axes` lists the axes of a variable font and their ranges. A collection sets weight, width and slant for you.
- `opsz` chooses forms made for a particular size. It follows the font size unless you set it.
- A negative `slnt` leans to the right. For `FontStyle.CreateOblique` the angle is positive to the right, as in CSS.

## Color fonts

Emoji can have layers and gradients (`COLR` versions 0 and 1) or bitmaps (`sbix` and `CBDT`). If the only colors come from [SVG pictures in the font](known-issues.md), choose another font.

![A fox, hands, a flag and keys from two fonts, an octopus in five sizes and emoji in a sentence](../img/gallery/color-fonts.png)

`face.Palettes` lists the palettes of a font. If there are two, `font.WithPalette(1)` chooses the second. You can also replace individual colors.

```csharp
var fox = new Font(face, 48, new FontOptions
{
    PaletteColors = [new(0, Colors.OrangeRed), new(2, Color.FromDisplayP3(1, 0.8, 0))],
});
```

## Fonts you do not trust

> [!WARNING]
> A crafted font can make the bundled HarfBuzz 15.0 loop forever. Load untrusted fonts and shape their text in a separate process that you can stop.

Limit the download size too. For a web font you can also limit how large it may be when unpacked.

```csharp
static FontFace? ReadFont(byte[] file)
{
    var options = new FontLoadOptions { MaxUnpackedBytes = 32 << 20 };
    return FontFace.TryLoad(file, 0, options, out var face) ? face : null;
}
```

`MaxUnpackedBytes` applies only to WOFF and WOFF2. Its default is 128 MiB.

## The native library

`XenoAtom.Drawing.Text` brings HarfBuzz for Windows, macOS and Linux. To use your own HarfBuzz, take version 8.0 or later, and leave the bundled files out in the project of the application:

```xml
<ItemGroup>
  <PackageReference
      Include="HarfBuzzSharp.NativeAssets.Linux"
      Version="*"
      ExcludeAssets="all" />
  <PackageReference
      Include="HarfBuzzSharp.NativeAssets.macOS"
      Version="*"
      ExcludeAssets="all" />
  <PackageReference
      Include="HarfBuzzSharp.NativeAssets.Win32"
      Version="*"
      ExcludeAssets="all" />
</ItemGroup>
```

Put `harfbuzz.dll` on Windows or `libharfbuzz.0.dylib` on macOS beside the application. On Linux you can use the installed `libharfbuzz.so.0`. For another path, set `harfbuzz.HarfbuzzDllImporterResolver` in `XenoAtom.Interop` before loading the first font.

A change of HarfBuzz or Unicode version can change the glyphs and where lines end. Save the original text with your document.
