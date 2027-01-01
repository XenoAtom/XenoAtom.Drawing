# The time of the GPU

```csharp
renderer.MeasuresGpuTime = renderer.CanMeasureGpuTime; // once. Not every driver can

// In each frame, after Render and the submission of earlier frames
Span<GpuFrameTime> times = stackalloc GpuFrameTime[8];
foreach (GpuFrameTime time in times[..renderer.ReadGpuTimes(times)])
{
    Console.WriteLine($"Frame {time.FrameNumber}: {time.Time.TotalMilliseconds:F2} ms");
}
```

- `ReadGpuTimes` never waits. A time comes a few frames later, and only once.
- `FrameNumber` connects it with `LastStatistics.FrameNumber`.
- The last 64 are kept. Read them in each frame.
- A frame whose commands are never submitted has no time.
- It is the time of the picture alone, without your own draws and without most uploads.
- Other programs on the same GPU make it longer. Compare medians of many frames, not single ones.
- On a GPU that draws in tiles (Apple), measuring ends a render pass and costs a little. Switch it off when nobody looks.

Keep a small ring of the last times for an overlay:

```csharp
var ring = new double[120];
var next = 0;

void Add(GpuFrameTime time) => ring[next++ % ring.Length] = time.Time.TotalMilliseconds;

double GetMedian()
{
    double[] sorted = [.. ring.Take(Math.Min(next, ring.Length)).Order()];
    return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
}
```

An overlay that shows its own numbers changes in each frame and keeps the window drawing. Draw it only on demand, or leave it out of the comparison with the history and update it twice a second.

`BitmapRenderer` has no such times: take a `Stopwatch` around `Render`.

A virtual Mac cannot measure GPU times: `CanMeasureGpuTime` is `false`.
