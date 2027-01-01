# Textures

## Draw into one

```csharp
var description = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(
    MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, 1280, 720, false);
description.SetUsage(MTLTextureUsage.MTLTextureUsageRenderTarget | MTLTextureUsage.MTLTextureUsageShaderRead);
description.SetStorageMode(MTLStorageMode.MTLStorageModePrivate);
MTLTextureProtocol texture = renderer.Device.NewTextureWithDescriptor(description);

using (new AutoreleasePool())
{
    var commands = renderer.CommandQueue.CommandBuffer();
    renderer.Render(commands, texture, recorder, new RenderOptions { Background = Colors.White });
    commands.Commit();
}

ObjCRuntime.objc_release(new(texture.Handle)); // at the end: what "New..." returns is yours
```

- No `Background` and `ContinuesTarget = true` draws over what is there. This needs `ShaderRead`.
- For a canvas that keeps its pixels, `renderer.CreateSurface(size)` is simpler.
- For pixels in memory, `renderer.RenderToBitmap` waits and copies.

## Show one in a picture

```csharp
var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque); // once
recorder.DrawImage(view, new RectF64(0, 0, 640, 360));

// In each frame, in one command buffer
DrawScene(commands, sceneTexture);
renderer.Render(commands, target, recorder, options);
```

| Need | |
| :--- | :--- |
| Texture | 2D, `MTLTextureUsageShaderRead`, one sample |
| Alpha | `Opaque`, `PremultipliedLinear`, or `PremultipliedEncoded` for most content of the system |
| Encoded colors in a format without `_sRGB`, opaque | `IsSrgbEncoded = true` |
| Display P3 | `Primaries = ColorPrimaries.DisplayP3` |
| Renders without a GPU too | `Fallback = bitmap` |

- The image keeps the texture alive until `Dispose`, or until it is collected.
- Draw the scene with the queue of the renderer, before the picture.
- A picture cannot draw into a texture that it reads.
- For a texture that is drawn much smaller, generate its mip levels with a blit encoder after each change.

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

For a scene that can pause, so that frames can be skipped:

```csharp
var paused = new TextureImage(sceneTexture, BitmapAlpha.Opaque) { UsesExplicitInvalidation = true };

void OnSceneDrawn() => paused.Invalidate(); // or with the Rect32 that changed
```
