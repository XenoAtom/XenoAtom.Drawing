# Animated GIF, WebP and PNG

`Bitmap.Load` gives one frame. A `BitmapDecoder` gives all:

```csharp
using BitmapDecoder decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
decoder.Update(File.ReadAllBytes("wave.gif"), isFinalBlock: true);
WritableBitmap image = decoder.CreateTarget();
for (var i = 0; i < decoder.FrameCount; i++)
{
    decoder.Decode(i, image);            // always a whole image
    image.Save($"wave-{i}.png");
    TimeSpan duration = decoder.GetFrame(i).Duration;
}
```

- For an unknown file: `BitmapCodecs.Find(bytes)` gives the codec, or `null`.
- Decode frames in order. Another order works, but can decode earlier ones again.
- Use one target for all. To keep a frame, call `image.ToBitmap()`.
- `LoopCount` is 0 for "forever", and `null` while it is not known.
- Browsers show a delay of 10 ms or less as 100 ms. The library gives you the number in the file.
- `BitmapDecodeOptions.MaxAnimationPixels` limits files from strangers.
- There is no writer for animations.

## Play it

Two targets in turns, so that the next frame can be decoded while the last one is drawn:

```csharp
sealed class AnimationPlayer : IDisposable
{
    private readonly BitmapDecoder _decoder;
    private readonly WritableBitmap[] _targets;
    private readonly ImageSlot _slot;
    private int _frame = -1;
    private int _turn;
    private TimeSpan _next;

    public AnimationPlayer(byte[] file)
    {
        IBitmapCodec codec = BitmapCodecs.Find(file) ?? throw new InvalidDataException("This is not an image.");
        _decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
        _decoder.Update(file, isFinalBlock: true);
        _targets = [_decoder.CreateTarget(), _decoder.CreateTarget()];
        _slot = new ImageSlot(_decoder.DecodedSize);
        Update(TimeSpan.Zero);
    }

    /// <summary>Record this once.</summary>
    public ImageSource Image => _slot;

    /// <summary>Returns whether the window has to draw again. Call it again at the time NextChange.</summary>
    public bool Update(TimeSpan now)
    {
        if (now < _next || (_frame >= 0 && _decoder.FrameCount == 1))
        {
            return false;
        }
        _frame = (_frame + 1) % _decoder.FrameCount;
        WritableBitmap target = _targets[_turn ^= 1]; // not _frame % 2: with an odd count, two frames in a row would share one
        _decoder.Decode(_frame, target);
        _slot.SetContent(target);
        TimeSpan delay = _decoder.GetFrame(_frame).Duration;
        _next = now + (delay <= TimeSpan.FromMilliseconds(10) ? TimeSpan.FromMilliseconds(100) : delay);
        return true;
    }

    public TimeSpan NextChange => _next;

    public void Dispose() => _decoder.Dispose();
}
```
