# Notes on the runs on Windows

Measured on 2026-12-25 with commit `8060aa26a094f073a2ae45e0b36dcfa4336ae0be`, one run after the other. [The page about the command](../readme.md) says how to read the files.

| Run | GPU | Time | Skipped |
|---|---|--:|---|
| [`first.md`](first.md) | NVIDIA GeForce RTX 4070 | 245 s | nothing |
| [`second.md`](second.md), the same again | NVIDIA GeForce RTX 4070 | 245 s | nothing |
| [`other.md`](other.md), with `--adapter 2` | AMD Radeon RX 7600 XT | 288 s | nothing |
| Tests of the renderer, with the newest `main`, `eba58c4b6ff9d819c2842c3bfa6abace098b2cdc` | NVIDIA GeForce RTX 4070 | 142 s with the build | nothing |

The computer has a third GPU, the AMD Radeon Graphics in the processor. It was not measured.

## What limits the numbers

- **One color probably does not show all that our shader costs.** On the RTX 4070, both Skia need half of "the least that is possible" for each further layer. Ours and "the least" draw to a target with sRGB (`R8_G8_B8_A8_UNorm_SRgb`), and Skia to `Rgba8888` without it. On the RX 7600 XT, all renderers need the same for each further layer. This fits a limit of the GPU for writing and mixing pixels, which hides the time of a shader that is faster than it. This limit was not measured by itself.
- **Gradients and images show the shader.** For each further layer with alpha 0.5, ours needs this many times the time of Skia. On the RTX 4070, a part of it can be the target with sRGB:

| GPU | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|
| RTX 4070 | 1.3 to 5.0 | 1.4 to 3.5 |
| RX 7600 XT | 2.8 to 10.6 | 2.7 to 11.6 |

- **The clock of the RTX 4070 changes during scenes that mostly need the processor.** A run of `Moving shapes` alone, with the clock read every 100 ms, had 795 to 2790 MHz for the GPU and 810 to 10501 MHz for its memory. `Nested layers` stayed at 2775 to 2790 MHz and 10501 MHz after its first second, and its times hardly differ. So the times of `Moving shapes` on this GPU only compare roughly, also between the renderers of one file. The wide ranges of `Icons`, `Map`, `Editor` and `Page` look the same, but their clock was not read. On the RX 7600 XT, most of these ranges are narrow.

## The pictures

The quick run wrote the pictures of all 11 scenes. Ours was compared by eye with each of the three Skia, as a whole and enlarged where they differ most. **No picture is black or empty, and no shapes are missing**, so the times of all renderers count.

- **Mixed colors:** transparent areas look different in Skia. It shows most in `Fading rows`, `Nested layers`, `Small groups`, the areas of `Dashboard` and `Moving shapes`.
- **Small text:** `Page` has 7.3 % of its pixels more than 64 steps away, the same in all three Skia. Skia draws the small text thinner and slightly lower. The words and lines are the same.
- **Edges:** `Editor`, `Icons`, `List`, `Map` and `Joined map` only differ at the edges of letters and shapes.
- **Without depth:** our two pictures of a scene are 0.00 steps apart in the table.

The table of the pictures is the same in the quick run, `first.md` and `second.md`. A quick run on the RX 7600 XT wrote its pictures too. Compared with those of the RTX 4070 by a program, no pixel is more than 56 steps away.

## Where `second.md` differs from `first.md` by more than 10 %

34 of 460 numbers, and none under "What our large shader costs". Each cell has the median and the range.

### The scenes: the GPU

| Scene | Renderer | `first.md` | `second.md` | Difference |
|---|---|--:|--:|--:|
| Map, nothing changed | XenoAtom | 0.344 (0.246 to 0.426) | 0.285 (0.232 to 0.442) | -17 % |
| Map, all changed | XenoAtom | 0.807 (0.675 to 0.929) | 0.682 (0.612 to 0.860) | -15 % |
| Moving shapes, nothing changed | XenoAtom | 0.373 (0.204 to 0.615) | 0.551 (0.432 to 0.639) | +48 % |
| Moving shapes, nothing changed | XenoAtom, no depth | 0.330 (0.189 to 0.387) | 0.397 (0.355 to 0.607) | +20 % |
| Moving shapes, nothing changed | Skia Ganesh | 0.379 (0.299 to 0.648) | 0.656 (0.389 to 0.698) | +73 % |
| Moving shapes, nothing changed | Skia Graphite, 4 samples | 1.504 (0.933 to 5.537) | 5.598 (1.436 to 5.687) | +272 % |
| Moving shapes, nothing changed | Skia Graphite, exact edges | 0.504 (0.446 to 0.953) | 1.041 (0.566 to 1.120) | +107 % |
| Moving shapes, all changed | XenoAtom | 0.568 (0.318 to 0.919) | 0.866 (0.652 to 0.995) | +52 % |
| Moving shapes, all changed | XenoAtom, no depth | 0.515 (0.301 to 0.604) | 0.622 (0.555 to 0.755) | +21 % |
| Moving shapes, all changed | Skia Ganesh | 0.495 (0.347 to 1.637) | 1.619 (0.477 to 1.676) | +227 % |
| Moving shapes, all changed | Skia Graphite, 4 samples | 1.568 (0.962 to 5.853) | 5.905 (1.498 to 6.001) | +277 % |
| Moving shapes, all changed | Skia Graphite, exact edges | 0.634 (0.561 to 1.360) | 1.506 (0.699 to 1.551) | +138 % |
| Editor, nothing changed | XenoAtom | 0.087 (0.081 to 0.404) | 0.106 (0.082 to 0.404) | +22 % |
| Editor, all changed | XenoAtom | 0.149 (0.137 to 0.514) | 0.198 (0.135 to 0.481) | +33 % |
| Page, nothing changed | Skia Ganesh | 0.072 (0.062 to 0.107) | 0.080 (0.065 to 0.115) | +11 % |
| Page, all changed | XenoAtom, no depth | 0.221 (0.196 to 0.392) | 0.249 (0.200 to 0.385) | +13 % |
| Page, all changed | Skia Ganesh | 0.145 (0.124 to 0.221) | 0.161 (0.126 to 0.234) | +11 % |

### The scenes: the processor

| Scene | Renderer | `first.md` | `second.md` | Difference |
|---|---|--:|--:|--:|
| Nothing, nothing changed | Skia Graphite, 4 samples | 0.009 (0.009 to 0.010) | 0.010 (0.009 to 0.013) | +11 % |
| Dashboard, all changed | XenoAtom | 0.286 (0.255 to 0.321) | 0.257 (0.256 to 0.340) | -10 % |
| List, nothing changed | Skia Graphite, exact edges | 0.480 (0.479 to 0.514) | 0.562 (0.480 to 0.801) | +17 % |
| Icons, nothing changed | Skia Ganesh | 2.718 (2.283 to 2.974) | 2.349 (2.261 to 3.520) | -14 % |
| Icons, all changed | Skia Ganesh | 2.731 (2.284 to 3.604) | 2.297 (2.291 to 2.816) | -16 % |
| Moving shapes, nothing changed | XenoAtom | 0.545 (0.532 to 0.880) | 0.890 (0.522 to 0.978) | +63 % |
| Moving shapes, nothing changed | XenoAtom, no depth | 0.552 (0.543 to 0.897) | 0.876 (0.528 to 0.903) | +59 % |
| Moving shapes, all changed | XenoAtom | 1.097 (1.080 to 1.609) | 1.457 (1.068 to 1.886) | +33 % |
| Moving shapes, all changed | XenoAtom, no depth | 1.129 (1.070 to 1.464) | 1.435 (1.101 to 1.494) | +27 % |
| Editor, nothing changed | XenoAtom | 0.047 (0.041 to 0.067) | 0.060 (0.041 to 0.087) | +28 % |
| Editor, nothing changed | Skia Ganesh | 0.355 (0.350 to 0.601) | 0.409 (0.357 to 0.587) | +15 % |
| Editor, all changed | XenoAtom, no depth | 0.352 (0.349 to 0.504) | 0.391 (0.351 to 0.543) | +11 % |
| Editor, all changed | Skia Ganesh | 1.748 (1.611 to 2.056) | 2.010 (1.811 to 2.432) | +15 % |
| Editor, all changed | Skia Graphite, 4 samples | 2.544 (2.455 to 3.476) | 2.269 (2.135 to 3.088) | -11 % |
| Nested layers, nothing changed | XenoAtom, no depth | 0.026 (0.025 to 0.035) | 0.030 (0.025 to 0.047) | +15 % |

### The time of a pixel

| Layer | Renderer | `first.md` | `second.md` | Difference |
|---|---|--:|--:|--:|
| Opaque: one color, first layer | Skia Ganesh | 0.0008 (0.0007 to 0.0008) | 0.0007 (0.0007 to 0.0010) | -13 % |
| Opaque: one color, first layer | Skia Graphite, 4 samples | 0.0007 (0.0006 to 0.0007) | 0.0006 (0.0005 to 0.0007) | -14 % |

## The tests

`dotnet test -c Release` for `XenoAtom.Drawing.Vulkan.Tests`, with `XENOATOM_DRAWING_REQUIRE_GPU=1`: **378 of 389 passed, 11 failed, none were skipped.** The five methods with failed tests ran once more, each alone in its process. All 11 failed again with the same messages. The call stacks below only have the lines of this repository.

### `BlendingTests.Pictures_AreTheSameAsInAFloatTarget`

With `R8_G8_B8_A8_UNorm_SRgb,False`:

```text
Assertion failed. Expected value to be less than the upper bound.
Picture 5, Linear, pixel 4, 63: <16, 201, 249> and not <11.812413, 200.37065, 249.25641>

upper bound: 0.01568627450980392
actual:      0.016421914100646973

Assert.IsLessThan(error, Math.Max(difference.X, Math.Max(difference.Y, difference.Z)))

at XenoAtom.Drawing.Vulkan.Tests.BlendingTests.Pictures_AreTheSameAsInAFloatTarget(PixelFormat format, Boolean isPrecise) in src\XenoAtom.Drawing.Vulkan.Tests\BlendingTests.cs:line 130
```

With `R8_G8_B8_A8_UNorm_SRgb,True` and `R8_G8_B8_A8_UNorm,False` and `R8_G8_B8_A8_UNorm,True`:

```text
Assertion failed. Expected value to be less than the upper bound.
Picture 5, Linear, pixel 8, 47: <10, 200, 249> and not <8.338823, 200.31467, 249.26767>

upper bound: 0.004313725490196079
actual:      0.006514418870210648

Assert.IsLessThan(error, Math.Max(difference.X, Math.Max(difference.Y, difference.Z)))

at XenoAtom.Drawing.Vulkan.Tests.BlendingTests.Pictures_AreTheSameAsInAFloatTarget(PixelFormat format, Boolean isPrecise) in src\XenoAtom.Drawing.Vulkan.Tests\BlendingTests.cs:line 130
```

### `ImageRenderingTests.Images_HaveTheirColors`

With `False` and `True`:

```text
Assertion failed.
Image 152, Bitmap 92 × 14, Rgba8Srgb, Premultiplied, LinearMipmap, 27.75795889308581, 5.476522568835188, 73.6222839134849, 16.512720731791443, pixel 83, 32: <0.13635254, 0.6010742, 0.54248047, 0.378851> and not Vector4D { X = 0.146406140658546, Y = 0.5997768999794684, Z = 0.5430602039187854, W = 0.38007564480396866 }, coverage 1

at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(GpuTarget target, VulkanRenderer renderer, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 673
at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Images_HaveTheirColors(Boolean hasDepth) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 180
```

### `ImageRenderingTests.NineParts_HaveTheirColors`

With `False` and `True`:

```text
Assertion failed.
Image 32, Bitmap 21 × 15, Rgba8Srgb, Premultiplied, LinearMipmap, 5.271589799444932, 10.615472328670077, 18.66667502913444, 15 into 18, 3, 145.82124861507737, 75.44823915066581, pixel 38, 87: <0.7402344, 0.020202637, 0.11364746, 0.45423058> and not Vector4D { X = 0.7393357266106014, Y = 0.020426488216761966, Z = 0.1228591147446816, W = 0.4527857296603121 }, coverage 1

at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(GpuTarget target, VulkanRenderer renderer, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 673
at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.NineParts_HaveTheirColors(Boolean hasDepth) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 216
```

### `PathClipRenderingTests.SharedEdge_StaysTheSame`

With `False` and `True`:

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
The same path 0, pixel 42, 20: <0.39215687, 0.39215687, 0.39215687, 0.39215687> instead of <0.39425746, 0.39425746, 0.39425746, 0.39425746>

upper bound: 0.00197078431372549
actual:      0.0021005868911743164

Assert.IsLessThanOrEqualTo(error, largest)

at XenoAtom.Drawing.Vulkan.Tests.PathClipRenderingTests.CheckSame(Vector4[] expected, Vector4[] actual, Double error, String message) in src\XenoAtom.Drawing.Vulkan.Tests\PathClipRenderingTests.cs:line 408
at XenoAtom.Drawing.Vulkan.Tests.PathClipRenderingTests.SharedEdge_StaysTheSame(Boolean hasDepth) in src\XenoAtom.Drawing.Vulkan.Tests\PathClipRenderingTests.cs:line 38
```

### `ReuseTests.TilesOfTheAtlas_HaveTheCoverageOfTheirEdges`

```text
Assertion failed. Expected values to be equal within tolerance.
Path 0, frame 0, pixel 88, 45

expected: 0.40202388167381287
actual:   0.4000000059604645
delta:    0.002

Assert.AreEqual(expected[j].X, pixels[j].X, <delta>)

at XenoAtom.Drawing.Vulkan.Tests.ReuseTests.TilesOfTheAtlas_HaveTheCoverageOfTheirEdges() in src\XenoAtom.Drawing.Vulkan.Tests\ReuseTests.cs:line 166
```

## The computer

- **Screens:** two, both with 3840 x 2160 at 60 Hz, both connected to the RTX 4070
- **RTX 4070:** driver 610.88, Vulkan 1.4.341, connected with 8 lanes of PCIe
- **RX 7600 XT and AMD Radeon Graphics:** driver 2026.04.17, Vulkan 1.4.315
- **Power:** the plan "High performance" of Windows

## What could have disturbed the runs

- **The clock of the RTX 4070**, as described above.
- **Open programs:** CodeAlta, which started the runs, Edge, Fork, a terminal, Docker Desktop and NVIDIA Broadcast. Before the runs, the processor was busy with 1 to 4 % and the GPUs with less than 0.2 %. The load was not recorded during the runs.
- **Layers of Vulkan from other programs:** OBS, Steam, RenderDoc and NVIDIA Nsight have some installed. At least the one of OBS is loaded into programs that use Vulkan. If they cost time, ours and Skia have them both.
- **Resets of a driver:** none. The log of Windows has no such event.
