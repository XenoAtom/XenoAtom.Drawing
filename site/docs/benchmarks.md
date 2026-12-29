---
title: Benchmarks
---
# Benchmarks

**XenoAtom.Drawing is faster than Skia in most scenes, and its edges are more exact.**

We draw 23 scenes with both libraries on three GPUs: dashboards, lists, editors, maps, effects and web pages. Skia has several renderers. The fast ones take 4 samples in each pixel. A slower one works out how much of the pixel a shape covers, as XenoAtom.Drawing always does.

| Compared with | Fastest Skia | Most exact Skia |
| :--- | ---: | ---: |
| Speed, same picture again | **1.6 to 2.1×** | **2.4 to 6.8×** |
| Speed, everything changes | **1.1 to 1.3×** | **2.8 to 4.4×** |
| Faster, share of the scenes | 57 to 83 % | 83 to 94 % |
| Error at a curve (ours is **5.0**) | 17.8 or 20.5 | 10.8 |

- **The speed** is the one of the median scene, on each of the three GPUs. At 2×, XenoAtom.Drawing needs half the time.
- **The error** is the mean, in steps of 255. See [How exact the edges are](#how-exact-the-edges-are).
- **Each scene takes less than 6 ms** with XenoAtom.Drawing, at 3072 × 2048 pixels. A display with 120 frames per second leaves 8.3 ms.

> [!NOTE]
> Before, this page showed Skia much too slow in five scenes with layers. Our benchmark did not tell Skia how large the layers are. Now it does. The GeForce and the Radeon miss these scenes until we have measured them again.

## Every scene against the fastest Skia

![A dot chart of 23 scenes on the Apple M4 Pro and 18 on the two other GPUs. In most of them XenoAtom.Drawing takes less time than the fastest Skia.](../img/benchmarks.svg)

**A dot on the right means that XenoAtom.Drawing is faster.** The time is the one of the processor and of the GPU together.

| | Apple M4 Pro | GeForce RTX 4070 | Radeon RX 7600 XT |
| :--- | ---: | ---: | ---: |
| Faster, same picture again | 15 of 23 scenes | 15 of 18 | 13 of 18 |
| Median, same picture again | 1.62× | 2.10× | 1.67× |
| Faster, everything changes | 13 of 23 scenes | 15 of 18 | 13 of 18 |
| Median, everything changes | 1.14× | 1.31× | 1.26× |
| Our longest time in a scene | 5.7 ms | 2.5 ms | 4.1 ms |

**The gain is on the processor**, which prepares the frame. For the median scene, it is 3.9× to 4.6× as fast when the picture stays the same, and 1.7× to 2.3× when everything changes. The GPU alone takes longer than with Skia (0.60× to 0.93×), and draws more exact edges.

## Where it is fast

- **Many small layers.** Groups that fade and icons with a soft shadow share a few textures. On the Apple M4 Pro, 200 small groups are 6 to 7 times as fast, and 200 icons with a shadow 15 to 21 times.
- **Static pictures.** Paths and glyphs stay cached on the GPU, so reusing an icon or a page of text costs very little.
- **Many shapes that move.** 10,000 shapes that turn take less than a third of the time.

## Where Skia is faster

Skia wins 34 of the 118 comparisons: each scene on each GPU, with a picture that stays or changes. **In 20 of these 34, only its renderers with 4 samples are faster.** Its most exact renderer is slower than XenoAtom.Drawing there.

| Scenes | What is different |
| :--- | :--- |
| Many cards with wide shadows | XenoAtom.Drawing works out each pixel of a shadow. Skia stretches a small blurred picture, in about 60 % of the time. Without a GPU and with a deviation of 8 pixels, a shadow of Skia is wrong by up to 14 steps of 255, and ours by up to 2 |
| Slanted blurs | Only the renderers with 4 samples are faster |
| Maps, dashboards and blurred glass, on the Apple M4 Pro | Only the renderers with 4 samples are faster, mostly when everything changes |
| Web pages with many images, on the Apple M4 Pro and the Radeon | Mostly, only the renderers with 4 samples are faster |
| Layers in layers, each as large as the window | Skia is faster, nearly always with exact edges too |

## Without a GPU

Skia draws on one thread. XenoAtom.Drawing can use one or several. Each scene is drawn again and again. A map without seams takes the place of `Slanted blur` here.

| | Apple M4 Pro | Ryzen 9 9950X |
| :--- | ---: | ---: |
| Faster, one thread | 10 of 23 scenes | 15 of 18 |
| Faster, 14 or 16 threads | 23 of 23 scenes | 18 of 18 |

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

The numbers of the chart, against the fastest Skia. Above 1×, XenoAtom.Drawing is faster. A dash is a scene that we have to measure again.

| Scene | Apple M4 Pro, same | GeForce RTX 4070, same | Radeon RX 7600 XT, same | Apple M4 Pro, changed | GeForce RTX 4070, changed | Radeon RX 7600 XT, changed |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 1.99× | 4.23× | 5.02× | 0.99× | 1.41× | 1.52× |
| List | 1.71× | 2.11× | 1.62× | 1.39× | 1.65× | 1.04× |
| Editor | 2.09× | 3.95× | 2.78× | 4.13× | 2.85× | 2.52× |
| Page | 1.62× | 2.55× | 2.52× | 1.14× | 1.07× | 1.06× |
| Icons | 4.31× | 9.39× | 8.58× | 1.21× | 1.34× | 1.37× |
| Map | 2.14× | 5.68× | 4.64× | 0.81× | 1.28× | 1.37× |
| Moving shapes | 5.90× | 10.01× | 9.26× | 3.60× | 5.52× | 6.46× |
| Cut pictures | 1.37× | 2.15× | 1.86× | 1.18× | 1.52× | 1.55× |
| Fading rows | 2.19× | – | – | 1.58× | – | – |
| Small groups | 7.30× | – | – | 6.13× | – | – |
| Nested layers | 0.85× | 0.46× | 0.61× | 0.83× | 0.49× | 0.65× |
| Blended cards | 1.79× | – | – | 1.60× | – | – |
| Shadows | 0.57× | 0.55× | 0.61× | 0.59× | 0.56× | 0.63× |
| Soft icons | 21.33× | – | – | 15.11× | – | – |
| Blurred window | 0.88× | 2.09× | 1.73× | 0.66× | 1.18× | 1.39× |
| Slanted blur | 0.37× | 0.93× | 0.81× | 0.30× | 0.76× | 0.65× |
| Glass cards | 1.02× | 1.95× | 1.62× | 0.84× | 1.25× | 1.29× |
| Web article | 1.14× | 1.67× | 1.44× | 1.07× | 1.54× | 1.22× |
| Web shop | 0.78× | 1.57× | 1.01× | 0.79× | 1.60× | 1.12× |
| Web tables | 2.59× | 6.02× | 4.37× | 2.14× | 4.71× | 3.93× |
| Web feed | 0.70× | 1.09× | 0.78× | 0.74× | 1.06× | 0.76× |
| Web animations | 0.54× | – | – | 1.64× | – | – |
| Web game | 0.92× | 1.23× | 0.93× | 0.93× | 1.27× | 0.97× |

## How we measure

- **The size** is 3072 × 2048 pixels.
- **The time** is a sum: the processor prepares and submits the frame, and the GPU draws it. In a program that draws frame after frame, the two can overlap.
- **Skia** is SkiaSharp 4.159.0. We measure three renderers for the GPU: Ganesh with 4 samples, and Graphite with 4 samples or exact edges.
- **Layers** get their bounds in Skia, which makes them fast. XenoAtom.Drawing finds the bounds by itself.
- **The device** is the same for both on Windows. On the Mac, Skia uses Metal, and XenoAtom.Drawing uses Vulkan on top of Metal.
- **Colors** mix as light does in XenoAtom.Drawing, and as sRGB numbers in Skia. Each library uses its default. With all threads and no GPU, both mix sRGB numbers.
- **The date** is 29 December 2026 on the Mac, with commit `010a7ced`, and 27 December on Windows, with commit `c1ede483`. We used .NET 11, macOS 27.3.1 and Windows 11.

The scenes are part of the repository. [Run them on your computer](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md), or read the [full reports](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports) with the times of each frame.

[Speed and memory](performance.md) explains how to keep your frames fast.
