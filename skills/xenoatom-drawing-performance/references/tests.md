# Tests for pixels and for speed

`BitmapRenderer` needs no GPU, no window and no display, and gives the same pixels for any number of threads. So tests run in every CI.

## Few pixels are drawn

```csharp
static long CountPixels(Picture before, Picture after, Size32 size)
{
    var renderer = new BitmapRenderer { CollectsStatistics = true };
    var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
    var history = new RedrawHistory();
    var options = new RenderOptions { Background = Colors.White };
    foreach (Picture frame in new[] { before, after })
    {
        history.Update(frame, options);
        if (!history.HasChanges(size))
        {
            return 0;
        }
        history.EndFrame(renderer.Render(target, frame, options with { Area = history.GetArea(size, age: 1) }));
    }
    return renderer.LastStatistics!.Value.DrawnPixels;
}
```

Compare `DrawnPixels` with a bound such as "less than twice the area of the button". `DrawCalls` and the numbers of the caches can change with a new version.

## The right pixels

Compare with a picture that you have looked at, with a tolerance:

```csharp
static int GetLargestDifference(Bitmap actual, Bitmap expected)
{
    if (actual.Size != expected.Size)
    {
        return 255;
    }
    actual = actual.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    expected = expected.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    var largest = 0;
    for (var y = 0; y < actual.Height; y++)
    {
        ReadOnlySpan<byte> a = actual.GetRow(y), b = expected.GetRow(y);
        for (var i = 0; i < a.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(a[i] - b[i]));
        }
    }
    return largest;
}
```

- Use a font file of your project, never `FontCollection.System`: system fonts differ.
- Allow a difference of a few steps. A new version can change single pixels, and a GPU rounds in other places. For text, count the pixels that differ more.
- Save the actual picture when a test fails, and look at it.

## Without pixels

- `recorder.Bounds` says where something was drawn.
- `now.HasSameContent(before)` says whether two recordings are equal.
- `picture.Read()` lists the calls.
- A single pixel: `bitmap.GetRow(y).Slice(x * 4, 4)`.

## No allocations

See the check in [allocations.md](allocations.md). Warm up first, and use `MaxThreads = 1`.

Times differ from computer to computer. Test counts, and measure times with BenchmarkDotNet.
