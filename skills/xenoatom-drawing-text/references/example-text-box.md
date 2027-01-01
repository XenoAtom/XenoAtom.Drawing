# Example: the model of a text box

One line of text with a caret, a selection, the mouse and the usual keys. Connect it to the events of your window library. It draws with any recorder.

```csharp
public sealed class TextBox(Font font, RectF64 bounds)
{
    private readonly TextStyle _style = new(font, Colors.Black);
    private TextLayout _layout = TextLayout.Create("", new TextStyle(font, Colors.Black));
    private TextPosition _caret;
    private int _anchor; // the other end of the selection
    private double _scroll;

    public string Text { get; private set; } = "";

    public TextRange Selection => new TextRange(_anchor, _caret.Index).Normalize();

    public void Insert(string text) => Replace(Selection, text);

    public void Backspace()
    {
        if (Selection.Length > 0)
        {
            Replace(Selection, "");
        }
        else if (_caret.Index > 0)
        {
            Replace(_layout.GetCharacter(_caret.Index - 1), "");
        }
    }

    public void Delete()
    {
        if (Selection.Length > 0)
        {
            Replace(Selection, "");
        }
        else if (_caret.Index < Text.Length)
        {
            Replace(_layout.GetCharacter(_caret.Index), "");
        }
    }

    public void MoveLeft(bool extend) => MoveTo(_layout.GetPositionLeftOf(_caret), extend);

    public void MoveRight(bool extend) => MoveTo(_layout.GetPositionRightOf(_caret), extend);

    public void MoveToStart(bool extend) => MoveTo(new TextPosition(0), extend);

    public void MoveToEnd(bool extend) => MoveTo(new TextPosition(Text.Length), extend);

    public void SelectAll()
    {
        _anchor = 0;
        MoveTo(new TextPosition(Text.Length), extend: true);
    }

    // extend: while the button is down, or with Shift
    public void MouseTo(PointF64 mouse, bool extend) => MoveTo(_layout.HitTest(mouse - Offset).Position, extend);

    public void DoubleClick(PointF64 mouse)
    {
        TextRange word = _layout.GetWord(_layout.HitTest(mouse - Offset).Character.Start);
        _anchor = word.Start;
        MoveTo(new TextPosition(word.End), extend: true);
    }

    public void Draw(PictureRecorder recorder, bool showsCaret)
    {
        recorder.FillRoundedRect(new RoundedRectF64(bounds, 4), Colors.White);
        recorder.StrokeRoundedRect(new RoundedRectF64(bounds, 4).Deflate(0.5), new Stroke(1), Colors.SteelBlue);
        var move = Matrix3x2F64.CreateTranslation(Offset);
        using (recorder.Clip(Content))
        {
            if (Selection.Length > 0)
            {
                foreach (RectF64 part in _layout.GetSelection(Selection))
                {
                    recorder.FillRect(part, Colors.LightSkyBlue, move);
                }
            }
            _layout.Draw(recorder, move);
            if (showsCaret)
            {
                recorder.FillRect(_layout.GetCaret(_caret, width: 1), Colors.Black, move);
            }
        }
    }

    private RectF64 Content => bounds.Deflate(new InsetsF64(8, 2));

    private SizeF64 Offset => new(Content.Left - _scroll, bounds.Center.Y - _layout.Height / 2);

    private void Replace(TextRange range, string text)
    {
        Text = string.Concat(Text.AsSpan(0, range.Start), text.ReplaceLineEndings(" "), Text.AsSpan(range.End));
        _layout = TextLayout.Create(Text, _style);
        _anchor = range.Start + text.ReplaceLineEndings(" ").Length;
        MoveTo(new TextPosition(_anchor), extend: false);
    }

    private void MoveTo(TextPosition position, bool extend)
    {
        _caret = position;
        if (!extend)
        {
            _anchor = position.Index;
        }

        // Scroll so that the caret is visible, and never past the end of the text
        double x = _layout.GetCaret(_caret).Left;
        _scroll = Math.Clamp(_scroll, x - Content.Width + 1, x);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _layout.Width - Content.Width + 1));
    }
}
```

- For several lines give the layout a `MaxWidth`, and add Up and Down as in [editing.md](editing.md).
- Text while an input method composes: insert it with a style that has `TextDecorations.Underline`, and replace it at each change.
- For undo, keep the text and the selection of each step.
