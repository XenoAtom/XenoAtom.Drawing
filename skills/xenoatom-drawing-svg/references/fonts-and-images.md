# Fonts and images in a file

## Fonts

A file has only names of fonts. By default they come from the system, so a text can look different, or wider, on another computer. Fonts inside the file (`@font-face` with data) are not used.

```csharp
private static readonly SvgOptions s_options = new()
{
    Fonts = FontCollection.Combine(
        FontCollection.FromFaces(FontFace.Load("Inter.ttf"), FontFace.Load("Inter-Bold.ttf")),
        FontCollection.System),
};
SvgPicture LoadChart() => SvgPicture.Load("chart.svg", s_options);
```

- The family name in the font must be the one in the SVG file. Look at `face.FamilyName`.
- In a container without fonts, text needs this.
- To be independent of fonts, convert text to paths in the editor that makes the file.

## Images

- Images inside the file (`data:` links) are read, in all formats that `Bitmap` reads.
- **Links are never followed.** Not to files and not to the web. `LoadImage` gets each link, and your code decides:

```csharp
static SvgPicture LoadWithImages(string path)
{
    string folder = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(path))!) + Path.DirectorySeparatorChar;
    return SvgPicture.Load(path, new SvgOptions
    {
        LoadImage = link =>
        {
            string file = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(link)));
            // Only images beside the file. A link can hold ".." or a full path
            return file.StartsWith(folder, StringComparison.Ordinal) && File.Exists(file) ? Bitmap.Load(file) : null;
        },
    });
}
```

`null` leaves the image out, and `Omissions` names it.

An image that comes later: return an `ImageSlot` of the right size, and set its content when the download ends. The picture stays the same.

```csharp
var slots = new Dictionary<string, ImageSlot>();
var options = new SvgOptions
{
    LoadImage = link => slots[link] = new ImageSlot(new Size32(640, 480)),
};
```

`<use>` of an element in the same file works. A link to an element in another file does not.
