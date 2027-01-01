# Wide gamut and HDR windows

1. Ask for a format. 2. Look at what you got. 3. Tell the renderer.

```csharp
var source = SwapchainSource.CreateWin32(windowHandle, System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());
var wanted = new SwapchainFormat(PixelFormat.R16_G16_B16_A16_Float, SwapchainColorSpace.ScRgb);
bool isOffered = device.Adapter.GetSwapchainFormats(source).Contains(wanted);

using SurfaceSwapchain hdr = device.CreateSwapchain(new SwapchainDescription(
    source, 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true)
{
    ColorSrgb = true,                             // for the fallback
    PreferredFormat = isOffered ? wanted : null,
});

static OutputColor GetOutput(SwapchainFormat active, double headroom) => active.ColorSpace switch
{
    SwapchainColorSpace.DisplayP3 => new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
    SwapchainColorSpace.ScRgb => new OutputColor
    {
        Curve = OperatingSystem.IsWindows() ? OutputCurve.ScRgb : OutputCurve.Linear,
        Headroom = headroom,
    },
    SwapchainColorSpace.Rec2020Pq => new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq, Headroom = headroom },
    SwapchainColorSpace.Rec2020Hlg => new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = headroom },
    _ => default, // a normal sRGB window
};
```

- **Ask for `ActiveFormat` after each `Acquire`.** The system can change it, for example when the window moves to another screen. When the output changes, call `history.Invalidate()`.
- `Headroom` is how much brighter than white the screen can be now: 1 is none. It comes from the window system, and changes with the brightness of the screen.
- On Windows with scRGB, also set `OutputColor.WhiteLevel` to the SDR white of the display.
- PQ and HLG need an opaque background.
- `BlendSpace` stays `Linear` for all of these.
- Colors brighter than white: `Color.FromLinear` with values above 1. Photos with a gain map get brighter by themselves.
- To switch in a running window, set `swapchain.PreferredFormat` and call `Resize`.

With SDL3, `SDL.EventType.WindowHDRStateChanged` and `WindowDisplayChanged` say when to ask again.

Do this last. An sRGB window is right on every screen.
