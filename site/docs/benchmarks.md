---
title: Benchmarks
---
# Benchmarks

**XenoAtom.Drawing is faster than Skia in most scenes, and its edges are more exact.**

We draw 23 scenes with both libraries on three GPUs: dashboards, lists, editors, maps, effects and web pages. Skia has several renderers. The fast ones take 4 samples in each pixel. A slower one works out how much of the pixel a shape covers, as XenoAtom.Drawing always does.

| Compared with | Fastest Skia | Most exact Skia |
| :--- | ---: | ---: |
| Speed, same picture again | **1.6 to 2.1×** | **2.4 to 5.3×** |
| Speed, everything changes | **1.1 to 1.5×** | **2.8 to 4.3×** |
| Faster, share of the scenes | 57 to 87 % | 83 to 96 % |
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
| Faster, same picture again | 15 of 23 scenes | 19 of 23 | 18 of 23 |
| Median, same picture again | 1.62× | 2.13× | 1.77× |
| Faster, everything changes | 13 of 23 scenes | 20 of 23 | 19 of 23 |
| Median, everything changes | 1.14× | 1.50× | 1.46× |
| Our longest time, except first frames | 5.7 ms | 2.4 ms | 4.1 ms |

**The gain is on the processor**, which prepares the frame. For the median scene, it is 4.0× to 5.1× as fast when the picture stays the same, and 2.3× to 2.9× when everything changes. The GPU alone takes longer than with Skia (0.70× to 0.93×), and draws more exact edges.

## Where it is fast

- **Many small layers.** Groups that fade and icons with a soft shadow share a few textures. 200 small groups are 4 to 7 times as fast, and 200 icons with a shadow 9 to 21 times.
- **Static pictures.** Paths and glyphs stay cached on the GPU, so reusing an icon or a page of text costs very little.
- **Many shapes that move.** 10,000 shapes that turn take less than a third of the time.

## Where Skia is faster

Skia wins 34 of the 138 comparisons: each scene on each GPU, with a picture that stays or changes. **In 20 of these 34, only its renderers with 4 samples are faster.** Its most exact renderer is slower than XenoAtom.Drawing there.

| Scenes | What is different |
| :--- | :--- |
| Many cards with wide shadows | XenoAtom.Drawing works out each pixel of a shadow. Skia stretches a small blurred picture, in 57 to 88 % of the time. Without a GPU and with a deviation of 8 pixels, a shadow of Skia is wrong by up to 14 steps of 255, and ours by up to 2 |
| Slanted blurs | Only the renderers with 4 samples are faster |
| Maps, dashboards and blurred glass, on the Apple M4 Pro | Only the renderers with 4 samples are faster, mostly when everything changes |
| Web pages with many images, on the Apple M4 Pro and the Radeon | Mostly, only the renderers with 4 samples are faster |
| A web page with animations that stand still | Only the renderers with 4 samples are faster, except on the Apple M4 Pro |
| Layers in layers, each as large as the window | Skia is faster, nearly always with exact edges too |

## Without a GPU

Skia draws on one thread. XenoAtom.Drawing can use one or several. Each scene is drawn again and again. A map without seams takes the place of `Slanted blur` here.

| | Apple M4 Pro | Ryzen 9 9950X |
| :--- | ---: | ---: |
| Faster, one thread | 10 of 23 scenes | 18 of 23 |
| Faster, 14 or 16 threads | 23 of 23 scenes | 23 of 23 |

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

The numbers of the chart, against the fastest Skia. Above 1×, XenoAtom.Drawing is faster.

| Scene | Apple M4 Pro, same | GeForce RTX 4070, same | Radeon RX 7600 XT, same | Apple M4 Pro, changed | GeForce RTX 4070, changed | Radeon RX 7600 XT, changed |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 1.99× | 4.17× | 4.91× | 0.99× | 1.42× | 1.52× |
| List | 1.71× | 2.13× | 1.77× | 1.39× | 1.67× | 1.21× |
| Editor | 2.09× | 4.04× | 3.30× | 4.13× | 2.60× | 2.32× |
| Page | 1.62× | 2.57× | 2.56× | 1.14× | 1.06× | 1.06× |
| Icons | 4.31× | 9.05× | 8.59× | 1.21× | 1.35× | 1.58× |
| Map | 2.14× | 5.92× | 4.59× | 0.81× | 1.55× | 1.50× |
| Moving shapes | 5.90× | 9.95× | 9.52× | 3.60× | 6.12× | 7.10× |
| Cut pictures | 1.37× | 2.13× | 1.81× | 1.18× | 1.50× | 1.64× |
| Fading rows | 2.19× | 2.39× | 2.23× | 1.58× | 1.47× | 1.27× |
| Small groups | 7.30× | 7.35× | 6.25× | 6.13× | 4.40× | 3.89× |
| Nested layers | 0.85× | 0.45× | 0.61× | 0.83× | 0.48× | 0.64× |
| Blended cards | 1.79× | 1.75× | 1.69× | 1.60× | 1.65× | 1.52× |
| Shadows | 0.57× | 0.88× | 0.83× | 0.59× | 0.88× | 0.81× |
| Soft icons | 21.33× | 14.89× | 13.02× | 15.11× | 9.94× | 8.94× |
| Blurred window | 0.88× | 2.12× | 1.73× | 0.66× | 1.20× | 1.46× |
| Slanted blur | 0.37× | 0.93× | 0.82× | 0.30× | 0.72× | 0.65× |
| Glass cards | 1.02× | 2.03× | 1.61× | 0.84× | 1.23× | 1.26× |
| Web article | 1.14× | 1.71× | 1.45× | 1.07× | 1.65× | 1.19× |
| Web shop | 0.78× | 1.60× | 1.19× | 0.79× | 1.62× | 1.31× |
| Web tables | 2.59× | 5.94× | 4.28× | 2.14× | 4.89× | 3.93× |
| Web feed | 0.70× | 1.08× | 0.84× | 0.74× | 1.07× | 0.80× |
| Web animations | 0.54× | 0.88× | 0.76× | 1.64× | 2.01× | 1.62× |
| Web game | 0.92× | 1.36× | 1.06× | 0.93× | 1.41× | 1.04× |

## How we measure

- **The size** is 3072 × 2048 pixels.
- **The time** is a sum: the processor prepares and submits the frame, and the GPU draws it. In a program that draws frame after frame, the two can overlap.
- **Skia** is SkiaSharp 4.159.0. We measure three renderers for the GPU: Ganesh with 4 samples, and Graphite with 4 samples or exact edges.
- **Layers** get their bounds in Skia, which makes them fast. XenoAtom.Drawing finds the bounds by itself.
- **The device** is the same for both on Windows. On the Mac, Skia uses Metal, and XenoAtom.Drawing uses Vulkan on top of Metal.
- **Colors** mix as light does in XenoAtom.Drawing, and as sRGB numbers in Skia. Each library uses its default. With all threads and no GPU, both mix sRGB numbers.

We measured on 29 December 2026 on the Mac, with commit `010a7ced`, and on 30 December on Windows, with commit `5f237478`. We used .NET 11, macOS 27.3.1 and Windows 11.

The scenes are part of the repository. [Run them on your computer](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md), or read the [full reports](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports) with the times of each frame.

[Speed and memory](performance.md) explains how to keep your frames fast.
