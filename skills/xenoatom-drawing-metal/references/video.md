# Video, camera, screen capture

Each of them gives a `CVPixelBuffer`. `VideoImage` shows it without a copy, with the colors that the buffer names, also HDR.

```csharp
VideoImage? video = null;
var slot = new ImageSlot(new Size32(1920, 1080));
recorder.DrawImage(slot, new RectF64(0, 0, 640, 360)); // once

void ShowFrame(CVBufferRef pixelBuffer)
{
    if (video is not null && video.CanShow(pixelBuffer))
    {
        video.SetPixelBuffer(renderer.Device, pixelBuffer);
        return;
    }
    video = VideoImage.FromPixelBuffer(renderer.Device, pixelBuffer); // the first frame, or a new size or format
    slot.SetContent(video);
}
```

From a pointer of another library: `new CVBufferRef(pointer)`.

- You can release the buffer after the call. The image keeps it until the GPU has read it: give a pool of fixed size three more.
- Draw the window again after each frame. The recording stays the same.

| Ask the source for | |
| :--- | :--- |
| `420v` | 8 bits |
| `x420` | 10 bits. Metal cannot read the **compressed** 10 bit formats |
| `BGRA`, as from a screen capture | Not a video. Use a `SurfaceTexture`, below |

## Red, green and blue

```csharp
TextureImage WrapCapture(CVBufferRef pixelBuffer, out SurfaceTexture surface)
{
    surface = new SurfaceTexture(renderer.Device, pixelBuffer); // dispose it after the image, see below
    return new TextureImage(surface.Texture, BitmapAlpha.Opaque)
    {
        Primaries = ColorPrimaries.DisplayP3, // what the capture was asked for. The default is sRGB
    };
}
```

**The pixel buffer goes back to its pool when you dispose the `SurfaceTexture`.** So do it only when the last command buffer that reads the frame is completed. The image keeps the texture alive, not the buffer.

For 10 bits in `BGR10A2Unorm`, also set `IsSrgbEncoded = true`.

## Planes in memory

For a decoder in software, such as FFmpeg, `new VideoImage(size, format)` and `SetPlanes` copy the planes: see the skill `xenoatom-drawing-images`. Its class `VideoImage` in `XenoAtom.Drawing.Metal` has the same members.

Metal textures of your own: `video.SetTextures(y, uv)`, or with `y, u, v, alpha`.
