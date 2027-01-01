# Frames without allocations

Recording and rendering allocate no managed memory once the lists have grown and the caches are warm. What is left is your own code.

| Allocates | Instead |
| :--- | :--- |
| `recorder.Finish()` in each frame | Give the recorder itself to `Render` |
| `new PathBuilder()…Build()` | Keep the builder, `Clear()` it, and pass it to `Fill` or `Stroke` |
| `recorder.Draw(part.Finish())` for a part that changes | `recorder.Draw(part)`, which copies |
| `new Stroke(2) { Dashes = [4, 4] }` | A static field. A stroke without dashes is free |
| New gradients, patterns, filters | Fields |
| `TextLayout.Create` of a changing text | `ReusableTextLayout` with a builder |
| `layout.GetSelection(range)` | The overload with a span |
| `ToBitmap`, `RenderToBitmap` | `Render` into a `WritableBitmap`, a texture or a window |
| Lambdas that capture, LINQ, `string.Format` | Loops, `TryWrite` into a stack buffer |

Values are free: `RectF64`, `Matrix3x2F64`, `RoundedRectF64`, `Color`, `Paint` of a color, `Shadow`, `LayerOptions`, `RenderOptions`. So are the scopes of `Clip` and `Layer`.

```csharp
private static readonly Stroke s_dashes = new(1) { Dashes = [4, 4] };
private readonly PathBuilder _wave = new();

void DrawWave(double phase)
{
    _wave.Clear().MoveTo(new(0, 100));
    for (var x = 0; x <= 300; x += 5)
    {
        _wave.LineTo(new(x, 50 + 20 * Math.Sin(x * 0.05 + phase)));
    }
    recorder.Stroke(_wave, s_dashes, Colors.Teal);
}
```

## Check it

```csharp
var painter = new BitmapRenderer { MaxThreads = 1 }; // the counter sees only this thread

void Frame()
{
    recorder.Clear();
    DrawFrame(recorder);
    painter.Render(target, recorder, new RenderOptions { Background = Colors.White });
}

for (var i = 0; i < 10; i++)
{
    Frame(); // lists grow, caches fill
}
long before = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < 10; i++)
{
    Frame();
}
long bytes = GC.GetAllocatedBytesForCurrentThread() - before; // 0
```

- Warm up with the same variety of content. A larger frame than all before grows the lists once more.
- A cache budget that is too small throws entries out and makes them again in each frame: look at `Evicted` in the statistics.
- Swapchains, drawables and your window library can allocate too. Measure without them first.
