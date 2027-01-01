# Video frames

Decoders give YUV planes. On the GPU, a `VideoImage` takes them as they are. It is in `XenoAtom.Drawing.Vulkan` and in `XenoAtom.Drawing.Metal`.

```csharp
var video = new VideoImage(new Size32(1920, 1080), new VideoFormat()); // keep it for the whole video
recorder.DrawImage(video, new RectF64(0, 0, 640, 360));                // record once

// For each frame, from any thread. NV12: a plane of Y, and one with pairs of U and V
video.SetPlanes(new VideoPlanes(planeY, 1920, planeUV, 1920));         // spans and their strides in bytes
```

Three planes (I420) use the constructor with `y, strideY, u, strideU, v, strideV`. `SetPlanes` copies, so you can use the memory again at once. Then ask the window for a frame.

## Without a GPU

```csharp
var format = new VideoFormat();
var converter = new VideoConverter(new Size32(1920, 1080), format); // keep both
var frame = new WritableBitmap(converter.Size, converter.Format.BitmapFormat, BitmapAlpha.Opaque);
recorder.DrawImage(frame, new RectF64(0, 0, 640, 360));

converter.Convert(new VideoPlanes(planeY, 1920, planeUV, 1920), frame); // for each frame
```

## The format

The defaults fit HD video. Set what the decoder tells you. Wrong values show wrong colors, without an error.

| `VideoFormat` | Meaning | Default |
| :--- | :--- | :--- |
| `Matrix` | `Bt709`, `Bt601` for old SD, `Bt2020` for HDR and UHD | `Bt709` |
| `Subsampling` | `Chroma420`, `Chroma422`, `Chroma444` | `Chroma420` |
| `IsFullRange` | 0 to 255, instead of 16 to 235 for Y and 16 to 240 for U and V. True for JPEG frames and many webcams | `false` |
| `BitDepth`, `UsesUpperBits` | 10 or 12 bits. P010 uses the upper bits | 8 |
| `ChromaPosition` | `Left`, `Center`, `TopLeft` | `Left` |
| `Profile` | `ColorProfile.FromCicp(9, 16)` for HDR10, `FromCicp(9, 18)` for HLG | sRGB |
| `IsAlphaPremultiplied` | The colors were multiplied by the alpha before they became YUV, as macOS does for HEVC | `false` |
| `PeakLuminance` | The brightest light, in cd/m² | from the profile |

Gray or too dark blacks: `IsFullRange` is wrong. Greens that are a bit off: `Matrix` is wrong.

- Decoders often give 1088 rows for 1080. Pass the size of the planes and the visible part: `new VideoImage(new Size32(1920, 1088), Rect32.FromSize(0, 0, 1920, 1080), format)`. `VideoConverter` has the same constructor.
- An alpha plane: `HasAlpha = true` on the `VideoImage`, and `Alpha` and `StrideAlpha` on the `VideoPlanes`.
- Another size or format in the middle of a stream needs a new `VideoImage`. Draw an `ImageSlot`, and give it the new one.
- The library decodes no video. Use FFmpeg, Media Foundation or VideoToolbox.

Frames that are on the GPU already need no copy: see `SetTextures` in the skill `xenoatom-drawing-vulkan`, and `CVPixelBuffer` in `xenoatom-drawing-metal`.
