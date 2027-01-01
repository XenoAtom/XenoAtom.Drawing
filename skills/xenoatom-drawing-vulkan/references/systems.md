# Systems and drivers

| System | Driver |
| :--- | :--- |
| Windows, Linux | The one of the GPU, with Vulkan 1.3 |
| macOS, Apple silicon and Intel | MoltenVK, in the package. Nothing to install |
| CI without a GPU | A software driver such as lavapipe, or better the `BitmapRenderer` |

## Without a driver

```csharp
static VulkanRenderer? TryCreateRenderer(out GraphicsDevice? device)
{
    device = null;
    try
    {
        using var manager = GraphicsManager.Create(); // the device keeps what it needs of it
        device = manager.GetBestAdapter().CreateDevice();
        return new VulkanRenderer(device);
    }
    catch (Exception error) when (error is GraphicsException or DllNotFoundException or PlatformNotSupportedException)
    {
        device?.Dispose();
        device = null;
        return null; // draw with a BitmapRenderer
    }
}
```

A `BitmapRenderer` draws the same pictures. Copy its bitmap to the window with the window library, such as a streaming texture of SDL.

## macOS with MoltenVK

- `ImageAge` is always 0, so each frame draws the whole window. The `RedrawHistory` still says when nothing changed.
- A window with premultiplied transparency falls back to inherited alpha.
- Ship the license of MoltenVK with your program: `licenses/LICENSE` in the package `XenoAtom.Interop.moltenvk`.
- To bring your own loader and driver, set `<XenoAtomGraphicsMoltenVK>false</XenoAtomGraphicsMoltenVK>` in the project.
- For a program only for Macs with Apple silicon and macOS 26, Metal without this layer is better: the skill `xenoatom-drawing-metal`.

Both in one program:

```csharp
bool usesMetal = OperatingSystem.IsMacOSVersionAtLeast(26)
    && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
```

## Validation

To find wrong calls of your own Vulkan code, install the Vulkan SDK, and create the manager and the device with debugging switched on. The package XenoAtom.Graphics describes the options. Do not ship with it.

## NativeAOT and trimming

Both work without a warning and without settings.
