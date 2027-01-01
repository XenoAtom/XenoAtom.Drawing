# Font files

```csharp
FontFace face = FontFace.Load("Inter.ttf");            // also .otf, .ttc, .woff, .woff2, a Stream, or bytes
var body = new Font(face, 16);

FontFace second = FontFace.Load("Helvetica.ttc", index: 1);
int count = second.FaceCount;
bool hasOmega = face.HasCharacter('Ω');
```

- Load a face **once** and share it, also between threads. There is nothing to dispose.
- A `Font` is only a face with a size. Make as many as you like.
- Do not change a file or a buffer that you gave to `Load` while the face is in use. `Load(Stream)` copies. WOFF is unpacked at once.
- `FromFolder` reads no WOFF. Load those with `FontFace.Load`, and pass the faces to `FontCollection.FromFaces`.

`TryLoad(bytes, out var face)` returns `false` for a file that is not a font.

| `FontFace` | |
| :--- | :--- |
| `FamilyName`, `StyleName`, `FullName`, `PostScriptName` | Names |
| `Style`, `StyleRange` | Weight, width, slant. A range for a variable font |
| `Axes` | The axes of a variable font |
| `HasColorGlyphs`, `Palettes` | Color fonts |
| `HasCharacter(codePoint)` | Is there a glyph |
| `UnitsPerEm`, `GlyphCount` | |
| `ReadTable(new OpenTypeTag("name"))` | Raw data |
| `CopyDataTo`, `DataLength` | The whole file, unpacked |

## Several files of one family

```csharp
FontCollection inter = FontCollection.FromFaces(
    FontFace.Load("Inter-Regular.ttf"),
    FontFace.Load("Inter-Bold.ttf"),
    FontFace.Load("Inter-Italic.ttf"));
Font bold = inter.GetFont("Inter", 16, new FontStyle(FontWeight.Bold));
```

As `@font-face` does it, to choose **before** loading: `FontStyleRange.FindBest(ranges, wanted)` returns the index of the best one.

## Fonts from strangers

> A crafted font can make HarfBuzz loop forever. No limit in this library stops that. Load such fonts, and shape their text, in a separate process that you can end.

Also limit the size of the file, and of what a WOFF unpacks to:

```csharp
var options = new FontLoadOptions { MaxUnpackedBytes = 32 << 20 };
bool isFont = FontFace.TryLoad(File.ReadAllBytes("upload.woff2"), 0, options, out FontFace? loaded);
```
