# Find fonts

```csharp
Font body = FontCollection.System.GetFont("sans-serif", 16);
Font title = FontCollection.System.GetFont("serif", 32, new FontStyle(FontWeight.Bold, FontSlant.Italic));
Font code = FontCollection.System.GetFont(["Cascadia Code", "JetBrains Mono", "monospace"], 14);
Font larger = body.WithSize(20);
```

| To | Use |
| :--- | :--- |
| Take the first family of a list, as in CSS | `GetFont([…, "sans-serif"], size)` |
| Know whether a family is there | `TryGetFont(name, size, out var font)` |
| Fill a font menu | `GetFamilyNames()` |
| See which face you got | `font.Face.FamilyName`, `font.Style` |

- Names are not case-sensitive. They are **families**: `"Arial"` with a bold style, not `"Arial Bold"`.
- Generic names: `system-ui`, `sans-serif`, `serif`, `monospace`, `emoji`.
- You get the closest style of the family. Check `font.Style`, it may not be bold.
- PingFang of macOS cannot be read. Ask for `"Hiragino Sans GB"`, or let the fallback choose.
- The first use of `FontCollection.System` reads the names of all fonts. Call `GetFamilyNames()` on another thread at the start if that is too slow. Fonts that are installed later appear after a restart.

## The same look on every computer

System fonts differ, and a container may have none. Ship the files:

```csharp
private static readonly FontCollection s_fonts = FontCollection.Combine(
    FontCollection.FromFolder(Path.Combine(AppContext.BaseDirectory, "fonts")), // .ttf .otf .ttc .otc
    FontCollection.System);

Font GetBody() => s_fonts.GetFont(["Inter", "sans-serif"], 16);
```

```xml
<ItemGroup>
  <None Include="fonts/*" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

Keep the collection in a static field. With `Combine`, the first collection that has a family wins.

From an embedded resource:

```csharp
static FontCollection LoadEmbedded(System.Reflection.Assembly assembly, params string[] names)
    => FontCollection.FromFaces([.. names.Select(name =>
    {
        using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        return FontFace.Load(stream);
    })]);
```

Generic names work only with `System`, or with collections that contain it.

Missing characters in a `TextLayout` still come from the system. To decide that too, see [scripts.md](scripts.md).

On Linux, `XenoAtom.Drawing.Text` brings its own HarfBuzz. Nothing has to be installed but fonts, such as `fonts-dejavu` or `fonts-noto`.
