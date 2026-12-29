# Apple M4 Pro

- Processor: Apple M4 Pro
- GPU 0: Apple M4 Pro, a GPU that shares the memory of the processor, driver KosmicKrisp vulkan-sdk-1.4.370, Vulkan 1.4.370.0

What other programs used meanwhile:

- The processor: 0.5 cores of the processor (com.apple.WebKit.WebContent 0.2)
- Apple M4 Pro: 0.3 cores of the processor (com.apple.WebKit.WebContent 0.2) and 0.1 % of this GPU (iTerm2 0.1 %)

Written by `dotnet run -c Release -- all` on 2026-12-29. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.

## The computer

- BenchmarkDotNet v0.16.0-preview.2, macOS 27.3.1 (26C91) [Darwin 27.3.0]
- Apple M4 Pro, 1 CPU, 14 logical and 14 physical cores
- Memory: 48 GB Total, 10 GB Available
- .NET SDK 11.0.100
- .NET 11.0.0, SkiaSharp 4.159.0, XenoAtom.Graphics 1.4.0
- Skia: on Metal, without the driver for Vulkan that ours needs
- Commit: 010a7ced6ef4ad35ff8797c0e0d3d92f4475e9a6

## The processor

One thread, except where a benchmark says something else.

### Animation

| Method             | Categories  | Mean        | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------- |------------ |------------:|----------:|----------:|------:|--------:|----------:|------------:|
| PlayPhotoGif       | GIF, photo  |  2,672.6 μs |  86.63 μs |  51.55 μs |  0.96 |    0.03 |  35.45 KB |       22.25 |
| PlayPhotoGif_Skia  | GIF, photo  |  2,788.3 μs |  93.71 μs |  61.98 μs |  1.00 |    0.00 |   1.59 KB |        1.00 |
|                    |             |             |           |           |       |         |           |             |
| PlayWindowGif      | GIF, window |    363.2 μs |   1.99 μs |   1.31 μs |  1.61 |    0.02 |  35.45 KB |       22.25 |
| PlayWindowGif_Skia | GIF, window |    224.9 μs |   5.09 μs |   3.37 μs |  1.00 |    0.00 |   1.59 KB |        1.00 |
|                    |             |             |           |           |       |         |           |             |
| PlayPhotoPng       | PNG, photo  | 11,348.7 μs | 231.15 μs | 137.56 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |           |           |       |         |           |             |
| PlayWindowPng      | PNG, window |    471.5 μs |  12.30 μs |   8.14 μs |     ? |       ? |   3.52 KB |           ? |

### BitmapColor

| Method          | Categories       | Mean        | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|---------------- |----------------- |------------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg      | JPEG, Display P3 | 13,136.8 μs | 199.77 μs | 118.88 μs |  0.56 |    0.01 | 11205464 B |    6,545.25 |
| DecodeJpeg_Skia | JPEG, Display P3 | 23,426.3 μs | 180.24 μs | 119.22 μs |  1.00 |    0.00 |     1712 B |        1.00 |
|                 |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | Red and blue     |    498.8 μs |  24.55 μs |  16.24 μs |     ? |       ? | 11182974 B |           ? |
|                 |                  |             |           |           |       |         |            |             |
| ToLinear        | To linear light  |  5,416.1 μs |  37.75 μs |  22.46 μs |  0.77 |    0.01 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | To linear light  |  7,031.3 μs |  61.11 μs |  40.42 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |                  |             |           |           |       |         |            |             |
| ToSrgb          | To sRGB          |  5,762.0 μs |  71.12 μs |  47.04 μs |  0.74 |    0.01 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | To sRGB          |  7,821.4 μs |  44.39 μs |  26.42 μs |  1.00 |    0.00 |      224 B |        1.00 |

### Codec

| Method                 | Categories                       | Mean       | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|----------------------- |--------------------------------- |-----------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg             | Decode JPEG                      |   4.427 ms | 0.0585 ms | 0.0387 ms |  1.33 |    0.02 | 11203450 B |    6,544.07 |
| DecodeJpeg_Skia        | Decode JPEG                      |   3.325 ms | 0.0452 ms | 0.0299 ms |  1.00 |    0.00 |     1712 B |        1.00 |
| DecodeJpeg_Quarter     | Decode JPEG                      |   2.236 ms | 0.0819 ms | 0.0541 ms |  0.67 |    0.02 |   721696 B |      421.55 |
| DecodeJpeg_InParts     | Decode JPEG                      |   4.540 ms | 0.0286 ms | 0.0189 ms |  1.37 |    0.01 |    21424 B |       12.51 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodePhotoPng         | Decode PNG, photo                |  13.252 ms | 0.3066 ms | 0.2028 ms |  1.00 |    0.02 | 11183056 B |    6,532.16 |
| DecodePhotoPng_InParts | Decode PNG, photo                |  13.708 ms | 0.1234 ms | 0.0816 ms |  1.03 |    0.01 |     1224 B |        0.71 |
| DecodePhotoPng_Skia    | Decode PNG, photo                |  13.277 ms | 0.2069 ms | 0.1368 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWindowPng        | Decode PNG, window               |   2.170 ms | 0.0295 ms | 0.0195 ms |  0.64 |    0.01 | 11183212 B |    6,532.25 |
| DecodeWindowPng_Skia   | Decode PNG, window               |   3.386 ms | 0.0659 ms | 0.0436 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWebP             | Decode WebP                      |   6.505 ms | 0.0704 ms | 0.0466 ms |  1.27 |    0.01 | 11187942 B |    6,535.01 |
| DecodeWebP_InParts     | Decode WebP                      |   6.476 ms | 0.1157 ms | 0.0765 ms |  1.27 |    0.02 |     5400 B |        3.15 |
| DecodeWebP_Skia        | Decode WebP                      |   5.110 ms | 0.0535 ms | 0.0280 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodePhotoWebP        | Decode WebP without loss, photo  |  34.222 ms | 0.3714 ms | 0.2457 ms |  1.21 |    0.05 | 11198768 B |    6,541.34 |
| DecodePhotoWebP_Skia   | Decode WebP without loss, photo  |  28.370 ms | 1.8575 ms | 1.2287 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWindowWebP       | Decode WebP without loss, window |   2.601 ms | 0.0318 ms | 0.0210 ms |  0.96 |    0.01 | 11200037 B |    6,542.08 |
| DecodeWindowWebP_Skia  | Decode WebP without loss, window |   2.697 ms | 0.0356 ms | 0.0236 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodeJpeg             | Encode JPEG                      |   5.817 ms | 0.1005 ms | 0.0598 ms |  0.71 |    0.01 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | Encode JPEG                      |   8.234 ms | 0.0646 ms | 0.0384 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodePhotoPng         | Encode PNG, photo                | 135.738 ms | 1.5388 ms | 1.0178 ms |  0.35 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | Encode PNG, photo                | 392.823 ms | 1.8644 ms | 1.2332 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodeWindowPng        | Encode PNG, window               |  22.876 ms | 0.0774 ms | 0.0460 ms |  0.40 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | Encode PNG, window               |  56.942 ms | 0.5785 ms | 0.3826 ms |  1.00 |    0.00 |      320 B |        1.00 |

### Color

| Method           | Mean       | Error     | StdDev    |
|----------------- |-----------:|----------:|----------:|
| FromSrgb         |  0.5135 ns | 0.0027 ns | 0.0018 ns |
| FromSrgbOneByOne |  0.7233 ns | 0.0030 ns | 0.0020 ns |
| ToSrgb           |  1.1228 ns | 0.0031 ns | 0.0018 ns |
| ToSrgbOneByOne   |  1.2614 ns | 0.0046 ns | 0.0030 ns |
| ToSrgbWithPow    | 11.3173 ns | 0.0560 ns | 0.0333 ns |
| Lerp             |  1.0244 ns | 0.0075 ns | 0.0050 ns |
| LerpSrgb         | 72.9528 ns | 0.8305 ns | 0.4942 ns |
| LerpOklab        | 23.1298 ns | 0.0930 ns | 0.0615 ns |

### Flatten

| Method      | Path     | Mean         | Error       | StdDev      | Ratio | RatioSD |
|------------ |--------- |-------------:|------------:|------------:|------:|--------:|
| **Flatten**     | **Circle**   |     **189.6 ns** |     **4.52 ns** |     **2.99 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Circle   |     804.1 ns |     6.88 ns |     4.09 ns |  4.24 |    0.07 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Cubics**   | **207,162.3 ns** |   **880.09 ns** |   **460.31 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Cubics   | 497,303.8 ns | 3,413.16 ns | 2,257.59 ns |  2.40 |    0.01 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Polyline** |   **6,229.3 ns** |    **37.06 ns** |    **22.05 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Polyline |  52,163.1 ns |   428.87 ns |   255.22 ns |  8.37 |    0.05 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text13**   |   **9,124.4 ns** |   **176.47 ns** |   **116.73 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text13   |  30,560.7 ns |   704.55 ns |   419.27 ns |  3.35 |    0.06 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text32**   |  **12,680.3 ns** |   **113.16 ns** |    **74.85 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text32   |  40,291.1 ns |   620.63 ns |   410.51 ns |  3.18 |    0.04 |

### Frame

| Method | Scene         | Mean      | Error    | StdDev   |
|------- |-------------- |----------:|---------:|---------:|
| **Build**  | **Board**         | **193.59 μs** | **0.745 μs** | **0.493 μs** |
| **Build**  | **Dashboard**     |  **25.83 μs** | **0.136 μs** | **0.090 μs** |
| **Build**  | **Editor**        |  **17.33 μs** | **0.059 μs** | **0.035 μs** |
| **Build**  | **Icons**         | **147.42 μs** | **1.458 μs** | **0.965 μs** |
| **Build**  | **List**          |  **29.26 μs** | **0.111 μs** | **0.058 μs** |
| **Build**  | **Map**           | **149.39 μs** | **0.826 μs** | **0.546 μs** |
| **Build**  | **Moving shapes** | **328.12 μs** | **3.666 μs** | **2.425 μs** |
| **Build**  | **Page**          |  **18.84 μs** | **0.097 μs** | **0.064 μs** |

### GlyphPainting

| Method | Kind   | Mean       | Error     | StdDev   | Gen0   | Allocated |
|------- |------- |-----------:|----------:|---------:|-------:|----------:|
| **Paint**  | **Bitmap** |   **249.5 ns** | **131.83 ns** | **87.20 ns** |      **-** |         **-** |
| **Paint**  | **Graph**  | **3,953.3 ns** |  **94.01 ns** | **62.18 ns** | **1.0667** |    **9120 B** |
| **Paint**  | **Layers** | **6,488.4 ns** |  **32.70 ns** | **21.63 ns** | **2.5259** |   **21336 B** |

### GradientGamut

| Method       | Interpolation | BlendSpace  | Mean         | Error       | StdDev      | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------- |-------------- |------------ |-------------:|------------:|------------:|------:|--------:|-------:|----------:|------------:|
| **WithoutGamut** | **EncodedSrgb**   | **Linear**      |     **759.5 ns** |     **7.68 ns** |     **4.57 ns** |  **1.00** |    **0.00** | **0.0831** |     **736 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | Linear      |     763.6 ns |     9.84 ns |     6.51 ns |  1.01 |    0.01 | 0.0836 |     736 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **EncodedSrgb**   | **EncodedSrgb** |     **127.9 ns** |     **0.40 ns** |     **0.24 ns** |  **1.00** |    **0.00** | **0.0570** |     **480 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | EncodedSrgb |     129.5 ns |     2.14 ns |     1.41 ns |  1.01 |    0.01 | 0.0565 |     480 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **Linear**      |     **117.1 ns** |     **0.99 ns** |     **0.59 ns** |  **1.00** |    **0.00** | **0.0564** |     **480 B** |        **1.00** |
| WithGamut    | Oklab         | Linear      |     143.8 ns |     1.26 ns |     0.75 ns |  1.23 |    0.01 | 0.0573 |     480 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **EncodedSrgb** |   **2,001.5 ns** |    **20.56 ns** |    **13.60 ns** |  **1.00** |    **0.00** | **0.2598** |    **2176 B** |        **1.00** |
| WithGamut    | Oklab         | EncodedSrgb |   2,026.3 ns |    15.18 ns |    10.04 ns |  1.01 |    0.01 | 0.2430 |    2176 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **Linear**      |   **5,856.2 ns** |   **329.35 ns** |   **217.84 ns** |  **1.00** |    **0.00** | **0.0569** |     **864 B** |        **1.00** |
| WithGamut    | Oklch         | Linear      | 226,301.5 ns | 1,675.89 ns | 1,108.50 ns | 38.69 |    1.35 |      - |    5888 B |        6.81 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **EncodedSrgb** |  **38,477.3 ns** |   **424.30 ns** |   **280.65 ns** |  **1.00** |    **0.00** | **0.3788** |    **3200 B** |        **1.00** |
| WithGamut    | Oklch         | EncodedSrgb | 250,386.7 ns | 2,404.44 ns | 1,590.39 ns |  6.51 |    0.06 |      - |    5952 B |        1.86 |

### GradientPieces

| Method                     | Stops | Interpolation | Mean            | Error         | StdDev        | Ratio    | RatioSD | Gen0    | Gen1    | Gen2    | Allocated | Alloc Ratio |
|--------------------------- |------ |-------------- |----------------:|--------------:|--------------:|---------:|--------:|--------:|--------:|--------:|----------:|------------:|
| **Gradient**                   | **2**     | **Linear**        |        **31.65 ns** |      **0.793 ns** |      **0.524 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Linear        |        87.41 ns |      1.732 ns |      1.145 ns |     2.76 |    0.06 |  0.0565 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Linear        |       818.66 ns |      6.996 ns |      4.627 ns |    25.87 |    0.43 |  0.0887 |       - |       - |     800 B |        2.22 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **EncodedSrgb**   |        **31.40 ns** |      **0.397 ns** |      **0.262 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | EncodedSrgb   |       338.39 ns |      2.925 ns |      1.935 ns |    10.78 |    0.10 |  0.0637 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | EncodedSrgb   |       130.46 ns |      1.204 ns |      0.796 ns |     4.15 |    0.04 |  0.0571 |       - |       - |     480 B |        1.33 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklab**         |        **31.21 ns** |      **0.215 ns** |      **0.142 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklab         |       116.31 ns |      0.550 ns |      0.364 ns |     3.73 |    0.02 |  0.0573 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Oklab         |       634.16 ns |      6.802 ns |      4.499 ns |    20.32 |    0.16 |  0.0773 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklch**         |        **31.22 ns** |      **0.294 ns** |      **0.175 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklch         |     3,948.89 ns |     62.701 ns |     32.794 ns |   126.50 |    1.20 |  0.0782 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Oklch         |     7,517.80 ns |     93.043 ns |     48.663 ns |   240.82 |    1.95 |  0.0759 |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lab**           |        **31.09 ns** |      **0.364 ns** |      **0.241 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lab           |       335.37 ns |      1.679 ns |      0.999 ns |    10.79 |    0.09 |  0.0570 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Lab           |     3,005.25 ns |     79.451 ns |     52.552 ns |    96.66 |    1.76 |  0.0569 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lch**           |        **31.03 ns** |      **0.331 ns** |      **0.219 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lch           |     3,078.24 ns |     26.247 ns |     17.360 ns |    99.20 |    0.86 |  0.0616 |       - |       - |     672 B |        1.87 |
| Gradient_AndPiecesForSrgb  | 2     | Lch           |     7,519.65 ns |     81.894 ns |     54.168 ns |   242.33 |    2.33 |  0.0749 |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hsl**           |        **30.72 ns** |      **0.222 ns** |      **0.147 ns** |     **1.00** |    **0.00** |  **0.0427** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hsl           |     3,872.11 ns |     77.296 ns |     51.127 ns |   126.04 |    1.69 |  0.0757 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Hsl           |     4,383.05 ns |    136.985 ns |     81.517 ns |   142.67 |    2.60 |  0.0444 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hwb**           |        **31.31 ns** |      **0.205 ns** |      **0.122 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hwb           |     1,999.17 ns |     23.479 ns |     15.530 ns |    63.85 |    0.53 |  0.0598 |       - |       - |     608 B |        1.69 |
| Gradient_AndPiecesForSrgb  | 2     | Hwb           |     3,206.40 ns |     35.609 ns |     23.553 ns |   102.41 |    0.81 |  0.0640 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **DisplayP3**     |        **30.79 ns** |      **0.214 ns** |      **0.127 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | DisplayP3     |     1,494.13 ns |     19.812 ns |     13.104 ns |    48.52 |    0.45 |  0.0598 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | DisplayP3     |     2,567.05 ns |     24.011 ns |     15.882 ns |    83.37 |    0.59 |  0.0513 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **A98Rgb**        |        **30.75 ns** |      **0.345 ns** |      **0.228 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | A98Rgb        |     1,407.63 ns |     11.851 ns |      7.052 ns |    45.79 |    0.39 |  0.0563 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | A98Rgb        |     2,482.01 ns |     31.411 ns |     18.692 ns |    80.73 |    0.81 |  0.0489 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **ProPhotoRgb**   |        **31.08 ns** |      **0.247 ns** |      **0.163 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | ProPhotoRgb   |     1,455.64 ns |     11.795 ns |      7.801 ns |    46.84 |    0.34 |  0.0585 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | ProPhotoRgb   |     5,481.36 ns |     48.338 ns |     31.972 ns |   176.37 |    1.32 |  0.0544 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Rec2020**       |        **30.63 ns** |      **0.222 ns** |      **0.147 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Rec2020       |     1,467.18 ns |     11.551 ns |      7.640 ns |    47.91 |    0.32 |  0.0583 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | Rec2020       |     3,990.94 ns |     30.065 ns |     17.891 ns |   130.32 |    0.82 |  0.0408 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Linear**        |        **87.32 ns** |      **1.498 ns** |      **0.991 ns** |     **1.00** |    **0.00** |  **0.1112** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Linear        |       356.45 ns |     11.399 ns |      7.540 ns |     4.08 |    0.09 |  0.1720 |       - |       - |    1440 B |        1.54 |
| Gradient_AndPiecesForSrgb  | 8     | Linear        |     6,135.78 ns |     57.745 ns |     38.195 ns |    70.28 |    0.87 |  0.5547 |       - |       - |    5056 B |        5.40 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **EncodedSrgb**   |        **86.19 ns** |      **0.895 ns** |      **0.532 ns** |     **1.00** |    **0.00** |  **0.1118** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | EncodedSrgb   |     3,636.87 ns |     35.768 ns |     23.659 ns |    42.20 |    0.36 |  0.3960 |       - |       - |    3584 B |        3.83 |
| Gradient_AndPiecesForSrgb  | 8     | EncodedSrgb   |       531.12 ns |      4.591 ns |      3.037 ns |     6.16 |    0.05 |  0.1690 |       - |       - |    1440 B |        1.54 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklab**         |        **88.16 ns** |      **4.230 ns** |      **2.798 ns** |     **1.00** |    **0.00** |  **0.1113** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklab         |     1,211.58 ns |      6.574 ns |      4.348 ns |    13.76 |    0.41 |  0.3397 |       - |       - |    2880 B |        3.08 |
| Gradient_AndPiecesForSrgb  | 8     | Oklab         |     6,370.09 ns |     44.239 ns |     29.261 ns |    72.32 |    2.15 |  0.5123 |       - |       - |    4736 B |        5.06 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklch**         |        **86.91 ns** |      **0.616 ns** |      **0.407 ns** |     **1.00** |    **0.00** |  **0.1117** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklch         |    26,227.03 ns |    290.140 ns |    191.910 ns |   301.79 |    2.50 |  0.5123 |       - |       - |    4480 B |        4.79 |
| Gradient_AndPiecesForSrgb  | 8     | Oklch         |   179,173.16 ns |  1,841.138 ns |    962.951 ns | 2,061.71 |   13.93 |       - |       - |       - |    9600 B |       10.26 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lab**           |        **88.57 ns** |      **4.210 ns** |      **2.785 ns** |     **1.00** |    **0.00** |  **0.1119** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lab           |     4,403.30 ns |     52.215 ns |     34.537 ns |    49.76 |    1.50 |  0.3079 |       - |       - |    2816 B |        3.01 |
| Gradient_AndPiecesForSrgb  | 8     | Lab           |    40,310.27 ns |    238.617 ns |    141.997 ns |   455.54 |   13.38 |  0.4058 |       - |       - |    4672 B |        4.99 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lch**           |        **86.12 ns** |      **0.968 ns** |      **0.576 ns** |     **1.00** |    **0.00** |  **0.1111** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lch           |    24,397.91 ns |    281.726 ns |    167.650 ns |   283.30 |    2.58 |  0.4845 |       - |       - |    4288 B |        4.58 |
| Gradient_AndPiecesForSrgb  | 8     | Lch           |   139,266.54 ns |  1,288.539 ns |    766.789 ns | 1,617.10 |   13.30 |       - |       - |       - |    7872 B |        8.41 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hsl**           |        **86.28 ns** |      **0.977 ns** |      **0.646 ns** |     **1.00** |    **0.00** |  **0.1117** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hsl           |    38,975.11 ns |    336.690 ns |    222.700 ns |   451.75 |    4.05 |  0.3882 |       - |       - |    5120 B |        5.47 |
| Gradient_AndPiecesForSrgb  | 8     | Hsl           |    27,293.98 ns |    409.715 ns |    271.001 ns |   316.36 |    3.75 |  0.2717 |       - |       - |    3712 B |        3.97 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hwb**           |        **86.13 ns** |      **0.731 ns** |      **0.435 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hwb           |    25,313.95 ns |    214.373 ns |    127.570 ns |   293.91 |    1.99 |  0.2520 |       - |       - |    4096 B |        4.38 |
| Gradient_AndPiecesForSrgb  | 8     | Hwb           |    20,959.59 ns |    303.986 ns |    201.068 ns |   243.35 |    2.52 |  0.2083 |       - |       - |    3328 B |        3.56 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **DisplayP3**     |        **85.94 ns** |      **0.689 ns** |      **0.456 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | DisplayP3     |    13,271.15 ns |    176.194 ns |    116.541 ns |   154.42 |    1.51 |  0.2654 |       - |       - |    3136 B |        3.35 |
| Gradient_AndPiecesForSrgb  | 8     | DisplayP3     |    49,413.73 ns |  1,071.708 ns |    708.868 ns |   574.98 |    8.38 |  0.4845 |       - |       - |    4224 B |        4.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **A98Rgb**        |        **99.51 ns** |     **14.138 ns** |      **8.414 ns** |     **1.00** |    **0.00** |  **0.1113** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | A98Rgb        |    13,618.93 ns |    290.379 ns |    172.800 ns |   137.69 |   10.52 |  0.2934 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | A98Rgb        |    46,615.83 ns |  1,801.602 ns |  1,191.648 ns |   471.28 |   37.37 |  0.4808 |       - |       - |    4032 B |        4.31 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **ProPhotoRgb**   |        **86.67 ns** |      **0.703 ns** |      **0.418 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | ProPhotoRgb   |    13,693.75 ns |    133.491 ns |     88.296 ns |   158.00 |    1.21 |  0.2735 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | ProPhotoRgb   |    66,438.14 ns |  4,708.256 ns |  2,801.808 ns |   766.59 |   30.87 |       - |       - |       - |    4800 B |        5.13 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Rec2020**       |        **91.42 ns** |      **1.469 ns** |      **0.972 ns** |     **1.00** |    **0.00** |  **0.1112** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Rec2020       |    12,095.49 ns |    266.102 ns |    158.353 ns |   132.32 |    2.11 |  0.2408 |       - |       - |    3008 B |        3.21 |
| Gradient_AndPiecesForSrgb  | 8     | Rec2020       |    54,785.77 ns |  1,179.631 ns |    780.253 ns |   599.32 |   10.13 |       - |       - |       - |    4352 B |        4.65 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Linear**        |     **2,331.05 ns** |     **60.153 ns** |     **35.796 ns** |     **1.00** |    **0.00** |  **2.9398** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Linear        |    11,295.15 ns |     90.709 ns |     59.998 ns |     4.85 |    0.07 |  4.9909 |  0.6806 |       - |   42176 B |        1.70 |
| Gradient_AndPiecesForSrgb  | 256   | Linear        |   216,596.60 ns |  2,437.714 ns |  1,612.397 ns |    92.94 |    1.50 | 30.1724 | 30.1724 | 30.1724 |  126237 B |        5.10 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **EncodedSrgb**   |     **2,297.57 ns** |     **32.530 ns** |     **19.358 ns** |     **1.00** |    **0.00** |  **2.9312** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | EncodedSrgb   |   115,308.04 ns |  1,374.576 ns |    909.197 ns |    50.19 |    0.55 |  9.0909 |  1.1364 |       - |   76992 B |        3.11 |
| Gradient_AndPiecesForSrgb  | 256   | EncodedSrgb   |    17,828.58 ns |    143.682 ns |     95.037 ns |     7.76 |    0.07 |  4.9858 |  0.5342 |       - |   42176 B |        1.70 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklab**         |     **2,286.63 ns** |     **19.309 ns** |     **12.772 ns** |     **1.00** |    **0.00** |  **2.9311** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklab         |    39,559.24 ns |    234.502 ns |    122.649 ns |    17.30 |    0.11 |  6.6824 |  0.3931 |       - |   57856 B |        2.34 |
| Gradient_AndPiecesForSrgb  | 256   | Oklab         |   220,349.39 ns |  1,773.333 ns |  1,055.282 ns |    96.37 |    0.68 | 25.8621 | 25.8621 | 25.8621 |  115545 B |        4.67 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklch**         |     **2,274.19 ns** |     **18.260 ns** |     **12.078 ns** |     **1.00** |    **0.00** |  **2.9462** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklch         |   803,899.94 ns | 13,393.444 ns |  7,005.030 ns |   353.50 |    3.41 |  7.8125 |       - |       - |   96448 B |        3.90 |
| Gradient_AndPiecesForSrgb  | 256   | Oklch         | 4,950,060.42 ns | 82,086.420 ns | 54,295.084 ns | 2,176.68 |   25.28 | 31.2500 | 31.2500 | 31.2500 |  232094 B |        9.38 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lab**           |     **2,268.81 ns** |     **26.536 ns** |     **17.552 ns** |     **1.00** |    **0.00** |  **2.9417** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lab           |   178,871.56 ns |  2,537.494 ns |  1,510.022 ns |    78.84 |    0.86 |  5.3571 |       - |       - |   59456 B |        2.40 |
| Gradient_AndPiecesForSrgb  | 256   | Lab           | 1,325,721.49 ns | 23,282.939 ns | 12,177.427 ns |   584.36 |    6.65 | 25.0000 | 25.0000 | 25.0000 |  112664 B |        4.55 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lch**           |     **2,269.29 ns** |     **26.437 ns** |     **17.487 ns** |     **1.00** |    **0.00** |  **2.9409** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lch           |   846,078.70 ns |  7,281.912 ns |  4,333.349 ns |   372.86 |    3.30 |  7.8125 |       - |       - |  101888 B |        4.12 |
| Gradient_AndPiecesForSrgb  | 256   | Lch           | 4,750,291.82 ns | 39,036.154 ns | 20,416.664 ns | 2,093.41 |   17.64 | 31.2500 | 31.2500 | 31.2500 |  222302 B |        8.98 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hsl**           |     **2,268.14 ns** |     **24.788 ns** |     **16.396 ns** |     **1.00** |    **0.00** |  **2.9388** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hsl           | 1,141,414.45 ns | 64,278.796 ns | 38,251.281 ns |   503.26 |   16.36 | 20.8333 | 20.8333 | 20.8333 |  112660 B |        4.55 |
| Gradient_AndPiecesForSrgb  | 256   | Hsl           |   871,237.96 ns |  8,795.255 ns |  5,817.517 ns |   384.14 |    3.60 |  7.8125 |       - |       - |   76928 B |        3.11 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hwb**           |     **2,258.13 ns** |     **26.746 ns** |     **17.691 ns** |     **1.00** |    **0.00** |  **2.9485** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hwb           |   974,246.95 ns | 18,677.751 ns | 12,354.176 ns |   431.46 |    6.13 |  8.9286 |       - |       - |  101312 B |        4.09 |
| Gradient_AndPiecesForSrgb  | 256   | Hwb           |   701,546.64 ns |  7,129.589 ns |  4,715.782 ns |   310.69 |    3.05 |  6.9444 |       - |       - |   67136 B |        2.71 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **DisplayP3**     |     **2,262.76 ns** |     **35.248 ns** |     **23.314 ns** |     **1.00** |    **0.00** |  **2.9304** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | DisplayP3     |   454,451.84 ns |  4,072.656 ns |  2,693.810 ns |   200.86 |    2.27 |  4.4643 |       - |       - |   65472 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | DisplayP3     | 1,525,089.48 ns | 10,630.754 ns |  7,031.585 ns |   674.06 |    7.24 |       - |       - |       - |   95424 B |        3.86 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **A98Rgb**        |     **2,264.94 ns** |     **24.385 ns** |     **16.129 ns** |     **1.00** |    **0.00** |  **2.9383** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | A98Rgb        |   440,688.40 ns |  4,983.749 ns |  3,296.442 ns |   194.58 |    1.92 |  4.1667 |       - |       - |   65600 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | A98Rgb        | 1,358,058.96 ns | 14,526.320 ns |  9,608.261 ns |   599.63 |    5.75 |       - |       - |       - |   90560 B |        3.66 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **ProPhotoRgb**   |     **2,264.82 ns** |     **45.638 ns** |     **27.158 ns** |     **1.00** |    **0.00** |  **2.9304** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | ProPhotoRgb   |   410,237.14 ns |  6,443.092 ns |  4,261.706 ns |   181.16 |    2.72 |  3.9063 |       - |       - |   62272 B |        2.52 |
| Gradient_AndPiecesForSrgb  | 256   | ProPhotoRgb   | 1,915,749.49 ns | 21,659.183 ns | 12,889.032 ns |   845.98 |   10.99 | 15.6250 | 15.6250 | 15.6250 |  113167 B |        4.57 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Rec2020**       |     **2,254.03 ns** |     **32.946 ns** |     **21.792 ns** |     **1.00** |    **0.00** |  **2.9435** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Rec2020       |   430,187.54 ns |  3,933.742 ns |  2,601.927 ns |   190.87 |    2.08 |  4.1667 |       - |       - |   63296 B |        2.56 |
| Gradient_AndPiecesForSrgb  | 256   | Rec2020       | 1,747,285.38 ns | 69,089.257 ns | 41,113.909 ns |   775.25 |   18.72 |       - |       - |       - |  105344 B |        4.26 |

### HitTest

| Method         | Path     | Mean             | Error          | StdDev        | Ratio  | RatioSD |
|--------------- |--------- |-----------------:|---------------:|--------------:|-------:|--------:|
| **Contains**       | **Circle**   |        **14.064 ns** |      **0.1132 ns** |     **0.0748 ns** |   **1.00** |    **0.00** |
| Skia           | Circle   |       110.995 ns |      1.2102 ns |     0.8005 ns |   7.89 |    0.07 |
| StrokeContains | Circle   |     1,299.322 ns |      8.4471 ns |     5.5872 ns |  92.39 |    0.60 |
| SkiaStroke     | Circle   |     1,501.166 ns |     49.5730 ns |    32.7895 ns | 106.74 |    2.29 |
|                |          |                  |                |               |        |         |
| **Contains**       | **Cubics**   |    **12,654.349 ns** |    **238.2183 ns** |   **124.5928 ns** |   **1.00** |    **0.00** |
| Skia           | Cubics   |    32,337.391 ns |    932.0521 ns |   554.6493 ns |   2.56 |    0.05 |
| StrokeContains | Cubics   |   146,388.428 ns |  1,418.3841 ns |   938.1733 ns |  11.57 |    0.13 |
| SkiaStroke     | Cubics   | 1,266,963.123 ns | 11,424.8999 ns | 7,556.8639 ns | 100.13 |    1.09 |
|                |          |                  |                |               |        |         |
| **Contains**       | **Polyline** |     **2,207.404 ns** |     **25.5950 ns** |    **15.2312 ns** |   **1.00** |    **0.00** |
| Skia           | Polyline |    17,767.044 ns |    124.4644 ns |    74.0668 ns |   8.05 |    0.06 |
| StrokeContains | Polyline |    67,510.920 ns |    761.0180 ns |   452.8696 ns |  30.59 |    0.28 |
| SkiaStroke     | Polyline |   690,516.979 ns |  7,596.3854 ns | 5,024.5386 ns | 312.83 |    2.97 |
|                |          |                  |                |               |        |         |
| **Contains**       | **Rect**     |         **6.418 ns** |      **0.0542 ns** |     **0.0359 ns** |   **1.00** |    **0.00** |
| Skia           | Rect     |        14.481 ns |      0.1510 ns |     0.0999 ns |   2.26 |    0.02 |
| StrokeContains | Rect     |       147.064 ns |      1.0066 ns |     0.6658 ns |  22.91 |    0.16 |
| SkiaStroke     | Rect     |       320.279 ns |      3.2398 ns |     2.1429 ns |  49.90 |    0.42 |
|                |          |                  |                |               |        |         |
| **Contains**       | **Text32**   |     **1,367.493 ns** |     **17.6239 ns** |    **10.4877 ns** |   **1.00** |    **0.00** |
| Skia           | Text32   |     4,071.308 ns |     76.2294 ns |    50.4210 ns |   2.98 |    0.04 |
| StrokeContains | Text32   |     6,635.626 ns |     55.2349 ns |    36.5345 ns |   4.85 |    0.04 |
| SkiaStroke     | Text32   |   125,824.432 ns |  2,645.5936 ns | 1,749.8963 ns |  92.02 |    1.39 |

### LongLine

| Method | Letters | Mean         | Error     | StdDev    |
|------- |-------- |-------------:|----------:|----------:|
| **Build**  | **1000**    |     **396.6 ns** |   **7.64 ns** |   **4.54 ns** |
| **Build**  | **100000**  | **119,701.6 ns** | **284.25 ns** | **188.01 ns** |

### Matrix

| Method              | Mean       | Error     | StdDev    |
|-------------------- |-----------:|----------:|----------:|
| Multiply            |  0.9629 ns | 0.0946 ns | 0.0626 ns |
| MultiplyNumerics    |  1.0056 ns | 0.0061 ns | 0.0036 ns |
| Invert              |  4.2388 ns | 0.0323 ns | 0.0169 ns |
| InvertNumerics      |  2.1178 ns | 0.0076 ns | 0.0045 ns |
| TransformPoints     |  0.2840 ns | 0.0043 ns | 0.0026 ns |
| TransformBounds     |  1.3591 ns | 0.0064 ns | 0.0043 ns |
| CountTranslations   |  0.3562 ns | 0.0017 ns | 0.0011 ns |
| Multiply4x4         |  4.4374 ns | 0.0416 ns | 0.0275 ns |
| Multiply4x4Numerics |  2.6872 ns | 0.0156 ns | 0.0082 ns |
| Invert4x4           | 23.5947 ns | 0.2004 ns | 0.1193 ns |
| Invert4x4Numerics   |  7.4234 ns | 0.0431 ns | 0.0285 ns |
| TransformPoints4x4  |  0.9575 ns | 0.0062 ns | 0.0037 ns |

### NewGradients

| Method | Kind                 | Pieces  | Mean        | Error      | StdDev    | Gen0   | Gen1   | Allocated |
|------- |--------------------- |-------- |------------:|-----------:|----------:|-------:|-------:|----------:|
| **Frame**  | **Old**                  | **Nothing** |    **44.16 ns** |   **0.135 ns** |  **0.089 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Light**   |    **44.01 ns** |   **0.218 ns** |  **0.144 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Srgb**    |    **44.55 ns** |   **0.190 ns** |  **0.126 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **NewWithTheSameColors** | **Nothing** |   **121.17 ns** |   **0.720 ns** |  **0.476 ns** | **0.0421** | **0.0300** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Light**   |   **121.91 ns** |   **1.532 ns** |  **0.912 ns** | **0.0421** | **0.0300** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Srgb**    |   **154.99 ns** |   **0.897 ns** |  **0.593 ns** | **0.0427** | **0.0290** |     **360 B** |
| **Frame**  | **NewWithOtherColors**   | **Nothing** |   **201.51 ns** |   **1.331 ns** |  **0.792 ns** | **0.0565** | **0.0323** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Light**   |   **203.37 ns** |   **1.915 ns** |  **1.139 ns** | **0.0565** | **0.0464** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Srgb**    | **1,930.12 ns** | **136.395 ns** | **90.217 ns** | **0.2083** | **0.1875** |    **1870 B** |

### Paint

| Method | Paint                | Mean     | Error    | StdDev   | Min      |
|------- |--------------------- |---------:|---------:|---------:|---------:|
| **Build**  | **16 stops**             | **23.29 ns** | **0.062 ns** | **0.041 ns** | **23.23 ns** |
| **Build**  | **16 st(...)turns [22]** | **26.34 ns** | **0.172 ns** | **0.103 ns** | **26.16 ns** |
| **Build**  | **Color**                | **10.35 ns** | **0.031 ns** | **0.020 ns** | **10.32 ns** |
| **Build**  | **Two colors**           | **23.36 ns** | **0.109 ns** | **0.065 ns** | **23.28 ns** |

### PlaneSpace

| Method               | Mean         | Error      | StdDev     | Allocated |
|--------------------- |-------------:|-----------:|-----------:|----------:|
| TenCrossingPlanes    |     26.40 μs |   0.277 μs |   0.183 μs |         - |
| WorstCase256Crossing | 14,219.39 μs | 205.369 μs | 135.839 μs |         - |
| WorstCase129Pairwise |  5,572.34 μs |  32.989 μs |  19.631 μs |         - |

### Point

| Method           | Mean      | Error     | StdDev    |
|----------------- |----------:|----------:|----------:|
| LerpF64          | 0.3675 ns | 0.0156 ns | 0.0093 ns |
| LerpF32          | 0.3285 ns | 0.0007 ns | 0.0005 ns |
| LerpVector2      | 0.3461 ns | 0.0009 ns | 0.0006 ns |
| LengthOfPolyline | 0.5017 ns | 0.0052 ns | 0.0031 ns |

### PointKernel

| Method              | Count | Mean       | Error      | StdDev     |
|-------------------- |------ |-----------:|-----------:|-----------:|
| **Translate**           | **12**    |   **3.458 ns** |  **0.1213 ns** |  **0.0802 ns** |
| Scale               | 12    |   3.390 ns |  0.0085 ns |  0.0056 ns |
| Rotate              | 12    |   4.113 ns |  0.0698 ns |  0.0462 ns |
| RotateOneByOne      | 12    |   4.361 ns |  0.1217 ns |  0.0805 ns |
| TranslateToF32      | 12    |   3.104 ns |  0.0063 ns |  0.0037 ns |
| ScaleToF32          | 12    |   3.656 ns |  0.0085 ns |  0.0056 ns |
| RotateToF32         | 12    |   4.213 ns |  0.0403 ns |  0.0240 ns |
| RotateToF32OneByOne | 12    |   5.177 ns |  0.0231 ns |  0.0153 ns |
| Bounds              | 12    |   3.683 ns |  0.0151 ns |  0.0100 ns |
| BoundsOneByOne      | 12    |   8.148 ns |  0.0603 ns |  0.0399 ns |
| **Translate**           | **1000**  | **259.081 ns** | **23.6442 ns** | **15.6392 ns** |
| Scale               | 1000  | 190.410 ns | 24.8251 ns | 16.4202 ns |
| Rotate              | 1000  | 256.917 ns |  9.9705 ns |  6.5949 ns |
| RotateOneByOne      | 1000  | 287.827 ns |  4.1400 ns |  2.4636 ns |
| TranslateToF32      | 1000  | 149.928 ns |  1.3353 ns |  0.7946 ns |
| ScaleToF32          | 1000  | 191.834 ns |  1.2505 ns |  0.8272 ns |
| RotateToF32         | 1000  | 311.430 ns |  2.0700 ns |  1.3692 ns |
| RotateToF32OneByOne | 1000  | 375.439 ns |  1.8629 ns |  1.2322 ns |
| Bounds              | 1000  | 243.940 ns |  1.4474 ns |  0.9574 ns |
| BoundsOneByOne      | 1000  | 425.644 ns |  3.3018 ns |  2.1839 ns |

### Recording

| Method          | Mean      | Error    | StdDev   | Ratio | RatioSD | Gen0     | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |----------:|---------:|---------:|------:|--------:|---------:|---------:|---------:|----------:|------------:|
| Record          |  55.65 μs | 0.215 μs | 0.142 μs |  1.00 |    0.00 |        - |        - |        - |         - |          NA |
| RecordAndFinish |  97.53 μs | 1.076 μs | 0.712 μs |  1.75 |    0.01 | 117.0635 | 117.0635 | 117.0635 |  420393 B |          NA |
| Skia            | 124.97 μs | 2.664 μs | 1.762 μs |  2.25 |    0.03 |        - |        - |        - |     104 B |          NA |

### Rect

| Method       | Mean      | Error     | StdDev    |
|------------- |----------:|----------:|----------:|
| Clip         | 0.7306 ns | 0.0374 ns | 0.0247 ns |
| CountVisible | 0.4970 ns | 0.0015 ns | 0.0009 ns |
| CountHits    | 0.3283 ns | 0.0007 ns | 0.0004 ns |
| UnionOfAll   | 0.7365 ns | 0.0084 ns | 0.0056 ns |
| RoundOut     | 0.9379 ns | 0.0025 ns | 0.0016 ns |
| RoundCorners | 1.6939 ns | 0.4798 ns | 0.3173 ns |

### ShortRun

| Method         | Mean     | Error     | StdDev    |
|--------------- |---------:|----------:|----------:|
| Record         | 1.026 ms | 0.0041 ms | 0.0027 ms |
| RecordAndBuild | 2.631 ms | 0.0134 ms | 0.0089 ms |

### Stroke

| Method               | Path        | Style  | Mean            | Error         | StdDev        | Ratio | RatioSD |
|--------------------- |------------ |------- |----------------:|--------------:|--------------:|------:|--------:|
| **Stroke**               | **Circle**      | **Dashed** |     **5,621.09 ns** |     **35.502 ns** |     **21.127 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Dashed |    11,950.40 ns |     63.112 ns |     41.745 ns |  2.13 |    0.01 |
| SkiaWithOurTolerance | Circle      | Dashed |    12,629.66 ns |     95.597 ns |     63.232 ns |  2.25 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Circle**      | **Round**  |     **1,554.52 ns** |      **8.052 ns** |      **5.326 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Round  |     1,128.79 ns |      7.556 ns |      4.496 ns |  0.73 |    0.00 |
| SkiaWithOurTolerance | Circle      | Round  |     2,056.20 ns |     20.911 ns |     13.831 ns |  1.32 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Circle**      | **Thin**   |     **1,526.55 ns** |      **8.743 ns** |      **5.783 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Thin   |     1,070.99 ns |     60.858 ns |     40.254 ns |  0.70 |    0.03 |
| SkiaWithOurTolerance | Circle      | Thin   |     2,149.78 ns |     28.471 ns |     18.832 ns |  1.41 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Cubics**      | **Dashed** | **6,108,792.59 ns** | **71,041.972 ns** | **42,275.938 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Dashed | 9,295,468.00 ns | 69,485.796 ns | 41,349.883 ns |  1.52 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Dashed | 9,509,652.49 ns | 63,818.833 ns | 42,212.207 ns |  1.56 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Cubics**      | **Round**  |   **803,180.05 ns** |  **9,931.132 ns** |  **6,568.829 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Round  | 1,193,973.18 ns |  8,897.634 ns |  5,885.234 ns |  1.49 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Round  | 1,412,996.30 ns | 10,211.709 ns |  6,754.414 ns |  1.76 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Cubics**      | **Thin**   |   **868,998.08 ns** | **10,193.328 ns** |  **6,065.886 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Thin   | 1,099,087.80 ns | 10,911.593 ns |  7,217.343 ns |  1.26 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Thin   | 1,315,846.67 ns | 10,269.086 ns |  6,792.364 ns |  1.51 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Line**        | **Dashed** |     **1,514.35 ns** |     **10.791 ns** |      **7.137 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Dashed |     1,927.47 ns |     54.015 ns |     35.728 ns |  1.27 |    0.02 |
| SkiaWithOurTolerance | Line        | Dashed |     1,931.46 ns |     26.253 ns |     15.623 ns |  1.28 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Line**        | **Round**  |        **93.33 ns** |      **0.823 ns** |      **0.544 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Round  |       144.41 ns |      1.871 ns |      1.238 ns |  1.55 |    0.02 |
| SkiaWithOurTolerance | Line        | Round  |       140.39 ns |      0.972 ns |      0.643 ns |  1.50 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Line**        | **Thin**   |        **80.65 ns** |      **0.712 ns** |      **0.471 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Thin   |       125.99 ns |      0.692 ns |      0.412 ns |  1.56 |    0.01 |
| SkiaWithOurTolerance | Line        | Thin   |       125.35 ns |      1.081 ns |      0.643 ns |  1.55 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Polyline**    | **Dashed** |   **612,108.17 ns** |  **6,313.334 ns** |  **3,756.964 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Dashed | 1,941,523.31 ns | 15,214.982 ns | 10,063.768 ns |  3.17 |    0.02 |
| SkiaWithOurTolerance | Polyline    | Dashed | 1,939,561.13 ns | 10,874.930 ns |  6,471.496 ns |  3.17 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Polyline**    | **Round**  |   **190,986.78 ns** |  **9,191.627 ns** |  **6,079.692 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Round  |   903,534.90 ns |  4,489.574 ns |  2,969.575 ns |  4.74 |    0.14 |
| SkiaWithOurTolerance | Polyline    | Round  |   897,228.31 ns |  5,793.315 ns |  3,831.919 ns |  4.70 |    0.14 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Polyline**    | **Thin**   |   **153,027.04 ns** |  **1,278.876 ns** |    **761.038 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Thin   |   576,726.56 ns |  4,881.944 ns |  3,229.104 ns |  3.77 |    0.03 |
| SkiaWithOurTolerance | Polyline    | Thin   |   573,891.03 ns |  3,172.436 ns |  2,098.370 ns |  3.75 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Rect**        | **Dashed** |     **2,510.13 ns** |     **15.316 ns** |     **10.131 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Dashed |     9,470.43 ns |     71.757 ns |     47.463 ns |  3.77 |    0.02 |
| SkiaWithOurTolerance | Rect        | Dashed |     9,503.59 ns |     75.880 ns |     50.190 ns |  3.79 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Rect**        | **Round**  |       **146.46 ns** |      **0.782 ns** |      **0.518 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Round  |       119.81 ns |      1.006 ns |      0.599 ns |  0.82 |    0.00 |
| SkiaWithOurTolerance | Rect        | Round  |       117.25 ns |      1.286 ns |      0.766 ns |  0.80 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Rect**        | **Thin**   |       **146.79 ns** |      **1.448 ns** |      **0.958 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Thin   |        82.85 ns |      0.584 ns |      0.386 ns |  0.56 |    0.00 |
| SkiaWithOurTolerance | Rect        | Thin   |        81.71 ns |      0.683 ns |      0.452 ns |  0.56 |    0.00 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **RoundedRect** | **Dashed** |     **4,491.06 ns** |     **31.715 ns** |     **20.977 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Dashed |    11,749.33 ns |    114.175 ns |     75.520 ns |  2.62 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Dashed |    11,820.63 ns |     64.084 ns |     42.387 ns |  2.63 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **RoundedRect** | **Round**  |       **887.42 ns** |      **6.978 ns** |      **4.152 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Round  |     1,123.55 ns |     20.211 ns |     13.368 ns |  1.27 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Round  |     1,117.49 ns |     30.585 ns |     20.230 ns |  1.26 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **RoundedRect** | **Thin**   |       **889.41 ns** |      **6.551 ns** |      **4.333 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Thin   |     1,113.56 ns |     19.503 ns |     12.900 ns |  1.25 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Thin   |     1,110.90 ns |     20.964 ns |     13.866 ns |  1.25 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Text32**      | **Dashed** |   **184,663.09 ns** |  **1,230.377 ns** |    **813.818 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Dashed |   280,715.25 ns |  3,284.905 ns |  1,954.794 ns |  1.52 |    0.01 |
| SkiaWithOurTolerance | Text32      | Dashed |   288,393.14 ns |  2,825.373 ns |  1,868.810 ns |  1.56 |    0.01 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Text32**      | **Round**  |    **91,560.88 ns** |    **605.933 ns** |    **400.787 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Round  |   123,124.48 ns |  2,685.282 ns |  1,776.148 ns |  1.34 |    0.02 |
| SkiaWithOurTolerance | Text32      | Round  |   132,307.98 ns |  2,867.183 ns |  1,896.464 ns |  1.45 |    0.02 |
|                      |             |        |                 |               |               |       |         |
| **Stroke**               | **Text32**      | **Thin**   |    **79,455.58 ns** |    **695.164 ns** |    **459.808 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Thin   |   107,194.01 ns |  2,493.093 ns |  1,649.027 ns |  1.35 |    0.02 |
| SkiaWithOurTolerance | Text32      | Thin   |   104,581.10 ns |  1,173.394 ns |    776.127 ns |  1.32 |    0.01 |

### StrokeView

| Method     | Path        | Style  | Mean            | Error         | StdDev        | Ratio |
|----------- |------------ |------- |----------------:|--------------:|--------------:|------:|
| **Everything** | **LargeChart**  | **Dashed** |  **6,918,182.1 ns** |  **50,021.51 ns** |  **33,086.13 ns** |  **1.00** |
| View       | LargeChart  | Dashed |    875,022.5 ns |   5,253.44 ns |   3,474.82 ns |  0.13 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeChart**  | **Solid**  |  **2,927,662.2 ns** | **167,241.59 ns** | **110,619.96 ns** |  **1.00** |
| View       | LargeChart  | Solid  |    689,311.1 ns |   2,770.19 ns |   1,648.50 ns |  0.24 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeCircle** | **Dashed** |  **1,222,315.0 ns** |   **5,644.90 ns** |   **3,359.19 ns** | **1.000** |
| View       | LargeCircle | Dashed |      2,689.2 ns |      16.56 ns |      10.95 ns | 0.002 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeCircle** | **Solid**  |     **48,953.1 ns** |     **304.23 ns** |     **201.23 ns** |  **1.00** |
| View       | LargeCircle | Solid  |        698.4 ns |       4.73 ns |       3.13 ns |  0.01 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeMap**    | **Dashed** | **53,220,527.1 ns** | **393,782.99 ns** | **260,463.07 ns** | **1.000** |
| View       | LargeMap    | Dashed |    360,523.0 ns |   2,848.18 ns |   1,883.89 ns | 0.007 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeMap**    | **Solid**  | **31,712,968.8 ns** | **368,495.36 ns** | **243,736.87 ns** |  **1.00** |
| View       | LargeMap    | Solid  |    347,185.0 ns |   2,301.28 ns |   1,369.45 ns |  0.01 |

### SvgPath

| Method    | Path     | Mean           | Error        | StdDev       | Ratio | RatioSD |
|---------- |--------- |---------------:|-------------:|-------------:|------:|--------:|
| **Parse**     | **Cubics**   |    **57,069.0 ns** |  **1,192.72 ns** |    **788.91 ns** |  **1.00** |    **0.00** |
| SkiaParse | Cubics   |    89,360.5 ns |    692.01 ns |    457.72 ns |  1.57 |    0.02 |
| Write     | Cubics   |   194,841.6 ns |  1,856.37 ns |    970.92 ns |  3.41 |    0.05 |
| SkiaWrite | Cubics   |   660,969.0 ns |  4,822.64 ns |  3,189.87 ns | 11.58 |    0.16 |
|           |          |                |              |              |       |         |
| **Parse**     | **Icon**     |       **558.4 ns** |      **3.72 ns** |      **2.46 ns** |  **1.00** |    **0.00** |
| SkiaParse | Icon     |       538.2 ns |      5.49 ns |      3.63 ns |  0.96 |    0.01 |
| Write     | Icon     |     2,326.1 ns |     30.96 ns |     16.19 ns |  4.17 |    0.03 |
| SkiaWrite | Icon     |     5,584.1 ns |     40.90 ns |     27.05 ns | 10.00 |    0.06 |
|           |          |                |              |              |       |         |
| **Parse**     | **Polyline** |   **188,256.2 ns** |  **3,515.26 ns** |  **2,325.13 ns** |  **1.00** |    **0.00** |
| SkiaParse | Polyline |   242,562.2 ns |  2,846.21 ns |  1,882.59 ns |  1.29 |    0.02 |
| Write     | Polyline |   707,957.3 ns |  5,206.56 ns |  3,443.82 ns |  3.76 |    0.05 |
| SkiaWrite | Polyline | 2,053,502.9 ns | 15,892.66 ns | 10,512.01 ns | 10.91 |    0.14 |
|           |          |                |              |              |       |         |
| **Parse**     | **Text32**   |    **46,113.6 ns** |    **623.15 ns** |    **412.18 ns** |  **1.00** |    **0.00** |
| SkiaParse | Text32   |    63,914.8 ns |    576.62 ns |    381.40 ns |  1.39 |    0.01 |
| Write     | Text32   |   141,801.2 ns |  1,901.33 ns |  1,257.61 ns |  3.08 |    0.04 |
| SkiaWrite | Text32   |   477,702.1 ns |  6,514.07 ns |  4,308.65 ns | 10.36 |    0.13 |

### TextAnalysis

| Method     | Language | Mean       | Error     | StdDev    |
|----------- |--------- |-----------:|----------:|----------:|
| **Properties** | **Arabic**   |  **1.0409 ns** | **0.0028 ns** | **0.0018 ns** |
| Clusters   | Arabic   |  0.6469 ns | 0.0055 ns | 0.0029 ns |
| Words      | Arabic   |  2.4779 ns | 0.0121 ns | 0.0072 ns |
| Lines      | Arabic   |  2.1250 ns | 0.0369 ns | 0.0220 ns |
| Scripts    | Arabic   |  0.9897 ns | 0.0094 ns | 0.0049 ns |
| Directions | Arabic   | 11.2196 ns | 0.0933 ns | 0.0617 ns |
| **Properties** | **English**  |  **1.0186 ns** | **0.0040 ns** | **0.0027 ns** |
| Clusters   | English  |  0.4902 ns | 0.0037 ns | 0.0025 ns |
| Words      | English  |  2.4551 ns | 0.0182 ns | 0.0109 ns |
| Lines      | English  |  1.2283 ns | 0.0295 ns | 0.0195 ns |
| Scripts    | English  |  0.7919 ns | 0.0059 ns | 0.0031 ns |
| Directions | English  |  0.2524 ns | 0.0017 ns | 0.0012 ns |
| **Properties** | **Japanese** |  **1.0394 ns** | **0.0037 ns** | **0.0025 ns** |
| Clusters   | Japanese |  0.4888 ns | 0.0028 ns | 0.0017 ns |
| Words      | Japanese |  2.1615 ns | 0.0251 ns | 0.0166 ns |
| Lines      | Japanese |  3.9410 ns | 0.1888 ns | 0.1249 ns |
| Scripts    | Japanese |  3.7078 ns | 0.0323 ns | 0.0192 ns |
| Directions | Japanese |  0.2523 ns | 0.0046 ns | 0.0031 ns |

### TextLayout

| Method             | Text     | Mean          | Error       | StdDev      | Gen0   | Gen1   | Allocated |
|------------------- |--------- |--------------:|------------:|------------:|-------:|-------:|----------:|
| **Build**              | **Arabic**   | **24,977.072 ns** | **247.4047 ns** | **147.2266 ns** | **4.4821** | **0.2490** |   **39064 B** |
| BuildThreeWidths   | Arabic   |  8,771.266 ns |  53.0601 ns |  31.5752 ns | 4.6589 | 0.4395 |   39187 B |
| MeasureThreeWidths | Arabic   |  3,381.178 ns |  78.4913 ns |  46.7089 ns |      - |      - |         - |
| HitTest            | Arabic   |     50.811 ns |   0.3042 ns |   0.2012 ns |      - |      - |         - |
| GetCaret           | Arabic   |     17.053 ns |   0.4177 ns |   0.2486 ns |      - |      - |         - |
| **Build**              | **English**  | **16,158.063 ns** | **123.9534 ns** |  **81.9875 ns** | **4.1774** | **0.3213** |   **35856 B** |
| BuildThreeWidths   | English  |  8,696.849 ns | 102.0495 ns |  60.7280 ns | 4.2867 | 0.2572 |   35979 B |
| MeasureThreeWidths | English  |  3,502.473 ns |  20.2049 ns |  13.3643 ns |      - |      - |         - |
| HitTest            | English  |     36.678 ns |   0.3100 ns |   0.1621 ns |      - |      - |         - |
| GetCaret           | English  |     18.028 ns |   1.5356 ns |   1.0157 ns |      - |      - |         - |
| **Build**              | **Fallback** | **58,053.527 ns** | **349.7182 ns** | **208.1117 ns** | **8.6806** | **1.1574** |   **76504 B** |
| BuildThreeWidths   | Fallback | 20,766.430 ns | 215.9291 ns | 142.8237 ns | 9.1667 | 1.4583 |   76792 B |
| MeasureThreeWidths | Fallback |  6,895.887 ns |  73.8804 ns |  48.8673 ns |      - |      - |         - |
| HitTest            | Fallback |     28.303 ns |   0.1783 ns |   0.1061 ns |      - |      - |         - |
| GetCaret           | Fallback |      7.200 ns |   0.0350 ns |   0.0231 ns |      - |      - |         - |
| **Build**              | **Label**    |    **488.558 ns** |   **4.3933 ns** |   **2.6144 ns** | **0.1510** |      **-** |    **1272 B** |
| BuildThreeWidths   | Label    |    228.945 ns |   2.9225 ns |   1.9331 ns | 0.1343 |      - |    1128 B |
| MeasureThreeWidths | Label    |     85.627 ns |   0.7260 ns |   0.4802 ns |      - |      - |         - |
| HitTest            | Label    |     17.166 ns |   0.1292 ns |   0.0769 ns |      - |      - |         - |
| GetCaret           | Label    |      7.172 ns |   0.0986 ns |   0.0587 ns |      - |      - |         - |

### TextShaping

| Method | Script     | Mean       | Error     | StdDev    | Gen0   | Allocated |
|------- |----------- |-----------:|----------:|----------:|-------:|----------:|
| **Shape**  | **Arabic**     | **108.855 ns** | **2.1640 ns** | **1.2878 ns** | **0.0042** |      **40 B** |
| Cached | Arabic     |   1.608 ns | 0.0139 ns | 0.0073 ns |      - |         - |
| **Shape**  | **Devanagari** | **336.214 ns** | **4.2677 ns** | **2.5396 ns** | **0.0031** |      **31 B** |
| Cached | Devanagari |   1.573 ns | 0.0257 ns | 0.0135 ns |      - |         - |
| **Shape**  | **Japanese**   |  **31.574 ns** | **0.1600 ns** | **0.0952 ns** | **0.0041** |      **36 B** |
| Cached | Japanese   |   1.507 ns | 0.0174 ns | 0.0115 ns |      - |         - |
| **Shape**  | **Latin**      |  **51.523 ns** | **0.8529 ns** | **0.5641 ns** | **0.0040** |      **35 B** |
| Cached | Latin      |   1.351 ns | 0.0145 ns | 0.0096 ns |      - |         - |

### Tile

| Method      | Path           | Mean            | Error         | StdDev        | Ratio | Allocated | Alloc Ratio |
|------------ |--------------- |----------------:|--------------:|--------------:|------:|----------:|------------:|
| **Tile**        | **Circle**         |       **834.84 ns** |      **5.771 ns** |      **3.817 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Circle         |       185.48 ns |      3.544 ns |      2.344 ns |  0.22 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Cubics**         | **4,343,269.28 ns** | **32,487.691 ns** | **21,488.596 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Cubics         |   204,759.11 ns |  1,454.657 ns |    962.166 ns |  0.05 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **DashesInPart**   |   **140,634.63 ns** |  **1,038.256 ns** |    **686.742 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | DashesInPart   |     6,070.42 ns |     58.864 ns |     35.029 ns |  0.04 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Mix**            |   **336,858.91 ns** |  **1,187.154 ns** |    **785.229 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Mix            |    24,612.50 ns |    220.752 ns |    146.014 ns |  0.07 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Polyline**       |   **121,248.16 ns** |    **675.095 ns** |    **446.534 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Polyline       |     6,039.86 ns |     50.972 ns |     33.715 ns |  0.05 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **PolylineInPart** |   **141,457.72 ns** |    **616.748 ns** |    **367.017 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | PolylineInPart |     6,043.26 ns |     78.029 ns |     51.611 ns |  0.04 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star192**        |     **2,603.57 ns** |     **19.943 ns** |     **11.868 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star192        |        27.88 ns |      0.162 ns |      0.107 ns |  0.01 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star48**         |       **385.14 ns** |      **3.865 ns** |      **2.556 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star48         |        27.93 ns |      0.160 ns |      0.095 ns |  0.07 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star768**        |    **10,089.39 ns** |     **57.133 ns** |     **37.790 ns** | **1.000** |         **-** |          **NA** |
| FlattenOnly | Star768        |        27.98 ns |      0.155 ns |      0.103 ns | 0.003 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Text32**         |    **27,117.75 ns** |    **171.854 ns** |    **113.671 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Text32         |    12,530.34 ns |     52.643 ns |     27.533 ns |  0.46 |         - |          NA |

### Video

| Method                           | Mean       | Error     | StdDev   | Allocated |
|--------------------------------- |-----------:|----------:|---------:|----------:|
| NV12                             |   947.5 μs |   3.23 μs |  1.92 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | 3,186.1 μs |  17.87 μs | 11.82 μs |         - |
| I420                             |   941.8 μs |   3.45 μs |  2.28 μs |         - |
| P010                             | 1,237.6 μs |  10.70 μs |  7.08 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | 8,636.3 μs | 109.25 μs | 65.01 μs |         - |

### VisibleImages

| Method | Scene     | Mean        | Error     | StdDev   | Allocated |
|------- |---------- |------------:|----------:|---------:|----------:|
| **Find**   | **Dashboard** |    **19.33 ns** |  **0.539 ns** | **0.282 ns** |         **-** |
| **Find**   | **Page**      |    **19.17 ns** |  **0.089 ns** | **0.046 ns** |         **-** |
| **Find**   | **Web shop**  | **2,494.77 ns** | **14.225 ns** | **9.409 ns** |         **-** |

## Apple M4 Pro

Apple M4 Pro, a GPU that shares the memory of the processor, driver KosmicKrisp vulkan-sdk-1.4.370, Vulkan 1.4.370.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.0106 (0.0104 to 0.0107) | 0.0076 (0.0075 to 0.0076) |
| 20 ms | 0.0105 (0.0104 to 0.0105) | 0.0076 (0.0075 to 0.0076) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.0102 (0.0097 to 0.0103) | **1.0** | 0.0075 (0.0075 to 0.0076) | **1.0** |
| The least, sRGB numbers | 0.0089 (0.0087 to 0.0092) | **1.0** | 0.0071 (0.0071 to 0.0071) | **1.0** |
| XenoAtom | 0.0123 (0.0104 to 0.0130) | **1.2** | 0.0109 (0.0108 to 0.0109) | **1.4** |
| XenoAtom, no depth | 0.0120 (0.0110 to 0.0138) | **1.2** | 0.0108 (0.0107 to 0.0109) | **1.4** |
| XenoAtom, sRGB numbers | 0.0112 (0.0102 to 0.0115) | **1.3** | 0.0101 (0.0100 to 0.0102) | **1.4** |
| Skia Ganesh | 0.0044 (0.0017 to 0.0093) | **0.5** | 0.0072 (0.0071 to 0.0074) | **1.0** |
| Skia Graphite, 4 samples | 0.0054 (0.0043 to 0.0062) | **0.6** | 0.0060 (0.0059 to 0.0062) | **0.8** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0102 (0.0097 to 0.0103) / 0.0075 (0.0075 to 0.0076) | 0.0089 (0.0087 to 0.0092) / 0.0071 (0.0071 to 0.0071) | 0.0123 (0.0104 to 0.0130) / 0.0109 (0.0108 to 0.0109) | 0.0120 (0.0110 to 0.0138) / 0.0108 (0.0107 to 0.0109) | 0.0112 (0.0102 to 0.0115) / 0.0101 (0.0100 to 0.0102) | 0.0044 (0.0017 to 0.0093) / 0.0072 (0.0071 to 0.0074) | 0.0054 (0.0043 to 0.0062) / 0.0060 (0.0059 to 0.0062) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0199 (0.0191 to 0.0207) / 0.0191 (0.0190 to 0.0191) | 0.0197 (0.0185 to 0.0208) / 0.0190 (0.0189 to 0.0190) | 0.0292 (0.0285 to 0.0294) / 0.0292 (0.0291 to 0.0292) | 0.0078 (0.0039 to 0.0083) / 0.0074 (0.0074 to 0.0075) | 0.0342 (0.0291 to 0.0350) / 0.0319 (0.0317 to 0.0319) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0315 (0.0292 to 0.0322) / 0.0308 (0.0308 to 0.0309) | 0.0316 (0.0308 to 0.0320) / 0.0308 (0.0308 to 0.0309) | 0.0169 (0.0163 to 0.0176) / 0.0173 (0.0173 to 0.0173) | 0.0090 (0.0048 to 0.0121) / 0.0074 (0.0072 to 0.0076) | 0.0316 (0.0282 to 0.0330) / 0.0318 (0.0318 to 0.0321) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0200 (0.0189 to 0.0214) / 0.0191 (0.0191 to 0.0191) | 0.0185 (0.0176 to 0.0192) / 0.0191 (0.0190 to 0.0191) | 0.0298 (0.0289 to 0.0308) / 0.0292 (0.0291 to 0.0292) | 0.0084 (0.0076 to 0.0090) / 0.0074 (0.0072 to 0.0075) | 0.0317 (0.0283 to 0.0323) / 0.0318 (0.0317 to 0.0319) |
| Alpha 0.5: linear, 2 colors, Oklch |  |  | 0.0259 (0.0249 to 0.0265) / 0.0264 (0.0264 to 0.0265) | 0.0268 (0.0244 to 0.0274) / 0.0264 (0.0264 to 0.0264) | 0.0296 (0.0280 to 0.0302) / 0.0292 (0.0291 to 0.0293) | 0.0067 (0.0059 to 0.0126) / 0.0074 (0.0073 to 0.0076) | 0.0310 (0.0293 to 0.0317) / 0.0319 (0.0317 to 0.0320) |
| Alpha 0.5: linear, 2 colors, Lab |  |  | 0.0201 (0.0177 to 0.0216) / 0.0191 (0.0190 to 0.0192) | 0.0190 (0.0181 to 0.0199) / 0.0190 (0.0189 to 0.0190) | 0.0320 (0.0308 to 0.0322) / 0.0310 (0.0309 to 0.0310) | 0.0064 (0.0035 to 0.0092) / 0.0076 (0.0073 to 0.0077) | 0.0312 (0.0283 to 0.0319) / 0.0318 (0.0317 to 0.0320) |
| Alpha 0.5: linear, 2 colors, Lch |  |  | 0.0262 (0.0247 to 0.0270) / 0.0264 (0.0264 to 0.0264) | 0.0258 (0.0257 to 0.0266) / 0.0264 (0.0264 to 0.0265) | 0.0313 (0.0299 to 0.0325) / 0.0309 (0.0309 to 0.0309) | 0.0110 (0.0060 to 0.0121) / 0.0074 (0.0073 to 0.0074) | 0.0307 (0.0304 to 0.0368) / 0.0318 (0.0317 to 0.0320) |
| Alpha 0.5: linear, 2 colors, Hsl |  |  | 0.0308 (0.0298 to 0.0327) / 0.0308 (0.0308 to 0.0309) | 0.0314 (0.0310 to 0.0321) / 0.0309 (0.0308 to 0.0309) | 0.0242 (0.0238 to 0.0251) / 0.0246 (0.0245 to 0.0247) | 0.0063 (0.0046 to 0.0088) / 0.0075 (0.0074 to 0.0075) | 0.0313 (0.0305 to 0.0319) / 0.0319 (0.0317 to 0.0319) |
| Alpha 0.5: linear, 2 colors, Hwb |  |  | 0.0320 (0.0301 to 0.0324) / 0.0309 (0.0308 to 0.0309) | 0.0311 (0.0298 to 0.0321) / 0.0308 (0.0307 to 0.0309) | 0.0248 (0.0243 to 0.0253) / 0.0246 (0.0245 to 0.0247) | 0.0078 (0.0059 to 0.0089) / 0.0074 (0.0074 to 0.0074) | 0.0322 (0.0272 to 0.0347) / 0.0318 (0.0317 to 0.0320) |
| Alpha 0.5: linear, 2 colors, DisplayP3 |  |  | 0.0266 (0.0241 to 0.0278) / 0.0264 (0.0264 to 0.0265) | 0.0267 (0.0254 to 0.0268) / 0.0264 (0.0264 to 0.0265) | 0.0296 (0.0287 to 0.0312) / 0.0291 (0.0291 to 0.0292) | 0.0075 (0.0052 to 0.0100) / 0.0075 (0.0074 to 0.0076) | 0.0324 (0.0302 to 0.0346) / 0.0318 (0.0316 to 0.0320) |
| Alpha 0.5: linear, 2 colors, A98Rgb |  |  | 0.0263 (0.0251 to 0.0275) / 0.0264 (0.0264 to 0.0265) | 0.0265 (0.0246 to 0.0276) / 0.0264 (0.0264 to 0.0265) | 0.0287 (0.0283 to 0.0292) / 0.0291 (0.0291 to 0.0292) | 0.0074 (0.0054 to 0.0094) / 0.0074 (0.0073 to 0.0074) | 0.0306 (0.0280 to 0.0320) / 0.0319 (0.0317 to 0.0320) |
| Alpha 0.5: linear, 2 colors, ProPhotoRgb |  |  | 0.0266 (0.0256 to 0.0272) / 0.0264 (0.0264 to 0.0265) | 0.0270 (0.0268 to 0.0273) / 0.0264 (0.0264 to 0.0264) | 0.0303 (0.0279 to 0.0308) / 0.0292 (0.0291 to 0.0292) | 0.0078 (0.0053 to 0.0091) / 0.0074 (0.0074 to 0.0075) | 0.0311 (0.0286 to 0.0324) / 0.0317 (0.0317 to 0.0319) |
| Alpha 0.5: linear, 2 colors, Rec2020 |  |  | 0.0261 (0.0247 to 0.0277) / 0.0264 (0.0263 to 0.0264) | 0.0260 (0.0254 to 0.0274) / 0.0264 (0.0263 to 0.0265) | 0.0294 (0.0285 to 0.0303) / 0.0292 (0.0291 to 0.0293) | 0.0075 (0.0068 to 0.0086) / 0.0074 (0.0072 to 0.0075) | 0.0307 (0.0285 to 0.0342) / 0.0319 (0.0316 to 0.0320) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0169 (0.0145 to 0.0180) / 0.0167 (0.0167 to 0.0168) | 0.0173 (0.0165 to 0.0177) / 0.0166 (0.0166 to 0.0167) | 0.0234 (0.0222 to 0.0241) / 0.0235 (0.0235 to 0.0236) | 0.0054 (0.0024 to 0.0106) / 0.0102 (0.0100 to 0.0104) | 0.0307 (0.0276 to 0.0374) / 0.0333 (0.0331 to 0.0335) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0263 (0.0242 to 0.0274) / 0.0259 (0.0259 to 0.0260) | 0.0259 (0.0243 to 0.0261) / 0.0259 (0.0259 to 0.0260) | 0.0308 (0.0286 to 0.0324) / 0.0299 (0.0299 to 0.0299) | 0.0111 (0.0093 to 0.0131) / 0.0111 (0.0111 to 0.0112) | 0.0394 (0.0360 to 0.0409) / 0.0392 (0.0391 to 0.0394) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0322 (0.0319 to 0.0329) / 0.0327 (0.0327 to 0.0327) | 0.0325 (0.0307 to 0.0337) / 0.0326 (0.0326 to 0.0327) | 0.0354 (0.0350 to 0.0361) / 0.0359 (0.0358 to 0.0359) | 0.0136 (0.0106 to 0.0143) / 0.0136 (0.0136 to 0.0137) | 0.0473 (0.0446 to 0.0505) / 0.0483 (0.0483 to 0.0484) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0192 (0.0177 to 0.0204) / 0.0182 (0.0181 to 0.0183) | 0.0192 (0.0189 to 0.0200) / 0.0183 (0.0181 to 0.0183) | 0.0201 (0.0190 to 0.0209) / 0.0197 (0.0197 to 0.0198) | 0.0060 (0.0048 to 0.0081) / 0.0084 (0.0083 to 0.0085) | 0.0314 (0.0302 to 0.0336) / 0.0337 (0.0336 to 0.0337) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0357 (0.0341 to 0.0363) / 0.0360 (0.0359 to 0.0360) | 0.0358 (0.0353 to 0.0370) / 0.0360 (0.0359 to 0.0360) | 0.0397 (0.0387 to 0.0399) / 0.0382 (0.0381 to 0.0383) | 0.0174 (0.0154 to 0.0202) / 0.0187 (0.0186 to 0.0189) | 0.0542 (0.0503 to 0.0574) / 0.0554 (0.0553 to 0.0556) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0313 (0.0309 to 0.0330) / 0.0324 (0.0324 to 0.0324) | 0.0323 (0.0299 to 0.0329) / 0.0324 (0.0323 to 0.0325) | 0.0464 (0.0451 to 0.0477) / 0.0459 (0.0459 to 0.0459) | 0.0280 (0.0255 to 0.0322) / 0.0266 (0.0264 to 0.0267) | 0.0470 (0.0461 to 0.0491) / 0.0477 (0.0475 to 0.0478) |
| Alpha 0.5: image, with its own size |  |  | 0.0237 (0.0232 to 0.0243) / 0.0140 (0.0139 to 0.0141) | 0.0205 (0.0191 to 0.0213) / 0.0142 (0.0142 to 0.0142) | 0.0270 (0.0262 to 0.0280) / 0.0213 (0.0213 to 0.0214) | 0.0100 (0.0094 to 0.0154) / 0.0095 (0.0092 to 0.0097) | 0.0127 (0.0114 to 0.0134) / 0.0106 (0.0105 to 0.0108) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0178 (0.0165 to 0.0183) / 0.0168 (0.0168 to 0.0168) | 0.0175 (0.0157 to 0.0191) / 0.0168 (0.0167 to 0.0169) | 0.0261 (0.0233 to 0.0265) / 0.0250 (0.0249 to 0.0251) | 0.0104 (0.0097 to 0.0123) / 0.0095 (0.0093 to 0.0096) | 0.0100 (0.0088 to 0.0130) / 0.0108 (0.0106 to 0.0108) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0507 (0.0490 to 0.0517) / 0.0235 (0.0233 to 0.0235) | 0.0477 (0.0469 to 0.0485) / 0.0236 (0.0236 to 0.0237) | 0.0501 (0.0500 to 0.0529) / 0.0319 (0.0319 to 0.0320) | 0.0164 (0.0149 to 0.0175) / 0.0083 (0.0081 to 0.0085) | 0.0167 (0.0164 to 0.0185) / 0.0109 (0.0108 to 0.0109) |
| Opaque: one color |  |  | 0.0024 (0.0011 to 0.0033) / 0.0006 (0.0005 to 0.0007) | -0.0006 (-0.0021 to 0.0006) / 0.0109 (0.0109 to 0.0110) | 0.0015 (0.0002 to 0.0017) / 0.0006 (0.0006 to 0.0007) | -0.0026 (-0.0051 to -0.0015) / 0.0000 (-0.0002 to 0.0001) | -0.0004 (-0.0013 to 0.0022) / -0.0000 (-0.0002 to 0.0002) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0275 (0.0267 to 0.0286) / 0.0003 (0.0003 to 0.0004) | 0.0191 (0.0167 to 0.0204) / 0.0191 (0.0190 to 0.0191) | 0.0361 (0.0348 to 0.0376) / 0.0003 (0.0003 to 0.0003) | 0.0054 (0.0034 to 0.0085) / 0.0072 (0.0071 to 0.0074) | 0.0258 (0.0239 to 0.0303) / 0.0000 (-0.0001 to 0.0002) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0376 (0.0357 to 0.0381) / 0.0003 (0.0003 to 0.0003) | 0.0314 (0.0289 to 0.0323) / 0.0308 (0.0308 to 0.0309) | 0.0263 (0.0258 to 0.0267) / 0.0003 (0.0003 to 0.0003) | 0.0074 (0.0059 to 0.0083) / 0.0072 (0.0071 to 0.0072) | 0.0278 (0.0244 to 0.0286) / -0.0000 (-0.0001 to 0.0001) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0285 (0.0280 to 0.0287) / 0.0003 (0.0003 to 0.0003) | 0.0193 (0.0190 to 0.0203) / 0.0191 (0.0190 to 0.0191) | 0.0352 (0.0341 to 0.0355) / 0.0003 (0.0003 to 0.0003) | 0.0075 (0.0074 to 0.0094) / 0.0071 (0.0069 to 0.0071) | 0.0278 (0.0267 to 0.0306) / -0.0001 (-0.0002 to 0.0000) |
| Opaque: linear, 2 colors, Oklch |  |  | 0.0333 (0.0329 to 0.0339) / 0.0003 (0.0003 to 0.0003) | 0.0272 (0.0271 to 0.0277) / 0.0264 (0.0264 to 0.0264) | 0.0343 (0.0340 to 0.0355) / 0.0003 (0.0002 to 0.0003) | 0.0059 (0.0053 to 0.0073) / 0.0072 (0.0071 to 0.0072) | 0.0279 (0.0278 to 0.0284) / 0.0000 (-0.0002 to 0.0000) |
| Opaque: linear, 2 colors, Lab |  |  | 0.0281 (0.0267 to 0.0286) / 0.0003 (0.0003 to 0.0003) | 0.0192 (0.0184 to 0.0203) / 0.0190 (0.0190 to 0.0191) | 0.0384 (0.0372 to 0.0389) / 0.0003 (0.0003 to 0.0003) | 0.0076 (0.0052 to 0.0094) / 0.0071 (0.0068 to 0.0072) | 0.0265 (0.0246 to 0.0317) / 0.0001 (-0.0002 to 0.0002) |
| Opaque: linear, 2 colors, Lch |  |  | 0.0341 (0.0325 to 0.0348) / 0.0003 (0.0002 to 0.0003) | 0.0268 (0.0251 to 0.0272) / 0.0264 (0.0264 to 0.0265) | 0.0386 (0.0367 to 0.0388) / 0.0003 (0.0002 to 0.0003) | 0.0078 (0.0065 to 0.0085) / 0.0071 (0.0070 to 0.0072) | 0.0278 (0.0267 to 0.0291) / -0.0000 (-0.0001 to 0.0001) |
| Opaque: linear, 2 colors, Hsl |  |  | 0.0366 (0.0353 to 0.0376) / 0.0003 (0.0003 to 0.0003) | 0.0307 (0.0292 to 0.0322) / 0.0309 (0.0308 to 0.0309) | 0.0309 (0.0306 to 0.0316) / 0.0003 (0.0003 to 0.0003) | 0.0073 (0.0057 to 0.0100) / 0.0071 (0.0070 to 0.0071) | 0.0260 (0.0239 to 0.0285) / -0.0000 (-0.0001 to 0.0002) |
| Opaque: linear, 2 colors, Hwb |  |  | 0.0364 (0.0356 to 0.0374) / 0.0003 (0.0003 to 0.0004) | 0.0313 (0.0307 to 0.0316) / 0.0308 (0.0308 to 0.0308) | 0.0305 (0.0287 to 0.0310) / 0.0003 (0.0002 to 0.0004) | 0.0086 (0.0053 to 0.0099) / 0.0071 (0.0069 to 0.0072) | 0.0277 (0.0248 to 0.0314) / -0.0001 (-0.0002 to 0.0001) |
| Opaque: linear, 2 colors, DisplayP3 |  |  | 0.0328 (0.0319 to 0.0345) / 0.0003 (0.0003 to 0.0004) | 0.0257 (0.0244 to 0.0266) / 0.0264 (0.0264 to 0.0265) | 0.0336 (0.0326 to 0.0339) / 0.0003 (0.0003 to 0.0004) | 0.0049 (0.0031 to 0.0076) / 0.0072 (0.0071 to 0.0073) | 0.0280 (0.0276 to 0.0305) / 0.0001 (-0.0000 to 0.0001) |
| Opaque: linear, 2 colors, A98Rgb |  |  | 0.0345 (0.0340 to 0.0350) / 0.0003 (0.0003 to 0.0003) | 0.0272 (0.0260 to 0.0276) / 0.0264 (0.0264 to 0.0264) | 0.0343 (0.0334 to 0.0348) / 0.0003 (0.0003 to 0.0004) | 0.0070 (0.0045 to 0.0090) / 0.0072 (0.0070 to 0.0073) | 0.0283 (0.0271 to 0.0324) / 0.0000 (-0.0002 to 0.0001) |
| Opaque: linear, 2 colors, ProPhotoRgb |  |  | 0.0329 (0.0309 to 0.0344) / 0.0003 (0.0003 to 0.0004) | 0.0262 (0.0248 to 0.0274) / 0.0265 (0.0264 to 0.0265) | 0.0364 (0.0357 to 0.0370) / 0.0003 (0.0002 to 0.0003) | 0.0073 (0.0066 to 0.0094) / 0.0071 (0.0071 to 0.0072) | 0.0268 (0.0233 to 0.0278) / 0.0000 (-0.0000 to 0.0001) |
| Opaque: linear, 2 colors, Rec2020 |  |  | 0.0336 (0.0316 to 0.0345) / 0.0003 (0.0003 to 0.0004) | 0.0266 (0.0259 to 0.0278) / 0.0264 (0.0264 to 0.0266) | 0.0337 (0.0322 to 0.0351) / 0.0003 (0.0002 to 0.0004) | 0.0089 (0.0042 to 0.0096) / 0.0071 (0.0070 to 0.0072) | 0.0270 (0.0245 to 0.0283) / 0.0000 (0.0000 to 0.0002) |
| Opaque: linear, 2 stops |  |  | 0.0263 (0.0257 to 0.0267) / 0.0003 (0.0002 to 0.0003) | 0.0168 (0.0158 to 0.0181) / 0.0167 (0.0166 to 0.0167) | 0.0307 (0.0294 to 0.0316) / 0.0003 (0.0002 to 0.0003) | 0.0087 (0.0065 to 0.0131) / 0.0098 (0.0097 to 0.0099) | 0.0295 (0.0276 to 0.0330) / 0.0001 (-0.0000 to 0.0001) |
| Opaque: linear, 8 stops |  |  | 0.0336 (0.0319 to 0.0341) / 0.0003 (0.0003 to 0.0003) | 0.0259 (0.0252 to 0.0266) / 0.0259 (0.0259 to 0.0259) | 0.0356 (0.0352 to 0.0364) / 0.0003 (0.0003 to 0.0003) | 0.0098 (0.0091 to 0.0112) / 0.0109 (0.0109 to 0.0110) | 0.0359 (0.0337 to 0.0378) / 0.0000 (-0.0001 to 0.0000) |
| Opaque: radial, 8 stops |  |  | 0.0380 (0.0359 to 0.0384) / 0.0003 (0.0002 to 0.0004) | 0.0305 (0.0300 to 0.0316) / 0.0327 (0.0326 to 0.0327) | 0.0389 (0.0370 to 0.0396) / 0.0003 (0.0003 to 0.0004) | 0.0110 (0.0084 to 0.0145) / 0.0135 (0.0133 to 0.0137) | 0.0455 (0.0400 to 0.0463) / -0.0000 (-0.0002 to 0.0002) |
| Opaque: two circles, 8 stops |  |  | 0.0184 (0.0171 to 0.0193) / 0.0182 (0.0182 to 0.0183) | 0.0184 (0.0180 to 0.0196) / 0.0182 (0.0181 to 0.0182) | 0.0194 (0.0183 to 0.0199) / 0.0198 (0.0197 to 0.0198) | 0.0071 (0.0026 to 0.0092) / 0.0083 (0.0082 to 0.0086) | 0.0309 (0.0304 to 0.0353) / 0.0337 (0.0335 to 0.0338) |
| Opaque: sweep, 8 stops |  |  | 0.0419 (0.0396 to 0.0422) / 0.0003 (0.0003 to 0.0004) | 0.0362 (0.0354 to 0.0370) / 0.0360 (0.0359 to 0.0361) | 0.0424 (0.0403 to 0.0436) / 0.0003 (0.0003 to 0.0004) | 0.0155 (0.0144 to 0.0189) / 0.0185 (0.0184 to 0.0187) | 0.0521 (0.0490 to 0.0559) / -0.0000 (-0.0002 to 0.0002) |
| Opaque: linear, 256 stops |  |  | 0.0386 (0.0375 to 0.0387) / 0.0003 (0.0002 to 0.0003) | 0.0330 (0.0327 to 0.0336) / 0.0325 (0.0323 to 0.0325) | 0.0521 (0.0513 to 0.0527) / 0.0003 (0.0002 to 0.0004) | 0.0277 (0.0264 to 0.0305) / 0.0266 (0.0265 to 0.0268) | 0.0451 (0.0444 to 0.0472) / -0.0000 (-0.0001 to 0.0002) |
| Opaque: image, with its own size |  |  | 0.0274 (0.0269 to 0.0286) / 0.0003 (0.0003 to 0.0003) | 0.0203 (0.0201 to 0.0212) / 0.0142 (0.0141 to 0.0142) | 0.0342 (0.0340 to 0.0354) / 0.0003 (0.0002 to 0.0003) | 0.0109 (0.0101 to 0.0139) / 0.0064 (0.0064 to 0.0066) | 0.0100 (0.0088 to 0.0109) / -0.0000 (-0.0002 to 0.0001) |
| Opaque: image, enlarged 3 times |  |  | 0.0525 (0.0517 to 0.0538) / 0.0003 (0.0003 to 0.0003) | 0.0184 (0.0181 to 0.0197) / 0.0168 (0.0168 to 0.0168) | 0.0577 (0.0570 to 0.0593) / 0.0003 (0.0002 to 0.0003) | 0.0090 (0.0040 to 0.0115) / 0.0065 (0.0064 to 0.0066) | 0.0079 (0.0062 to 0.0123) / -0.0001 (-0.0001 to -0.0000) |
| Opaque: image, reduced to 2/3 |  |  | 0.0884 (0.0882 to 0.0891) / 0.0003 (0.0003 to 0.0003) | 0.0492 (0.0471 to 0.0507) / 0.0235 (0.0234 to 0.0236) | 0.0952 (0.0935 to 0.0956) / 0.0003 (0.0002 to 0.0003) | 0.0180 (0.0150 to 0.0200) / 0.0083 (0.0082 to 0.0084) | 0.0162 (0.0142 to 0.0190) / -0.0001 (-0.0001 to -0.0001) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.137 (0.135 to 0.143) | 0.138 (0.131 to 0.141) | 0.136 (0.133 to 0.138) | 0.137 (0.125 to 0.148) | 0.135 (0.128 to 0.140) | 0.137 (0.135 to 0.143) |
| Nothing | the place | 0.136 (0.134 to 0.138), 95 %: 0.167 | 0.135 (0.131 to 0.142), 95 %: 0.152 | 0.136 (0.131 to 0.145), 95 %: 0.158 | 0.137 (0.126 to 0.141), 95 %: 0.145 | 0.136 (0.130 to 0.139), 95 %: 0.154 | 0.132 (0.118 to 0.139), 95 %: 0.163 |
| Nothing | all | 0.135 (0.132 to 0.142) | 0.138 (0.131 to 0.145) | 0.138 (0.129 to 0.141) | 0.138 (0.132 to 0.139) | 0.136 (0.125 to 0.138) | 0.138 (0.135 to 0.139) |
| Nothing | first frame | 0.135 (0.134 to 0.142) | 0.137 (0.132 to 0.139) | 0.135 (0.132 to 0.136) | 0.134 (0.128 to 0.141) | 0.138 (0.137 to 0.140) | 0.132 (0.117 to 0.141) |
| Dashboard | nothing | 0.314 (0.310 to 0.317) | 0.353 (0.348 to 0.360) | 0.315 (0.305 to 0.318) | 0.389 (0.382 to 0.397) | 0.429 (0.417 to 0.436) | 1.195 (1.012 to 1.223) |
| Dashboard | the place | 0.274 (0.234 to 0.321), 95 %: 0.322 | 0.319 (0.264 to 0.356), 95 %: 0.358 | 0.271 (0.235 to 0.311), 95 %: 0.314 | 0.358 (0.274 to 0.388), 95 %: 0.396 | 0.373 (0.305 to 0.424), 95 %: 0.434 | 1.024 (0.294 to 1.197), 95 %: 1.197 |
| Dashboard | all | 0.531 (0.526 to 0.535) | 0.622 (0.605 to 0.635) | 0.530 (0.523 to 0.538) | 1.061 (0.978 to 1.100) | 0.464 (0.445 to 0.469) | 1.173 (1.134 to 1.194) |
| Dashboard | first frame | 0.482 (0.480 to 0.484) | 0.523 (0.522 to 0.526) | 0.484 (0.481 to 0.494) | 1.162 (0.470 to 1.193) | 0.436 (0.419 to 0.436) | 1.181 (1.074 to 1.233) |
| List | nothing | 0.291 (0.278 to 0.297) | 0.564 (0.558 to 0.576) | 0.295 (0.292 to 0.300) | 0.308 (0.301 to 0.310) | 0.391 (0.390 to 0.398) | 0.328 (0.320 to 0.331) |
| List | the place | 0.285 (0.273 to 0.294), 95 %: 0.298 | 0.564 (0.561 to 0.570), 95 %: 0.658 | 0.283 (0.275 to 0.292), 95 %: 0.298 | 0.303 (0.299 to 0.320), 95 %: 0.344 | 0.400 (0.387 to 0.403), 95 %: 0.415 | 0.310 (0.302 to 0.318), 95 %: 0.348 |
| List | all | 0.373 (0.360 to 0.386) | 0.757 (0.736 to 0.779) | 0.384 (0.381 to 0.394) | 0.339 (0.329 to 0.356) | 0.484 (0.480 to 0.496) | 0.350 (0.336 to 0.372) |
| List | first frame | 0.326 (0.322 to 0.332) | 0.602 (0.591 to 0.612) | 0.329 (0.325 to 0.332) | 0.309 (0.309 to 0.331) | 0.401 (0.384 to 0.877) | 0.342 (0.326 to 0.409) |
| Icons | nothing | 0.299 (0.295 to 0.304) | 0.294 (0.292 to 0.300) | 0.301 (0.295 to 0.305) | 0.619 (0.617 to 0.621) | 0.472 (0.447 to 0.477) | 0.272 (0.262 to 0.312) |
| Icons | the place | 0.252 (0.225 to 0.288), 95 %: 0.296 | 0.247 (0.222 to 0.285), 95 %: 0.287 | 0.257 (0.215 to 0.287), 95 %: 0.292 | 0.550 (0.286 to 0.609), 95 %: 0.609 | 0.436 (0.257 to 0.459), 95 %: 0.466 | 0.255 (0.244 to 0.268), 95 %: 0.281 |
| Icons | all | 0.746 (0.739 to 0.765) | 0.811 (0.795 to 0.814) | 0.759 (0.751 to 0.773) | 0.630 (0.625 to 0.634) | 0.509 (0.497 to 0.514) | 1.072 (1.059 to 1.104) |
| Icons | first frame | 0.689 (0.677 to 0.691) | 0.685 (0.679 to 0.690) | 0.689 (0.685 to 0.698) | 0.626 (0.625 to 0.634) | 0.473 (0.470 to 0.489) | 0.274 (0.252 to 0.288) |
| Map | nothing | 0.619 (0.609 to 0.621) | 0.704 (0.696 to 0.707) | 0.628 (0.623 to 0.635) | 2.113 (2.069 to 2.231) | 0.532 (0.529 to 0.555) | 2.783 (2.765 to 2.799) |
| Map | the place | 0.665 (0.547 to 0.692), 95 %: 0.750 | 0.757 (0.632 to 0.848), 95 %: 0.852 | 0.674 (0.560 to 0.757), 95 %: 0.759 | 2.064 (1.973 to 2.109), 95 %: 2.176 | 0.521 (0.424 to 0.530), 95 %: 0.546 | 4.368 (3.487 to 4.766), 95 %: 4.934 |
| Map | all | 1.015 (1.001 to 1.031) | 1.193 (1.190 to 1.212) | 1.022 (1.020 to 1.038) | 6.596 (6.488 to 7.116) | 0.564 (0.554 to 0.701) | 6.391 (5.142 to 6.986) |
| Map | first frame | 0.980 (0.976 to 0.994) | 1.122 (1.117 to 1.144) | 0.999 (0.992 to 1.011) | 4.554 (3.940 to 5.108) | 1.108 (1.041 to 1.134) | 4.490 (4.039 to 4.760) |
| Moving shapes | nothing | 0.435 (0.420 to 0.463) | 0.431 (0.427 to 0.441) | 0.433 (0.430 to 0.438) | 0.623 (0.607 to 1.119) | 1.028 (0.997 to 1.593) | 1.375 (1.273 to 1.493) |
| Moving shapes | the place | 0.430 (0.419 to 0.433), 95 %: 0.437 | 0.433 (0.427 to 0.435), 95 %: 0.445 | 0.434 (0.430 to 0.440), 95 %: 0.443 | 1.273 (1.248 to 1.306), 95 %: 1.350 | 1.567 (1.018 to 1.674), 95 %: 1.685 | 1.337 (0.917 to 1.405), 95 %: 1.436 |
| Moving shapes | what moves | 0.619 (0.619 to 0.622) | 0.624 (0.620 to 0.634) | 0.630 (0.623 to 0.632) | 1.415 (1.403 to 1.507) | 1.634 (1.039 to 1.687) | 1.436 (0.844 to 1.458) |
| Moving shapes | first frame | 0.522 (0.519 to 0.563) | 0.525 (0.524 to 0.526) | 0.528 (0.517 to 0.533) | 0.629 (0.619 to 0.648) | 1.607 (1.015 to 1.699) | 1.364 (0.826 to 1.388) |
| Mixed shapes | what moves | 1.043 (1.035 to 1.047) | 1.181 (1.179 to 1.188) | 1.056 (1.051 to 1.060) | 1.688 (1.670 to 1.733) | 2.060 (2.034 to 2.130) | 1.613 (1.011 to 1.669) |
| Mixed, repeated ground | what moves | 1.422 (1.413 to 1.433) | 1.626 (1.609 to 1.630) | 1.463 (1.456 to 1.473) | 1.749 (1.717 to 1.767) | 2.095 (2.081 to 2.112) | 1.675 (1.617 to 1.710) |
| Mixed, clip by a path | what moves | 1.125 (1.104 to 1.129) | 1.262 (1.241 to 1.270) | 1.137 (1.126 to 1.147) | 1.848 (1.834 to 1.877) | 2.012 (1.475 to 2.044) | 1.761 (1.574 to 1.828) |
| Mixed, often a rare thing | what moves | 1.387 (1.373 to 1.391) | 1.608 (1.600 to 1.613) | 1.423 (1.409 to 1.426) | 1.775 (1.704 to 1.801) | 2.186 (2.174 to 2.219) | 1.795 (1.739 to 1.810) |
| Editor | nothing | 0.213 (0.203 to 0.213) | 0.217 (0.202 to 0.218) | 0.206 (0.204 to 0.216) | 0.234 (0.217 to 0.239) | 0.247 (0.235 to 0.250) | 0.250 (0.243 to 0.255) |
| Editor | the place | 0.203 (0.197 to 0.209), 95 %: 0.215 | 0.211 (0.200 to 0.213), 95 %: 0.219 | 0.207 (0.203 to 0.208), 95 %: 0.222 | 0.230 (0.226 to 0.236), 95 %: 0.244 | 0.245 (0.237 to 0.256), 95 %: 0.276 | 0.245 (0.243 to 0.247), 95 %: 0.283 |
| Editor | all | 0.287 (0.278 to 0.291) | 0.331 (0.320 to 0.341) | 0.288 (0.278 to 0.291) | 0.270 (0.267 to 0.294) | 0.267 (0.262 to 0.285) | 0.269 (0.264 to 0.310) |
| Editor | first frame | 0.216 (0.203 to 0.219) | 0.219 (0.204 to 0.226) | 0.212 (0.207 to 0.214) | 0.242 (0.238 to 0.252) | 0.249 (0.243 to 0.276) | 0.253 (0.248 to 0.268) |
| Page | nothing | 0.287 (0.285 to 0.293) | 0.291 (0.290 to 0.297) | 0.284 (0.280 to 0.293) | 0.279 (0.277 to 0.292) | 0.313 (0.312 to 0.322) | 0.316 (0.314 to 0.325) |
| Page | the place | 0.288 (0.265 to 0.297), 95 %: 0.301 | 0.289 (0.269 to 0.294), 95 %: 0.300 | 0.286 (0.259 to 0.288), 95 %: 0.297 | 0.275 (0.265 to 0.282), 95 %: 0.288 | 0.307 (0.285 to 0.323), 95 %: 0.332 | 0.311 (0.304 to 0.320), 95 %: 0.328 |
| Page | all | 0.362 (0.359 to 0.375) | 0.411 (0.406 to 0.416) | 0.366 (0.358 to 0.367) | 0.317 (0.289 to 0.336) | 0.336 (0.326 to 0.356) | 0.334 (0.329 to 0.348) |
| Page | first frame | 0.289 (0.288 to 0.330) | 0.293 (0.283 to 0.336) | 0.287 (0.284 to 0.292) | 0.291 (0.274 to 0.903) | 0.325 (0.316 to 0.890) | 0.347 (0.316 to 0.821) |
| Cut pictures | nothing | 0.745 (0.738 to 0.751) | 0.795 (0.791 to 0.802) | 0.757 (0.752 to 0.763) | 0.833 (0.825 to 0.897) | 0.503 (0.497 to 0.510) | 0.830 (0.821 to 0.839) |
| Cut pictures | the place | 0.758 (0.741 to 0.759), 95 %: 0.798 | 0.824 (0.807 to 0.835), 95 %: 0.851 | 0.783 (0.773 to 0.799), 95 %: 0.811 | 0.832 (0.830 to 0.912), 95 %: 0.920 | 0.513 (0.508 to 0.518), 95 %: 0.526 | 0.874 (0.868 to 0.891), 95 %: 0.926 |
| Cut pictures | all | 0.883 (0.877 to 0.902) | 0.984 (0.980 to 0.992) | 0.903 (0.891 to 0.907) | 0.864 (0.850 to 0.884) | 0.663 (0.638 to 0.669) | 0.986 (0.930 to 1.179) |
| Cut pictures | first frame | 0.764 (0.755 to 0.766) | 0.814 (0.801 to 0.815) | 0.774 (0.767 to 0.775) | 0.834 (0.832 to 0.837) | 0.499 (0.496 to 0.503) | 0.829 (0.821 to 0.842) |
| Fading rows | nothing | 0.446 (0.439 to 0.455) | 0.453 (0.442 to 0.455) | 0.458 (0.457 to 0.465) | 0.566 (0.558 to 0.599) | 0.575 (0.565 to 0.587) | 0.607 (0.588 to 0.616) |
| Fading rows | the place | 0.455 (0.449 to 0.458), 95 %: 0.482 | 0.450 (0.446 to 0.454), 95 %: 0.474 | 0.462 (0.458 to 0.472), 95 %: 0.486 | 0.585 (0.582 to 0.608), 95 %: 0.628 | 0.588 (0.584 to 0.599), 95 %: 0.672 | 0.613 (0.600 to 0.617), 95 %: 0.642 |
| Fading rows | all | 0.555 (0.541 to 0.561) | 0.628 (0.619 to 0.644) | 0.559 (0.557 to 0.578) | 0.606 (0.602 to 0.633) | 0.581 (0.567 to 0.595) | 0.755 (0.729 to 0.781) |
| Fading rows | first frame | 0.518 (0.490 to 0.522) | 0.515 (0.510 to 0.519) | 0.513 (0.512 to 0.532) | 0.585 (0.582 to 0.600) | 0.670 (0.603 to 1.000) | 0.610 (0.605 to 0.630) |
| Small groups | nothing | 0.494 (0.485 to 0.498) | 0.496 (0.477 to 0.502) | 0.502 (0.495 to 0.503) | 2.958 (2.934 to 3.082) | 2.863 (2.629 to 2.911) | 3.342 (3.260 to 3.637) |
| Small groups | the place | 0.493 (0.464 to 0.498), 95 %: 0.516 | 0.481 (0.471 to 0.489), 95 %: 0.505 | 0.491 (0.478 to 0.499), 95 %: 0.513 | 2.941 (2.868 to 3.082), 95 %: 3.289 | 2.862 (2.767 to 2.904), 95 %: 2.955 | 3.348 (3.177 to 3.649), 95 %: 3.840 |
| Small groups | all | 0.550 (0.548 to 0.561) | 0.633 (0.619 to 0.644) | 0.557 (0.541 to 0.569) | 2.991 (2.935 to 3.028) | 2.911 (2.840 to 2.926) | 4.799 (4.727 to 5.478) |
| Small groups | first frame | 0.536 (0.532 to 0.541) | 0.531 (0.512 to 0.538) | 0.540 (0.530 to 0.543) | 3.144 (3.103 to 3.303) | 2.816 (2.696 to 2.888) | 3.420 (3.325 to 3.514) |
| Nested layers | nothing | 0.733 (0.708 to 0.740) | 0.729 (0.729 to 0.733) | 0.730 (0.718 to 0.732) | 0.678 (0.671 to 0.681) | 0.633 (0.629 to 0.637) | 0.638 (0.634 to 0.640) |
| Nested layers | the place | 0.739 (0.713 to 0.743), 95 %: 0.751 | 0.735 (0.731 to 0.740), 95 %: 0.746 | 0.735 (0.729 to 0.735), 95 %: 0.746 | 0.671 (0.669 to 0.680), 95 %: 0.687 | 0.635 (0.625 to 0.642), 95 %: 0.653 | 0.626 (0.623 to 0.637), 95 %: 0.641 |
| Nested layers | all | 0.749 (0.728 to 0.767) | 0.819 (0.815 to 0.850) | 0.748 (0.740 to 0.767) | 0.705 (0.692 to 0.715) | 0.642 (0.636 to 0.651) | 0.632 (0.631 to 0.644) |
| Nested layers | first frame | 0.735 (0.728 to 0.738) | 0.730 (0.719 to 0.736) | 0.726 (0.718 to 0.728) | 0.678 (0.671 to 0.683) | 0.639 (0.625 to 0.642) | 0.630 (0.624 to 0.639) |
| Blended cards | nothing | 0.841 (0.825 to 0.847) | 0.844 (0.836 to 0.846) | 0.843 (0.841 to 0.849) | 2.863 (2.694 to 2.896) | 1.286 (1.275 to 1.308) | 1.412 (1.385 to 1.486) |
| Blended cards | the place | 0.855 (0.848 to 0.862), 95 %: 0.877 | 0.857 (0.843 to 0.863), 95 %: 0.872 | 0.853 (0.844 to 0.855), 95 %: 0.866 | 2.778 (2.557 to 2.841), 95 %: 2.887 | 1.273 (1.256 to 1.296), 95 %: 1.364 | 1.439 (1.411 to 1.462), 95 %: 1.510 |
| Blended cards | all | 0.905 (0.892 to 0.928) | 0.905 (0.899 to 0.927) | 0.904 (0.882 to 0.921) | 2.623 (2.403 to 2.762) | 1.287 (1.254 to 1.339) | 1.399 (1.381 to 1.452) |
| Blended cards | first frame | 0.861 (0.854 to 0.862) | 0.858 (0.854 to 0.859) | 0.866 (0.853 to 0.868) | 2.609 (2.565 to 2.836) | 1.299 (1.254 to 1.379) | 1.422 (1.411 to 1.450) |
| Shadows | nothing | 0.845 (0.830 to 0.848) | 1.652 (1.647 to 1.659) | 0.826 (0.818 to 0.831) | 0.427 (0.396 to 0.430) | 0.414 (0.394 to 0.422) | 0.404 (0.396 to 0.416) |
| Shadows | the place | 0.828 (0.822 to 0.847), 95 %: 0.855 | 1.647 (1.627 to 1.672), 95 %: 1.680 | 0.815 (0.806 to 0.819), 95 %: 0.830 | 0.420 (0.387 to 0.427), 95 %: 0.440 | 0.409 (0.391 to 0.418), 95 %: 0.427 | 0.411 (0.396 to 0.415), 95 %: 0.430 |
| Shadows | all | 0.843 (0.822 to 0.862) | 1.703 (1.653 to 1.741) | 0.827 (0.803 to 0.843) | 6.408 (5.826 to 7.339) | 0.426 (0.415 to 0.428) | 0.423 (0.417 to 0.433) |
| Shadows | first frame | 0.840 (0.833 to 0.849) | 1.652 (1.647 to 1.653) | 0.825 (0.823 to 0.830) | 0.423 (0.415 to 0.426) | 0.413 (0.389 to 0.421) | 0.407 (0.399 to 0.415) |
| Soft icons | nothing | 0.584 (0.570 to 0.589) | 0.592 (0.585 to 0.593) | 0.580 (0.564 to 0.583) | 12.715 (12.603 to 12.819) | 14.532 (14.024 to 14.573) | 14.876 (14.625 to 14.954) |
| Soft icons | the place | 0.568 (0.561 to 0.581), 95 %: 0.591 | 0.569 (0.567 to 0.593), 95 %: 0.601 | 0.577 (0.543 to 0.582), 95 %: 0.586 | 12.632 (11.573 to 14.637), 95 %: 14.668 | 14.522 (13.358 to 15.039), 95 %: 15.100 | 14.988 (13.027 to 15.192), 95 %: 15.352 |
| Soft icons | all | 0.692 (0.672 to 0.702) | 0.764 (0.744 to 0.777) | 0.694 (0.680 to 0.700) | 13.832 (13.220 to 14.895) | 15.676 (15.371 to 16.038) | 16.873 (16.086 to 17.714) |
| Soft icons | first frame | 0.664 (0.652 to 0.668) | 0.669 (0.668 to 0.673) | 0.656 (0.649 to 0.666) | 13.887 (12.509 to 14.949) | 14.480 (14.181 to 14.599) | 14.837 (14.664 to 15.011) |
| Blurred window | nothing | 1.052 (1.048 to 1.059) | 1.191 (1.188 to 1.195) | 1.028 (1.019 to 1.030) | 0.689 (0.686 to 0.694) | 0.671 (0.665 to 0.679) | 1.436 (1.259 to 1.463) |
| Blurred window | the place | 0.979 (0.924 to 1.046), 95 %: 1.168 | 1.133 (1.063 to 1.197), 95 %: 1.201 | 0.965 (0.921 to 1.024), 95 %: 1.036 | 0.651 (0.531 to 0.686), 95 %: 0.687 | 0.606 (0.512 to 0.673), 95 %: 0.678 | 1.281 (0.529 to 1.435), 95 %: 1.455 |
| Blurred window | all | 1.238 (1.220 to 1.248) | 1.368 (1.353 to 1.413) | 1.224 (1.186 to 1.230) | 1.231 (1.045 to 1.318) | 0.697 (0.685 to 0.714) | 0.885 (0.827 to 1.475) |
| Blurred window | first frame | 1.252 (1.238 to 1.258) | 1.396 (1.385 to 1.405) | 1.233 (1.225 to 1.235) | 1.330 (0.830 to 1.494) | 0.681 (0.664 to 0.685) | 1.160 (0.739 to 1.389) |
| Slanted blur | nothing | 4.452 (4.446 to 4.460) | 4.449 (4.441 to 4.469) | 4.424 (4.398 to 4.435) | 2.173 (1.916 to 2.222) | 1.314 (1.314 to 1.330) | 2.262 (2.217 to 2.283) |
| Slanted blur | the place | 4.301 (4.163 to 4.461), 95 %: 4.461 | 4.293 (4.160 to 4.441), 95 %: 4.441 | 4.261 (4.106 to 4.406), 95 %: 4.406 | 2.085 (1.871 to 2.196), 95 %: 2.238 | 1.295 (1.192 to 1.325), 95 %: 1.339 | 2.026 (1.583 to 2.152), 95 %: 2.210 |
| Slanted blur | all | 5.316 (4.586 to 5.378) | 5.298 (4.551 to 5.365) | 5.254 (4.474 to 5.305) | 2.128 (2.088 to 2.193) | 1.332 (1.319 to 1.345) | 2.088 (1.669 to 2.269) |
| Slanted blur | first frame | 4.655 (4.648 to 4.681) | 4.664 (4.644 to 4.666) | 4.612 (4.587 to 4.637) | 2.045 (1.455 to 2.215) | 1.316 (1.307 to 1.319) | 1.602 (1.589 to 1.629) |
| Glass cards | nothing | 1.230 (1.223 to 1.234) | 1.235 (1.218 to 1.256) | 1.217 (1.204 to 1.222) | 0.790 (0.778 to 0.832) | 0.838 (0.826 to 0.850) | 1.379 (0.943 to 1.395) |
| Glass cards | the place | 1.164 (1.104 to 1.230), 95 %: 1.232 | 1.158 (1.099 to 1.229), 95 %: 1.233 | 1.134 (1.092 to 1.213), 95 %: 1.216 | 0.795 (0.747 to 0.810), 95 %: 0.834 | 0.763 (0.736 to 0.833), 95 %: 0.837 | 0.969 (0.741 to 1.323), 95 %: 1.396 |
| Glass cards | all | 1.432 (1.418 to 1.473) | 1.442 (1.427 to 1.465) | 1.418 (1.409 to 1.452) | 1.344 (1.140 to 1.383) | 0.883 (0.861 to 0.896) | 1.073 (1.035 to 1.373) |
| Glass cards | first frame | 1.400 (1.399 to 1.407) | 1.407 (1.395 to 1.411) | 1.386 (1.378 to 1.406) | 1.257 (0.900 to 1.320) | 0.842 (0.829 to 0.869) | 0.936 (0.918 to 0.941) |
| Seamless map | nothing | 3.176 (3.166 to 3.189) | 3.163 (3.155 to 3.172) | 3.170 (3.163 to 3.182) | 2.128 (1.999 to 2.131) | 0.528 (0.526 to 0.530) | 2.794 (2.048 to 2.812) |
| Seamless map | the place | 3.112 (2.600 to 3.170), 95 %: 3.170 | 3.102 (2.593 to 3.167), 95 %: 3.167 | 3.103 (2.599 to 3.168), 95 %: 3.179 | 2.047 (1.910 to 2.161), 95 %: 2.234 | 0.521 (0.442 to 0.532), 95 %: 0.546 | 5.232 (4.582 to 5.651), 95 %: 5.656 |
| Seamless map | all | 3.270 (3.224 to 3.276) | 3.268 (3.217 to 3.298) | 3.273 (3.222 to 3.315) | 7.116 (6.401 to 8.069) | 0.566 (0.555 to 0.669) | 6.303 (5.884 to 7.145) |
| Seamless map | first frame | 3.209 (3.204 to 3.218) | 3.203 (3.188 to 3.212) | 3.210 (3.208 to 3.226) | 4.528 (3.888 to 4.613) | 1.092 (0.569 to 1.102) | 4.475 (4.101 to 4.592) |
| Web article | nothing | 0.245 (0.243 to 0.247) | 0.318 (0.307 to 0.324) | 0.249 (0.245 to 0.258) | 0.228 (0.226 to 0.236) | 0.292 (0.285 to 0.304) | 0.251 (0.248 to 0.255) |
| Web article | the place | 0.223 (0.221 to 0.234), 95 %: 0.244 | 0.284 (0.239 to 0.332), 95 %: 0.332 | 0.222 (0.219 to 0.243), 95 %: 0.246 | 0.232 (0.229 to 0.240), 95 %: 0.245 | 0.285 (0.283 to 0.289), 95 %: 0.312 | 0.253 (0.242 to 0.264), 95 %: 0.280 |
| Web article | the place, by parts of a pixel | 0.226 (0.220 to 0.253), 95 %: 0.260 | 0.294 (0.248 to 0.362), 95 %: 0.369 | 0.224 (0.219 to 0.259), 95 %: 0.263 | 0.237 (0.228 to 0.248), 95 %: 0.262 | 0.292 (0.287 to 0.296), 95 %: 0.309 | 0.247 (0.240 to 0.262), 95 %: 0.295 |
| Web article | what moves | 0.312 (0.311 to 0.316) | 0.320 (0.317 to 0.325) | 0.321 (0.313 to 0.325) | 0.261 (0.253 to 0.266) | 0.293 (0.287 to 0.307) | 0.256 (0.241 to 0.262) |
| Web article | first frame | 0.334 (0.328 to 0.336) | 0.406 (0.405 to 0.417) | 0.344 (0.335 to 0.349) | 0.248 (0.242 to 0.249) | 0.292 (0.283 to 0.293) | 0.264 (0.253 to 0.276) |
| Web shop | nothing | 0.702 (0.699 to 0.709) | 1.229 (1.227 to 1.242) | 0.714 (0.707 to 0.717) | 0.360 (0.358 to 0.363) | 0.449 (0.443 to 0.455) | 0.370 (0.354 to 0.381) |
| Web shop | the place | 0.610 (0.561 to 0.683), 95 %: 0.694 | 1.181 (1.162 to 1.221), 95 %: 1.225 | 0.617 (0.567 to 0.696), 95 %: 0.701 | 0.374 (0.356 to 0.389), 95 %: 0.413 | 0.443 (0.421 to 0.461), 95 %: 0.494 | 0.356 (0.336 to 0.386), 95 %: 0.446 |
| Web shop | the place, by parts of a pixel | 0.862 (0.798 to 1.048), 95 %: 1.068 | 2.146 (2.130 to 2.200), 95 %: 2.200 | 0.874 (0.806 to 1.075), 95 %: 1.088 | 0.389 (0.376 to 0.394), 95 %: 0.401 | 0.434 (0.418 to 0.461), 95 %: 0.475 | 0.359 (0.352 to 0.381), 95 %: 0.418 |
| Web shop | what moves | 0.719 (0.710 to 0.723) | 1.273 (1.252 to 1.280) | 0.726 (0.716 to 0.728) | 0.369 (0.352 to 0.370) | 0.464 (0.452 to 0.474) | 0.372 (0.368 to 0.382) |
| Web shop | first frame | 0.949 (0.947 to 1.009) | 1.474 (1.465 to 1.481) | 0.960 (0.955 to 0.967) | 0.372 (0.368 to 0.390) | 0.476 (0.457 to 0.484) | 0.376 (0.364 to 0.417) |
| Web tables | nothing | 0.336 (0.318 to 0.341) | 0.664 (0.660 to 0.669) | 0.332 (0.328 to 0.336) | 0.375 (0.370 to 0.382) | 0.423 (0.408 to 0.431) | 0.340 (0.332 to 0.344) |
| Web tables | the place | 0.348 (0.343 to 0.356), 95 %: 0.370 | 0.674 (0.666 to 0.686), 95 %: 0.710 | 0.343 (0.334 to 0.354), 95 %: 0.384 | 0.378 (0.373 to 0.388), 95 %: 0.403 | 0.426 (0.406 to 0.427), 95 %: 0.444 | 0.337 (0.324 to 0.355), 95 %: 0.364 |
| Web tables | the place, by parts of a pixel | 0.393 (0.383 to 0.398), 95 %: 0.411 | 0.720 (0.715 to 0.723), 95 %: 0.738 | 0.393 (0.389 to 0.396), 95 %: 0.404 | 0.377 (0.375 to 0.384), 95 %: 0.426 | 0.456 (0.453 to 0.486), 95 %: 0.552 | 0.364 (0.342 to 0.370), 95 %: 0.393 |
| Web tables | what moves | 0.372 (0.368 to 0.382) | 0.696 (0.690 to 0.709) | 0.370 (0.367 to 0.389) | 0.380 (0.377 to 0.395) | 0.416 (0.411 to 0.424) | 0.336 (0.315 to 0.361) |
| Web tables | first frame | 0.379 (0.375 to 0.385) | 0.706 (0.703 to 0.721) | 0.375 (0.373 to 0.385) | 0.381 (0.375 to 0.403) | 0.433 (0.415 to 0.438) | 0.334 (0.327 to 0.341) |
| Web feed | nothing | 0.651 (0.646 to 0.655) | 0.649 (0.642 to 0.665) | 0.654 (0.653 to 0.661) | 0.301 (0.279 to 0.309) | 0.441 (0.438 to 0.466) | 0.326 (0.301 to 0.345) |
| Web feed | the place | 0.662 (0.658 to 0.668), 95 %: 0.676 | 0.658 (0.656 to 0.665), 95 %: 0.676 | 0.666 (0.665 to 0.674), 95 %: 0.684 | 0.305 (0.277 to 0.312), 95 %: 0.314 | 0.447 (0.433 to 0.458), 95 %: 0.472 | 0.332 (0.311 to 0.348), 95 %: 0.364 |
| Web feed | the place, by parts of a pixel | 0.673 (0.672 to 0.689), 95 %: 0.695 | 0.676 (0.665 to 0.678), 95 %: 0.688 | 0.681 (0.671 to 0.686), 95 %: 0.690 | 0.310 (0.279 to 0.320), 95 %: 0.332 | 0.450 (0.434 to 0.457), 95 %: 0.511 | 0.324 (0.315 to 0.331), 95 %: 0.375 |
| Web feed | what moves | 0.679 (0.658 to 0.713) | 0.679 (0.655 to 0.715) | 0.683 (0.653 to 0.722) | 0.340 (0.299 to 0.354) | 0.474 (0.454 to 0.480) | 0.334 (0.325 to 0.346) |
| Web feed | first frame | 0.759 (0.751 to 0.770) | 0.755 (0.754 to 0.776) | 0.759 (0.751 to 0.761) | 0.316 (0.282 to 0.321) | 0.467 (0.445 to 0.472) | 0.338 (0.325 to 0.362) |
| Web animations | nothing | 1.327 (1.321 to 1.348) | 1.649 (1.637 to 1.660) | 1.304 (1.303 to 1.324) | 0.542 (0.534 to 0.582) | 0.591 (0.568 to 0.623) | 0.549 (0.527 to 0.560) |
| Web animations | the place | 1.222 (0.918 to 1.304), 95 %: 1.333 | 1.669 (1.284 to 1.719), 95 %: 1.720 | 1.213 (0.938 to 1.309), 95 %: 1.312 | 0.555 (0.430 to 0.570), 95 %: 0.599 | 0.575 (0.449 to 0.624), 95 %: 0.632 | 0.532 (0.362 to 0.560), 95 %: 0.565 |
| Web animations | the place, by parts of a pixel | 1.734 (1.170 to 1.998), 95 %: 1.998 | 2.649 (2.245 to 2.689), 95 %: 2.689 | 1.728 (1.184 to 1.978), 95 %: 1.978 | 0.572 (0.377 to 0.581), 95 %: 0.608 | 0.610 (0.542 to 0.632), 95 %: 0.659 | 0.541 (0.373 to 0.601), 95 %: 0.604 |
| Web animations | what moves | 1.452 (1.285 to 1.556) | 1.747 (1.293 to 1.810) | 1.437 (1.266 to 1.554) | 1.117 (0.910 to 1.187) | 0.619 (0.611 to 0.681) | 0.587 (0.504 to 0.648) |
| Web animations | first frame | 1.383 (1.357 to 1.409) | 1.681 (1.673 to 1.732) | 1.350 (1.328 to 1.393) | 0.549 (0.543 to 0.551) | 0.606 (0.590 to 0.637) | 0.550 (0.513 to 0.556) |
| Web game | nothing | 0.861 (0.859 to 0.868) | 0.873 (0.858 to 0.880) | 0.857 (0.847 to 0.863) | 0.472 (0.463 to 0.478) | 0.715 (0.688 to 0.716) | 0.634 (0.633 to 0.666) |
| Web game | the place | 0.709 (0.435 to 0.867), 95 %: 0.875 | 0.719 (0.437 to 0.874), 95 %: 0.880 | 0.704 (0.438 to 0.860), 95 %: 0.864 | 0.457 (0.299 to 0.477), 95 %: 0.546 | 0.691 (0.397 to 0.697), 95 %: 0.775 | 0.624 (0.262 to 0.730), 95 %: 0.731 |
| Web game | the place, by parts of a pixel | 0.775 (0.474 to 0.928), 95 %: 0.928 | 0.792 (0.485 to 0.941), 95 %: 0.951 | 0.780 (0.483 to 0.927), 95 %: 0.927 | 0.688 (0.284 to 0.767), 95 %: 0.767 | 0.700 (0.489 to 0.711), 95 %: 0.767 | 0.649 (0.251 to 0.710), 95 %: 0.716 |
| Web game | what moves | 0.861 (0.856 to 0.870) | 0.869 (0.867 to 0.877) | 0.854 (0.848 to 0.860) | 0.473 (0.454 to 0.477) | 0.710 (0.700 to 0.734) | 0.676 (0.653 to 0.690) |
| Web game | first frame | 0.979 (0.974 to 0.982) | 0.982 (0.980 to 0.987) | 0.972 (0.966 to 0.978) | 0.507 (0.491 to 0.519) | 0.709 (0.681 to 0.726) | 0.677 (0.658 to 0.692) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.015 (0.015 to 0.016) | 0.015 (0.015 to 0.016) | 0.015 (0.015 to 0.016) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.008) |
| Nothing | the place | 0.015 (0.015 to 0.016), 95 %: 0.024 | 0.015 (0.015 to 0.016), 95 %: 0.025 | 0.015 (0.015 to 0.016), 95 %: 0.025 | 0.007 (0.007 to 0.008), 95 %: 0.011 | 0.008 (0.007 to 0.008), 95 %: 0.010 | 0.008 (0.007 to 0.008), 95 %: 0.010 |
| Nothing | all | 0.015 (0.015 to 0.016) | 0.015 (0.014 to 0.016) | 0.016 (0.015 to 0.016) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.008) |
| Nothing | first frame | 0.016 (0.015 to 0.017) | 0.015 (0.015 to 0.015) | 0.015 (0.015 to 0.016) | 0.008 (0.007 to 0.008) | 0.007 (0.007 to 0.008) | 0.007 (0.007 to 0.008) |
| Dashboard | nothing | 0.052 (0.052 to 0.054) | 0.050 (0.050 to 0.051) | 0.056 (0.054 to 0.056) | 0.715 (0.701 to 0.720) | 0.299 (0.287 to 0.337) | 8.146 (8.133 to 8.172) |
| Dashboard | the place | 0.050 (0.046 to 0.051), 95 %: 0.065 | 0.048 (0.044 to 0.049), 95 %: 0.057 | 0.052 (0.046 to 0.054), 95 %: 0.068 | 0.491 (0.334 to 0.791), 95 %: 0.897 | 0.232 (0.202 to 0.334), 95 %: 0.372 | 5.558 (2.818 to 8.163), 95 %: 8.155 |
| Dashboard | all | 0.256 (0.244 to 0.260) | 0.272 (0.263 to 0.291) | 0.257 (0.250 to 0.266) | 8.049 (7.958 to 8.803) | 0.312 (0.309 to 0.394) | 8.394 (8.267 to 8.730) |
| Dashboard | first frame | 0.252 (0.245 to 0.260) | 0.243 (0.234 to 0.245) | 0.246 (0.238 to 0.256) | 8.034 (7.993 to 8.056) | 0.296 (0.287 to 0.302) | 8.160 (8.146 to 9.765) |
| List | nothing | 0.056 (0.055 to 0.057) | 0.054 (0.052 to 0.056) | 0.068 (0.067 to 0.068) | 0.285 (0.283 to 0.286) | 0.291 (0.283 to 0.297) | 0.360 (0.350 to 0.363) |
| List | the place | 0.058 (0.056 to 0.059), 95 %: 0.067 | 0.054 (0.052 to 0.071), 95 %: 0.103 | 0.070 (0.068 to 0.071), 95 %: 0.079 | 0.293 (0.289 to 0.328), 95 %: 0.341 | 0.315 (0.307 to 0.346), 95 %: 0.356 | 0.372 (0.364 to 0.380), 95 %: 0.415 |
| List | all | 0.132 (0.131 to 0.135) | 0.132 (0.129 to 0.135) | 0.147 (0.147 to 0.149) | 0.362 (0.361 to 0.488) | 0.318 (0.309 to 0.407) | 0.813 (0.803 to 0.911) |
| List | first frame | 0.135 (0.107 to 0.145) | 0.125 (0.109 to 0.213) | 0.139 (0.124 to 0.156) | 0.314 (0.312 to 0.329) | 0.323 (0.320 to 0.348) | 0.410 (0.377 to 0.451) |
| Icons | nothing | 0.193 (0.192 to 0.193) | 0.192 (0.190 to 0.212) | 0.206 (0.202 to 0.216) | 1.503 (1.461 to 1.510) | 2.045 (2.009 to 2.136) | 2.406 (2.365 to 2.493) |
| Icons | the place | 0.104 (0.078 to 0.148), 95 %: 0.187 | 0.112 (0.079 to 0.139), 95 %: 0.194 | 0.107 (0.080 to 0.152), 95 %: 0.204 | 0.722 (0.310 to 1.544), 95 %: 1.552 | 0.950 (0.353 to 2.044), 95 %: 2.043 | 1.509 (0.780 to 2.468), 95 %: 2.488 |
| Icons | all | 1.047 (1.036 to 1.060) | 1.034 (1.032 to 1.043) | 1.058 (1.036 to 1.063) | 1.538 (1.508 to 1.552) | 2.110 (2.054 to 2.227) | 12.891 (12.605 to 13.065) |
| Icons | first frame | 0.341 (0.334 to 0.344) | 0.336 (0.331 to 0.338) | 0.353 (0.348 to 0.426) | 1.546 (1.531 to 1.552) | 2.062 (2.022 to 2.141) | 2.466 (2.459 to 2.530) |
| Map | nothing | 0.198 (0.194 to 0.203) | 0.196 (0.192 to 0.202) | 0.203 (0.199 to 0.208) | 13.775 (13.684 to 13.895) | 1.218 (1.208 to 1.223) | 14.371 (14.341 to 14.428) |
| Map | the place | 0.307 (0.227 to 0.317), 95 %: 0.530 | 0.298 (0.207 to 0.347), 95 %: 0.598 | 0.322 (0.217 to 0.323), 95 %: 0.554 | 11.788 (5.239 to 14.518), 95 %: 41.435 | 1.264 (0.996 to 1.279), 95 %: 1.308 | 37.675 (30.260 to 38.083), 95 %: 41.587 |
| Map | all | 1.286 (1.253 to 1.320) | 1.291 (1.258 to 1.887) | 1.296 (1.246 to 1.373) | 44.407 (43.022 to 45.169) | 1.305 (1.258 to 1.355) | 44.246 (43.309 to 44.797) |
| Map | first frame | 1.522 (1.407 to 1.643) | 1.462 (1.411 to 1.639) | 1.575 (1.348 to 1.886) | 42.460 (42.336 to 42.961) | 1.271 (1.246 to 1.330) | 35.331 (35.143 to 35.490) |
| Moving shapes | nothing | 0.410 (0.402 to 0.413) | 0.441 (0.415 to 0.487) | 0.730 (0.701 to 0.781) | 4.517 (4.461 to 4.535) | 3.958 (3.933 to 4.071) | 7.445 (7.422 to 7.459) |
| Moving shapes | the place | 0.634 (0.557 to 0.659), 95 %: 0.713 | 0.721 (0.707 to 0.775), 95 %: 0.877 | 1.039 (0.965 to 1.068), 95 %: 1.215 | 4.834 (4.821 to 4.918), 95 %: 4.919 | 4.280 (4.258 to 4.338), 95 %: 4.415 | 7.750 (7.740 to 7.857), 95 %: 7.857 |
| Moving shapes | what moves | 1.228 (1.124 to 1.268) | 1.217 (1.183 to 1.252) | 1.472 (1.437 to 1.545) | 15.648 (15.573 to 15.754) | 5.024 (5.021 to 5.071) | 9.233 (9.189 to 9.290) |
| Moving shapes | first frame | 0.897 (0.870 to 0.941) | 0.993 (0.936 to 1.022) | 1.302 (1.272 to 1.419) | 4.936 (4.891 to 5.079) | 4.078 (4.037 to 4.122) | 7.521 (7.480 to 7.580) |
| Mixed shapes | what moves | 1.286 (1.279 to 1.292) | 1.284 (1.275 to 1.379) | 1.742 (1.674 to 1.870) | 19.009 (18.849 to 19.045) | 6.183 (6.179 to 6.214) | 10.589 (10.516 to 10.678) |
| Mixed, repeated ground | what moves | 1.307 (1.281 to 1.371) | 1.280 (1.277 to 1.318) | 1.869 (1.621 to 1.883) | 19.082 (18.952 to 20.729) | 6.154 (6.142 to 6.165) | 10.481 (10.418 to 10.489) |
| Mixed, clip by a path | what moves | 1.915 (1.874 to 1.968) | 1.916 (1.877 to 2.039) | 2.364 (2.205 to 2.516) | 21.497 (21.358 to 22.586) | 6.249 (6.238 to 6.346) | 11.050 (10.954 to 11.096) |
| Mixed, often a rare thing | what moves | 1.740 (1.730 to 1.899) | 1.742 (1.720 to 1.851) | 2.301 (1.932 to 2.387) | 20.762 (20.572 to 20.889) | 6.569 (6.560 to 6.597) | 11.351 (11.329 to 11.394) |
| Editor | nothing | 0.040 (0.039 to 0.042) | 0.038 (0.038 to 0.042) | 0.051 (0.049 to 0.054) | 0.295 (0.286 to 0.300) | 0.551 (0.538 to 0.557) | 0.547 (0.535 to 0.560) |
| Editor | the place | 0.045 (0.043 to 0.046), 95 %: 0.064 | 0.041 (0.040 to 0.046), 95 %: 0.059 | 0.054 (0.051 to 0.064), 95 %: 0.072 | 0.280 (0.277 to 0.303), 95 %: 0.307 | 0.577 (0.569 to 0.603), 95 %: 0.620 | 0.577 (0.572 to 0.603), 95 %: 0.619 |
| Editor | all | 0.721 (0.699 to 0.767) | 0.714 (0.704 to 0.741) | 0.725 (0.724 to 0.728) | 3.889 (2.042 to 4.858) | 5.194 (3.708 to 5.523) | 5.257 (3.729 to 5.637) |
| Editor | first frame | 0.142 (0.139 to 0.158) | 0.138 (0.135 to 0.162) | 0.149 (0.145 to 0.157) | 0.482 (0.468 to 0.489) | 0.784 (0.780 to 0.800) | 0.760 (0.754 to 0.844) |
| Page | nothing | 0.046 (0.045 to 0.054) | 0.045 (0.044 to 0.053) | 0.053 (0.053 to 0.055) | 0.261 (0.255 to 0.271) | 0.369 (0.366 to 0.369) | 0.369 (0.366 to 0.378) |
| Page | the place | 0.051 (0.044 to 0.054), 95 %: 0.077 | 0.049 (0.045 to 0.053), 95 %: 0.070 | 0.050 (0.045 to 0.055), 95 %: 0.073 | 0.245 (0.234 to 0.271), 95 %: 0.281 | 0.397 (0.378 to 0.399), 95 %: 0.417 | 0.396 (0.367 to 0.398), 95 %: 0.418 |
| Page | all | 1.862 (1.833 to 1.948) | 1.838 (1.820 to 1.845) | 1.852 (1.833 to 1.871) | 2.223 (1.913 to 2.394) | 2.373 (2.255 to 2.792) | 2.436 (2.243 to 2.739) |
| Page | first frame | 0.640 (0.626 to 0.684) | 0.556 (0.548 to 0.572) | 0.569 (0.563 to 0.569) | 0.883 (0.871 to 0.917) | 0.990 (0.968 to 1.018) | 0.974 (0.967 to 0.983) |
| Cut pictures | nothing | 0.370 (0.366 to 0.437) | 0.372 (0.367 to 0.555) | 0.539 (0.456 to 0.635) | 2.222 (2.213 to 2.288) | 1.019 (1.016 to 1.046) | 2.308 (2.234 to 2.489) |
| Cut pictures | the place | 0.395 (0.391 to 0.549), 95 %: 0.607 | 0.389 (0.384 to 0.661), 95 %: 0.673 | 0.617 (0.472 to 0.832), 95 %: 0.906 | 2.362 (2.336 to 2.559), 95 %: 2.611 | 1.157 (1.153 to 1.192), 95 %: 1.256 | 2.589 (2.532 to 2.624), 95 %: 2.746 |
| Cut pictures | all | 0.741 (0.698 to 1.020) | 0.750 (0.688 to 1.147) | 0.998 (0.784 to 1.181) | 2.424 (2.319 to 2.465) | 1.256 (1.158 to 1.304) | 3.549 (3.500 to 3.692) |
| Cut pictures | first frame | 0.533 (0.529 to 0.538) | 0.518 (0.513 to 0.734) | 0.608 (0.606 to 0.920) | 2.699 (2.214 to 2.909) | 1.025 (1.017 to 1.059) | 2.379 (2.292 to 2.605) |
| Fading rows | nothing | 0.079 (0.073 to 0.083) | 0.072 (0.071 to 0.074) | 0.090 (0.090 to 0.091) | 0.589 (0.586 to 0.591) | 0.573 (0.567 to 0.579) | 0.631 (0.626 to 0.633) |
| Fading rows | the place | 0.081 (0.080 to 0.083), 95 %: 0.095 | 0.080 (0.079 to 0.080), 95 %: 0.091 | 0.098 (0.098 to 0.113), 95 %: 0.131 | 0.607 (0.588 to 0.628), 95 %: 0.660 | 0.585 (0.579 to 0.594), 95 %: 0.631 | 0.657 (0.652 to 0.667), 95 %: 0.720 |
| Fading rows | all | 0.210 (0.207 to 0.215) | 0.207 (0.206 to 0.211) | 0.225 (0.223 to 0.230) | 0.705 (0.662 to 0.709) | 0.628 (0.593 to 0.630) | 1.647 (1.621 to 1.699) |
| Fading rows | first frame | 0.196 (0.179 to 0.294) | 0.160 (0.149 to 0.163) | 0.172 (0.162 to 0.190) | 0.623 (0.619 to 0.640) | 0.663 (0.648 to 0.754) | 0.731 (0.713 to 0.795) |
| Small groups | nothing | 0.148 (0.114 to 0.173) | 0.110 (0.106 to 0.111) | 0.127 (0.126 to 0.128) | 2.609 (2.501 to 2.635) | 1.821 (1.809 to 1.861) | 2.095 (2.060 to 2.158) |
| Small groups | the place | 0.163 (0.153 to 0.265), 95 %: 0.295 | 0.160 (0.156 to 0.177), 95 %: 0.203 | 0.179 (0.176 to 0.186), 95 %: 0.216 | 2.385 (2.368 to 2.421), 95 %: 2.659 | 1.862 (1.831 to 1.866), 95 %: 1.945 | 2.215 (2.123 to 2.272), 95 %: 2.410 |
| Small groups | all | 0.224 (0.214 to 0.321) | 0.221 (0.211 to 0.228) | 0.239 (0.233 to 0.243) | 2.334 (2.313 to 2.382) | 1.830 (1.805 to 1.854) | 3.600 (3.551 to 3.791) |
| Small groups | first frame | 0.195 (0.177 to 0.218) | 0.151 (0.149 to 0.229) | 0.169 (0.165 to 0.170) | 2.316 (2.269 to 2.320) | 1.908 (1.880 to 1.970) | 2.114 (2.081 to 2.265) |
| Nested layers | nothing | 0.057 (0.056 to 0.057) | 0.055 (0.054 to 0.065) | 0.057 (0.055 to 0.058) | 0.046 (0.046 to 0.047) | 0.040 (0.040 to 0.041) | 0.040 (0.040 to 0.040) |
| Nested layers | the place | 0.058 (0.057 to 0.072), 95 %: 0.112 | 0.056 (0.056 to 0.064), 95 %: 0.100 | 0.058 (0.058 to 0.060), 95 %: 0.101 | 0.046 (0.045 to 0.047), 95 %: 0.055 | 0.041 (0.040 to 0.041), 95 %: 0.048 | 0.040 (0.040 to 0.041), 95 %: 0.047 |
| Nested layers | all | 0.060 (0.059 to 0.061) | 0.058 (0.057 to 0.081) | 0.060 (0.060 to 0.063) | 0.048 (0.047 to 0.049) | 0.041 (0.040 to 0.041) | 0.041 (0.041 to 0.042) |
| Nested layers | first frame | 0.057 (0.056 to 0.059) | 0.056 (0.054 to 0.057) | 0.058 (0.056 to 0.060) | 0.048 (0.047 to 0.049) | 0.041 (0.041 to 0.041) | 0.040 (0.040 to 0.040) |
| Blended cards | nothing | 0.347 (0.342 to 0.388) | 0.272 (0.263 to 0.340) | 0.279 (0.268 to 0.281) | 1.804 (1.690 to 1.942) | 0.844 (0.819 to 0.852) | 1.052 (1.020 to 1.072) |
| Blended cards | the place | 0.447 (0.286 to 0.465), 95 %: 0.486 | 0.282 (0.274 to 0.372), 95 %: 0.387 | 0.292 (0.286 to 0.295), 95 %: 0.322 | 1.569 (1.543 to 1.599), 95 %: 1.832 | 0.836 (0.805 to 0.858), 95 %: 0.941 | 1.060 (1.031 to 1.077), 95 %: 1.174 |
| Blended cards | all | 0.417 (0.313 to 0.441) | 0.314 (0.307 to 0.397) | 0.325 (0.322 to 0.335) | 1.471 (1.425 to 1.545) | 0.829 (0.802 to 0.845) | 1.103 (1.092 to 1.134) |
| Blended cards | first frame | 0.379 (0.309 to 0.400) | 0.302 (0.295 to 0.383) | 0.310 (0.307 to 0.455) | 1.312 (1.297 to 1.334) | 0.913 (0.788 to 0.947) | 1.138 (1.093 to 1.171) |
| Shadows | nothing | 0.038 (0.037 to 0.042) | 0.036 (0.036 to 0.055) | 0.040 (0.040 to 0.042) | 0.209 (0.206 to 0.210) | 0.135 (0.097 to 0.153) | 0.098 (0.097 to 0.099) |
| Shadows | the place | 0.045 (0.043 to 0.046), 95 %: 0.087 | 0.042 (0.041 to 0.042), 95 %: 0.080 | 0.045 (0.045 to 0.048), 95 %: 0.089 | 0.218 (0.217 to 0.222), 95 %: 0.232 | 0.106 (0.104 to 0.109), 95 %: 0.122 | 0.104 (0.104 to 0.107), 95 %: 0.121 |
| Shadows | all | 0.039 (0.038 to 0.047) | 0.037 (0.036 to 0.038) | 0.042 (0.041 to 0.042) | 4.041 (3.883 to 4.125) | 0.098 (0.095 to 0.100) | 0.099 (0.095 to 0.099) |
| Shadows | first frame | 0.037 (0.036 to 0.037) | 0.035 (0.035 to 0.042) | 0.038 (0.037 to 0.040) | 0.215 (0.211 to 0.215) | 0.111 (0.096 to 0.119) | 0.095 (0.093 to 0.127) |
| Soft icons | nothing | 0.367 (0.343 to 0.376) | 0.427 (0.259 to 0.454) | 0.360 (0.273 to 0.478) | 7.567 (7.344 to 7.725) | 6.559 (5.895 to 6.661) | 6.658 (6.493 to 6.748) |
| Soft icons | the place | 0.535 (0.393 to 0.572), 95 %: 0.698 | 0.523 (0.355 to 0.648), 95 %: 0.739 | 0.506 (0.369 to 0.677), 95 %: 0.761 | 7.285 (6.554 to 7.354), 95 %: 7.756 | 6.295 (5.861 to 6.431), 95 %: 6.872 | 6.612 (6.054 to 7.040), 95 %: 7.131 |
| Soft icons | all | 0.712 (0.522 to 0.744) | 0.715 (0.512 to 0.839) | 0.748 (0.527 to 0.838) | 7.387 (7.240 to 7.564) | 6.523 (6.020 to 6.607) | 9.848 (9.475 to 9.946) |
| Soft icons | first frame | 0.421 (0.398 to 0.461) | 0.460 (0.309 to 0.470) | 0.452 (0.323 to 0.536) | 8.741 (7.514 to 9.212) | 7.199 (6.590 to 7.244) | 7.183 (7.036 to 7.739) |
| Blurred window | nothing | 0.097 (0.093 to 0.098) | 0.094 (0.094 to 0.098) | 0.101 (0.098 to 0.102) | 0.779 (0.776 to 0.824) | 0.341 (0.341 to 0.371) | 8.257 (8.236 to 8.322) |
| Blurred window | the place | 0.093 (0.087 to 0.097), 95 %: 0.147 | 0.091 (0.088 to 0.094), 95 %: 0.136 | 0.097 (0.088 to 0.098), 95 %: 0.143 | 0.703 (0.344 to 0.930), 95 %: 1.039 | 0.278 (0.199 to 0.352), 95 %: 0.366 | 5.998 (2.853 to 8.311), 95 %: 8.292 |
| Blurred window | all | 0.358 (0.352 to 0.371) | 0.351 (0.346 to 0.381) | 0.353 (0.341 to 0.360) | 8.276 (8.143 to 8.419) | 0.353 (0.352 to 0.363) | 8.679 (8.527 to 8.775) |
| Blurred window | first frame | 0.337 (0.324 to 0.347) | 0.311 (0.301 to 0.325) | 0.301 (0.292 to 0.334) | 8.104 (8.091 to 8.239) | 0.337 (0.335 to 0.362) | 8.254 (8.218 to 9.086) |
| Slanted blur | nothing | 0.091 (0.089 to 0.094) | 0.089 (0.084 to 0.093) | 0.089 (0.088 to 0.117) | 7.923 (7.834 to 8.070) | 0.365 (0.363 to 0.370) | 7.170 (7.158 to 7.240) |
| Slanted blur | the place | 0.086 (0.081 to 0.089), 95 %: 0.162 | 0.088 (0.080 to 0.104), 95 %: 0.249 | 0.093 (0.084 to 0.098), 95 %: 0.195 | 7.479 (5.080 to 8.116), 95 %: 8.116 | 0.377 (0.326 to 0.393), 95 %: 0.416 | 8.325 (5.718 to 8.985), 95 %: 9.178 |
| Slanted blur | all | 0.364 (0.353 to 0.383) | 0.358 (0.340 to 0.376) | 0.374 (0.338 to 0.396) | 7.899 (7.747 to 8.007) | 0.371 (0.370 to 0.376) | 8.972 (8.784 to 9.022) |
| Slanted blur | first frame | 0.359 (0.346 to 0.455) | 0.346 (0.335 to 0.380) | 0.345 (0.325 to 0.359) | 8.200 (8.016 to 9.377) | 0.374 (0.367 to 0.376) | 8.677 (8.490 to 9.143) |
| Glass cards | nothing | 0.154 (0.152 to 0.164) | 0.151 (0.150 to 0.152) | 0.161 (0.153 to 0.165) | 1.020 (1.017 to 1.024) | 0.570 (0.564 to 0.601) | 8.480 (8.459 to 8.537) |
| Glass cards | the place | 0.145 (0.122 to 0.158), 95 %: 0.214 | 0.151 (0.120 to 0.155), 95 %: 0.210 | 0.149 (0.121 to 0.159), 95 %: 0.200 | 0.921 (0.594 to 1.247), 95 %: 1.301 | 0.563 (0.453 to 0.652), 95 %: 0.718 | 5.867 (3.138 to 8.505), 95 %: 8.487 |
| Glass cards | all | 0.387 (0.377 to 0.395) | 0.378 (0.375 to 0.403) | 0.394 (0.382 to 0.402) | 8.520 (8.313 to 9.010) | 0.646 (0.641 to 0.671) | 8.751 (8.614 to 8.962) |
| Glass cards | first frame | 0.367 (0.346 to 0.371) | 0.337 (0.336 to 0.348) | 0.352 (0.321 to 0.358) | 8.348 (8.313 to 8.509) | 0.568 (0.563 to 0.572) | 9.582 (9.438 to 9.638) |
| Seamless map | nothing | 0.253 (0.244 to 0.263) | 0.270 (0.266 to 0.300) | 0.297 (0.253 to 0.314) | 13.802 (13.642 to 13.870) | 1.214 (1.202 to 1.223) | 14.535 (14.344 to 15.301) |
| Seamless map | the place | 1.551 (1.290 to 1.564), 95 %: 2.311 | 1.849 (1.246 to 2.057), 95 %: 2.408 | 1.544 (1.307 to 1.601), 95 %: 2.034 | 11.507 (5.528 to 14.480), 95 %: 41.455 | 1.243 (0.982 to 1.272), 95 %: 1.292 | 37.728 (29.543 to 38.141), 95 %: 41.549 |
| Seamless map | all | 2.777 (2.754 to 3.403) | 2.791 (2.644 to 3.628) | 2.694 (2.644 to 3.046) | 43.261 (42.246 to 45.346) | 1.294 (1.245 to 1.360) | 44.349 (43.271 to 44.868) |
| Seamless map | first frame | 2.934 (2.876 to 3.085) | 3.008 (2.806 to 3.431) | 3.349 (2.941 to 3.543) | 42.385 (42.000 to 42.872) | 1.312 (1.263 to 1.379) | 35.478 (35.335 to 37.081) |
| Web article | nothing | 0.044 (0.044 to 0.046) | 0.039 (0.038 to 0.040) | 0.046 (0.046 to 0.048) | 0.102 (0.102 to 0.103) | 0.232 (0.230 to 0.232) | 0.240 (0.233 to 0.247) |
| Web article | the place | 0.045 (0.044 to 0.046), 95 %: 0.059 | 0.040 (0.037 to 0.041), 95 %: 0.053 | 0.046 (0.046 to 0.049), 95 %: 0.062 | 0.108 (0.107 to 0.108), 95 %: 0.118 | 0.272 (0.255 to 0.283), 95 %: 0.335 | 0.293 (0.263 to 0.300), 95 %: 0.351 |
| Web article | the place, by parts of a pixel | 0.067 (0.063 to 0.070), 95 %: 0.088 | 0.059 (0.057 to 0.062), 95 %: 0.075 | 0.071 (0.066 to 0.071), 95 %: 0.092 | 0.172 (0.167 to 0.185), 95 %: 0.230 | 0.357 (0.347 to 0.391), 95 %: 0.436 | 0.395 (0.364 to 0.427), 95 %: 0.480 |
| Web article | what moves | 0.044 (0.043 to 0.048) | 0.039 (0.039 to 0.043) | 0.046 (0.045 to 0.047) | 0.120 (0.117 to 0.126) | 0.251 (0.240 to 0.258) | 0.259 (0.253 to 0.280) |
| Web article | first frame | 0.287 (0.277 to 0.333) | 0.270 (0.259 to 0.281) | 0.274 (0.269 to 0.290) | 0.161 (0.156 to 0.162) | 0.339 (0.328 to 0.349) | 0.324 (0.319 to 0.385) |
| Web shop | nothing | 0.099 (0.097 to 0.103) | 0.098 (0.097 to 0.099) | 0.103 (0.101 to 0.106) | 0.263 (0.261 to 0.266) | 0.374 (0.370 to 0.416) | 0.444 (0.443 to 0.449) |
| Web shop | the place | 0.149 (0.112 to 0.187), 95 %: 0.272 | 0.139 (0.106 to 0.172), 95 %: 0.289 | 0.157 (0.116 to 0.191), 95 %: 0.243 | 0.347 (0.322 to 0.360), 95 %: 0.386 | 0.483 (0.466 to 0.568), 95 %: 0.587 | 0.542 (0.509 to 0.572), 95 %: 0.598 |
| Web shop | the place, by parts of a pixel | 0.170 (0.142 to 0.220), 95 %: 0.244 | 0.179 (0.147 to 0.192), 95 %: 0.233 | 0.176 (0.152 to 0.231), 95 %: 0.253 | 0.505 (0.444 to 0.632), 95 %: 0.680 | 0.658 (0.607 to 0.777), 95 %: 0.880 | 0.709 (0.632 to 0.753), 95 %: 0.870 |
| Web shop | what moves | 0.131 (0.120 to 0.134) | 0.134 (0.123 to 0.167) | 0.134 (0.127 to 0.140) | 0.303 (0.302 to 0.355) | 0.481 (0.445 to 0.591) | 0.547 (0.538 to 0.580) |
| Web shop | first frame | 0.643 (0.629 to 0.765) | 0.649 (0.586 to 0.673) | 0.630 (0.578 to 0.714) | 0.347 (0.343 to 0.384) | 0.503 (0.500 to 0.586) | 0.622 (0.560 to 0.816) |
| Web tables | nothing | 0.077 (0.075 to 0.080) | 0.074 (0.074 to 0.090) | 0.086 (0.085 to 0.088) | 0.796 (0.793 to 0.818) | 0.648 (0.642 to 0.654) | 1.184 (1.163 to 1.227) |
| Web tables | the place | 0.093 (0.086 to 0.094), 95 %: 0.142 | 0.089 (0.088 to 0.092), 95 %: 0.169 | 0.103 (0.097 to 0.103), 95 %: 0.150 | 0.815 (0.804 to 0.824), 95 %: 0.840 | 0.711 (0.707 to 0.715), 95 %: 0.744 | 1.206 (1.202 to 1.246), 95 %: 1.293 |
| Web tables | the place, by parts of a pixel | 0.161 (0.155 to 0.165), 95 %: 0.204 | 0.152 (0.146 to 0.156), 95 %: 0.187 | 0.165 (0.161 to 0.168), 95 %: 0.189 | 0.965 (0.951 to 0.981), 95 %: 1.045 | 0.862 (0.860 to 0.878), 95 %: 0.916 | 1.340 (1.323 to 1.395), 95 %: 1.431 |
| Web tables | what moves | 0.136 (0.131 to 0.148) | 0.125 (0.123 to 0.129) | 0.141 (0.139 to 0.145) | 1.002 (0.968 to 1.006) | 0.672 (0.663 to 0.679) | 1.266 (1.222 to 1.270) |
| Web tables | first frame | 0.230 (0.214 to 0.237) | 0.224 (0.213 to 0.243) | 0.229 (0.224 to 0.239) | 1.247 (1.235 to 1.290) | 0.863 (0.832 to 0.877) | 1.452 (1.414 to 1.476) |
| Web feed | nothing | 0.122 (0.122 to 0.126) | 0.122 (0.121 to 0.139) | 0.128 (0.125 to 0.157) | 0.238 (0.236 to 0.239) | 0.322 (0.321 to 0.324) | 0.396 (0.382 to 0.398) |
| Web feed | the place | 0.120 (0.116 to 0.137), 95 %: 0.172 | 0.118 (0.114 to 0.137), 95 %: 0.183 | 0.123 (0.116 to 0.160), 95 %: 0.195 | 0.210 (0.207 to 0.211), 95 %: 0.242 | 0.319 (0.300 to 0.321), 95 %: 0.354 | 0.390 (0.372 to 0.397), 95 %: 0.434 |
| Web feed | the place, by parts of a pixel | 0.134 (0.128 to 0.170), 95 %: 0.184 | 0.134 (0.128 to 0.151), 95 %: 0.174 | 0.135 (0.128 to 0.191), 95 %: 0.204 | 0.242 (0.235 to 0.267), 95 %: 0.288 | 0.488 (0.363 to 0.492), 95 %: 0.565 | 0.453 (0.442 to 0.479), 95 %: 0.515 |
| Web feed | what moves | 0.145 (0.139 to 0.206) | 0.142 (0.139 to 0.192) | 0.147 (0.141 to 0.149) | 0.273 (0.254 to 0.280) | 0.505 (0.449 to 0.527) | 0.419 (0.413 to 0.427) |
| Web feed | first frame | 0.344 (0.337 to 0.371) | 0.329 (0.326 to 0.387) | 0.343 (0.336 to 0.455) | 0.298 (0.290 to 0.301) | 0.477 (0.416 to 0.488) | 0.680 (0.605 to 0.688) |
| Web animations | nothing | 0.131 (0.129 to 0.132) | 0.141 (0.124 to 0.211) | 0.134 (0.130 to 0.158) | 0.249 (0.249 to 0.255) | 0.315 (0.314 to 0.403) | 0.485 (0.483 to 0.512) |
| Web animations | the place | 0.138 (0.067 to 0.146), 95 %: 0.201 | 0.132 (0.064 to 0.135), 95 %: 0.224 | 0.142 (0.067 to 0.220), 95 %: 0.248 | 0.264 (0.209 to 0.269), 95 %: 0.296 | 0.332 (0.212 to 0.482), 95 %: 0.526 | 0.550 (0.414 to 0.691), 95 %: 0.779 |
| Web animations | the place, by parts of a pixel | 0.233 (0.151 to 0.236), 95 %: 0.294 | 0.220 (0.134 to 0.234), 95 %: 0.256 | 0.227 (0.139 to 0.239), 95 %: 0.285 | 0.339 (0.232 to 0.347), 95 %: 0.710 | 0.393 (0.277 to 0.596), 95 %: 0.762 | 0.761 (0.469 to 0.821), 95 %: 1.336 |
| Web animations | what moves | 0.410 (0.341 to 0.450) | 0.382 (0.354 to 0.386) | 0.377 (0.336 to 0.408) | 3.328 (2.713 to 4.644) | 2.434 (1.995 to 4.115) | 3.168 (1.393 to 4.439) |
| Web animations | first frame | 0.209 (0.194 to 0.219) | 0.192 (0.173 to 0.276) | 0.204 (0.192 to 0.253) | 0.298 (0.297 to 0.303) | 0.372 (0.358 to 0.435) | 0.553 (0.546 to 0.640) |
| Web game | nothing | 0.130 (0.128 to 0.159) | 0.128 (0.127 to 0.134) | 0.137 (0.135 to 0.140) | 0.440 (0.394 to 0.460) | 0.605 (0.508 to 0.648) | 0.542 (0.537 to 0.622) |
| Web game | the place | 0.146 (0.131 to 0.161), 95 %: 0.200 | 0.147 (0.136 to 0.161), 95 %: 0.207 | 0.155 (0.131 to 0.168), 95 %: 0.210 | 0.421 (0.284 to 0.530), 95 %: 0.619 | 0.427 (0.290 to 0.725), 95 %: 0.761 | 0.574 (0.220 to 1.053), 95 %: 1.119 |
| Web game | the place, by parts of a pixel | 0.229 (0.141 to 0.251), 95 %: 0.284 | 0.215 (0.141 to 0.255), 95 %: 0.276 | 0.211 (0.139 to 0.264), 95 %: 0.284 | 0.463 (0.236 to 1.106), 95 %: 1.372 | 0.743 (0.311 to 0.807), 95 %: 0.869 | 0.946 (0.256 to 1.214), 95 %: 1.279 |
| Web game | what moves | 0.149 (0.148 to 0.150) | 0.147 (0.146 to 0.148) | 0.156 (0.155 to 0.161) | 0.464 (0.441 to 0.563) | 0.730 (0.721 to 0.870) | 0.864 (0.858 to 1.035) |
| Web game | first frame | 0.377 (0.348 to 0.398) | 0.359 (0.356 to 0.367) | 0.369 (0.360 to 0.390) | 1.020 (0.968 to 1.098) | 0.636 (0.570 to 0.762) | 1.127 (1.106 to 1.205) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.75, 0.00 % | 12.98, 0.00 % | 12.98, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.68, 0.00 % | 13.93, 0.00 % | 13.93, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.98, 0.00 % | 13.26, 0.00 % | 13.26, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.00, 0.00 % | 0.03, 0.00 % | 0.03, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.02, 0.00 % | 0.07, 0.00 % | 0.07, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.23, 0.00 % | 3.28, 0.01 % | 3.26, 0.04 % | 3.26, 0.01 % |
| List | 0.00, 0.00 % | 0.36, 0.00 % | 0.37, 0.00 % | 0.48, 0.00 % | 0.36, 0.00 % |
| Icons | 0.00, 0.00 % | 0.99, 0.00 % | 1.16, 0.19 % | 1.16, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.13, 0.00 % | 0.22, 0.00 % | 0.41, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.70, 0.00 % | 3.73, 0.13 % | 3.84, 0.14 % | 3.68, 0.02 % |
| Mixed shapes | 0.00, 0.00 % | 2.82, 0.00 % | 3.01, 0.02 % | 2.92, 0.02 % | 2.94, 0.00 % |
| Mixed, repeated ground | 0.00, 0.00 % | 2.09, 0.00 % | 2.35, 0.01 % | 2.31, 0.01 % | 2.29, 0.00 % |
| Mixed, clip by a path | 0.00, 0.00 % | 2.81, 0.00 % | 3.00, 0.02 % | 2.91, 0.02 % | 2.93, 0.00 % |
| Mixed, often a rare thing | 0.00, 0.00 % | 2.79, 0.02 % | 2.99, 0.04 % | 2.90, 0.02 % | 2.92, 0.02 % |
| Editor | 0.00, 0.00 % | 0.22, 0.00 % | 0.86, 0.18 % | 0.86, 0.18 % | 0.86, 0.18 % |
| Page | 0.00, 0.00 % | 0.48, 0.00 % | 12.30, 7.08 % | 12.30, 7.08 % | 12.30, 7.08 % |
| Cut pictures | 0.00, 0.00 % | 0.16, 0.00 % | 0.23, 0.01 % | 0.24, 0.01 % | 0.17, 0.00 % |
| Fading rows | 0.00, 0.00 % | 8.11, 0.00 % | 8.16, 0.01 % | 8.16, 0.01 % | 8.16, 0.00 % |
| Small groups | 0.00, 0.00 % | 2.64, 0.00 % | 2.65, 0.00 % | 2.64, 0.00 % | 2.64, 0.00 % |
| Nested layers | 0.00, 0.00 % | 11.40, 0.00 % | 11.50, 0.00 % | 11.50, 0.00 % | 11.50, 0.00 % |
| Blended cards | 0.00, 0.00 % | 3.78, 0.26 % | 3.78, 0.68 % | 3.78, 0.68 % | 3.78, 0.68 % |
| Shadows | 0.00, 0.00 % | 1.70, 0.00 % | 1.85, 0.00 % | 1.70, 0.00 % | 1.70, 0.00 % |
| Soft icons | 0.00, 0.00 % | 1.05, 0.00 % | 1.06, 0.00 % | 1.06, 0.00 % | 1.06, 0.00 % |
| Blurred window | 0.00, 0.00 % | 7.50, 0.00 % | 7.57, 0.00 % | 7.54, 0.00 % | 7.55, 0.00 % |
| Slanted blur | 0.00, 0.00 % | 7.16, 0.00 % | 7.17, 0.00 % | 7.11, 0.00 % | 7.15, 0.00 % |
| Glass cards | 0.00, 0.00 % | 3.44, 0.00 % | 3.42, 0.01 % | 3.40, 0.02 % | 3.40, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |
| Web article | 0.00, 0.00 % | 0.09, 0.00 % | 0.56, 0.19 % | 0.56, 0.19 % | 0.56, 0.19 % |
| Web shop | 0.00, 0.00 % | 1.37, 0.02 % | 1.71, 0.20 % | 1.71, 0.20 % | 1.71, 0.19 % |
| Web tables | 0.00, 0.00 % | 0.54, 0.00 % | 1.17, 0.36 % | 1.17, 0.36 % | 1.16, 0.36 % |
| Web feed | 0.00, 0.00 % | 0.18, 0.00 % | 0.42, 0.15 % | 0.42, 0.15 % | 0.42, 0.15 % |
| Web animations | 0.00, 0.00 % | 10.77, 1.11 % | 11.03, 1.21 % | 11.02, 1.21 % | 11.02, 1.21 % |
| Web game | 0.00, 0.00 % | 2.25, 0.01 % | 2.58, 0.19 % | 2.59, 0.19 % | 2.59, 0.19 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.524 | 0.922 | 0.267 | 2.498 | 1 | 0 |
| Map | seamless | 3.075 | 3.156 | 0.251 | 4.083 | 2 | 182644 |
| OneCell | none | 1.663 | 1.294 | 0.340 | 0.340 | 1 | 0 |
| OneCell | seamless | 39.117 | 38.240 | 0.758 | 3.187 | 2 | 10000 |
| Front | none | 0.835 | 0.798 | 1.253 | 2.684 | 1 | 0 |
| Front | seamless | 5.451 | 5.268 | 3.608 | 9.137 | 2 | 208959 |
| FrontOpaque | none | 0.241 | 0.246 | 0.726 | 2.260 | 1 | 0 |
| FrontOpaque | seamless | 0.648 | 0.709 | 1.939 | 7.924 | 2 | 3809 |
| Lines | none | 1.175 | 1.108 | 0.085 | 0.085 | 1 | 0 |
| Lines | seamless | 16.815 | 15.939 | 0.155 | 1.786 | 2 | 265979 |
| Images | none | 0.594 | 0.608 | 0.073 | 0.106 | 1 | 0 |
| Images | seamless | 1.232 | 1.514 | 0.098 | 0.263 | 2 | 37807 |
| ManyLarge | none | 96.300 | 90.271 | 0.037 | 0.033 | 1 | 0 |
| ManyLarge | seamless | 443.683 | 421.934 | 0.091 | 0.496 | 2 | 28800 |

### The creation of the pipelines

Apple M4 Pro, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 32.8 (25.9-33.2) | 0.5 (0.4-0.6) | 0.9 (0.7-0.9) |
| gradient | 32.9 (30.4-33.9) | 24.3 (23.9-26.9) | 24.3 (23.9-26.9) |
| image | 31.3 (27.4-31.7) | 51.0 (50.4-51.6) | 51.0 (50.4-51.6) |
| clip by a path | 27.7 (25.9-28.6) | 106.3 (105.1-109.8) | 106.3 (105.1-109.8) |
| all three | 25.7 (25.4-26.2) | 106.6 (105.9-108.1) | 106.6 (105.9-108.1) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 32.1 (31.7-32.2) | 73.6 (73.2-74.6) |
| only colors, same device | 1.1 (1.1-1.7) | 1.1 (1.1-80.2) |
| gradient, new device | 35.0 (34.5-37.0) | 77.8 (76.4-79.4) |
| gradient, same device | 1.1 (1.1-2.4) | 1.1 (1.1-81.5) |
| image, new device | 57.5 (57.1-60.4) | 102.8 (102.4-108.1) |
| image, same device | 1.5 (1.4-1.9) | 1.5 (1.4-83.6) |
| clip by a path, new device | 117.3 (116.0-117.6) | 158.6 (157.3-159.3) |
| clip by a path, same device | 1.2 (1.1-1.7) | 1.2 (1.1-80.6) |
| all three, new device | 113.6 (112.3-114.2) | 159.3 (158.4-159.8) |
| all three, same device | 1.4 (1.2-1.8) | 1.4 (1.2-80.2) |

## How long it took

- **The processor:** 33.0 minutes. In seconds: Animation 48, BitmapColor 53, Codec 132, Color 47, Flatten 52, Frame 49, GlyphPainting 39, GradientGamut 62, GradientPieces 316, HitTest 74, LongLine 36, Matrix 57, NewGradients 52, Paint 38, PlaneSpace 39, Point 39, PointKernel 75, Recording 40, Rect 43, ShortRun 37, Stroke 172, StrokeView 59, SvgPath 63, TextAnalysis 69, TextLayout 84, TextShaping 49, Tile 82, Video 41, VisibleImages 38
- **Apple M4 Pro:** 16.0 minutes. In seconds: Clock 4, "XenoAtom, no depth" 1, "XenoAtom, sRGB numbers" 1, "Skia Ganesh" 1, "Skia Graphite, 4 samples" 1, "Skia Graphite, exact edges" 1, Layers 146, Nothing 23, Dashboard 25, List 25, Icons 25, Map 39, "Moving shapes" 27, "Mixed shapes" 9, "Mixed, repeated ground" 9, "Mixed, clip by a path" 10, "Mixed, often a rare thing" 10, Editor 25, Page 25, "Cut pictures" 25, "Fading rows" 26, "Small groups" 26, "Nested layers" 24, "Blended cards" 25, Shadows 25, "Soft icons" 33, "Blurred window" 26, "Slanted blur" 28, "Glass cards" 26, "Seamless map" 40, "Web article" 30, "Web shop" 31, "Web tables" 31, "Web feed" 30, "Web animations" 31, "Web game" 31, "Seamless layers" 35, Pipelines 31
