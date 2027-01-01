# Text that changes all the time

A frame counter, a clock, the value under the mouse. Fill the same `ReusableTextLayout`:

```csharp
using var builder = new TextLayoutBuilder(cacheBudget: 64 * 1024); // keep all three
var label = new ReusableTextLayout();
var style = new TextStyle(font, Colors.Black);

void DrawFrameRate(double rate)
{
    Span<char> text = stackalloc char[32];
    text.TryWrite(System.Globalization.CultureInfo.InvariantCulture, $"{rate:F1} fps", out int length);
    builder.Clear().Append(text[..length], style).Build(TextLayoutOptions.Default, label);
    label.Draw(recorder, new PointF64(20, 40));
}
```

- It allocates nothing once builder and layout have seen texts of this length and these styles, and the cache of the builder is full. So give the builder a small `cacheBudget`.
- Still allocates: above 65,536 `char`, 1,024 changes of style, or eight kinds of characters from other fonts.
- The recorder copies the glyphs. Fill the layout again at once.
- One thread at a time.
- Use the feature `tnum` in the font, so that the digits do not jump.

| Text | Use |
| :--- | :--- |
| Stays for many frames | `TextLayout`. A renderer draws it faster, because its glyph runs are objects it knows |
| New in nearly each frame | `ReusableTextLayout` |
| One of a few values | A dictionary of `TextLayout` |

Do not build a new layout in each frame "to be sure". Keep the text that it was made of, and compare:

```csharp
TextLayout? cached = null;

TextLayout GetLabel(string text, TextStyle current)
{
    if (cached is null || cached.Text != text)
    {
        cached = TextLayout.Create(text, current);
    }
    return cached;
}
```

Compare also the font, the color and the width, if they can change.

Code that takes both kinds uses the base class `TextLayoutBase`. It has everything but `Runs`.

For a log or a terminal with thousands of lines: one layout per line, made when the line becomes visible, and dropped when it is far away.
