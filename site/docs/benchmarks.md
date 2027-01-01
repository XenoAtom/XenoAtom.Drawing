---
title: Benchmarks
---
# Benchmarks

**XenoAtom.Drawing is faster than Skia in most scenes, and its edges are more exact.**

We compare 23 scenes on three GPUs. Two Skia renderers take 4 samples per pixel. The third estimates how much of each pixel a shape covers, as XenoAtom.Drawing does.

| Compared with | Fastest Skia | Most exact Skia |
| :--- | ---: | ---: |
| Speed, same picture again | **1.2 to 2.2×** | **2.1 to 5.4×** |
| Speed, changed or moving picture | **1.1 to 1.6×** | **2.5 to 4.4×** |
| Faster, share of scenes per GPU and frame type | 52 to 91 % | 83 to 96 % |
| Error at a curve (ours is **5.0**) | 17.8 or 20.5 | 10.8 |

- **Speed** is the median ratio across scenes on each GPU. At 2×, XenoAtom.Drawing needs half the time.
- **Error** is the mean in steps of 255. See [How exact the edges are](#how-exact-the-edges-are).
- **22 of the 23 scenes have a median time below 4.1 ms** with XenoAtom.Drawing on every GPU at 3072 × 2048 pixels. At 120 frames per second, you have 8.3 ms per frame. The slanted blur takes up to 9.0 ms on the M4. [Fast blurs](#fast-blurs) shorten it.

> [!NOTE]
> Earlier results overstated Skia’s time in five scenes. We now give Skia the layer bounds on all three GPUs.

## Every scene against the fastest Skia

![XenoAtom.Drawing beats the fastest Skia in most of the 23 scenes on each GPU.](../img/benchmarks.svg)

**To the right of 1×, XenoAtom.Drawing is faster.** We add processor and GPU times before choosing the fastest Skia renderer for each frame type and scene.

| | Apple M4 | GeForce RTX 4070 | Radeon RX 7600 XT |
| :--- | ---: | ---: | ---: |
| Faster, same picture again | 13 of 23 scenes | 21 of 23 | 19 of 23 |
| Median, same picture again | 1.15× | 2.15× | 1.78× |
| Faster, changed or moving picture | 12 of 23 scenes | 20 of 23 | 19 of 23 |
| Median, changed or moving picture | 1.09× | 1.58× | 1.41× |
| Our slowest scene after the first frame | 9.0 ms | 2.0 ms | 3.3 ms |

**The gain comes from preparing the frame.** Against Skia’s best processor time per scene, the median speedup is 4.2× to 4.4× for repeats and 2.8× to 3.0× for changes or motion. Against Skia’s best GPU time alone, XenoAtom.Drawing is slower (0.70× to 0.88×).

**On a Mac, use [Metal](metal.md).** On the same M4, its median speedup over our Vulkan renderer is 1.27×, for both frame types.

## Where it is fast

- **Many small layers.** XenoAtom.Drawing draws 200 translucent groups 4 to 10 times as fast as Skia, and 200 icons with soft shadows 9 to 23 times as fast.
- **Static pictures.** Drawing the same icons again is 2 to 9 times as fast.
- **Moving shapes.** Drawing 10,000 shapes that turn takes less than half of Skia’s time.

## Where Skia is faster

Skia wins 34 of 138 comparisons: 23 scenes on three GPUs, each repeated and changed. **In 21 of those 34, only Skia’s renderers with 4 samples win.**

| Scene | When Skia wins |
| :--- | :--- |
| Shadows | On all three GPUs, even with exact edges. Skia takes 69 to 88 % of our time |
| Nested layers | On all three GPUs. Exact edges also win except on the Radeon when the picture changes |
| Slanted blur | Only with 4 samples: both frame types on the M4, changed pictures on the Windows GPUs |
| Blurred window, cut pictures and glass cards | Only on the M4 with 4 samples |
| Dashboard, icons, map and web article | Only on the M4 with 4 samples, when the picture changes |
| Web shop and web game | Only on the M4, when they stand still. Exact edges also win for the shop |
| Web feed | On the M4 and the Radeon, only with 4 samples |
| Web animations | Only when they stand still: on the M4 even with exact edges, on the Radeon only with 4 samples |

## Fast blurs

Use [`BlurQuality.Fast`](effects.md#blur) for speed or keep the default, `BlurQuality.Exact`, for a closer match to a Gaussian blur. The table shows **exact / fast** in milliseconds for a repeated frame, on the GPU alone or one CPU thread.

| Scene | M4 GPU | RTX 4070 | RX 7600 XT | M4 CPU | Ryzen 9 9950X |
| :--- | ---: | ---: | ---: | ---: | ---: |
| Soft icons | 1.06 / 0.90 | 0.17 / 0.14 | 0.37 / 0.25 | 24.3 / 17.6 | 25.4 / 17.4 |
| Blurred window | 1.96 / 1.67 | 0.42 / 0.38 | 0.66 / 0.53 | 51.6 / 43.4 | 51.9 / 46.2 |
| Slanted blur | 6.51 / 2.44 | 1.21 / 0.51 | 2.20 / 0.79 | 250.5 / 72.0 | 241.9 / 76.8 |
| Glass cards | 2.27 / 2.02 | 0.51 / 0.47 | 0.73 / 0.61 | 41.4 / 38.5 | 43.0 / 39.0 |
| Web animations | 2.53 / 2.36 | 0.37 / 0.34 | 0.65 / 0.51 | 47.1 / 46.9 | 51.8 / 48.7 |

For the repeated slanted blur, fast mode cuts GPU time by 63 % on the M4, 58 % on the GeForce and 64 % on the Radeon. Without a GPU, it runs 1.78× as fast as Skia on the Ryzen (Skia: 136.3 ms) and 3.72× on the M4 (Skia: 268.2 ms).

## Without a GPU

![With 10 threads on the M4 or 16 on the Ryzen, XenoAtom.Drawing beats single-threaded Skia in all 23 scenes.](../img/benchmarks-cpu.svg)

Both libraries redraw the same 23 scenes. Skia uses one thread. XenoAtom.Drawing uses `BlurQuality.Exact` with one thread or several: 10 on the M4 and 16 on the Ryzen.

| | Apple M4 | Ryzen 9 9950X |
| :--- | ---: | ---: |
| Faster, one thread | 12 of 23 scenes | 19 of 23 |
| Median, one thread | 1.07× | 1.32× |
| Faster, multiple threads | 23 of 23 scenes | 23 of 23 |
| Median, multiple threads | 4.92× | 8.71× |

## How exact the edges are

On the M4, we compare each edge pixel with its exact coverage. Each cell shows **mean / maximum** error in steps of 255. Smaller is better.

| On the GPU | XenoAtom.Drawing | Skia Graphite, exact edges | Skia Graphite, 4 samples | Skia Ganesh, 4 samples |
| :--- | ---: | ---: | ---: | ---: |
| Straight edges | **0.3 / 0.6** | 6.7 / 75 | 17.8 / 96 | 10.8 / 96 |
| Curves | **5.0 / 32** | 10.8 / 108 | 20.5 / 115 | 17.8 / 115 |
| Letters from 8 to 16 pixels | **3.6 / 26** | 7.5 / 63 | 20.3 / 121 | 20.3 / 121 |
| Strokes of 0.5 to 1 pixel | **4.6 / 43** | 13.3 / 206 | 20.5 / 151 | 14.1 / 251 |

- The shapes are white paths on black. Colors mix as sRGB numbers in both libraries.
- The letters are paths too, so this is not the usual way to draw text.
- Without a GPU, XenoAtom.Drawing has the same errors. Those of Skia are close to its exact edges on the GPU.

## All scenes

These are the GPU chart ratios. We count wins before rounding.

| Scene | Apple M4, same | GeForce RTX 4070, same | Radeon RX 7600 XT, same | Apple M4, changed | GeForce RTX 4070, changed | Radeon RX 7600 XT, changed |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 1.15× | 4.28× | 4.94× | 0.89× | 1.49× | 1.54× |
| List | 1.35× | 2.15× | 1.75× | 1.13× | 1.81× | 1.25× |
| Editor | 1.52× | 3.78× | 3.45× | 3.59× | 2.73× | 2.63× |
| Page | 1.23× | 2.53× | 2.54× | 1.14× | 1.07× | 1.09× |
| Icons | 2.27× | 9.09× | 8.96× | 0.72× | 1.72× | 1.44× |
| Map | 1.28× | 5.76× | 4.54× | 0.62× | 1.58× | 1.41× |
| Moving shapes | 3.71× | 9.67× | 9.40× | 2.21× | 6.09× | 6.21× |
| Cut pictures | 0.75× | 2.17× | 1.83× | 0.69× | 1.51× | 1.61× |
| Fading rows | 2.81× | 2.36× | 2.23× | 2.09× | 1.52× | 1.28× |
| Small groups | 10.49× | 7.17× | 6.49× | 8.62× | 4.59× | 4.12× |
| Nested layers | 0.75× | 0.55× | 0.64× | 0.78× | 0.57× | 0.67× |
| Blended cards | 3.18× | 1.87× | 1.78× | 3.27× | 1.60× | 1.56× |
| Shadows | 0.78× | 0.69× | 0.86× | 0.88× | 0.71× | 0.86× |
| Soft icons | 23.27× | 14.87× | 12.71× | 18.71× | 10.13× | 9.25× |
| Blurred window | 0.75× | 2.13× | 1.78× | 0.59× | 1.21× | 1.49× |
| Slanted blur | 0.41× | 1.32× | 1.10× | 0.31× | 0.88× | 0.80× |
| Glass cards | 0.999× | 2.03× | 1.72× | 0.79× | 1.31× | 1.33× |
| Web article | 1.06× | 1.69× | 1.44× | 0.94× | 1.60× | 1.25× |
| Web shop | 0.67× | 1.69× | 1.26× | 1.09× | 1.69× | 1.27× |
| Web tables | 1.97× | 6.21× | 4.61× | 2.40× | 5.04× | 4.14× |
| Web feed | 0.75× | 1.10× | 0.89× | 0.89× | 1.09× | 0.88× |
| Web animations | 0.52× | 1.004× | 0.84× | 1.28× | 2.08× | 1.88× |
| Web game | 0.99× | 1.36× | 1.13× | 1.43× | 1.44× | 1.17× |

## How we measure

- **Time** combines the median time to prepare and submit a frame and the median time to draw it. These can overlap in an application.
- **SkiaSharp 4.159.0** uses Ganesh with 4 samples, or Graphite with 4 samples or exact edges.
- **On Windows**, both libraries use the same Vulkan device. On the Mac, both use Metal.
- **Colors** mix in linear light on the GPU in XenoAtom.Drawing and as sRGB numbers in Skia. Without a GPU we use sRGB numbers for both.

We measured the Windows GPUs and both CPUs on 30 December 2026 (`f91e3ebc`), and the M4 GPU on 1 January 2027 (`5dd828b4`). We used .NET 11, macOS 27.3 and Windows 11.

[Run the scenes](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md) or browse the [benchmark reports](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports).

[Speed and memory](performance.md) explains how to keep your frames fast.
