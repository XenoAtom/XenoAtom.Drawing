---
title: Benchmarks
---
# Benchmarks

How much time does a frame need, compared with Skia? We draw 23 scenes with both libraries on three GPUs: dashboards, lists, editors, maps, effects and web pages. We add the time of the processor and the time of the GPU.

![A dot chart of 23 scenes. In most of them XenoAtom.Drawing takes less time than the fastest Skia on all three GPUs.](../img/benchmarks.svg)

**A dot on the right means that XenoAtom.Drawing is faster.** At 2×, it needs half the time of Skia.

| | Apple M4 Pro | GeForce RTX 4070 | Radeon RX 7600 XT |
| :--- | ---: | ---: | ---: |
| Faster, same picture again | 15 of 23 scenes | 20 of 23 | 17 of 23 |
| Median, same picture again | 1.59× | 2.15× | 1.86× |
| Faster, everything changes | 13 of 23 scenes | 20 of 23 | 18 of 23 |
| Median, everything changes | 1.11× | 1.52× | 1.37× |
| Our longest time in a scene | 5.7 ms | 2.5 ms | 4.1 ms |

**The gain is on the processor**, which prepares the frame. For the median scene, it is 4.0× to 4.7× as fast when the picture stays the same, and 1.9× to 2.9× when everything changes. The GPU alone takes about as long as with Skia, or a little longer: 0.78× to 1.03×.

## Where it is fast

- **Many small layers.** Groups that fade and icons with a soft shadow share a few textures. In these scenes, they are 3 to 89 times as fast. Skia gets no bounds for its layers here, which can cost it time.
- **Static pictures.** Paths and glyphs stay cached on the GPU, so reusing an icon or a page of text costs very little.
- **Many shapes that move.** 10,000 shapes that turn take less than a third of the time.

## Where Skia is faster

- **Many cards with wide shadows.** Skia takes about half the time.
- **Slanted blurs**, which are long in one direction and narrow in the other.
- **Layers in layers**, when each is as large as the window.
- **Some web pages with many images**, on the Apple M4 Pro and the Radeon.

## Without a GPU

Skia draws on one thread. XenoAtom.Drawing can use one or all. Each scene is drawn again and again. A map without seams takes the place of `Slanted blur` here.

| | Apple M4 Pro | Ryzen 9 9950X |
| :--- | ---: | ---: |
| Faster, one thread | 13 of 23 scenes | 20 of 23 |
| Faster, 14 threads | 23 of 23 scenes | not measured |

## How exact the edges are

Speed is worth little if the edges look rough. We compare each pixel at an edge with its exact coverage, in steps of 255. **Smaller is better.** Each cell has the mean error and the largest one.

| | XenoAtom.Drawing | Skia, processor | Skia Ganesh, GPU | Skia Graphite, GPU |
| :--- | ---: | ---: | ---: | ---: |
| Straight edges | 0.3 / 0.6 | 6.8 / 75 | 10.8 / 96 | 6.7 / 75 |
| Curves | 5.0 / 32 | 10.9 / 108 | 17.8 / 115 | 10.8 / 108 |
| Letters from 8 to 16 pixels | 3.6 / 26 | 7.5 / 63 | 20.3 / 121 | 7.5 / 63 |
| Strokes of 0.5 to 1 pixel | 4.6 / 43 | 16.1 / 167 | 14.1 / 251 | 13.3 / 206 |

- The shapes are white paths on black. Colors mix as sRGB numbers in both libraries.
- The letters are paths too, so this is not the usual way to draw text.
- Graphite uses its exact edges here. With 4 samples, its errors are larger.

## All scenes

The numbers of the chart. Above 1×, XenoAtom.Drawing is faster.

| Scene | Apple M4 Pro, same | GeForce RTX 4070, same | Radeon RX 7600 XT, same | Apple M4 Pro, changed | GeForce RTX 4070, changed | Radeon RX 7600 XT, changed |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 2.02× | 4.23× | 5.02× | 0.98× | 1.41× | 1.52× |
| List | 1.69× | 2.11× | 1.62× | 1.35× | 1.65× | 1.04× |
| Editor | 2.14× | 3.95× | 2.78× | 4.13× | 2.85× | 2.52× |
| Page | 1.59× | 2.55× | 2.52× | 1.11× | 1.07× | 1.06× |
| Icons | 4.33× | 9.39× | 8.58× | 1.16× | 1.34× | 1.37× |
| Map | 2.13× | 5.68× | 4.64× | 0.81× | 1.28× | 1.37× |
| Moving shapes | 5.99× | 10.01× | 9.26× | 3.62× | 5.52× | 6.46× |
| Cut pictures | 1.31× | 2.15× | 1.86× | 1.13× | 1.52× | 1.55× |
| Fading rows | 11.02× | 5.16× | 6.18× | 7.58× | 2.91× | 3.21× |
| Small groups | 50.64× | 24.59× | 26.94× | 42.08× | 14.58× | 16.24× |
| Nested layers | 0.84× | 0.46× | 0.61× | 0.83× | 0.49× | 0.65× |
| Blended cards | 3.20× | 4.10× | 5.59× | 2.89× | 3.72× | 5.22× |
| Shadows | 0.45× | 0.55× | 0.61× | 0.46× | 0.56× | 0.63× |
| Soft icons | 88.74× | 59.87× | 73.05× | 72.72× | 48.35× | 57.75× |
| Blurred window | 0.90× | 2.09× | 1.73× | 0.66× | 1.18× | 1.39× |
| Slanted blur | 0.37× | 0.93× | 0.81× | 0.30× | 0.76× | 0.65× |
| Glass cards | 1.02× | 1.95× | 1.62× | 0.82× | 1.25× | 1.29× |
| Web article | 1.17× | 1.67× | 1.44× | 1.04× | 1.54× | 1.22× |
| Web shop | 0.80× | 1.57× | 1.01× | 0.84× | 1.60× | 1.12× |
| Web tables | 2.59× | 6.02× | 4.37× | 2.07× | 4.71× | 3.93× |
| Web feed | 0.72× | 1.09× | 0.78× | 0.75× | 1.06× | 0.76× |
| Web animations | 0.62× | 1.01× | 0.76× | 1.40× | 2.24× | 2.00× |
| Web game | 0.86× | 1.23× | 0.93× | 0.98× | 1.27× | 0.97× |

## How we measure

- **The size** is 3072 × 2048 pixels.
- **The time** is a sum: the processor prepares and submits the frame, and the GPU draws it. In a program that draws frame after frame, the two can overlap.
- **Skia** is SkiaSharp 4.159.0. It has three renderers for the GPU, and we take the fastest one for each scene.
- **The device** is the same for both on Windows. On the Mac, Skia uses Metal, and XenoAtom.Drawing uses Vulkan on top of Metal.
- **Colors** mix as light does in XenoAtom.Drawing, and as sRGB numbers in Skia. Each library uses its default. With all threads and no GPU, both mix sRGB numbers.
- **The date** is 27 December 2026, with commit `c1ede483`, .NET 11, macOS 27.3.1 and Windows 11.

The scenes are part of the repository. [Run them on your computer](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md), or read the [full reports](https://github.com/XenoAtom/XenoAtom.Drawing/tree/340aabe4/doc/benchmarks) with the times of each frame.

[Speed and memory](performance.md) explains how to keep your frames fast.
