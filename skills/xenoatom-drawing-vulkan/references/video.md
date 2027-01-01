# Video

`VideoImage` shows planes of YUV and converts the colors on the GPU. Keep one per stream.

```csharp
var video = new VideoImage(new Size32(1920, 1080), new VideoFormat());
recorder.DrawImage(video, new RectF64(0, 0, 640, 360));

void OnFrame() // from any thread: copies the planes
{
    video.SetPlanes(new VideoPlanes(planeY, 1920, planeUV, 1920));
}
```

After `SetPlanes`, draw the window again. The recording stays the same, and `RedrawHistory` sees the new frame.

## Textures of a decoder

Planes that are already on the GPU are used without a copy:

```csharp
void Show(VideoImage image, Texture luma, Texture chroma)
{
    using TextureView y = device.CreateTextureView(luma);
    using TextureView uv = device.CreateTextureView(chroma);
    image.SetTextures(new VideoTextures(y, uv));
}
```

- The textures must keep the frame until the GPU has read it. Use them in turns, three or more.
- Three planes: `new VideoTextures(y, u, v)`. A fourth for transparency: `Alpha = …`, with `HasAlpha = true` on the image.
- On macOS, this renderer cannot read the `IOSurface` of a decoder. Lock it and pass its planes to `SetPlanes`, or use the skill `xenoatom-drawing-metal`.
- Decode in a command buffer that is submitted before the one of the picture.

## Right colors

| Source | `VideoFormat` |
| :--- | :--- |
| HD, 8 bits, NV12 or I420 | `new VideoFormat()` |
| SD | `Matrix = VideoMatrix.Bt601` |
| HDR10 in P010 | `BitDepth = 10, UsesUpperBits = true, Matrix = VideoMatrix.Bt2020, Profile = ColorProfile.FromCicp(9, 16)` |
| A webcam or JPEG frames | `IsFullRange = true` |

Take these values from the stream, never guess. Two or three planes: the constructor of `VideoPlanes` says which. All properties of `VideoFormat`, and video without a GPU, are in the skill `xenoatom-drawing-images`.

If the decoder gives more lines than are visible (1088 for 1080), use `new VideoImage(planeSize, visibleArea, format)`.

## Pace

Show each frame at its time: choose the newest frame whose time has come, call `SetPlanes`, and ask for a window frame. `SurfaceSwapchain.ReadPresentTimings` says when a frame really appeared: see [window.md](window.md).
