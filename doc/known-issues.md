# Known issues

What does not work yet, what to do until then, and what we wait for. Points leave this list when they are done.

A limit that stays is on the page of its feature, and what the library leaves out on purpose is in [Skia](skia.md#what-is-left-out).

## Fonts and text

- **A font made on purpose can stop a program.** With HarfBuzz 15.0, a few wrong rules for the places of glyphs make a loop without an end, and another such font takes 8 seconds when its face is first used. HarfBuzz 15.1 has the fixes, but the packages `HarfBuzzSharp.NativeAssets` do not have it yet.
  - Until then, shape text with fonts of strangers in a process that you can end.
  - With 15.1, our workarounds for 15.0 go too. They are listed beside the version, in [`src/Directory.Packages.props`](../src/Directory.Packages.props).
- **PingFang of macOS cannot be drawn.** Its outlines are in a table `hvgl`, which our HarfBuzz does not read. Chinese text takes another font of the system, such as Hiragino Sans GB.
- **Emoji that a font has only as SVG** are drawn as plain outlines. Use a font with [`COLR` or bitmaps](fonts.md#color-fonts).

## Images and video

- **AVIF and JPEG XL cannot be read.** AVIF needs a native decoder such as dav1d, and no package on nuget.org has one for all systems. When there is one, AVIF gets a package of its own. Until then, register [a codec of your own](image-files.md#other-formats).
- **Frames of a hardware decoder on Windows and macOS** cannot be used as textures. For Direct3D 11 and IOSurface, the code is written in XenoAtom.Graphics, and waits for its tests on Windows. Until then, give a [`VideoImage`](images.md#video) the planes from memory.

## Windows and screens

- **A program does not learn when a frame was shown.** This is written in XenoAtom.Graphics and waits for tests on Windows.

## What can be added

Nobody has needed these yet. Each one can come later without breaking a program.

- **Pictures as PDF**, with text that can be searched, to print a page. Until then, draw the page into a bitmap with the density of the printer. [`Picture.Read()`](reading.md) already gives each draw and the file of each font. The binding of HarfBuzz still needs the functions that make a font with only the used glyphs.
- **HDR highlight roll-off for a `WritableBitmap` drawn directly.** A `WritableBitmap` keeps its `PeakLuminance` across `Snapshot`, `ToBitmap` and another process, but drawing it directly cuts light brighter than the headroom of the target. Draw the `Bitmap` from `ToBitmap()` when roll-off is needed.
- **An explicit grid for SVG filters.** `kernelUnitLength` specifies the spacing between samples of a convolution or a light. Today they use adjacent pixels. Draw the filter in a [`PictureImage`](images.md#a-picture-as-an-image) with one pixel per grid step, then scale it back. For `feConvolveMatrix`, [Gecko's software filter](https://github.com/mozilla-firefox/firefox/blob/main/gfx/2d/FilterNodeSoftware.cpp) uses the spacing. [Blink](https://github.com/chromium/chromium/blob/main/third_party/blink/renderer/core/svg/svg_fe_convolve_matrix_element.cc#L202-L215) does not pass it to the filter and [WebKit's software filter](https://github.com/WebKit/WebKit/blob/main/Source/WebCore/platform/graphics/filters/software/FEConvolveMatrixSoftwareApplier.cpp#L146-L179) reads adjacent pixels.
- **Heavier text as on macOS.** On macOS, Edge makes the strokes of small text wider by default. For the weight of the same letters here, use `-webkit-font-smoothing: antialiased` in the browser. [Text weight correction](rendering.md#the-weight-of-text) compensates for linear blending.
- **Many small planes that all change.** Each [plane](planes.md) is drawn in a pass of its own on the GPU. A hundred cards of 200 × 150 pixels that turn at once take 1.0 ms on a GeForce RTX 4070 and 2.6 ms on a Radeon RX 7600 XT, and more than half of it is for the passes. Several planes in one pass would be faster.
- `miter-clip` as a `LineJoin`. No browser draws it either.
- A method that places text along a path. Today it is [a loop](text.md#a-text-along-a-path) of a few lines.
- A path beside a path at a constant distance, such as for the name of a street next to its line.
- Boolean operations on paths, for design tools. They would also join the parts of a letter of a variable font, which overlap when its outline is drawn as a stroke.
