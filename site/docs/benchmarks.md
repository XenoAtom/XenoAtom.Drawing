---
title: Benchmarks
---
# Benchmarks

**XenoAtom.Drawing is faster than Skia in most scenes, and its edges are more exact.**

We draw 23 scenes with both libraries on three GPUs: dashboards, lists, editors, maps, effects and web pages. Skia has several renderers. The fast ones take 4 samples in each pixel. A slower one works out how much of the pixel a shape covers, as XenoAtom.Drawing always does.

| Compared with | Fastest Skia | Most exact Skia |
| :--- | ---: | ---: |
| Speed, same picture again | **1.6 to 2.2×** | **2.4 to 5.4×** |
| Speed, everything changes | **1.1 to 1.6×** | **2.8 to 4.4×** |
| Faster, share of the scenes | 57 to 91 % | 83 to 96 % |
| Error at a curve (ours is **5.0**) | 17.8 or 20.5 | 10.8 |

- **The speed** is the one of the median scene, on each of the three GPUs. At 2×, XenoAtom.Drawing needs half the time.
- **The error** is the mean, in steps of 255. See [How exact the edges are](#how-exact-the-edges-are).
- **Each scene takes less than 6 ms** with XenoAtom.Drawing, at 3072 × 2048 pixels. A display with 120 frames per second leaves 8.3 ms.

> [!NOTE]
> Before, this page showed Skia much too slow in five scenes with layers. Our benchmark did not tell Skia how large the layers are. Now it does, on all three GPUs.

## Every scene against the fastest Skia

![A dot chart of 23 scenes on three GPUs. In most of them XenoAtom.Drawing takes less time than the fastest Skia.](../img/benchmarks.svg)

**A dot on the right means that XenoAtom.Drawing is faster.** The time is the one of the processor and of the GPU together.

| | Apple M4 Pro | GeForce RTX 4070 | Radeon RX 7600 XT |
| :--- | ---: | ---: | ---: |
| Faster, same picture again | 15 of 23 scenes | 21 of 23 | 19 of 23 |
| Median, same picture again | 1.62× | 2.15× | 1.78× |
| Faster, everything changes | 13 of 23 scenes | 20 of 23 | 19 of 23 |
| Median, everything changes | 1.14× | 1.58× | 1.41× |
| Our longest time, except first frames | 5.7 ms | 2.0 ms | 3.3 ms |

**The gain is on the processor**, which prepares the frame. For the median scene, it is 4.0× to 4.4× as fast when the picture stays the same, and 2.3× to 3.0× when everything changes. The GPU alone takes longer than with Skia (0.70× to 0.91×), and draws more exact edges.

## Where it is fast

- **Many small layers.** Groups that fade and icons with a soft shadow share a few textures. 200 small groups are 4 to 7 times as fast, and 200 icons with a shadow 9 to 21 times.
- **Static pictures.** Paths and glyphs stay cached on the GPU, so reusing an icon or a page of text costs very little.
- **Many shapes that move.** 10,000 shapes that turn take less than a third of the time.

## Where Skia is faster

Skia wins 31 of the 138 comparisons: each scene on each GPU, with a picture that stays or changes. **In 17 of these 31, only its renderers with 4 samples are faster.** Its most exact renderer is slower than XenoAtom.Drawing there.

| Scenes | What is different |
| :--- | :--- |
| Many cards with wide shadows | XenoAtom.Drawing works out each pixel of a shadow. Skia stretches a small blurred picture, in 57 to 86 % of the time. Without a GPU and with a deviation of 8 pixels, a shadow of Skia is wrong by up to 14 steps of 255, and ours by up to 2 |
| Slanted blurs when everything changes | Only the renderers with 4 samples are faster on Windows. With `BlurQuality.Fast`, the GPU time drops by 58 to 64 % |
| Maps, dashboards and blurred glass, on the Apple M4 Pro | Only the renderers with 4 samples are faster, mostly when everything changes |
| Web pages with many images, on the Apple M4 Pro and the Radeon | Mostly, only the renderers with 4 samples are faster |
| A web page with animations that stand still, on the Apple M4 Pro and the Radeon | Only the renderers with 4 samples are faster on the Radeon |
| Layers in layers, each as large as the window | Skia is faster, nearly always with exact edges too |

## Fast blurs

By default, every blur uses `BlurQuality.Exact`, which stays within one step of 255 of a Gaussian blur. Setting [`BlurQuality.Fast`](effects.md#blur) halves and enlarges with cheaper filters, as Skia does. The table shows the GPU time of XenoAtom.Drawing and the one-thread CPU time (in milliseconds, same picture again).

| Scene | RTX 4070 GPU, exact | RTX 4070 GPU, fast | RX 7600 XT GPU, exact | RX 7600 XT GPU, fast | Ryzen 9 9950X 1T, exact | Ryzen 9 9950X 1T, fast | Apple M4 1T, exact | Apple M4 1T, fast |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Soft icons | 0.17 | 0.14 | 0.37 | 0.25 | 25.4 | 17.4 | 24.3 | 17.6 |
| Blurred window | 0.42 | 0.38 | 0.66 | 0.53 | 51.9 | 46.2 | 51.6 | 43.4 |
| Slanted blur | 1.21 | 0.51 | 2.20 | 0.79 | 241.9 | 76.8 | 250.5 | 72.0 |
| Glass cards | 0.51 | 0.47 | 0.73 | 0.61 | 43.0 | 39.0 | 41.4 | 38.5 |
| Web animations | 0.37 | 0.34 | 0.65 | 0.51 | 51.8 | 48.7 | 47.1 | 46.9 |

On `Slanted blur`, `BlurQuality.Fast` is 1.78× as fast as Skia on one Ryzen thread (76.8 ms against 136.3 ms) and 3.72× as fast on one Apple M4 thread (72.0 ms against 268.2 ms).

## Without a GPU

![A dot chart of 23 scenes on two CPUs, with one thread and with all threads. With all threads XenoAtom.Drawing is faster than Skia in every scene.](../img/benchmarks-cpu.svg)

Skia draws on one thread. XenoAtom.Drawing can use one or several. Each scene is drawn again and again, mixing sRGB numbers in both libraries with `BlurQuality.Exact`. A map without seams takes the place of `Slanted blur` here.

| | Apple M4 (10 threads) | Ryzen 9 9950X (16 threads) |
| :--- | ---: | ---: |
| Faster, one thread | 11 of 23 scenes | 19 of 23 |
| Median, one thread | 0.98× | 1.32× |
| Faster, all threads | 23 of 23 scenes | 23 of 23 |
| Median, all threads | 4.85× | 8.71× |

## How exact the edges are

We compare each pixel at an edge with its exact coverage, in steps of 255. **Smaller is better.** Each cell has the mean error and the largest one.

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

The numbers of the GPU chart, against the fastest Skia. Above 1×, XenoAtom.Drawing is faster.

| Scene | Apple M4 Pro, same | GeForce RTX 4070, same | Radeon RX 7600 XT, same | Apple M4 Pro, changed | GeForce RTX 4070, changed | Radeon RX 7600 XT, changed |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 1.99× | 4.28× | 4.94× | 0.99× | 1.49× | 1.54× |
| List | 1.71× | 2.15× | 1.75× | 1.39× | 1.81× | 1.25× |
| Editor | 2.09× | 3.78× | 3.45× | 4.13× | 2.73× | 2.63× |
| Page | 1.62× | 2.53× | 2.54× | 1.14× | 1.07× | 1.09× |
| Icons | 4.31× | 9.09× | 8.96× | 1.21× | 1.72× | 1.44× |
| Map | 2.14× | 5.76× | 4.54× | 0.81× | 1.58× | 1.41× |
| Moving shapes | 5.90× | 9.67× | 9.40× | 3.60× | 6.09× | 6.21× |
| Cut pictures | 1.37× | 2.17× | 1.83× | 1.18× | 1.51× | 1.61× |
| Fading rows | 2.19× | 2.36× | 2.23× | 1.58× | 1.52× | 1.28× |
| Small groups | 7.30× | 7.17× | 6.49× | 6.13× | 4.59× | 4.12× |
| Nested layers | 0.85× | 0.55× | 0.64× | 0.83× | 0.57× | 0.67× |
| Blended cards | 1.79× | 1.87× | 1.78× | 1.60× | 1.60× | 1.56× |
| Shadows | 0.57× | 0.69× | 0.86× | 0.59× | 0.71× | 0.86× |
| Soft icons | 21.33× | 14.87× | 12.71× | 15.11× | 10.13× | 9.25× |
| Blurred window | 0.88× | 2.13× | 1.78× | 0.66× | 1.21× | 1.49× |
| Slanted blur | 0.37× | 1.32× | 1.10× | 0.30× | 0.88× | 0.80× |
| Glass cards | 1.02× | 2.03× | 1.72× | 0.84× | 1.31× | 1.33× |
| Web article | 1.14× | 1.69× | 1.44× | 1.07× | 1.60× | 1.25× |
| Web shop | 0.78× | 1.69× | 1.26× | 0.79× | 1.69× | 1.27× |
| Web tables | 2.59× | 6.21× | 4.61× | 2.14× | 5.04× | 4.14× |
| Web feed | 0.70× | 1.10× | 0.89× | 0.74× | 1.09× | 0.88× |
| Web animations | 0.54× | 1.00× | 0.84× | 1.64× | 2.08× | 1.88× |
| Web game | 0.92× | 1.36× | 1.13× | 0.93× | 1.44× | 1.17× |

## How we measure

- **The size** is 3072 × 2048 pixels.
- **The time** is a sum: the processor prepares and submits the frame, and the GPU draws it. In a program that draws frame after frame, the two can overlap.
- **Skia** is SkiaSharp 4.159.0. We measure three renderers for the GPU: Ganesh with 4 samples, and Graphite with 4 samples or exact edges.
- **Layers** get their bounds in Skia, which makes them fast. XenoAtom.Drawing finds the bounds by itself.
- **The device** is the same for both on Windows. On the Mac, Skia uses Metal, and XenoAtom.Drawing uses Vulkan on top of Metal.
- **Colors** mix as light does in XenoAtom.Drawing, and as sRGB numbers in Skia. Each library uses its default on the GPU. Without a GPU, both mix sRGB numbers.

We measured the Apple M4 Pro GPU on 29 December 2026, with commit `010a7ced`, and the Windows GPUs and both CPUs (Ryzen 9 9950X and Apple M4) on 30 December 2026, with commit `f91e3ebc`. We used .NET 11, macOS 27.3 and Windows 11.

The scenes are part of the repository. [Run them on your computer](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md), or read the [full reports](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports) with the times of each frame.

[Speed and memory](performance.md) explains how to keep your frames fast.
