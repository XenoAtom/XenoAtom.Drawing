# Draw into a texture

```csharp
var description = TextureDescription.Texture2D(1280, 720, 1, 1,
    PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget | TextureUsage.Sampled);
using Texture texture = device.CreateTexture(description);
using Framebuffer framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));

commands.Begin();
renderer.Render(commands, framebuffer, recorder, new RenderOptions { Background = Colors.White });
commands.End();
device.Submit(commands);
```

- One color target, one sample per pixel. `Render` sets the framebuffer and the viewport itself.
- `Sampled` is only needed when something reads the texture, and for `ContinuesTarget`.
- The same command buffer can `Begin` again right after `Submit`. Do not wait for the GPU between frames.
- After `Render`, set your own pipeline, framebuffer and resources again before you record more.

## Into a texture with content

| To | Options |
| :--- | :--- |
| Start with a color | `Background = Colors.White` |
| Start empty | `Background = Colors.Transparent` |
| Draw over the pixels that are there | No `Background`, `ContinuesTarget = true` |
| Draw again only a part | `Area`, with a `Background` |

`ContinuesTarget` needs `RenderTarget | Sampled`, one level, one layer, and a format that matches the blend space: see [formats.md](formats.md).

## Draw over a 3D scene

Render the scene first, into the same framebuffer, then the picture over it, in one command buffer:

```csharp
commands.Begin();
DrawScene(commands, sceneFramebuffer);
renderer.Render(commands, sceneFramebuffer, recorder, new RenderOptions { ContinuesTarget = true });
commands.End();
device.Submit(commands);
```

Glass and blend modes of the picture then see the scene. If it only lies behind, a `TextureImage` in the picture is simpler: see [textures.md](textures.md).

## Read the pixels back

`RenderToBitmap` does all of it, and waits:

```csharp
Bitmap shot = renderer.RenderToBitmap(picture, new Size32(1280, 720), new RenderOptions { Background = Colors.White }, out RenderResult result);
```

Keep it for tests, thumbnails and export. Is the GPU worth it for one small image? Often not: `picture.ToBitmap` needs no device, and the transfer costs time.

## A canvas that keeps its pixels

For a paint program, use `renderer.CreateSurface(size)`: a `DrawingSurface` keeps its pixels on the GPU, draws pictures over them, and can be drawn as an image. See the skill `xenoatom-drawing`.
