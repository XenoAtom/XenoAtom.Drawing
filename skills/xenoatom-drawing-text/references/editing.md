# Caret, selection and hit tests

All coordinates are those of the layout: subtract the place of the text from the mouse, and add it when you draw.

```csharp
var offset = new SizeF64(field.Left - scroll, field.Top);
TextHit hit = layout.HitTest(mouse - offset);
TextPosition caret = hit.Position;                          // between two characters
TextRange selection = layout.GetWord(hit.Character.Start);  // a double click

var move = Matrix3x2F64.CreateTranslation(offset);
using (recorder.Clip(field))
{
    foreach (RectF64 part in layout.GetSelection(selection)) // several for several lines or directions
    {
        recorder.FillRect(part, Colors.LightSkyBlue, move);
    }
    layout.Draw(recorder, move);
    recorder.FillRect(layout.GetCaret(caret, width: 1), Colors.Black, move);
}
```

| Key | Code |
| :--- | :--- |
| Left, Right | `GetPositionLeftOf(caret)`, `GetPositionRightOf(caret)`: on the screen, also over line breaks and in Hebrew. At the end you get the same position |
| Up, Down | `GetCaret(caret)`, then `HitTest` one line higher or lower with the **x where the movement began** |
| Home, End | `GetLineIndex(caret)`, then `new TextPosition(Lines[i].Range.Start)`, or `new TextPosition(Lines[i].ContentEnd) { IsAfterPrevious = true }`: without it, the caret of a wrapped line goes to the next one |
| Delete | Remove `GetCharacter(caret.Index)` |
| Backspace | Remove `GetCharacter(caret.Index - 1)` if the index is above 0 |
| Ctrl+Left, Ctrl+Right | `GetWord(index - 1).Start` if the index is above 0, or `GetWord(index).End`. Spaces are words too |

```csharp
TextPosition MoveVertically(TextLayout text, TextPosition position, int lines, double x)
{
    int line = text.GetLineIndex(position) + lines;
    if (line < 0 || line >= text.Lines.Length)
    {
        return position;
    }
    return text.HitTest(new PointF64(x, text.Lines[line].Bounds.Center.Y)).Position;
}
```

## What is easy to get wrong

- **Keep the whole `TextPosition`**, with `IsAfterPrevious`, not only its `Index`. At the end of a wrapped line, and between two directions, one index has two places on the screen.
- A range that is dragged backwards has `Start` after `End`. Call `Normalize()` before you cut the string.
- An index is a `char` index. An emoji or an accent has several. `GetCharacter` keeps them together.
- `HitTest` returns the nearest place for every point. `IsInside` tells whether the point is on a character.
- An empty text still has one line with a height, so the caret shows.
- After each change of the text make a new layout. Positions of the old one do not count for it, only indices.

`GetSelection(range, span)` fills memory of yours and returns the count, without an allocation.

Scroll so that the caret is visible: compare `GetCaret(caret)` plus the offset with the field. Blink only the area of the caret: see the skill `xenoatom-drawing-performance`.
