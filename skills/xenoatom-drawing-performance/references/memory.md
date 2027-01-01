# Memory

Renderers keep what they may need again, up to a budget:

```csharp
var budgets = new CacheBudgets
{
    Images = 64L << 20,  // copies of images on the GPU, pictures drawn as images
    Shapes = 32L << 20,  // edges, tiles, glyphs
    Layers = 64L << 20,  // spare targets of layers and filters. 0 keeps none
};
using var gpu = new VulkanRenderer(device, budgets);
var cpu = new BitmapRenderer(budgets);
using var text = new TextLayoutBuilder(cacheBudget: 1L << 20);
```

- Without a value, a GPU renderer usually keeps up to 256 MiB of images and 64 MiB of edges, more if a frame needs it, and drops what it has not used for a while. Set one if you need a limit.
- A frame can use more while it draws. The budget is for what stays afterwards.
- Too small budgets cost time and allocations in each frame. Look at `Evicted` in the statistics.

| What | Space |
| :--- | :--- |
| A `Bitmap` | Its pixels, and about a third more when it is drawn smaller |
| A `PictureImage` | 8 bytes per pixel |
| A layer on the GPU | 8 bytes per pixel, and a depth of 4 with Vulkan |
| A `PictureRecorder`, a `PathBuilder` | Their largest content, also after `Clear()` |

## A window that is hidden

```csharp
void OnHidden()
{
    renderer.Trim();   // drops all caches, keeps the pipelines
    commands.Reset();  // a recorded command buffer holds its resources
}
```

The next frame is slower. Do not call `Trim` during an animation. A `DrawingSurface` has its own `Trim`.

## Memory that grows

| Cause | Repair |
| :--- | :--- |
| A static list or dictionary of `Bitmap`, `TextLayout` or `Picture` | Limit it, by the last use |
| New `Bitmap` objects for the same file | One cache by path and size |
| Images decoded at full size for small places | `BitmapDecodeOptions.MinSize` |
| Pictures that hold old pictures | Record again without them |
| `SurfaceSnapshot`, `DrawingSurface`, textures | Dispose them |
| One `VulkanRenderer` per window | Share one for all windows of a device |

A renderer drops an image after its `Bitmap` is no longer used, and when the budget is full. It does not keep your objects alive forever.

`GraphicsDevice.GetMemoryStatistics` of XenoAtom.Graphics reports the memory of the whole Vulkan device.
