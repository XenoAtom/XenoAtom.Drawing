# Scroll, zoom and turn

## Scroll

```csharp
double y = Math.Round(scroll * scaleOfTheScreen) / scaleOfTheScreen; // whole pixels of the screen
using (recorder.Clip(field))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(field.Left, field.Top - y));
}
```

`list` is a `Picture`, recorded once. By whole pixels, the GPU uses all its shapes and glyphs again, and letters stay calm. For a smooth animation keep the exact offset in your state and round only for drawing.

## Long lists

Record rows in groups, for example 50 rows per `Picture`, and draw only the visible groups:

```csharp
const int RowsPerGroup = 50;
const double RowHeight = 24;
var groups = new Dictionary<int, Picture>();

void DrawRows(double top, int rowCount, Action<PictureRecorder, int> drawRow)
{
    double groupHeight = RowsPerGroup * RowHeight;
    int first = Math.Max(0, (int)(top / groupHeight));
    int last = Math.Min((rowCount - 1) / RowsPerGroup, (int)((top + field.Height) / groupHeight));
    for (int group = first; group <= last; group++)
    {
        if (!groups.TryGetValue(group, out Picture? rows))
        {
            var part = new PictureRecorder();
            for (int row = group * RowsPerGroup; row < Math.Min(rowCount, (group + 1) * RowsPerGroup); row++)
            {
                drawRow(part, row); // at y = row * RowHeight
            }
            groups[group] = rows = part.Finish();
        }
        recorder.Draw(rows, Matrix3x2F64.CreateTranslation(field.Left, field.Top - top));
    }
}
```

When a row changes, drop its group. Drop groups far away when the dictionary gets large. The row under the mouse is better drawn over the list than recorded into a group.

## Zoom

Each scale needs new edges for paths and new glyphs. This is fine for a page. For a large map with hundreds of thousands of points:

- draw a `PictureImage` while the zoom runs, and the `Picture` when it stops
- leave out what is smaller than a pixel, with a picture per level of detail

```csharp
// While turning or zooming. Keep the image for the whole animation
var map = new PictureImage(picture, new RectF64(0, 0, 800, 600), new Size32(1600, 1200));
recorder.DrawImage(map, new RectF64(0, 0, 800, 600), matrix);
```

Shapes that only move, or change their color, are cheap as they are. Rectangles, rounded rectangles, ellipses and lines are cheap also when they grow or turn.

## Parallax and sticky headers

Draw each part with its own offset, each rounded. The order of the calls decides what covers what.
