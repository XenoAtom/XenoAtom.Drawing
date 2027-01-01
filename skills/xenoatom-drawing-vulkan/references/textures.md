# Textures in a picture

`TextureImage` draws a texture of your scene, engine or compute shader as an image, without a copy:

```csharp
var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque); // once
recorder.DrawImage(view, new RectF64(0, 0, 640, 360));         // with all options of an image

// In each frame: the scene first, then the picture, in one command buffer
commands.Begin();
DrawScene(commands, sceneFramebuffer);
renderer.Render(commands, swapchain.Framebuffer, recorder, options);
commands.End();
device.Submit(commands, swapchain);
```

| Need | |
| :--- | :--- |
| Texture | 2D, `TextureUsage.Sampled`, one layer, one sample. For an array pass a `TextureView` of one layer |
| Alpha | `Opaque`, `PremultipliedLinear` (multiplied in linear light), `PremultipliedEncoded` (after encoding) |
| Encoded colors in a format without `_SRgb`, opaque | `IsSrgbEncoded = true` |
| Display P3 | `Primaries = ColorPrimaries.DisplayP3` |
| Renders without a GPU too | `Fallback = bitmap` |

- The texture must live as long as a picture uses it. You dispose it.
- A picture cannot draw into a texture that it reads.
- Floats and formats without `_SRgb` mean linear light, unless you say otherwise.

An opacity, a rotation and round corners, as for any image:

```csharp
void DrawThree(TextureImage image)
{
    recorder.DrawImage(image, box, new ImageOptions { Opacity = 0.5 });
    recorder.DrawImage(image, box, Matrix3x2F64.CreateRotation(0.3, box.Center));
    using (recorder.Clip(new RoundedRectF64(box, 24)))
    {
        recorder.DrawImage(image, box);
    }
}
```

## Drawn smaller

Without mip levels, a texture that is drawn at less than half of its size gets rough edges and flickers. Give it levels, and fill them after each change:

```csharp
Texture withLevels = device.CreateTexture(TextureDescription.Texture2D(1024, 1024, 11, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb,
    TextureUsage.RenderTarget | TextureUsage.Sampled | TextureUsage.GenerateMipmaps));
// After the scene was drawn into level 0, outside of your render pass
commands.GenerateMipmaps(withLevels);
```

This is right for linear light, and for opaque or linear products in an `_SRgb` format.

## Only when it changed

A `RedrawHistory` takes the texture as changed in each frame. For a scene that can pause:

```csharp
var paused = new TextureImage(sceneTexture, BitmapAlpha.Opaque) { UsesExplicitInvalidation = true };

void OnSceneDrawn() => paused.Invalidate(); // or with the Rect32 that changed
```
