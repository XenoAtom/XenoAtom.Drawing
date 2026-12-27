# Fonts

A `FontCollection` finds a font by its name, and a `FontFace` is one that you load yourself. A `Font` is a face with a size. The types are in `XenoAtom.Drawing.Text`.

```csharp
Font body = FontCollection.System.GetFont("sans-serif", 16);
Font title = FontCollection.System.GetFont("serif", 32, new FontStyle(FontWeight.Bold));
Font larger = body.WithSize(20);

Font own = new Font(FontFace.Load("NotoSans.ttf"), size: 16);
```

The size is the one of CSS and of other programs: the height of the square in which the glyphs are designed. Its unit is the one of the picture. The size 0 is allowed, such as for a text that grows from nothing: nothing is drawn, and the letters have no width. Tabs and the spacing of a [`TextStyle`](text.md) stay.

## Fonts by their name

```csharp
var fonts = FontCollection.Combine(FontCollection.FromFolder("fonts"), FontCollection.System);
var bold = new FontStyle(FontWeight.Bold);
if (!fonts.TryGetFont("Fira Code", 14, bold, out var code))
{
    code = fonts.GetFont("monospace", 14, bold); // a usual font of this kind
}
```

- **`system-ui`, `sans-serif`, `serif`, `monospace` and `emoji`** give a usual font of that kind.
- **`GetFont` throws a `KeyNotFoundException`** if the family is not there, and `TryGetFont` returns `false`.
- **Installed fonts are different on each computer**, and a container of Linux often has none. An application that must look the same everywhere brings its fonts, and uses `FromFolder` or `FromFaces`.
- In `Combine`, the first collection that has the family gives the font.
- The name can be in any language that the font has, and in upper or lower case.
- **The style is matched as in CSS:** the width counts first, then the slant, then the weight. A family without a bold font gives one that it has, and `font.Style` says which. To make it bold yourself, see [styles that a family lacks](#styles-that-a-family-lacks).
- **A program with a list of its own**, such as the rules `@font-face` of a page, gets the same choice from `FontStyleRange.FindBest`. The files do not have to be loaded for it. `face.GetVariations(style)` then gives the places on the axes.
- **`TryGetFallback` finds a font for a text that another font does not have.** [Lines of your own](text-lines.md) shows how. A `TextLayout` does it itself.
- **`FontStyle.CreateOblique(FontWeight.Regular, 10)` asks for letters that lean by an angle**, as `oblique 10deg` of CSS. Above 0, they lean to the right. The axis `slnt` of a variable font has the opposite sign, and the collection takes care of that.
- `FromFolder` looks for `.ttf`, `.otf`, `.ttc` and `.otc` files, up to eight folders deep. Files that are damaged are left out, and so are fonts whose outlines cannot be read, such as PingFang on macOS.
- **The first use of `FontCollection.System` reads the names of all fonts**, which takes about 0.05 s on an Apple M4 Pro, and longer if the system has not read the files lately. A program can do this on another thread at its start: `Task.Run(FontCollection.System.GetFamilyNames)`. Fonts that are installed later are not found.

## A face from a file

```csharp
var face = FontFace.Load("NotoSans.ttf");

var regular = new Font(face, size: 16);
var strong = new Font(face, 16, new FontOptions { Variations = [new("wght", 650)], Features = [new("tnum")] });

double line = regular.Metrics.LineHeight; // from one baseline to the next one
bool hasOmega = face.HasCharacter('Ω');
byte[] math = face.ReadTable(new OpenTypeTag("MATH")); // empty if the font has none
```

- **Load a file once and share the face.** Two faces of the same file are different ones, and each has its own caches. A face and a `Font` never change, several threads can use them, and there is nothing to dispose.
- **The file, or the memory that you give to `Load`, is used without a copy.** It must not change or be returned to a pool while the font is in use (unlike `Load(Stream)`, which copies).
- The formats are TrueType and OpenType, and [WOFF and WOFF2](#fonts-of-web-pages). For a file with several fonts, `Load(path, index)` takes one of its `FaceCount` fonts.
- `Metrics` has the numbers that [place lines of text](#measures-of-a-line).
- Data that is not a font gives an `InvalidDataException`. `FontFace.TryLoad` returns `false` instead when the data is not a supported font or exceeds `MaxUnpackedBytes`. The broken parts of a damaged font are ignored. If a font makes more than 64 glyphs of one character, the text counts as [missing](text-lines.md#a-paragraph) in it. Do not put such a font into a `FontCollection`: the search for a fallback only asks which characters a font has, and finds it again.

## The font of a glyph

A [picture reader](reading.md) gives the `GlyphRun` of each draw of text. Use its source to find the face, the places on its axes, the palette and any synthetic bold or slant.

```csharp
static void WriteFace(GlyphRun run, Stream output)
{
    if (Font.TryGetFont(run.Source, out var font))
    {
        var face = font.Face;
        var bytes = new byte[face.DataLength];
        face.CopyDataTo(bytes);
        output.Write(bytes);
    }
}
```

- The bytes contain the whole file, including the other faces of a collection. Save `face.FaceIndex` with it. A web font gives the unpacked file. Check the font license before sharing the file.
- `new Font(font.Face, font.Size, font.Options).GlyphSource` is the same object as `run.Source`. The options give the axis values in use, including optical size. Features and line metrics belong to shaping and layout.
- Use `run.Size` to draw. Many sizes can share a source. The font has size zero unless the face needs a size for tracking.
- For a [source of your own](glyphs.md), `TryGetFont` returns false. Use `TryGetOutline` for glyphs with an outline.

## Fonts of web pages

`Load` also reads WOFF and WOFF2. It knows them by their first bytes, not by the name of the file. For a font that comes from somebody else, set a limit:

```csharp
static FontFace? LoadFromPage(byte[] file)
{
    try
    {
        return FontFace.Load(file, index: 0, new FontLoadOptions { MaxUnpackedBytes = 32 << 20 });
    }
    catch (InvalidDataException)
    {
        return null; // damaged, or larger than 32 MB: the page takes its next font
    }
}
```

- **The font is unpacked at once, into memory of its own.** The file, or the memory that you gave, is not used after that. Unpacking 170 KB takes about 1 ms on an Apple M4 Pro.
- **A small file can have a very large font.** Without options, the limit is 128 MB. The lengths in a file are not believed: memory is only taken for data that is there.
- What the browsers refuse is refused here too, such as tables that overlap.
- **A font made on purpose can still stop your program:** with HarfBuzz 15.0, a few wrong rules for the places of glyphs make a loop without an end. HarfBuzz 15.1 has the fix, but [its packages are not there yet](known-issues.md#fonts-and-text). Until then, shape text with fonts of strangers in a process that you can end.
- `FromFolder` does not look for `.woff` and `.woff2` files. Load them yourself, and use `FromFaces`.

## Variable fonts and features

`FontOptions` has what a `Font` chooses from its face, such as `Variations` and `Features`. `font.Options` gives them back. For another face, use `new Font(other, 16, font.Options with { Palette = 0 })`: an axis or a feature that it does not have is ignored, but a palette that it does not have throws an `ArgumentOutOfRangeException`.

![The heights of a font, letters from thin to black, from narrow to wide and from upright to leaning, and digits, arrows and pairs with a feature and without it](img/gallery/fonts.png)

- **A `FontVariation` is a place on an axis**, such as `wght` 650. `FontFace.Axes` lists the axes with their ranges. A value outside becomes the nearest one inside, and an axis that the face does not have is ignored. Values use the native units of OpenType: for `slnt`, degrees with the opposite sign from CSS (negative leans to the right). A collection sets the axes for the weight, the width and the slant itself.
- The axis `opsz` is for forms that are made for a size. It follows the size of the font, unless you set it.
- **A `FontFeature` turns on a feature of OpenType**, such as `tnum` for digits of the same width.
- If an axis or a feature is there twice, the last one counts.

## Styles that a family lacks

A page often has only the regular font of a family, and still a word in bold or in italics. A browser makes the strokes thicker then, or slants the letters. `GetSynthesis` says what it would do for a style, and `FontOptions` does it:

```csharp
static Font CreateLikeABrowser(FontFace face, double size, FontStyle style)
{
    var (boldEm, slantDegrees) = face.StyleRange.GetSynthesis(style); // 0 for what the font has itself
    return new Font(face, size, new FontOptions { Variations = face.GetVariations(style), SyntheticBoldEm = boldEm, SyntheticSlantDegrees = slantDegrees });
}
```

- **Nothing does this by itself.** A real bold or italic font always looks better, and a collection gives what it has.
- **Letters keep their width**, as in CSS, so a bold text has the same lines. `SyntheticBoldEm` is what the strokes get, as a part of the size.
- `SyntheticSlantDegrees` is an angle in degrees, to the right above 0. Emoji are slanted too, and never bolder.
- A font that helps out in a `TextLayout` is changed in the same way, but only if it lacks the style too.

## Measures of a line

```csharp
FontMetrics metrics = font.Metrics;
double next = metrics.LineHeight; // from one baseline to the next one
Font small = font.WithSize(metrics.SuperscriptSize); // for a superscript, whose baseline is SuperscriptPosition above the other one

// A font of the system that stands in for one that is not loaded yet, with the line of that one
var standIn = new Font(font.Face, 16, new FontOptions { AscentOverrideEm = 0.93, DescentOverrideEm = 0.24, LineGapOverrideEm = 0 });

// A small text beside a large one, both on the lower edge of the Chinese characters: how far the baseline of the small one is below the other
double down = small.GetBaseline(FontBaseline.IdeographicBottom, UnicodeScript.Han) - font.GetBaseline(FontBaseline.IdeographicBottom, UnicodeScript.Han);
```

- They are numbers of the font, in the unit of its size, and not a box around the glyphs, which can reach out of it: that is `Bounds` of a `GlyphRun`.
- **The overrides are parts of the size**, so 0.93 is `ascent-override: 93%` of CSS. They change the horizontal lines of a `TextLayout`, but not the glyphs, not `VerticalMetrics`, and not the fonts that help out. For `size-adjust`, use another size.
- `VerticalMetrics` has the numbers for a [line that goes down](text-lines.md#vertical-lines). They count from its middle.
- `GetBaseline` gives the height of the line on which the letters of a script stand or hang, above the one of Latin letters. It asks the font each time, so keep the number. It is for horizontal lines: in a vertical one, upright text stands around the middle of the line.
- What a font does not say is guessed as in the browsers.

## Color fonts

Emoji are drawn in their colors, from layers and gradients (`COLR`, versions 0 and 1) or bitmaps (`sbix`, `CBDT`). Pictures in SVG are not read: such a glyph is its outline in the color of the text. So is a picture that needs far more work than those of real fonts.

![A large fox, hands, a flag and keys from two kinds of fonts, an octopus in five sizes, and emoji in a sentence](img/gallery/color-fonts.png)

`FontFace.Palettes` lists the palettes of a color font with their colors, and `font.WithPalette(1)` chooses the second one, as `Palette` of the `FontOptions` does. `PaletteColors` puts your own colors in the place of some of them:

```csharp
var fox = new Font(font.Face, 48, new FontOptions { PaletteColors = [new(0, Colors.OrangeRed), new(2, Color.FromDisplayP3(1, 0.8, 0))] });
```

Other colors are another source of glyphs, so a renderer draws their images again. Do not change them in each frame of a long text.

## The native library

The glyphs and their places come from [HarfBuzz](https://harfbuzz.github.io/), a native library. The package brings it for Windows, macOS and Linux, also for Alpine, so there is nothing to do. An application published for one platform gets one file of 2 to 4 MB.

**Another version of HarfBuzz or of Unicode can give a text other glyphs, widths and lines.** So does a new version of this library, which has its own tables of Unicode. If you save a document, save its text, and not the places of its glyphs or where its lines end.

To use the HarfBuzz of the system instead, version 8.0 or later, leave the binaries out in the project of the application:

```xml
<ItemGroup>
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Linux" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.macOS" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Win32" Version="15.0.0.100" ExcludeAssets="all" />
</ItemGroup>
```

On Linux, `libharfbuzz.so.0` is then found where the system has it. macOS and Windows have none: put the library beside the application, or name it with `harfbuzz.HarfbuzzDllImporterResolver` of `XenoAtom.Interop` before the first font is loaded.
