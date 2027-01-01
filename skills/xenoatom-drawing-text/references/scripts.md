# Languages, fallback and emoji

A `TextLayout` handles right-to-left text, joined scripts, accents and emoji by itself. Give it the whole paragraph as one string.

## Missing characters

They come from `FontCollection.System`. To decide which fonts are used, give the builder a collection:

```csharp
var fonts = FontCollection.FromFolder("fonts");
using var builder = new TextLayoutBuilder(fonts);          // only these, also for missing characters
var style = new TextStyle(fonts.GetFont("Noto Sans", 16)) { Language = "ja" };
TextLayout tokyo = builder.Append("Tokyo 東京", style).Build();
```

- `TextLayout.Create` always uses the system for them.
- `new TextLayoutBuilder(FontCollection.Empty)` uses none. Missing characters then show the empty box of the font.
- `layout.Runs` says which font drew which range.

```csharp
foreach (TextRun run in layout.Runs)
{
    Console.WriteLine($"{run.Range.Start}..{run.Range.End}: {run.Font.Face.FullName}");
}
```

Characters of the private use area (icon fonts) never fall back.

## Language

Set `TextStyle.Language` when you know it. Chinese, Japanese and Korean share code points with different shapes: `"ja"`, `"zh-Hans"`, `"zh-Hant"`, `"ko"`. It also counts for Turkish i and for rules of line breaks.

## Right to left

- `Direction = TextDirection.Automatic` takes it from the first strong letter of each paragraph. For a user interface in Arabic or Hebrew, set `RightToLeft`.
- `TextAlignment.Start` follows it.
- Columns and icons of your page must be mirrored by your code.

## Thai, Lao, Khmer, Burmese

They have no spaces between words. Without a dictionary, lines break only at spaces. Add the package `XenoAtom.Drawing.Text.Words`:

```csharp
var options = new TextLayoutOptions { MaxWidth = 320, Segmenter = DictionaryWordSegmenter.Shared };
```

It also makes `GetWord` right for a double click. For another language implement `IWordSegmenter`.

## Emoji

They work in any text: `"Done 🎉"`. The color font of the system is used. To use one font everywhere, put it into your collection. A single emoji as a picture: make a layout with the size you need, and draw it.

## Count characters

What a reader sees as one character can be several `char`. Use the boundaries of the library, not `string.Length`:

```csharp
static int CountCharacters(string text)
{
    var places = new TextBoundaries[text.Length + 1];
    TextAnalysis.GetBoundaries(text, TextBoundaries.Character, places);
    return places.AsSpan(1).Count(TextBoundaries.Character);
}
```
