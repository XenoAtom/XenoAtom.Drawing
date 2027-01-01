# Example: a scrolling list

A complete program without a window. It scrolls a list of 10,000 rows and prints what each frame did. It needs `XenoAtom.Drawing` and `XenoAtom.Drawing.Text`.

```csharp
using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

var size = new Size32(400, 600);
var list = new RowList(10_000, size);
var recorder = new PictureRecorder();
var renderer = new BitmapRenderer { CollectsStatistics = true };
var target = new WritableBitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
var history = new RedrawHistory();
var options = new RenderOptions { Background = Colors.White };

double[] offsets = [0, 0, 120, 240, 240];
int?[] hovered = [null, 3, 3, null, null];
for (var i = 0; i < offsets.Length; i++)
{
    recorder.Clear();
    list.Draw(recorder, offsets[i], hovered[i]);
    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        Console.WriteLine("Nothing to draw");
        continue;
    }
    var result = renderer.Render(target, recorder, options with { Area = history.GetArea(size, age: 1) });
    history.EndFrame(result);
    Console.WriteLine($"{renderer.LastStatistics?.DrawnPixels} pixels");
}
target.Save("list.png");

sealed class RowList(int count, Size32 size)
{
    private const int RowsPerGroup = 32;
    private const double RowHeight = 28;
    private readonly Dictionary<int, Picture> _groups = [];
    private readonly PictureRecorder _part = new();
    private readonly TextStyle _style = new(FontCollection.System.GetFont("sans-serif", 14), Color.Parse("#223"));

    public void Draw(PictureRecorder recorder, double scroll, int? hovered)
    {
        scroll = Math.Round(Math.Clamp(scroll, 0, count * RowHeight - size.Height)); // whole pixels at a scale of 1
        var move = Matrix3x2F64.CreateTranslation(0, -scroll);
        using (recorder.Clip(new RectF64(0, 0, size.Width, size.Height)))
        {
            // Below the text, and not part of the kept pictures
            if (hovered is { } row)
            {
                recorder.FillRect(RectF64.FromSize(0, row * RowHeight, size.Width, RowHeight), Color.Parse("#dcebff"), move);
            }
            int first = (int)(scroll / (RowsPerGroup * RowHeight));
            int last = Math.Min((count - 1) / RowsPerGroup, (int)((scroll + size.Height) / (RowsPerGroup * RowHeight)));
            for (int group = first; group <= last; group++)
            {
                recorder.Draw(GetGroup(group), move);
            }
        }

        // The thumb of the scroll bar
        double height = Math.Max(24, size.Height * size.Height / (count * RowHeight));
        double top = scroll / (count * RowHeight - size.Height) * (size.Height - height);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(size.Width - 8, top, 6, height), 3), Colors.Gray.WithAlpha(0.6));
    }

    /// <summary>Call it when the content of a row has changed.</summary>
    public void Invalidate(int row) => _groups.Remove(row / RowsPerGroup);

    private Picture GetGroup(int group)
    {
        if (_groups.TryGetValue(group, out Picture? picture))
        {
            return picture;
        }
        for (int row = group * RowsPerGroup; row < Math.Min(count, (group + 1) * RowsPerGroup); row++)
        {
            double y = row * RowHeight;
            var text = TextLayout.Create(string.Create(CultureInfo.InvariantCulture, $"Row {row:N0}"), _style);
            text.Draw(_part, new PointF64(12, Math.Round(y + (RowHeight - text.Height) / 2)));
            _part.FillRect(RectF64.FromSize(0, y + RowHeight - 1, size.Width, 1), Color.Parse("#eceff3"));
        }
        if (_groups.Count > 64)
        {
            _groups.Clear(); // simple, and rare
        }
        return _groups[group] = _part.Finish();
    }
}
```

For a screen scale, round to `1 / scale`, and set the scale as the `Transform` of the options.
