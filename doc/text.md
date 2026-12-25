# Text: fonts

`XenoAtom.Drawing.Text` goes from a string to glyphs with their places, and measures text. It draws nothing and needs no renderer. Its types are in the namespace `XenoAtom.Drawing.Text`.

The package is in development. Today it has fonts. Paragraphs come next.

```csharp
var face = FontFace.Load("NotoSans.ttf");

var font = new Font(face, size: 16);
var strong = new Font(face, 16, [new FontVariation("wght", 650)], [new FontFeature("tnum")]);

double line = font.Metrics.LineHeight; // from one baseline to the next one
bool hasOmega = face.HasCharacter('Ω');
```

## The types

| Type | What it is |
| :--- | :--- |
| `FontFace` | A font of a file, a stream or memory, without a size. It has the names, the style, the characters and the axes |
| `Font` | A face with a size, places on the axes and features |
| `FontMetrics` | The measures of a `Font` for a line: ascent, descent, height of small and capital letters, underline |
| `FontStyle` | Weight, slant and width. The default value is the regular font |
| `FontVariation` | A place on an axis of a variable font, such as `wght` 650 |
| `FontFeature` | A feature of OpenType with its value, such as `tnum` for digits of the same width |
| `FontAxis` | An axis of a face, with its range and its name |
| `OpenTypeTag` | The four characters that name an axis or a feature |

## Rules

**Faces**

- Load a font once and share it. Two faces of the same file are different ones, and each has its own caches.
- A face and a `Font` never change, and several threads can use them. There is nothing to dispose: the garbage collector frees them.
- A file is mapped into the memory, and memory is used without a copy. Neither may change while the font is in use.
- The formats are TrueType and OpenType, also as a collection: `Load(path, index)` takes one of its `FaceCount` fonts. The fonts of web pages, WOFF and WOFF2, are not supported.
- Data that is not a font gives an `InvalidDataException`. A damaged font can still be loaded. Its broken parts are ignored.

**Fonts**

- The size is the length of the square in which the glyphs are designed. Its unit is yours, usually logical pixels, and all measures have it too.
- A value outside of the range of an axis becomes the nearest one inside. An axis that the face does not have is ignored.
- The axis `opsz` is for forms that are made for a size, such as more open letters in small text. It follows the size of the font, unless you choose a place on it.
- When an axis or a feature is there twice, the last one counts.
- Two fonts with the same values are equal.

**Lines of Thai, Lao, Khmer and Burmese**

- These scripts have no spaces between words, and finding the words needs a dictionary. Until there is one, a line can end between any two clusters: what a reader takes for one character. A line never ends after a vowel that is written before its consonant, but a vowel after its consonant can still start one.

## The native library

The glyphs and their places come from [HarfBuzz](https://harfbuzz.github.io/), a native library. The package brings it for Windows, macOS and Linux, also for Alpine, with the packages `HarfBuzzSharp.NativeAssets.*`. An application published for one platform gets one file of 2 to 4 MB.

To use the HarfBuzz of the system instead, leave the binaries out in the project of the application:

```xml
<ItemGroup>
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Linux" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.macOS" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Win32" Version="15.0.0.100" ExcludeAssets="all" />
</ItemGroup>
```

On Linux, `libharfbuzz.so.0` is then found where the system has it. macOS and Windows have none: put the library beside the application, or name it with `harfbuzz.HarfbuzzDllImporterResolver` of `XenoAtom.Interop` before the first font is loaded.
