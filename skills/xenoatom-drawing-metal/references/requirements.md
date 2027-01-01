# Requirements

| | |
| :--- | :--- |
| Mac | Apple silicon. Not an Intel Mac |
| System | macOS 26 or later |
| Virtual Macs, as in CI | Work, but cannot measure GPU times |
| iOS, tvOS, Mac Catalyst | Not supported |

Ask with the guard below before you use anything of Metal. Do not wait for an exception: on other systems it can be one of the loader.

## CA1416

The compiler warns where the code could run on another system.

**The program is only for such Macs:** in any file,

```csharp
[assembly: System.Runtime.Versioning.SupportedOSPlatform("macos26.0")]
```

**The program runs on other systems too:** put the code for Metal into a class with the attribute, and ask a guard:

```csharp
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;

Picture picture = new PictureRecorder().Finish();
Bitmap bitmap = MetalDrawing.IsSupported
    ? MetalDrawing.Render(picture, new Size32(100, 100))
    : picture.ToBitmap(new Size32(100, 100));

[SupportedOSPlatform("macos26.0")]
static class MetalDrawing
{
    private static readonly MetalRenderer s_renderer = new();

    [SupportedOSPlatformGuard("macos26.0")]
    public static bool IsSupported => OperatingSystem.IsMacOSVersionAtLeast(26)
        && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    public static Bitmap Render(Picture picture, Size32 size) => s_renderer.RenderToBitmap(picture, size);
}
```

## Metal and Vulkan in one program

A program can reference both packages and choose when it starts. Pictures, bitmaps and fonts work with both. To keep the rest of the program free of both:

- Hide each behind your own small interface: `Show(Picture picture, Size32 size)`, `Resize`, `Dispose`.
- Both namespaces have a `TextureImage` and a `VideoImage`. Keep them in separate files.
- Only the code of the window differs. Everything that records pictures is shared.

On an Intel Mac or an older macOS, take `XenoAtom.Drawing.Vulkan`, which brings MoltenVK.

NativeAOT and trimming work without a warning and without settings.
