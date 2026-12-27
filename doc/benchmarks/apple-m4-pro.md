# Apple M4 Pro

- Processor: Apple M4 Pro
- GPU 0: Apple M4 Pro, a GPU that shares the memory of the processor, driver KosmicKrisp vulkan-sdk-1.4.370, Vulkan 1.4.370.0

What other programs used meanwhile:

- The processor: 0.3 cores of the processor (com.apple.WebKit.WebContent 0.2)
- Apple M4 Pro: 0.4 cores of the processor (com.apple.WebKit.WebContent 0.2, CodeAlta 0.1) and 0.1 % of this GPU (iTerm2 0.1 %)

Written by `dotnet run -c Release -- all` on 2026-12-27. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks/readme.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.

## The computer

- BenchmarkDotNet v0.16.0-preview.2, macOS 27.3.1 (26C91) [Darwin 27.3.0]
- Apple M4 Pro, 1 CPU, 14 logical and 14 physical cores
- Memory: 48 GB Total, 16.47 GB Available
- .NET SDK 11.0.100
- .NET 11.0.0, SkiaSharp 4.159.0, XenoAtom.Graphics 1.3.0
- Skia: on Metal, without the driver for Vulkan that ours needs
- Commit: c1ede48323192b1fc64a2c4597346eb057267ef8

## The processor

One thread, except where a benchmark says something else.

### Animation

| Method             | Categories  | Mean        | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------- |------------ |------------:|---------:|---------:|------:|--------:|----------:|------------:|
| PlayPhotoGif       | GIF, photo  |  2,605.5 μs | 63.01 μs | 41.68 μs |  0.94 |    0.02 |  35.44 KB |       22.24 |
| PlayPhotoGif_Skia  | GIF, photo  |  2,759.6 μs | 33.60 μs | 19.99 μs |  1.00 |    0.00 |   1.59 KB |        1.00 |
|                    |             |             |          |          |       |         |           |             |
| PlayWindowGif      | GIF, window |    359.1 μs |  4.28 μs |  2.83 μs |  1.58 |    0.03 |  35.44 KB |       22.24 |
| PlayWindowGif_Skia | GIF, window |    227.0 μs |  7.12 μs |  4.24 μs |  1.00 |    0.00 |   1.59 KB |        1.00 |
|                    |             |             |          |          |       |         |           |             |
| PlayPhotoPng       | PNG, photo  | 10,899.2 μs | 92.98 μs | 61.50 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |          |          |       |         |           |             |
| PlayWindowPng      | PNG, window |    456.6 μs |  6.04 μs |  3.99 μs |     ? |       ? |   3.48 KB |           ? |

### BitmapColor

| Method          | Categories       | Mean        | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|---------------- |----------------- |------------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg      | JPEG, Display P3 | 12,871.5 μs |  45.75 μs |  27.23 μs |  0.55 |    0.00 | 11205432 B |    6,545.23 |
| DecodeJpeg_Skia | JPEG, Display P3 | 23,476.1 μs | 178.57 μs | 118.11 μs |  1.00 |    0.00 |     1712 B |        1.00 |
|                 |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | Red and blue     |    479.5 μs |  25.77 μs |  15.34 μs |     ? |       ? | 11182974 B |           ? |
|                 |                  |             |           |           |       |         |            |             |
| ToLinear        | To linear light  |  5,335.6 μs |  33.40 μs |  19.87 μs |  0.76 |    0.00 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | To linear light  |  7,059.5 μs |  50.28 μs |  33.25 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |                  |             |           |           |       |         |            |             |
| ToSrgb          | To sRGB          |  5,819.8 μs |  41.37 μs |  24.62 μs |  0.74 |    0.00 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | To sRGB          |  7,820.9 μs |  31.63 μs |  20.92 μs |  1.00 |    0.00 |      224 B |        1.00 |

### Codec

| Method                 | Categories                       | Mean       | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|----------------------- |--------------------------------- |-----------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg             | Decode JPEG                      |   4.323 ms | 0.0581 ms | 0.0384 ms |  1.30 |    0.02 | 11203418 B |    6,544.05 |
| DecodeJpeg_Skia        | Decode JPEG                      |   3.319 ms | 0.0524 ms | 0.0346 ms |  1.00 |    0.00 |     1712 B |        1.00 |
| DecodeJpeg_Quarter     | Decode JPEG                      |   2.201 ms | 0.0430 ms | 0.0256 ms |  0.66 |    0.01 |   721664 B |      421.53 |
| DecodeJpeg_InParts     | Decode JPEG                      |   4.537 ms | 0.0254 ms | 0.0151 ms |  1.37 |    0.01 |    21376 B |       12.49 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodePhotoPng         | Decode PNG, photo                |  13.285 ms | 0.0862 ms | 0.0513 ms |  1.01 |    0.01 | 11183032 B |    6,532.14 |
| DecodePhotoPng_InParts | Decode PNG, photo                |  13.746 ms | 0.1075 ms | 0.0711 ms |  1.04 |    0.01 |     1184 B |        0.69 |
| DecodePhotoPng_Skia    | Decode PNG, photo                |  13.203 ms | 0.1533 ms | 0.0912 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWindowPng        | Decode PNG, window               |   2.143 ms | 0.0218 ms | 0.0144 ms |  0.64 |    0.00 | 11183188 B |    6,532.24 |
| DecodeWindowPng_Skia   | Decode PNG, window               |   3.363 ms | 0.0265 ms | 0.0139 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWebP             | Decode WebP                      |   6.507 ms | 0.0443 ms | 0.0264 ms |  1.28 |    0.01 | 11187942 B |    6,535.01 |
| DecodeWebP_InParts     | Decode WebP                      |   6.411 ms | 0.0813 ms | 0.0538 ms |  1.26 |    0.01 |     5384 B |        3.14 |
| DecodeWebP_Skia        | Decode WebP                      |   5.086 ms | 0.0553 ms | 0.0366 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodePhotoWebP        | Decode WebP without loss, photo  |  34.763 ms | 0.1898 ms | 0.1129 ms |  1.19 |    0.03 | 11198768 B |    6,541.34 |
| DecodePhotoWebP_Skia   | Decode WebP without loss, photo  |  29.244 ms | 1.3298 ms | 0.8796 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| DecodeWindowWebP       | Decode WebP without loss, window |   2.511 ms | 0.0281 ms | 0.0186 ms |  0.93 |    0.01 | 11200037 B |    6,542.08 |
| DecodeWindowWebP_Skia  | Decode WebP without loss, window |   2.703 ms | 0.0285 ms | 0.0188 ms |  1.00 |    0.00 |     1712 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodeJpeg             | Encode JPEG                      |   5.829 ms | 0.0825 ms | 0.0546 ms |  0.71 |    0.01 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | Encode JPEG                      |   8.208 ms | 0.0518 ms | 0.0308 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodePhotoPng         | Encode PNG, photo                | 133.879 ms | 0.4002 ms | 0.2093 ms |  0.34 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | Encode PNG, photo                | 392.271 ms | 2.0565 ms | 1.3603 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |                                  |            |           |           |       |         |            |             |
| EncodeWindowPng        | Encode PNG, window               |  22.887 ms | 0.2682 ms | 0.1774 ms |  0.40 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | Encode PNG, window               |  56.564 ms | 0.8345 ms | 0.4966 ms |  1.00 |    0.00 |      320 B |        1.00 |

### Color

| Method           | Mean       | Error     | StdDev    |
|----------------- |-----------:|----------:|----------:|
| FromSrgb         |  0.5099 ns | 0.0022 ns | 0.0011 ns |
| FromSrgbOneByOne |  0.7213 ns | 0.0011 ns | 0.0007 ns |
| ToSrgb           |  1.1265 ns | 0.0021 ns | 0.0014 ns |
| ToSrgbOneByOne   |  1.2941 ns | 0.0034 ns | 0.0022 ns |
| ToSrgbWithPow    | 11.3417 ns | 0.0508 ns | 0.0336 ns |
| Lerp             |  1.0043 ns | 0.0121 ns | 0.0080 ns |
| LerpSrgb         | 73.9363 ns | 0.9764 ns | 0.6459 ns |
| LerpOklab        | 23.4116 ns | 0.1983 ns | 0.1312 ns |

### Flatten

| Method      | Path     | Mean         | Error       | StdDev      | Ratio | RatioSD |
|------------ |--------- |-------------:|------------:|------------:|------:|--------:|
| **Flatten**     | **Circle**   |     **204.0 ns** |     **1.02 ns** |     **0.61 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Circle   |     803.0 ns |     6.79 ns |     4.49 ns |  3.94 |    0.02 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Cubics**   | **216,170.8 ns** | **1,772.49 ns** | **1,054.78 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Cubics   | 496,782.1 ns | 2,533.89 ns | 1,676.01 ns |  2.30 |    0.01 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Polyline** |   **6,188.5 ns** |    **52.68 ns** |    **34.84 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Polyline |  52,095.7 ns |   357.20 ns |   236.27 ns |  8.42 |    0.06 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text13**   |   **9,863.8 ns** |    **46.49 ns** |    **27.67 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text13   |  30,860.9 ns |   840.08 ns |   555.66 ns |  3.13 |    0.05 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text32**   |  **14,632.6 ns** |    **85.93 ns** |    **56.84 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text32   |  39,607.2 ns |   325.82 ns |   215.51 ns |  2.71 |    0.02 |

### Frame

| Method | Scene         | Mean      | Error    | StdDev   |
|------- |-------------- |----------:|---------:|---------:|
| **Build**  | **Board**         | **200.36 μs** | **0.285 μs** | **0.189 μs** |
| **Build**  | **Dashboard**     |  **26.63 μs** | **0.144 μs** | **0.086 μs** |
| **Build**  | **Editor**        |  **17.92 μs** | **0.096 μs** | **0.057 μs** |
| **Build**  | **Icons**         | **150.93 μs** | **0.665 μs** | **0.440 μs** |
| **Build**  | **List**          |  **30.06 μs** | **0.132 μs** | **0.087 μs** |
| **Build**  | **Map**           | **149.90 μs** | **0.938 μs** | **0.621 μs** |
| **Build**  | **Moving shapes** | **332.80 μs** | **2.298 μs** | **1.202 μs** |
| **Build**  | **Page**          |  **19.19 μs** | **0.202 μs** | **0.134 μs** |

### GlyphPainting

| Method | Kind   | Mean       | Error    | StdDev   | Gen0   | Allocated |
|------- |------- |-----------:|---------:|---------:|-------:|----------:|
| **Paint**  | **Bitmap** |   **182.2 ns** |  **1.01 ns** |  **0.60 ns** |      **-** |         **-** |
| **Paint**  | **Graph**  | **3,843.5 ns** | **28.11 ns** | **16.73 ns** | **1.0809** |    **9120 B** |
| **Paint**  | **Layers** | **6,321.0 ns** | **38.53 ns** | **25.49 ns** | **2.5100** |   **21336 B** |

### GradientGamut

| Method       | Interpolation | BlendSpace  | Mean         | Error       | StdDev      | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------- |-------------- |------------ |-------------:|------------:|------------:|------:|--------:|-------:|----------:|------------:|
| **WithoutGamut** | **EncodedSrgb**   | **Linear**      |     **747.7 ns** |     **5.77 ns** |     **3.82 ns** |  **1.00** |    **0.00** | **0.0811** |     **736 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | Linear      |     762.7 ns |     5.11 ns |     3.38 ns |  1.02 |    0.01 | 0.0840 |     736 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **EncodedSrgb**   | **EncodedSrgb** |     **129.2 ns** |     **0.47 ns** |     **0.31 ns** |  **1.00** |    **0.00** | **0.0567** |     **480 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | EncodedSrgb |     129.1 ns |     0.87 ns |     0.52 ns |  1.00 |    0.00 | 0.0565 |     480 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **Linear**      |     **117.0 ns** |     **1.17 ns** |     **0.77 ns** |  **1.00** |    **0.00** | **0.0569** |     **480 B** |        **1.00** |
| WithGamut    | Oklab         | Linear      |     140.4 ns |     0.98 ns |     0.65 ns |  1.20 |    0.01 | 0.0573 |     480 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **EncodedSrgb** |   **1,988.6 ns** |    **16.54 ns** |    **10.94 ns** |  **1.00** |    **0.00** | **0.2564** |    **2176 B** |        **1.00** |
| WithGamut    | Oklab         | EncodedSrgb |   2,007.7 ns |    18.66 ns |    12.34 ns |  1.01 |    0.01 | 0.2602 |    2176 B |        1.00 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **Linear**      |   **4,131.2 ns** |    **22.94 ns** |    **13.65 ns** |  **1.00** |    **0.00** | **0.0819** |     **864 B** |        **1.00** |
| WithGamut    | Oklch         | Linear      | 273,179.7 ns | 1,087.49 ns |   647.15 ns | 66.13 |    0.25 |      - |    5888 B |        6.81 |
|              |               |             |              |             |             |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **EncodedSrgb** |  **35,693.3 ns** |   **269.81 ns** |   **178.47 ns** |  **1.00** |    **0.00** | **0.3551** |    **3200 B** |        **1.00** |
| WithGamut    | Oklch         | EncodedSrgb | 306,432.4 ns | 2,294.80 ns | 1,517.87 ns |  8.59 |    0.06 |      - |    5952 B |        1.86 |

### GradientPieces

| Method                     | Stops | Interpolation | Mean            | Error         | StdDev        | Ratio    | RatioSD | Gen0    | Gen1    | Gen2    | Allocated | Alloc Ratio |
|--------------------------- |------ |-------------- |----------------:|--------------:|--------------:|---------:|--------:|--------:|--------:|--------:|----------:|------------:|
| **Gradient**                   | **2**     | **Linear**        |        **31.27 ns** |      **0.287 ns** |      **0.190 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Linear        |        88.66 ns |      0.707 ns |      0.468 ns |     2.84 |    0.02 |  0.0573 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Linear        |       798.41 ns |      9.095 ns |      5.412 ns |    25.54 |    0.22 |  0.0955 |       - |       - |     800 B |        2.22 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **EncodedSrgb**   |        **31.95 ns** |      **0.357 ns** |      **0.236 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | EncodedSrgb   |       337.16 ns |      2.799 ns |      1.851 ns |    10.55 |    0.09 |  0.0643 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | EncodedSrgb   |       130.34 ns |      0.780 ns |      0.464 ns |     4.08 |    0.03 |  0.0562 |       - |       - |     480 B |        1.33 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklab**         |        **31.05 ns** |      **0.195 ns** |      **0.129 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklab         |       116.08 ns |      0.818 ns |      0.541 ns |     3.74 |    0.02 |  0.0564 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Oklab         |       637.98 ns |      5.467 ns |      3.616 ns |    20.54 |    0.14 |  0.0762 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklch**         |        **31.01 ns** |      **0.237 ns** |      **0.157 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklch         |     2,794.73 ns |     21.356 ns |     14.126 ns |    90.13 |    0.62 |  0.0844 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Oklch         |     6,249.62 ns |     37.330 ns |     22.215 ns |   201.56 |    1.19 |  0.0628 |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lab**           |        **30.95 ns** |      **0.216 ns** |      **0.143 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lab           |       278.26 ns |      1.956 ns |      1.294 ns |     8.99 |    0.06 |  0.0557 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Lab           |     2,348.88 ns |     15.086 ns |      9.978 ns |    75.89 |    0.45 |  0.0702 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lch**           |        **31.14 ns** |      **0.667 ns** |      **0.441 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lch           |     2,231.10 ns |     14.560 ns |      9.631 ns |    71.66 |    1.01 |  0.0667 |       - |       - |     672 B |        1.87 |
| Gradient_AndPiecesForSrgb  | 2     | Lch           |     6,188.89 ns |     43.683 ns |     28.894 ns |   198.78 |    2.81 |  0.0616 |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hsl**           |        **30.77 ns** |      **0.264 ns** |      **0.175 ns** |     **1.00** |    **0.00** |  **0.0427** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hsl           |     3,526.40 ns |     20.010 ns |     13.235 ns |   114.62 |    0.74 |  0.0706 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Hsl           |     3,921.11 ns |     32.366 ns |     21.408 ns |   127.45 |    0.95 |  0.0778 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hwb**           |        **30.74 ns** |      **0.242 ns** |      **0.160 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hwb           |     1,917.98 ns |     20.720 ns |     10.837 ns |    62.40 |    0.46 |  0.0575 |       - |       - |     608 B |        1.69 |
| Gradient_AndPiecesForSrgb  | 2     | Hwb           |     2,987.81 ns |     27.107 ns |     17.930 ns |    97.20 |    0.74 |  0.0594 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **DisplayP3**     |        **30.75 ns** |      **0.330 ns** |      **0.218 ns** |     **1.00** |    **0.00** |  **0.0429** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | DisplayP3     |     1,297.07 ns |     10.744 ns |      7.106 ns |    42.19 |    0.36 |  0.0645 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | DisplayP3     |     2,261.94 ns |     47.079 ns |     31.140 ns |    73.57 |    1.09 |  0.0445 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **A98Rgb**        |        **30.63 ns** |      **0.465 ns** |      **0.277 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | A98Rgb        |     1,189.23 ns |      8.999 ns |      5.952 ns |    38.83 |    0.38 |  0.0593 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | A98Rgb        |     2,136.37 ns |     13.808 ns |      9.133 ns |    69.75 |    0.66 |  0.0640 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **ProPhotoRgb**   |        **30.69 ns** |      **0.187 ns** |      **0.124 ns** |     **1.00** |    **0.00** |  **0.0428** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | ProPhotoRgb   |     1,243.05 ns |     10.489 ns |      6.938 ns |    40.51 |    0.27 |  0.0621 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | ProPhotoRgb   |     4,869.10 ns |     34.157 ns |     22.593 ns |   158.67 |    0.93 |  0.0483 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Rec2020**       |        **30.51 ns** |      **0.373 ns** |      **0.222 ns** |     **1.00** |    **0.00** |  **0.0430** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Rec2020       |     1,249.04 ns |     10.506 ns |      6.949 ns |    40.93 |    0.36 |  0.0623 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | Rec2020       |     3,536.68 ns |     23.609 ns |     15.616 ns |   115.91 |    0.94 |  0.0709 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Linear**        |        **86.49 ns** |      **0.917 ns** |      **0.606 ns** |     **1.00** |    **0.00** |  **0.1113** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Linear        |       346.16 ns |      3.850 ns |      2.291 ns |     4.00 |    0.04 |  0.1693 |       - |       - |    1440 B |        1.54 |
| Gradient_AndPiecesForSrgb  | 8     | Linear        |     6,175.85 ns |     71.299 ns |     47.160 ns |    71.41 |    0.71 |  0.5515 |       - |       - |    5056 B |        5.40 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **EncodedSrgb**   |        **86.44 ns** |      **0.860 ns** |      **0.569 ns** |     **1.00** |    **0.00** |  **0.1119** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | EncodedSrgb   |     3,614.56 ns |     34.679 ns |     22.938 ns |    41.82 |    0.37 |  0.3944 |       - |       - |    3584 B |        3.83 |
| Gradient_AndPiecesForSrgb  | 8     | EncodedSrgb   |       524.70 ns |      5.660 ns |      3.743 ns |     6.07 |    0.06 |  0.1679 |       - |       - |    1440 B |        1.54 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklab**         |        **86.17 ns** |      **1.049 ns** |      **0.624 ns** |     **1.00** |    **0.00** |  **0.1116** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklab         |     1,199.46 ns |      6.315 ns |      4.177 ns |    13.92 |    0.11 |  0.3338 |       - |       - |    2880 B |        3.08 |
| Gradient_AndPiecesForSrgb  | 8     | Oklab         |     6,305.84 ns |     44.162 ns |     29.210 ns |    73.18 |    0.60 |  0.5045 |       - |       - |    4736 B |        5.06 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklch**         |        **86.37 ns** |      **1.932 ns** |      **1.150 ns** |     **1.00** |    **0.00** |  **0.1111** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklch         |    21,163.07 ns |    253.955 ns |    167.975 ns |   245.08 |    3.57 |  0.4209 |       - |       - |    4480 B |        4.79 |
| Gradient_AndPiecesForSrgb  | 8     | Oklch         |   145,943.10 ns |  1,500.942 ns |    992.780 ns | 1,690.08 |   23.75 |       - |       - |       - |    9600 B |       10.26 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lab**           |        **85.70 ns** |      **0.838 ns** |      **0.554 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lab           |     3,348.21 ns |     40.156 ns |     26.561 ns |    39.07 |    0.38 |  0.3303 |       - |       - |    2816 B |        3.01 |
| Gradient_AndPiecesForSrgb  | 8     | Lab           |    33,699.74 ns |    224.984 ns |    148.813 ns |   393.24 |    2.93 |  0.3378 |       - |       - |    4672 B |        4.99 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lch**           |        **86.26 ns** |      **1.045 ns** |      **0.691 ns** |     **1.00** |    **0.00** |  **0.1114** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lch           |    19,441.07 ns |    193.222 ns |    127.804 ns |   225.40 |    2.24 |  0.3870 |       - |       - |    4288 B |        4.58 |
| Gradient_AndPiecesForSrgb  | 8     | Lch           |   115,330.11 ns |  1,415.570 ns |    936.312 ns | 1,337.13 |   14.61 |       - |       - |       - |    7872 B |        8.41 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hsl**           |        **85.70 ns** |      **0.566 ns** |      **0.296 ns** |     **1.00** |    **0.00** |  **0.1114** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hsl           |    37,144.16 ns |    238.501 ns |    141.928 ns |   433.44 |    2.12 |  0.3698 |       - |       - |    5120 B |        5.47 |
| Gradient_AndPiecesForSrgb  | 8     | Hsl           |    25,102.98 ns |    191.371 ns |    126.580 ns |   292.93 |    1.70 |  0.2500 |       - |       - |    3712 B |        3.97 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hwb**           |        **86.07 ns** |      **0.596 ns** |      **0.394 ns** |     **1.00** |    **0.00** |  **0.1118** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hwb           |    24,634.97 ns |    261.237 ns |    172.792 ns |   286.23 |    2.29 |  0.2470 |       - |       - |    4096 B |        4.38 |
| Gradient_AndPiecesForSrgb  | 8     | Hwb           |    19,405.66 ns |    178.473 ns |    118.049 ns |   225.47 |    1.64 |  0.3858 |       - |       - |    3328 B |        3.56 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **DisplayP3**     |        **85.76 ns** |      **0.389 ns** |      **0.204 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | DisplayP3     |    11,687.07 ns |    126.732 ns |     83.825 ns |   136.28 |    0.98 |  0.3434 |       - |       - |    3136 B |        3.35 |
| Gradient_AndPiecesForSrgb  | 8     | DisplayP3     |    43,012.24 ns |    329.805 ns |    218.146 ns |   501.56 |    2.68 |  0.4310 |       - |       - |    4224 B |        4.51 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **A98Rgb**        |        **86.47 ns** |      **0.582 ns** |      **0.385 ns** |     **1.00** |    **0.00** |  **0.1112** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | A98Rgb        |    11,442.22 ns |     96.458 ns |     63.801 ns |   132.34 |    0.90 |  0.3428 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | A98Rgb        |    38,207.52 ns |    508.749 ns |    302.749 ns |   441.89 |    3.82 |  0.3788 |       - |       - |    4032 B |        4.31 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **ProPhotoRgb**   |        **85.83 ns** |      **0.735 ns** |      **0.486 ns** |     **1.00** |    **0.00** |  **0.1114** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | ProPhotoRgb   |    11,877.27 ns |    118.647 ns |     78.478 ns |   138.39 |    1.15 |  0.3565 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | ProPhotoRgb   |    54,384.18 ns |    895.962 ns |    533.173 ns |   633.67 |    6.81 |  0.5388 |       - |       - |    4800 B |        5.13 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Rec2020**       |        **85.75 ns** |      **0.714 ns** |      **0.472 ns** |     **1.00** |    **0.00** |  **0.1115** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Rec2020       |     9,564.07 ns |     72.900 ns |     48.219 ns |   111.54 |    0.79 |  0.2907 |       - |       - |    3008 B |        3.21 |
| Gradient_AndPiecesForSrgb  | 8     | Rec2020       |    44,540.48 ns |    339.921 ns |    224.837 ns |   519.43 |    3.70 |  0.4433 |       - |       - |    4352 B |        4.65 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Linear**        |     **2,237.72 ns** |     **22.809 ns** |     **15.086 ns** |     **1.00** |    **0.00** |  **2.9467** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Linear        |    11,403.62 ns |    158.151 ns |     94.113 ns |     5.10 |    0.05 |  4.9639 |  0.6769 |       - |   42176 B |        1.70 |
| Gradient_AndPiecesForSrgb  | 256   | Linear        |   211,993.70 ns |  1,214.008 ns |    802.991 ns |    94.74 |    0.70 | 29.1667 | 29.1667 | 29.1667 |  126236 B |        5.10 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **EncodedSrgb**   |     **2,231.16 ns** |     **26.055 ns** |     **17.234 ns** |     **1.00** |    **0.00** |  **2.9362** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | EncodedSrgb   |   112,455.54 ns |    914.788 ns |    478.452 ns |    50.40 |    0.42 |  8.9286 |  1.1161 |       - |   76992 B |        3.11 |
| Gradient_AndPiecesForSrgb  | 256   | EncodedSrgb   |    17,812.43 ns |    181.726 ns |    120.201 ns |     7.98 |    0.08 |  4.9858 |  0.5342 |       - |   42176 B |        1.70 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklab**         |     **2,229.61 ns** |     **23.526 ns** |     **14.000 ns** |     **1.00** |    **0.00** |  **2.9489** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklab         |    40,383.09 ns |    300.750 ns |    157.298 ns |    18.11 |    0.13 |  6.8109 |  0.4006 |       - |   57856 B |        2.34 |
| Gradient_AndPiecesForSrgb  | 256   | Oklab         |   218,740.30 ns |  2,538.561 ns |  1,679.101 ns |    98.11 |    0.93 | 25.8621 | 25.8621 | 25.8621 |  115545 B |        4.67 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklch**         |     **2,236.98 ns** |     **15.698 ns** |     **10.383 ns** |     **1.00** |    **0.00** |  **2.9487** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklch         |   617,289.94 ns |  6,396.407 ns |  4,230.827 ns |   275.95 |    2.18 | 11.3636 |       - |       - |   96448 B |        3.90 |
| Gradient_AndPiecesForSrgb  | 256   | Oklch         | 4,016,301.94 ns | 45,685.232 ns | 27,186.549 ns | 1,795.45 |   13.99 | 31.2500 | 31.2500 | 31.2500 |  232094 B |        9.38 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lab**           |     **2,237.36 ns** |     **28.404 ns** |     **18.788 ns** |     **1.00** |    **0.00** |  **2.9430** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lab           |   133,494.82 ns |  1,126.566 ns |    670.401 ns |    59.67 |    0.56 |  6.5104 |       - |       - |   59456 B |        2.40 |
| Gradient_AndPiecesForSrgb  | 256   | Lab           | 1,095,005.70 ns |  9,128.039 ns |  4,774.141 ns |   489.45 |    4.41 | 20.8333 | 20.8333 | 20.8333 |  112660 B |        4.55 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lch**           |     **2,241.50 ns** |     **31.344 ns** |     **18.652 ns** |     **1.00** |    **0.00** |  **2.9456** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lch           |   662,106.28 ns |  6,321.521 ns |  4,181.295 ns |   295.40 |    2.92 |  6.2500 |       - |       - |  101888 B |        4.12 |
| Gradient_AndPiecesForSrgb  | 256   | Lch           | 3,885,727.08 ns | 35,360.550 ns | 23,388.814 ns | 1,733.64 |   16.86 | 31.2500 | 31.2500 | 31.2500 |  222302 B |        8.98 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hsl**           |     **2,235.94 ns** |     **21.944 ns** |     **13.059 ns** |     **1.00** |    **0.00** |  **2.9456** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hsl           | 1,029,979.90 ns |  8,069.963 ns |  5,337.781 ns |   460.66 |    3.41 | 20.8333 | 20.8333 | 20.8333 |  112660 B |        4.55 |
| Gradient_AndPiecesForSrgb  | 256   | Hsl           |   793,574.54 ns | 10,968.066 ns |  7,254.696 ns |   354.93 |    3.66 |  7.8125 |       - |       - |   76928 B |        3.11 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hwb**           |     **2,226.17 ns** |     **24.736 ns** |     **16.361 ns** |     **1.00** |    **0.00** |  **2.9311** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hwb           |   917,448.95 ns |  5,205.126 ns |  3,097.487 ns |   412.14 |    3.17 |  8.9286 |       - |       - |  101312 B |        4.09 |
| Gradient_AndPiecesForSrgb  | 256   | Hwb           |   635,924.30 ns |  4,705.838 ns |  3,112.620 ns |   285.67 |    2.40 |  6.2500 |       - |       - |   67136 B |        2.71 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **DisplayP3**     |     **2,242.75 ns** |     **23.641 ns** |     **15.637 ns** |     **1.00** |    **0.00** |  **2.9443** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | DisplayP3     |   402,455.19 ns |  3,662.233 ns |  2,422.340 ns |   179.45 |    1.58 |  3.9063 |       - |       - |   65472 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | DisplayP3     | 1,343,234.37 ns | 22,884.091 ns | 15,136.409 ns |   598.95 |    7.58 |       - |       - |       - |   95424 B |        3.86 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **A98Rgb**        |     **2,231.05 ns** |     **20.254 ns** |     **12.053 ns** |     **1.00** |    **0.00** |  **2.9367** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | A98Rgb        |   375,505.68 ns |  2,817.887 ns |  1,676.879 ns |   168.31 |    1.12 |  7.3529 |       - |       - |   65600 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | A98Rgb        | 1,178,303.21 ns | 15,172.524 ns | 10,035.685 ns |   528.15 |    5.08 | 10.4167 |       - |       - |   90560 B |        3.66 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **ProPhotoRgb**   |     **2,230.92 ns** |     **20.524 ns** |     **10.734 ns** |     **1.00** |    **0.00** |  **2.9489** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | ProPhotoRgb   |   350,497.78 ns |  3,299.093 ns |  1,963.237 ns |   157.11 |    1.10 |  6.9444 |       - |       - |   62272 B |        2.52 |
| Gradient_AndPiecesForSrgb  | 256   | ProPhotoRgb   | 1,691,517.51 ns | 25,037.039 ns | 16,560.451 ns |   758.23 |    7.88 | 15.6250 | 15.6250 | 15.6250 |  113167 B |        4.57 |
|                            |       |               |                 |               |               |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Rec2020**       |     **2,230.44 ns** |     **26.467 ns** |     **17.506 ns** |     **1.00** |    **0.00** |  **2.9448** |       **-** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Rec2020       |   362,109.59 ns |  3,668.897 ns |  2,426.748 ns |   162.36 |    1.60 |  6.9444 |       - |       - |   63296 B |        2.56 |
| Gradient_AndPiecesForSrgb  | 256   | Rec2020       | 1,519,560.26 ns | 16,260.678 ns | 10,755.432 ns |   681.32 |    6.87 |       - |       - |       - |  105344 B |        4.26 |

### HitTest

| Method         | Path     | Mean             | Error          | StdDev         | Ratio  | RatioSD |
|--------------- |--------- |-----------------:|---------------:|---------------:|-------:|--------:|
| **Contains**       | **Circle**   |        **18.946 ns** |      **0.1637 ns** |      **0.1083 ns** |   **1.00** |    **0.00** |
| Skia           | Circle   |       110.883 ns |      1.8025 ns |      1.1922 ns |   5.85 |    0.07 |
| StrokeContains | Circle   |     1,444.517 ns |      5.9744 ns |      3.9517 ns |  76.25 |    0.46 |
| SkiaStroke     | Circle   |     1,478.648 ns |     32.3157 ns |     16.9017 ns |  78.05 |    0.94 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Cubics**   |    **14,600.982 ns** |    **204.8106 ns** |    **121.8795 ns** |   **1.00** |    **0.00** |
| Skia           | Cubics   |    31,792.863 ns |    360.8757 ns |    214.7514 ns |   2.18 |    0.02 |
| StrokeContains | Cubics   |   168,660.164 ns |  1,121.3475 ns |    741.7020 ns |  11.55 |    0.10 |
| SkiaStroke     | Cubics   | 1,264,942.450 ns | 19,937.1360 ns | 13,187.1810 ns |  86.64 |    1.10 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Polyline** |     **2,235.404 ns** |     **28.2827 ns** |     **18.7072 ns** |   **1.00** |    **0.00** |
| Skia           | Polyline |    17,740.131 ns |     71.6301 ns |     47.3789 ns |   7.94 |    0.07 |
| StrokeContains | Polyline |    70,238.947 ns |    331.9107 ns |    197.5148 ns |  31.42 |    0.27 |
| SkiaStroke     | Polyline |   683,763.193 ns |  4,195.8581 ns |  2,496.8879 ns | 305.90 |    2.69 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Rect**     |         **6.893 ns** |      **0.0460 ns** |      **0.0241 ns** |   **1.00** |    **0.00** |
| Skia           | Rect     |        14.242 ns |      0.1690 ns |      0.1118 ns |   2.07 |    0.02 |
| StrokeContains | Rect     |       154.462 ns |      1.0692 ns |      0.6363 ns |  22.41 |    0.11 |
| SkiaStroke     | Rect     |       316.681 ns |      3.7586 ns |      2.4861 ns |  45.94 |    0.38 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Text32**   |     **1,672.599 ns** |     **31.2611 ns** |     **20.6772 ns** |   **1.00** |    **0.00** |
| Skia           | Text32   |     4,047.082 ns |     46.9381 ns |     31.0466 ns |   2.42 |    0.03 |
| StrokeContains | Text32   |     7,098.147 ns |     37.8858 ns |     22.5452 ns |   4.24 |    0.05 |
| SkiaStroke     | Text32   |   122,855.392 ns |    851.4293 ns |    563.1678 ns |  73.46 |    0.93 |

### LongLine

| Method | Letters | Mean         | Error     | StdDev    |
|------- |-------- |-------------:|----------:|----------:|
| **Build**  | **1000**    |     **401.3 ns** |   **9.72 ns** |   **5.78 ns** |
| **Build**  | **100000**  | **143,481.4 ns** | **319.56 ns** | **211.37 ns** |

### Matrix

| Method              | Mean       | Error     | StdDev    |
|-------------------- |-----------:|----------:|----------:|
| Multiply            |  1.0332 ns | 0.0407 ns | 0.0269 ns |
| MultiplyNumerics    |  0.9960 ns | 0.0022 ns | 0.0013 ns |
| Invert              |  4.2111 ns | 0.0316 ns | 0.0209 ns |
| InvertNumerics      |  2.1116 ns | 0.0089 ns | 0.0047 ns |
| TransformPoints     |  0.4974 ns | 0.0027 ns | 0.0018 ns |
| TransformBounds     |  1.7122 ns | 0.0129 ns | 0.0085 ns |
| CountTranslations   |  0.3293 ns | 0.0013 ns | 0.0009 ns |
| Multiply4x4         |  4.4221 ns | 0.0298 ns | 0.0197 ns |
| Multiply4x4Numerics |  2.6824 ns | 0.0163 ns | 0.0108 ns |
| Invert4x4           | 23.5794 ns | 0.1695 ns | 0.1121 ns |
| Invert4x4Numerics   |  7.5014 ns | 0.0957 ns | 0.0570 ns |
| TransformPoints4x4  |  0.9554 ns | 0.0063 ns | 0.0038 ns |

### NewGradients

| Method | Kind                 | Pieces  | Mean        | Error      | StdDev    | Gen0   | Gen1   | Allocated |
|------- |--------------------- |-------- |------------:|-----------:|----------:|-------:|-------:|----------:|
| **Frame**  | **Old**                  | **Nothing** |    **45.51 ns** |   **0.254 ns** |  **0.168 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Light**   |    **45.77 ns** |   **0.193 ns** |  **0.115 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Srgb**    |    **44.87 ns** |   **0.157 ns** |  **0.093 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **NewWithTheSameColors** | **Nothing** |   **121.74 ns** |   **0.473 ns** |  **0.282 ns** | **0.0421** | **0.0300** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Light**   |   **123.05 ns** |   **0.431 ns** |  **0.256 ns** | **0.0429** | **0.0306** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Srgb**    |   **152.77 ns** |   **1.103 ns** |  **0.657 ns** | **0.0427** | **0.0290** |     **360 B** |
| **Frame**  | **NewWithOtherColors**   | **Nothing** |   **204.30 ns** |   **2.890 ns** |  **1.911 ns** | **0.0565** | **0.0323** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Light**   |   **202.63 ns** |   **1.123 ns** |  **0.743 ns** | **0.0565** | **0.0464** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Srgb**    | **1,941.35 ns** | **140.891 ns** | **93.191 ns** | **0.2083** | **0.1875** |    **1870 B** |

### Paint

| Method | Paint                | Mean     | Error    | StdDev   | Min      |
|------- |--------------------- |---------:|---------:|---------:|---------:|
| **Build**  | **16 stops**             | **24.87 ns** | **0.229 ns** | **0.136 ns** | **24.69 ns** |
| **Build**  | **16 st(...)turns [22]** | **27.37 ns** | **0.086 ns** | **0.057 ns** | **27.29 ns** |
| **Build**  | **Color**                | **11.40 ns** | **0.012 ns** | **0.008 ns** | **11.39 ns** |
| **Build**  | **Two colors**           | **24.74 ns** | **0.078 ns** | **0.051 ns** | **24.69 ns** |

### PlaneSpace

| Method               | Mean         | Error     | StdDev    | Allocated |
|--------------------- |-------------:|----------:|----------:|----------:|
| TenCrossingPlanes    |     25.88 μs |  0.195 μs |  0.116 μs |         - |
| WorstCase256Crossing | 14,044.76 μs | 68.012 μs | 40.473 μs |         - |
| WorstCase129Pairwise |  5,556.85 μs | 12.866 μs |  7.656 μs |         - |

### Point

| Method           | Mean      | Error     | StdDev    |
|----------------- |----------:|----------:|----------:|
| LerpF64          | 0.5509 ns | 0.0018 ns | 0.0012 ns |
| LerpF32          | 0.3283 ns | 0.0010 ns | 0.0007 ns |
| LerpVector2      | 0.3457 ns | 0.0004 ns | 0.0002 ns |
| LengthOfPolyline | 0.6773 ns | 0.0020 ns | 0.0013 ns |

### PointKernel

| Method              | Count | Mean       | Error      | StdDev     |
|-------------------- |------ |-----------:|-----------:|-----------:|
| **Translate**           | **12**    |   **3.297 ns** |  **0.0486 ns** |  **0.0321 ns** |
| Scale               | 12    |   3.536 ns |  0.0128 ns |  0.0067 ns |
| Rotate              | 12    |   3.735 ns |  0.0109 ns |  0.0072 ns |
| RotateOneByOne      | 12    |   7.500 ns |  0.1440 ns |  0.0952 ns |
| TranslateToF32      | 12    |   3.230 ns |  0.0092 ns |  0.0061 ns |
| ScaleToF32          | 12    |   3.589 ns |  0.0057 ns |  0.0034 ns |
| RotateToF32         | 12    |   4.091 ns |  0.0268 ns |  0.0177 ns |
| RotateToF32OneByOne | 12    |   8.182 ns |  0.0238 ns |  0.0157 ns |
| Bounds              | 12    |   3.684 ns |  0.0183 ns |  0.0121 ns |
| BoundsOneByOne      | 12    |   5.157 ns |  0.5469 ns |  0.3618 ns |
| **Translate**           | **1000**  | **183.054 ns** | **13.2398 ns** |  **8.7573 ns** |
| Scale               | 1000  | 193.489 ns | 22.0137 ns | 14.5607 ns |
| Rotate              | 1000  | 279.948 ns | 11.4786 ns |  6.8308 ns |
| RotateOneByOne      | 1000  | 496.330 ns |  3.9312 ns |  2.6003 ns |
| TranslateToF32      | 1000  | 148.558 ns |  0.3790 ns |  0.2256 ns |
| ScaleToF32          | 1000  | 187.480 ns |  0.4689 ns |  0.3101 ns |
| RotateToF32         | 1000  | 309.932 ns |  2.0211 ns |  1.2027 ns |
| RotateToF32OneByOne | 1000  | 677.784 ns |  4.8430 ns |  3.2033 ns |
| Bounds              | 1000  | 244.718 ns |  1.0713 ns |  0.6375 ns |
| BoundsOneByOne      | 1000  | 456.174 ns |  5.6172 ns |  3.7154 ns |

### Recording

| Method          | Mean      | Error    | StdDev   | Ratio | Gen0     | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |----------:|---------:|---------:|------:|---------:|---------:|---------:|----------:|------------:|
| Record          |  59.91 μs | 0.215 μs | 0.128 μs |  1.00 |        - |        - |        - |         - |          NA |
| RecordAndFinish |  99.84 μs | 0.405 μs | 0.268 μs |  1.67 | 117.0635 | 117.0635 | 117.0635 |  420393 B |          NA |
| Skia            | 122.61 μs | 1.364 μs | 0.902 μs |  2.05 |        - |        - |        - |     104 B |          NA |

### Rect

| Method       | Mean      | Error     | StdDev    |
|------------- |----------:|----------:|----------:|
| Clip         | 0.6979 ns | 0.0079 ns | 0.0052 ns |
| CountVisible | 0.6243 ns | 0.0025 ns | 0.0016 ns |
| CountHits    | 0.4842 ns | 0.0124 ns | 0.0082 ns |
| UnionOfAll   | 0.7363 ns | 0.0029 ns | 0.0019 ns |
| RoundOut     | 0.9386 ns | 0.0036 ns | 0.0024 ns |
| RoundCorners | 1.8980 ns | 0.0156 ns | 0.0103 ns |

### ShortRun

| Method         | Mean     | Error     | StdDev    |
|--------------- |---------:|----------:|----------:|
| Record         | 1.039 ms | 0.0063 ms | 0.0042 ms |
| RecordAndBuild | 2.665 ms | 0.0086 ms | 0.0057 ms |

### Stroke

| Method               | Path        | Style  | Mean            | Error          | StdDev        | Ratio | RatioSD |
|--------------------- |------------ |------- |----------------:|---------------:|--------------:|------:|--------:|
| **Stroke**               | **Circle**      | **Dashed** |     **5,964.04 ns** |      **35.865 ns** |     **21.343 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Dashed |    11,962.13 ns |      77.716 ns |     51.405 ns |  2.01 |    0.01 |
| SkiaWithOurTolerance | Circle      | Dashed |    12,790.80 ns |     130.182 ns |     86.107 ns |  2.14 |    0.02 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Circle**      | **Round**  |     **2,039.13 ns** |      **22.538 ns** |     **13.412 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Round  |     1,075.61 ns |      48.532 ns |     32.101 ns |  0.53 |    0.02 |
| SkiaWithOurTolerance | Circle      | Round  |     2,081.14 ns |      15.828 ns |     10.469 ns |  1.02 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Circle**      | **Thin**   |     **2,021.75 ns** |      **23.850 ns** |     **15.775 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Thin   |     1,045.17 ns |      26.415 ns |     17.472 ns |  0.52 |    0.01 |
| SkiaWithOurTolerance | Circle      | Thin   |     2,145.02 ns |      13.080 ns |      7.784 ns |  1.06 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Cubics**      | **Dashed** | **6,519,691.48 ns** | **104,408.718 ns** | **62,131.954 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Dashed | 9,327,884.85 ns |  65,182.167 ns | 43,113.968 ns |  1.43 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Dashed | 9,574,796.31 ns |  64,811.727 ns | 38,568.419 ns |  1.47 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Cubics**      | **Round**  |   **910,365.33 ns** |  **13,283.954 ns** |  **7,905.068 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Round  | 1,179,142.10 ns |   7,835.194 ns |  5,182.496 ns |  1.30 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Round  | 1,438,616.37 ns |  16,250.028 ns |  9,670.131 ns |  1.58 |    0.02 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Cubics**      | **Thin**   |   **780,034.11 ns** |   **5,339.521 ns** |  **3,531.762 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Thin   | 1,101,886.54 ns |   7,381.855 ns |  4,882.640 ns |  1.41 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Thin   | 1,320,092.19 ns |   9,335.703 ns |  6,174.989 ns |  1.69 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Line**        | **Dashed** |     **1,543.26 ns** |       **8.250 ns** |      **5.457 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Dashed |     1,962.32 ns |      44.433 ns |     29.390 ns |  1.27 |    0.02 |
| SkiaWithOurTolerance | Line        | Dashed |     1,959.28 ns |      25.884 ns |     17.121 ns |  1.27 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Line**        | **Round**  |        **96.36 ns** |       **0.216 ns** |      **0.128 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Round  |       138.18 ns |       0.241 ns |      0.126 ns |  1.43 |    0.00 |
| SkiaWithOurTolerance | Line        | Round  |       135.89 ns |       1.556 ns |      1.029 ns |  1.41 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Line**        | **Thin**   |        **84.39 ns** |       **0.702 ns** |      **0.464 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Thin   |       125.25 ns |       1.175 ns |      0.777 ns |  1.48 |    0.01 |
| SkiaWithOurTolerance | Line        | Thin   |       124.62 ns |       1.255 ns |      0.747 ns |  1.48 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Polyline**    | **Dashed** |   **625,073.90 ns** |  **15,385.028 ns** |  **9,155.384 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Dashed | 1,938,266.67 ns |  10,667.034 ns |  7,055.583 ns |  3.10 |    0.04 |
| SkiaWithOurTolerance | Polyline    | Dashed | 1,940,889.32 ns |  13,632.482 ns |  9,017.043 ns |  3.11 |    0.05 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Polyline**    | **Round**  |   **217,649.30 ns** |   **2,941.756 ns** |  **1,750.592 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Round  |   919,660.08 ns |   8,707.026 ns |  5,759.159 ns |  4.23 |    0.04 |
| SkiaWithOurTolerance | Polyline    | Round  |   918,865.91 ns |  12,159.312 ns |  7,235.812 ns |  4.22 |    0.05 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Polyline**    | **Thin**   |   **188,628.39 ns** |   **2,932.924 ns** |  **1,939.947 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Thin   |   575,685.06 ns |   4,555.087 ns |  3,012.908 ns |  3.05 |    0.03 |
| SkiaWithOurTolerance | Polyline    | Thin   |   575,821.07 ns |   4,079.056 ns |  2,698.043 ns |  3.05 |    0.03 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Rect**        | **Dashed** |     **2,574.35 ns** |      **11.866 ns** |      **7.849 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Dashed |     9,487.35 ns |      41.744 ns |     27.611 ns |  3.69 |    0.01 |
| SkiaWithOurTolerance | Rect        | Dashed |     9,496.32 ns |      41.802 ns |     27.649 ns |  3.69 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Rect**        | **Round**  |       **153.18 ns** |       **2.828 ns** |      **1.871 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Round  |       122.00 ns |       1.066 ns |      0.635 ns |  0.80 |    0.01 |
| SkiaWithOurTolerance | Rect        | Round  |       120.40 ns |       0.880 ns |      0.582 ns |  0.79 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Rect**        | **Thin**   |       **141.30 ns** |       **0.769 ns** |      **0.508 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Thin   |        83.27 ns |       0.555 ns |      0.367 ns |  0.59 |    0.00 |
| SkiaWithOurTolerance | Rect        | Thin   |        81.19 ns |       0.301 ns |      0.199 ns |  0.57 |    0.00 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Dashed** |     **4,356.47 ns** |      **33.446 ns** |     **22.123 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Dashed |    11,701.53 ns |      81.152 ns |     53.677 ns |  2.69 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Dashed |    11,838.08 ns |      73.762 ns |     48.789 ns |  2.72 |    0.02 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Round**  |     **1,040.52 ns** |      **11.086 ns** |      **7.333 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Round  |     1,119.68 ns |       8.688 ns |      5.170 ns |  1.08 |    0.01 |
| SkiaWithOurTolerance | RoundedRect | Round  |     1,148.99 ns |      12.991 ns |      8.593 ns |  1.10 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Thin**   |     **1,034.57 ns** |      **10.787 ns** |      **6.419 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Thin   |     1,123.94 ns |      23.078 ns |     15.264 ns |  1.09 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Thin   |     1,114.16 ns |      13.769 ns |      9.107 ns |  1.08 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Text32**      | **Dashed** |   **196,402.87 ns** |   **2,013.787 ns** |  **1,331.995 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Dashed |   285,338.86 ns |   2,337.039 ns |  1,545.807 ns |  1.45 |    0.01 |
| SkiaWithOurTolerance | Text32      | Dashed |   293,051.41 ns |   2,690.724 ns |  1,779.747 ns |  1.49 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Text32**      | **Round**  |   **106,068.73 ns** |     **775.314 ns** |    **512.822 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Round  |   123,805.15 ns |   2,197.122 ns |  1,453.260 ns |  1.17 |    0.01 |
| SkiaWithOurTolerance | Text32      | Round  |   132,488.46 ns |     898.655 ns |    594.405 ns |  1.25 |    0.01 |
|                      |             |        |                 |                |               |       |         |
| **Stroke**               | **Text32**      | **Thin**   |    **90,880.56 ns** |     **906.739 ns** |    **599.752 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Thin   |   108,909.39 ns |   2,287.728 ns |  1,513.190 ns |  1.20 |    0.02 |
| SkiaWithOurTolerance | Text32      | Thin   |   104,535.04 ns |   1,028.874 ns |    680.537 ns |  1.15 |    0.01 |

### StrokeView

| Method     | Path        | Style  | Mean            | Error         | StdDev        | Ratio |
|----------- |------------ |------- |----------------:|--------------:|--------------:|------:|
| **Everything** | **LargeChart**  | **Dashed** |  **7,137,316.2 ns** |  **61,791.82 ns** |  **36,771.32 ns** |  **1.00** |
| View       | LargeChart  | Dashed |    880,795.7 ns |   5,025.91 ns |   3,324.33 ns |  0.12 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeChart**  | **Solid**  |  **3,325,054.5 ns** | **129,440.99 ns** |  **77,028.26 ns** |  **1.00** |
| View       | LargeChart  | Solid  |    741,492.3 ns |   2,918.36 ns |   1,930.31 ns |  0.22 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeCircle** | **Dashed** |  **1,321,438.1 ns** |   **5,466.31 ns** |   **3,252.91 ns** | **1.000** |
| View       | LargeCircle | Dashed |      3,026.6 ns |      29.30 ns |      19.38 ns | 0.002 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeCircle** | **Solid**  |     **54,827.4 ns** |     **357.29 ns** |     **236.33 ns** |  **1.00** |
| View       | LargeCircle | Solid  |        859.1 ns |       9.32 ns |       6.16 ns |  0.02 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeMap**    | **Dashed** | **55,666,608.3 ns** | **523,791.31 ns** | **346,455.52 ns** | **1.000** |
| View       | LargeMap    | Dashed |    392,677.9 ns |   2,403.85 ns |   1,430.49 ns | 0.007 |
|            |             |        |                 |               |               |       |
| **Everything** | **LargeMap**    | **Solid**  | **33,512,747.9 ns** | **434,142.71 ns** | **287,158.52 ns** | **1.000** |
| View       | LargeMap    | Solid  |    310,324.5 ns |   2,420.54 ns |   1,601.04 ns | 0.009 |

### SvgPath

| Method    | Path     | Mean           | Error        | StdDev       | Ratio | RatioSD |
|---------- |--------- |---------------:|-------------:|-------------:|------:|--------:|
| **Parse**     | **Cubics**   |    **53,711.7 ns** |    **827.89 ns** |    **547.60 ns** |  **1.00** |    **0.00** |
| SkiaParse | Cubics   |    89,526.8 ns |    768.51 ns |    508.32 ns |  1.67 |    0.02 |
| Write     | Cubics   |   199,227.0 ns |  3,195.12 ns |  1,901.37 ns |  3.71 |    0.05 |
| SkiaWrite | Cubics   |   665,481.3 ns |  5,370.16 ns |  3,195.69 ns | 12.39 |    0.13 |
|           |          |                |              |              |       |         |
| **Parse**     | **Icon**     |       **550.8 ns** |      **4.62 ns** |      **3.06 ns** |  **1.00** |    **0.00** |
| SkiaParse | Icon     |       545.8 ns |      6.65 ns |      3.96 ns |  0.99 |    0.01 |
| Write     | Icon     |     2,360.1 ns |     30.80 ns |     20.37 ns |  4.29 |    0.04 |
| SkiaWrite | Icon     |     5,622.2 ns |    143.36 ns |     85.31 ns | 10.21 |    0.16 |
|           |          |                |              |              |       |         |
| **Parse**     | **Polyline** |   **183,814.1 ns** |  **2,180.43 ns** |  **1,297.54 ns** |  **1.00** |    **0.00** |
| SkiaParse | Polyline |   242,227.3 ns |  2,335.18 ns |  1,544.58 ns |  1.32 |    0.01 |
| Write     | Polyline |   721,006.5 ns | 14,453.73 ns |  9,560.24 ns |  3.92 |    0.06 |
| SkiaWrite | Polyline | 2,084,911.1 ns | 22,296.45 ns | 14,747.72 ns | 11.34 |    0.11 |
|           |          |                |              |              |       |         |
| **Parse**     | **Text32**   |    **44,280.8 ns** |    **474.03 ns** |    **313.54 ns** |  **1.00** |    **0.00** |
| SkiaParse | Text32   |    63,586.1 ns |    506.26 ns |    334.86 ns |  1.44 |    0.01 |
| Write     | Text32   |   141,518.4 ns |  1,791.38 ns |  1,066.02 ns |  3.20 |    0.03 |
| SkiaWrite | Text32   |   476,085.5 ns |  3,399.78 ns |  2,023.15 ns | 10.75 |    0.08 |

### TextAnalysis

| Method     | Language | Mean       | Error     | StdDev    |
|----------- |--------- |-----------:|----------:|----------:|
| **Properties** | **Arabic**   |  **1.0403 ns** | **0.0041 ns** | **0.0027 ns** |
| Clusters   | Arabic   |  0.6399 ns | 0.0135 ns | 0.0089 ns |
| Words      | Arabic   |  2.4795 ns | 0.0212 ns | 0.0141 ns |
| Lines      | Arabic   |  2.1902 ns | 0.0950 ns | 0.0628 ns |
| Scripts    | Arabic   |  0.9924 ns | 0.0081 ns | 0.0054 ns |
| Directions | Arabic   | 11.1253 ns | 0.0610 ns | 0.0403 ns |
| **Properties** | **English**  |  **1.0179 ns** | **0.0058 ns** | **0.0038 ns** |
| Clusters   | English  |  0.4905 ns | 0.0043 ns | 0.0028 ns |
| Words      | English  |  2.4653 ns | 0.0600 ns | 0.0397 ns |
| Lines      | English  |  1.2345 ns | 0.0320 ns | 0.0167 ns |
| Scripts    | English  |  0.7872 ns | 0.0032 ns | 0.0017 ns |
| Directions | English  |  0.2521 ns | 0.0021 ns | 0.0014 ns |
| **Properties** | **Japanese** |  **1.0367 ns** | **0.0042 ns** | **0.0028 ns** |
| Clusters   | Japanese |  0.4902 ns | 0.0036 ns | 0.0024 ns |
| Words      | Japanese |  2.1540 ns | 0.0138 ns | 0.0082 ns |
| Lines      | Japanese |  3.8563 ns | 0.0289 ns | 0.0191 ns |
| Scripts    | Japanese |  3.6909 ns | 0.0185 ns | 0.0122 ns |
| Directions | Japanese |  0.2503 ns | 0.0020 ns | 0.0013 ns |

### TextLayout

| Method             | Text     | Mean          | Error       | StdDev      | Gen0   | Gen1   | Allocated |
|------------------- |--------- |--------------:|------------:|------------:|-------:|-------:|----------:|
| **Build**              | **Arabic**   | **24,435.809 ns** | **203.3900 ns** | **134.5299 ns** | **4.6387** | **0.2441** |   **39064 B** |
| BuildThreeWidths   | Arabic   |  9,011.261 ns | 107.1964 ns |  70.9038 ns | 4.6196 | 0.4529 |   39187 B |
| MeasureThreeWidths | Arabic   |  3,353.638 ns |  17.9902 ns |  11.8994 ns |      - |      - |         - |
| HitTest            | Arabic   |     49.725 ns |   0.6985 ns |   0.4157 ns |      - |      - |         - |
| GetCaret           | Arabic   |     16.917 ns |   0.1124 ns |   0.0744 ns |      - |      - |         - |
| **Build**              | **English**  | **16,021.746 ns** | **108.9714 ns** |  **56.9942 ns** | **4.1454** | **0.3189** |   **35856 B** |
| BuildThreeWidths   | English  |  8,807.800 ns |  32.8851 ns |  21.7515 ns | 4.2892 | 0.2626 |   35979 B |
| MeasureThreeWidths | English  |  3,507.192 ns |  33.9117 ns |  17.7365 ns |      - |      - |         - |
| HitTest            | English  |     36.413 ns |   0.4658 ns |   0.2772 ns |      - |      - |         - |
| GetCaret           | English  |     16.968 ns |   0.2028 ns |   0.1341 ns |      - |      - |         - |
| **Build**              | **Fallback** | **59,234.117 ns** | **363.5884 ns** | **240.4912 ns** | **8.8443** | **1.1792** |   **76504 B** |
| BuildThreeWidths   | Fallback | 20,742.021 ns | 218.6203 ns | 144.6038 ns | 9.0759 | 1.4439 |   76792 B |
| MeasureThreeWidths | Fallback |  6,969.564 ns |  96.5418 ns |  57.4504 ns |      - |      - |         - |
| HitTest            | Fallback |     28.078 ns |   0.2868 ns |   0.1897 ns |      - |      - |         - |
| GetCaret           | Fallback |      7.200 ns |   0.0380 ns |   0.0226 ns |      - |      - |         - |
| **Build**              | **Label**    |    **481.388 ns** |   **3.1102 ns** |   **1.8508 ns** | **0.1496** |      **-** |    **1272 B** |
| BuildThreeWidths   | Label    |    229.748 ns |   3.7091 ns |   2.4533 ns | 0.1338 |      - |    1128 B |
| MeasureThreeWidths | Label    |     84.216 ns |   1.6392 ns |   0.9755 ns |      - |      - |         - |
| HitTest            | Label    |     16.718 ns |   0.1220 ns |   0.0726 ns |      - |      - |         - |
| GetCaret           | Label    |      7.129 ns |   0.0575 ns |   0.0342 ns |      - |      - |         - |

### TextShaping

| Method | Script     | Mean       | Error     | StdDev    | Gen0   | Allocated |
|------- |----------- |-----------:|----------:|----------:|-------:|----------:|
| **Shape**  | **Arabic**     | **108.104 ns** | **0.9740 ns** | **0.6442 ns** | **0.0042** |      **40 B** |
| Cached | Arabic     |   1.625 ns | 0.0208 ns | 0.0137 ns |      - |         - |
| **Shape**  | **Devanagari** | **346.938 ns** | **6.1245 ns** | **3.6446 ns** | **0.0031** |      **31 B** |
| Cached | Devanagari |   1.555 ns | 0.0093 ns | 0.0048 ns |      - |         - |
| **Shape**  | **Japanese**   |  **31.907 ns** | **0.4190 ns** | **0.2771 ns** | **0.0041** |      **36 B** |
| Cached | Japanese   |   1.538 ns | 0.0230 ns | 0.0137 ns |      - |         - |
| **Shape**  | **Latin**      |  **52.436 ns** | **0.5554 ns** | **0.3674 ns** | **0.0042** |      **35 B** |
| Cached | Latin      |   1.350 ns | 0.0181 ns | 0.0120 ns |      - |         - |

### Tile

| Method      | Path           | Mean            | Error         | StdDev        | Ratio | Allocated | Alloc Ratio |
|------------ |--------------- |----------------:|--------------:|--------------:|------:|----------:|------------:|
| **Tile**        | **Circle**         |       **855.84 ns** |     **17.244 ns** |     **11.406 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Circle         |       206.92 ns |      3.091 ns |      1.840 ns |  0.24 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Cubics**         | **4,356,739.73 ns** | **54,966.346 ns** | **32,709.591 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Cubics         |   215,626.58 ns |  2,643.593 ns |  1,382.650 ns |  0.05 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **DashesInPart**   |   **145,507.81 ns** |    **420.723 ns** |    **220.046 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | DashesInPart   |     7,641.28 ns |    768.631 ns |    508.402 ns |  0.05 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Mix**            |   **329,237.51 ns** |  **2,933.838 ns** |  **1,940.552 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Mix            |    24,168.04 ns |    174.960 ns |    115.725 ns |  0.07 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Polyline**       |   **122,072.09 ns** |    **526.686 ns** |    **348.370 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Polyline       |     8,123.02 ns |    206.004 ns |    136.259 ns |  0.07 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **PolylineInPart** |   **150,630.67 ns** |    **936.015 ns** |    **619.116 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | PolylineInPart |     8,173.85 ns |    103.484 ns |     68.448 ns |  0.05 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star192**        |     **2,604.66 ns** |     **20.683 ns** |     **12.308 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star192        |        28.53 ns |      0.084 ns |      0.050 ns |  0.01 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star48**         |       **391.64 ns** |      **1.698 ns** |      **1.011 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star48         |        28.45 ns |      0.196 ns |      0.129 ns |  0.07 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Star768**        |    **10,108.16 ns** |    **101.761 ns** |     **60.557 ns** | **1.000** |         **-** |          **NA** |
| FlattenOnly | Star768        |        28.46 ns |      0.108 ns |      0.064 ns | 0.003 |         - |          NA |
|             |                |                 |               |               |       |           |             |
| **Tile**        | **Text32**         |    **29,181.65 ns** |    **294.595 ns** |    **175.309 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Text32         |    14,510.21 ns |    160.078 ns |    105.882 ns |  0.50 |         - |          NA |

### Video

| Method                           | Mean       | Error    | StdDev   | Allocated |
|--------------------------------- |-----------:|---------:|---------:|----------:|
| NV12                             |   953.4 μs |  4.56 μs |  3.02 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | 3,218.7 μs | 18.33 μs | 10.91 μs |         - |
| I420                             |   941.7 μs |  3.30 μs |  1.96 μs |         - |
| P010                             | 1,234.7 μs |  7.97 μs |  4.74 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | 8,621.4 μs | 67.89 μs | 40.40 μs |         - |

### VisibleImages

| Method | Scene     | Mean        | Error    | StdDev   | Allocated |
|------- |---------- |------------:|---------:|---------:|----------:|
| **Find**   | **Dashboard** |    **19.39 ns** | **0.853 ns** | **0.507 ns** |         **-** |
| **Find**   | **Page**      |    **19.24 ns** | **0.590 ns** | **0.309 ns** |         **-** |
| **Find**   | **Web shop**  | **2,327.05 ns** | **4.983 ns** | **3.296 ns** |         **-** |

## Apple M4 Pro

Apple M4 Pro, a GPU that shares the memory of the processor, driver KosmicKrisp vulkan-sdk-1.4.370, Vulkan 1.4.370.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.0105 (0.0105 to 0.0106) | 0.0076 (0.0075 to 0.0076) |
| 20 ms | 0.0105 (0.0105 to 0.0106) | 0.0076 (0.0075 to 0.0076) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.0100 (0.0095 to 0.0102) | **1.0** | 0.0075 (0.0075 to 0.0076) | **1.0** |
| The least, sRGB numbers | 0.0091 (0.0088 to 0.0092) | **1.0** | 0.0071 (0.0071 to 0.0071) | **1.0** |
| XenoAtom | 0.0117 (0.0101 to 0.0136) | **1.2** | 0.0108 (0.0108 to 0.0109) | **1.4** |
| XenoAtom, no depth | 0.0119 (0.0103 to 0.0127) | **1.2** | 0.0109 (0.0108 to 0.0109) | **1.4** |
| XenoAtom, sRGB numbers | 0.0107 (0.0097 to 0.0119) | **1.2** | 0.0103 (0.0102 to 0.0103) | **1.4** |
| Skia Ganesh | 0.0059 (0.0055 to 0.0069) | **0.7** | 0.0071 (0.0069 to 0.0073) | **1.0** |
| Skia Graphite, 4 samples | 0.0048 (0.0009 to 0.0064) | **0.5** | 0.0060 (0.0059 to 0.0062) | **0.8** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0100 (0.0095 to 0.0102) / 0.0075 (0.0075 to 0.0076) | 0.0091 (0.0088 to 0.0092) / 0.0071 (0.0071 to 0.0071) | 0.0117 (0.0101 to 0.0136) / 0.0108 (0.0108 to 0.0109) | 0.0119 (0.0103 to 0.0127) / 0.0109 (0.0108 to 0.0109) | 0.0107 (0.0097 to 0.0119) / 0.0103 (0.0102 to 0.0103) | 0.0059 (0.0055 to 0.0069) / 0.0071 (0.0069 to 0.0073) | 0.0048 (0.0009 to 0.0064) / 0.0060 (0.0059 to 0.0062) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0214 (0.0211 to 0.0225) / 0.0221 (0.0221 to 0.0222) | 0.0219 (0.0207 to 0.0223) / 0.0222 (0.0221 to 0.0223) | 0.0342 (0.0332 to 0.0349) / 0.0332 (0.0332 to 0.0333) | 0.0086 (0.0051 to 0.0095) / 0.0074 (0.0073 to 0.0075) | 0.0321 (0.0295 to 0.0339) / 0.0315 (0.0313 to 0.0316) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0344 (0.0335 to 0.0350) / 0.0342 (0.0342 to 0.0342) | 0.0345 (0.0326 to 0.0354) / 0.0344 (0.0343 to 0.0344) | 0.0199 (0.0187 to 0.0209) / 0.0205 (0.0205 to 0.0205) | 0.0066 (0.0041 to 0.0111) / 0.0075 (0.0074 to 0.0076) | 0.0308 (0.0271 to 0.0322) / 0.0315 (0.0314 to 0.0316) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0218 (0.0209 to 0.0220) / 0.0222 (0.0221 to 0.0222) | 0.0213 (0.0203 to 0.0224) / 0.0222 (0.0221 to 0.0222) | 0.0325 (0.0306 to 0.0338) / 0.0333 (0.0333 to 0.0334) | 0.0083 (0.0066 to 0.0100) / 0.0074 (0.0072 to 0.0074) | 0.0314 (0.0287 to 0.0341) / 0.0316 (0.0315 to 0.0316) |
| Alpha 0.5: linear, 2 colors, Oklch |  |  | 0.0274 (0.0270 to 0.0275) / 0.0298 (0.0297 to 0.0298) | 0.0284 (0.0273 to 0.0286) / 0.0297 (0.0297 to 0.0298) | 0.0318 (0.0316 to 0.0323) / 0.0333 (0.0333 to 0.0333) | 0.0072 (0.0047 to 0.0076) / 0.0074 (0.0072 to 0.0075) | 0.0308 (0.0281 to 0.0349) / 0.0315 (0.0314 to 0.0316) |
| Alpha 0.5: linear, 2 colors, Lab |  |  | 0.0215 (0.0198 to 0.0224) / 0.0221 (0.0221 to 0.0222) | 0.0216 (0.0189 to 0.0221) / 0.0221 (0.0221 to 0.0222) | 0.0345 (0.0329 to 0.0357) / 0.0351 (0.0351 to 0.0352) | 0.0072 (0.0069 to 0.0083) / 0.0074 (0.0072 to 0.0076) | 0.0297 (0.0293 to 0.0321) / 0.0314 (0.0313 to 0.0315) |
| Alpha 0.5: linear, 2 colors, Lch |  |  | 0.0285 (0.0276 to 0.0298) / 0.0298 (0.0297 to 0.0298) | 0.0292 (0.0276 to 0.0307) / 0.0297 (0.0297 to 0.0298) | 0.0357 (0.0343 to 0.0363) / 0.0351 (0.0351 to 0.0352) | 0.0071 (0.0043 to 0.0134) / 0.0073 (0.0072 to 0.0074) | 0.0321 (0.0273 to 0.0357) / 0.0315 (0.0313 to 0.0317) |
| Alpha 0.5: linear, 2 colors, Hsl |  |  | 0.0343 (0.0328 to 0.0351) / 0.0342 (0.0342 to 0.0343) | 0.0345 (0.0327 to 0.0351) / 0.0344 (0.0343 to 0.0344) | 0.0284 (0.0275 to 0.0293) / 0.0290 (0.0289 to 0.0290) | 0.0057 (0.0031 to 0.0069) / 0.0074 (0.0073 to 0.0075) | 0.0314 (0.0302 to 0.0363) / 0.0315 (0.0313 to 0.0316) |
| Alpha 0.5: linear, 2 colors, Hwb |  |  | 0.0349 (0.0334 to 0.0358) / 0.0343 (0.0341 to 0.0343) | 0.0347 (0.0334 to 0.0351) / 0.0343 (0.0343 to 0.0344) | 0.0279 (0.0258 to 0.0289) / 0.0290 (0.0289 to 0.0291) | 0.0074 (0.0044 to 0.0096) / 0.0075 (0.0074 to 0.0075) | 0.0325 (0.0292 to 0.0353) / 0.0315 (0.0315 to 0.0316) |
| Alpha 0.5: linear, 2 colors, DisplayP3 |  |  | 0.0287 (0.0278 to 0.0293) / 0.0298 (0.0297 to 0.0298) | 0.0291 (0.0274 to 0.0299) / 0.0297 (0.0297 to 0.0298) | 0.0336 (0.0330 to 0.0348) / 0.0332 (0.0331 to 0.0332) | 0.0071 (0.0050 to 0.0105) / 0.0074 (0.0074 to 0.0075) | 0.0325 (0.0294 to 0.0350) / 0.0315 (0.0314 to 0.0317) |
| Alpha 0.5: linear, 2 colors, A98Rgb |  |  | 0.0283 (0.0270 to 0.0289) / 0.0298 (0.0298 to 0.0298) | 0.0285 (0.0277 to 0.0301) / 0.0298 (0.0297 to 0.0298) | 0.0327 (0.0316 to 0.0337) / 0.0332 (0.0332 to 0.0334) | 0.0074 (0.0047 to 0.0086) / 0.0074 (0.0072 to 0.0074) | 0.0309 (0.0262 to 0.0355) / 0.0315 (0.0314 to 0.0317) |
| Alpha 0.5: linear, 2 colors, ProPhotoRgb |  |  | 0.0274 (0.0263 to 0.0284) / 0.0297 (0.0297 to 0.0298) | 0.0273 (0.0270 to 0.0279) / 0.0297 (0.0297 to 0.0298) | 0.0316 (0.0306 to 0.0335) / 0.0333 (0.0332 to 0.0334) | 0.0075 (0.0056 to 0.0077) / 0.0074 (0.0073 to 0.0074) | 0.0312 (0.0299 to 0.0317) / 0.0315 (0.0314 to 0.0316) |
| Alpha 0.5: linear, 2 colors, Rec2020 |  |  | 0.0289 (0.0270 to 0.0300) / 0.0297 (0.0297 to 0.0298) | 0.0278 (0.0265 to 0.0306) / 0.0297 (0.0296 to 0.0298) | 0.0323 (0.0316 to 0.0342) / 0.0333 (0.0333 to 0.0333) | 0.0064 (0.0037 to 0.0092) / 0.0075 (0.0072 to 0.0076) | 0.0308 (0.0267 to 0.0348) / 0.0315 (0.0315 to 0.0316) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0202 (0.0191 to 0.0205) / 0.0201 (0.0200 to 0.0201) | 0.0201 (0.0192 to 0.0205) / 0.0201 (0.0200 to 0.0202) | 0.0291 (0.0264 to 0.0292) / 0.0290 (0.0289 to 0.0290) | 0.0088 (0.0067 to 0.0101) / 0.0099 (0.0098 to 0.0101) | 0.0320 (0.0314 to 0.0365) / 0.0329 (0.0329 to 0.0330) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0290 (0.0280 to 0.0297) / 0.0293 (0.0292 to 0.0293) | 0.0294 (0.0261 to 0.0306) / 0.0293 (0.0293 to 0.0293) | 0.0348 (0.0327 to 0.0352) / 0.0342 (0.0341 to 0.0342) | 0.0100 (0.0083 to 0.0156) / 0.0110 (0.0109 to 0.0110) | 0.0397 (0.0378 to 0.0424) / 0.0393 (0.0391 to 0.0393) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0337 (0.0326 to 0.0346) / 0.0346 (0.0346 to 0.0347) | 0.0345 (0.0331 to 0.0351) / 0.0348 (0.0347 to 0.0348) | 0.0376 (0.0346 to 0.0378) / 0.0373 (0.0373 to 0.0374) | 0.0114 (0.0109 to 0.0131) / 0.0137 (0.0135 to 0.0137) | 0.0474 (0.0469 to 0.0489) / 0.0484 (0.0484 to 0.0485) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0242 (0.0230 to 0.0246) / 0.0242 (0.0242 to 0.0243) | 0.0250 (0.0240 to 0.0268) / 0.0245 (0.0244 to 0.0245) | 0.0247 (0.0240 to 0.0257) / 0.0249 (0.0248 to 0.0249) | 0.0073 (0.0045 to 0.0091) / 0.0084 (0.0081 to 0.0085) | 0.0328 (0.0312 to 0.0335) / 0.0334 (0.0332 to 0.0334) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0359 (0.0349 to 0.0373) / 0.0366 (0.0366 to 0.0366) | 0.0366 (0.0359 to 0.0369) / 0.0367 (0.0366 to 0.0368) | 0.0396 (0.0382 to 0.0406) / 0.0386 (0.0385 to 0.0386) | 0.0184 (0.0167 to 0.0220) / 0.0189 (0.0187 to 0.0189) | 0.0564 (0.0552 to 0.0577) / 0.0554 (0.0553 to 0.0556) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0359 (0.0343 to 0.0367) / 0.0359 (0.0358 to 0.0359) | 0.0363 (0.0357 to 0.0374) / 0.0359 (0.0359 to 0.0361) | 0.0499 (0.0489 to 0.0510) / 0.0500 (0.0499 to 0.0501) | 0.0277 (0.0264 to 0.0290) / 0.0267 (0.0266 to 0.0268) | 0.0475 (0.0427 to 0.0476) / 0.0478 (0.0477 to 0.0480) |
| Alpha 0.5: image, with its own size |  |  | 0.0234 (0.0219 to 0.0249) / 0.0168 (0.0168 to 0.0169) | 0.0220 (0.0206 to 0.0224) / 0.0170 (0.0169 to 0.0170) | 0.0259 (0.0249 to 0.0268) / 0.0227 (0.0227 to 0.0228) | 0.0120 (0.0080 to 0.0141) / 0.0094 (0.0091 to 0.0094) | 0.0132 (0.0100 to 0.0179) / 0.0107 (0.0106 to 0.0108) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0206 (0.0198 to 0.0209) / 0.0194 (0.0194 to 0.0195) | 0.0198 (0.0182 to 0.0219) / 0.0195 (0.0194 to 0.0196) | 0.0267 (0.0254 to 0.0270) / 0.0253 (0.0253 to 0.0254) | 0.0095 (0.0090 to 0.0109) / 0.0094 (0.0093 to 0.0097) | 0.0108 (0.0074 to 0.0117) / 0.0108 (0.0106 to 0.0111) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0500 (0.0495 to 0.0526) / 0.0251 (0.0251 to 0.0251) | 0.0480 (0.0477 to 0.0483) / 0.0253 (0.0252 to 0.0254) | 0.0504 (0.0495 to 0.0525) / 0.0318 (0.0317 to 0.0318) | 0.0156 (0.0141 to 0.0183) / 0.0083 (0.0082 to 0.0084) | 0.0173 (0.0126 to 0.0193) / 0.0108 (0.0107 to 0.0110) |
| Opaque: one color |  |  | 0.0014 (0.0002 to 0.0027) / 0.0007 (0.0006 to 0.0007) | -0.0004 (-0.0017 to 0.0002) / 0.0109 (0.0109 to 0.0110) | 0.0011 (-0.0012 to 0.0024) / 0.0007 (0.0006 to 0.0007) | -0.0006 (-0.0021 to 0.0015) / -0.0000 (-0.0001 to 0.0001) | -0.0019 (-0.0046 to 0.0003) / 0.0000 (-0.0001 to 0.0002) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0266 (0.0265 to 0.0268) / 0.0003 (0.0003 to 0.0003) | 0.0223 (0.0214 to 0.0228) / 0.0222 (0.0221 to 0.0222) | 0.0363 (0.0350 to 0.0370) / 0.0003 (0.0003 to 0.0004) | 0.0067 (0.0063 to 0.0072) / 0.0071 (0.0071 to 0.0072) | 0.0281 (0.0268 to 0.0298) / -0.0000 (-0.0002 to 0.0001) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0362 (0.0348 to 0.0367) / 0.0003 (0.0003 to 0.0003) | 0.0344 (0.0337 to 0.0354) / 0.0343 (0.0343 to 0.0344) | 0.0269 (0.0263 to 0.0278) / 0.0003 (0.0002 to 0.0003) | 0.0071 (0.0056 to 0.0085) / 0.0072 (0.0071 to 0.0073) | 0.0274 (0.0260 to 0.0283) / -0.0000 (-0.0000 to 0.0001) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0269 (0.0260 to 0.0281) / 0.0003 (0.0003 to 0.0004) | 0.0219 (0.0205 to 0.0226) / 0.0222 (0.0221 to 0.0223) | 0.0357 (0.0345 to 0.0360) / 0.0003 (0.0003 to 0.0003) | 0.0062 (0.0059 to 0.0090) / 0.0071 (0.0069 to 0.0072) | 0.0282 (0.0270 to 0.0319) / -0.0000 (-0.0002 to 0.0001) |
| Opaque: linear, 2 colors, Oklch |  |  | 0.0333 (0.0330 to 0.0341) / 0.0003 (0.0003 to 0.0003) | 0.0299 (0.0284 to 0.0303) / 0.0297 (0.0297 to 0.0298) | 0.0352 (0.0346 to 0.0360) / 0.0003 (0.0003 to 0.0003) | 0.0071 (0.0055 to 0.0078) / 0.0071 (0.0071 to 0.0072) | 0.0276 (0.0274 to 0.0336) / -0.0000 (-0.0002 to -0.0000) |
| Opaque: linear, 2 colors, Lab |  |  | 0.0274 (0.0268 to 0.0282) / 0.0003 (0.0002 to 0.0003) | 0.0216 (0.0209 to 0.0228) / 0.0222 (0.0221 to 0.0222) | 0.0385 (0.0367 to 0.0401) / 0.0003 (0.0003 to 0.0004) | 0.0074 (0.0049 to 0.0107) / 0.0071 (0.0071 to 0.0073) | 0.0273 (0.0264 to 0.0287) / 0.0000 (-0.0002 to 0.0002) |
| Opaque: linear, 2 colors, Lch |  |  | 0.0325 (0.0320 to 0.0333) / 0.0003 (0.0002 to 0.0003) | 0.0279 (0.0272 to 0.0292) / 0.0298 (0.0297 to 0.0299) | 0.0386 (0.0369 to 0.0398) / 0.0003 (0.0003 to 0.0004) | 0.0049 (0.0024 to 0.0068) / 0.0071 (0.0071 to 0.0074) | 0.0276 (0.0272 to 0.0327) / -0.0000 (-0.0001 to -0.0000) |
| Opaque: linear, 2 colors, Hsl |  |  | 0.0359 (0.0351 to 0.0367) / 0.0003 (0.0003 to 0.0004) | 0.0347 (0.0329 to 0.0353) / 0.0343 (0.0343 to 0.0344) | 0.0318 (0.0306 to 0.0330) / 0.0003 (0.0003 to 0.0004) | 0.0067 (0.0042 to 0.0085) / 0.0071 (0.0071 to 0.0073) | 0.0283 (0.0262 to 0.0343) / -0.0000 (-0.0001 to 0.0002) |
| Opaque: linear, 2 colors, Hwb |  |  | 0.0361 (0.0340 to 0.0374) / 0.0003 (0.0003 to 0.0003) | 0.0351 (0.0338 to 0.0368) / 0.0344 (0.0343 to 0.0344) | 0.0318 (0.0312 to 0.0333) / 0.0003 (0.0003 to 0.0003) | 0.0067 (0.0054 to 0.0077) / 0.0071 (0.0071 to 0.0072) | 0.0284 (0.0262 to 0.0302) / 0.0000 (-0.0000 to 0.0002) |
| Opaque: linear, 2 colors, DisplayP3 |  |  | 0.0319 (0.0316 to 0.0331) / 0.0003 (0.0003 to 0.0003) | 0.0286 (0.0282 to 0.0299) / 0.0298 (0.0297 to 0.0298) | 0.0347 (0.0345 to 0.0362) / 0.0003 (0.0003 to 0.0003) | 0.0071 (0.0057 to 0.0092) / 0.0071 (0.0071 to 0.0073) | 0.0271 (0.0262 to 0.0279) / 0.0000 (-0.0000 to 0.0001) |
| Opaque: linear, 2 colors, A98Rgb |  |  | 0.0329 (0.0308 to 0.0337) / 0.0003 (0.0003 to 0.0003) | 0.0295 (0.0287 to 0.0312) / 0.0298 (0.0298 to 0.0298) | 0.0353 (0.0346 to 0.0355) / 0.0003 (0.0003 to 0.0003) | 0.0074 (0.0063 to 0.0087) / 0.0071 (0.0071 to 0.0072) | 0.0287 (0.0262 to 0.0298) / -0.0001 (-0.0002 to 0.0000) |
| Opaque: linear, 2 colors, ProPhotoRgb |  |  | 0.0322 (0.0318 to 0.0331) / 0.0003 (0.0003 to 0.0004) | 0.0285 (0.0282 to 0.0293) / 0.0297 (0.0297 to 0.0297) | 0.0371 (0.0363 to 0.0375) / 0.0003 (0.0003 to 0.0003) | 0.0068 (0.0063 to 0.0076) / 0.0071 (0.0069 to 0.0072) | 0.0279 (0.0266 to 0.0287) / -0.0000 (-0.0000 to 0.0001) |
| Opaque: linear, 2 colors, Rec2020 |  |  | 0.0325 (0.0310 to 0.0332) / 0.0003 (0.0002 to 0.0003) | 0.0288 (0.0281 to 0.0306) / 0.0297 (0.0297 to 0.0298) | 0.0354 (0.0342 to 0.0357) / 0.0003 (0.0003 to 0.0003) | 0.0057 (0.0041 to 0.0087) / 0.0072 (0.0071 to 0.0073) | 0.0269 (0.0267 to 0.0308) / 0.0000 (-0.0002 to 0.0001) |
| Opaque: linear, 2 stops |  |  | 0.0254 (0.0238 to 0.0263) / 0.0003 (0.0003 to 0.0003) | 0.0204 (0.0195 to 0.0209) / 0.0200 (0.0200 to 0.0201) | 0.0322 (0.0305 to 0.0330) / 0.0003 (0.0002 to 0.0003) | 0.0090 (0.0075 to 0.0092) / 0.0098 (0.0097 to 0.0099) | 0.0287 (0.0280 to 0.0314) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 8 stops |  |  | 0.0327 (0.0316 to 0.0339) / 0.0003 (0.0002 to 0.0003) | 0.0288 (0.0265 to 0.0296) / 0.0293 (0.0292 to 0.0293) | 0.0355 (0.0352 to 0.0369) / 0.0003 (0.0003 to 0.0003) | 0.0111 (0.0086 to 0.0149) / 0.0110 (0.0109 to 0.0111) | 0.0352 (0.0334 to 0.0361) / 0.0000 (-0.0000 to 0.0001) |
| Opaque: radial, 8 stops |  |  | 0.0359 (0.0343 to 0.0378) / 0.0003 (0.0003 to 0.0003) | 0.0342 (0.0331 to 0.0350) / 0.0347 (0.0347 to 0.0348) | 0.0380 (0.0375 to 0.0403) / 0.0003 (0.0002 to 0.0003) | 0.0119 (0.0112 to 0.0136) / 0.0135 (0.0134 to 0.0137) | 0.0447 (0.0420 to 0.0468) / 0.0000 (-0.0001 to 0.0002) |
| Opaque: two circles, 8 stops |  |  | 0.0237 (0.0223 to 0.0262) / 0.0242 (0.0241 to 0.0243) | 0.0251 (0.0236 to 0.0260) / 0.0244 (0.0244 to 0.0245) | 0.0261 (0.0255 to 0.0264) / 0.0249 (0.0248 to 0.0249) | 0.0073 (0.0031 to 0.0076) / 0.0083 (0.0081 to 0.0084) | 0.0327 (0.0323 to 0.0368) / 0.0333 (0.0332 to 0.0334) |
| Opaque: sweep, 8 stops |  |  | 0.0381 (0.0368 to 0.0390) / 0.0003 (0.0003 to 0.0004) | 0.0368 (0.0349 to 0.0369) / 0.0367 (0.0366 to 0.0367) | 0.0402 (0.0395 to 0.0410) / 0.0003 (0.0003 to 0.0004) | 0.0171 (0.0155 to 0.0191) / 0.0184 (0.0184 to 0.0187) | 0.0521 (0.0495 to 0.0560) / 0.0000 (-0.0000 to 0.0001) |
| Opaque: linear, 256 stops |  |  | 0.0372 (0.0361 to 0.0383) / 0.0003 (0.0002 to 0.0004) | 0.0369 (0.0360 to 0.0380) / 0.0360 (0.0359 to 0.0360) | 0.0517 (0.0507 to 0.0525) / 0.0003 (0.0003 to 0.0003) | 0.0267 (0.0249 to 0.0280) / 0.0267 (0.0264 to 0.0267) | 0.0454 (0.0414 to 0.0461) / -0.0001 (-0.0001 to 0.0000) |
| Opaque: image, with its own size |  |  | 0.0281 (0.0274 to 0.0292) / 0.0003 (0.0003 to 0.0003) | 0.0217 (0.0206 to 0.0230) / 0.0170 (0.0169 to 0.0171) | 0.0340 (0.0335 to 0.0349) / 0.0003 (0.0003 to 0.0003) | 0.0107 (0.0094 to 0.0115) / 0.0064 (0.0064 to 0.0065) | 0.0107 (0.0083 to 0.0130) / -0.0001 (-0.0002 to -0.0000) |
| Opaque: image, enlarged 3 times |  |  | 0.0416 (0.0405 to 0.0427) / 0.0003 (0.0003 to 0.0003) | 0.0206 (0.0190 to 0.0208) / 0.0195 (0.0194 to 0.0195) | 0.0476 (0.0470 to 0.0481) / 0.0003 (0.0003 to 0.0003) | 0.0098 (0.0092 to 0.0122) / 0.0065 (0.0063 to 0.0066) | 0.0083 (0.0043 to 0.0137) / -0.0001 (-0.0001 to 0.0001) |
| Opaque: image, reduced to 2/3 |  |  | 0.0666 (0.0654 to 0.0672) / 0.0003 (0.0002 to 0.0003) | 0.0490 (0.0477 to 0.0494) / 0.0253 (0.0252 to 0.0253) | 0.0718 (0.0711 to 0.0724) / 0.0003 (0.0003 to 0.0003) | 0.0166 (0.0165 to 0.0220) / 0.0083 (0.0083 to 0.0084) | 0.0173 (0.0167 to 0.0195) / -0.0001 (-0.0003 to -0.0001) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.141 (0.132 to 0.143) | 0.134 (0.131 to 0.139) | 0.135 (0.131 to 0.142) | 0.137 (0.129 to 0.140) | 0.137 (0.135 to 0.138) | 0.137 (0.134 to 0.138) |
| Nothing | the place | 0.138 (0.131 to 0.143), 95 %: 0.149 | 0.135 (0.133 to 0.143), 95 %: 0.147 | 0.134 (0.130 to 0.148), 95 %: 0.150 | 0.127 (0.123 to 0.139), 95 %: 0.146 | 0.136 (0.135 to 0.141), 95 %: 0.153 | 0.134 (0.123 to 0.138), 95 %: 0.145 |
| Nothing | all | 0.133 (0.130 to 0.138) | 0.135 (0.131 to 0.137) | 0.135 (0.131 to 0.141) | 0.136 (0.123 to 0.140) | 0.135 (0.121 to 0.135) | 0.139 (0.135 to 0.143) |
| Nothing | first frame | 0.135 (0.131 to 0.143) | 0.137 (0.134 to 0.139) | 0.138 (0.132 to 0.147) | 0.137 (0.128 to 0.139) | 0.139 (0.135 to 0.142) | 0.140 (0.134 to 0.143) |
| Dashboard | nothing | 0.311 (0.308 to 0.320) | 0.345 (0.343 to 0.354) | 0.314 (0.300 to 0.320) | 0.389 (0.379 to 0.394) | 0.435 (0.426 to 0.437) | 1.143 (0.492 to 1.209) |
| Dashboard | the place | 0.269 (0.228 to 0.314), 95 %: 0.319 | 0.315 (0.258 to 0.358), 95 %: 0.405 | 0.267 (0.233 to 0.310), 95 %: 0.318 | 0.354 (0.274 to 0.387), 95 %: 0.395 | 0.372 (0.297 to 0.427), 95 %: 0.429 | 1.070 (0.294 to 1.162), 95 %: 1.173 |
| Dashboard | all | 0.528 (0.522 to 0.535) | 0.619 (0.611 to 0.629) | 0.519 (0.515 to 0.534) | 1.077 (0.753 to 1.083) | 0.458 (0.457 to 0.465) | 1.174 (1.102 to 1.178) |
| Dashboard | first frame | 0.484 (0.475 to 0.490) | 0.522 (0.520 to 0.526) | 0.478 (0.474 to 0.483) | 1.096 (1.039 to 1.146) | 0.434 (0.402 to 0.439) | 1.064 (0.490 to 1.220) |
| List | nothing | 0.288 (0.283 to 0.292) | 0.584 (0.578 to 0.594) | 0.287 (0.281 to 0.296) | 0.295 (0.284 to 0.307) | 0.392 (0.383 to 0.394) | 0.326 (0.312 to 0.340) |
| List | the place | 0.290 (0.286 to 0.294), 95 %: 0.303 | 0.589 (0.579 to 0.595), 95 %: 0.601 | 0.288 (0.280 to 0.289), 95 %: 0.297 | 0.305 (0.295 to 0.325), 95 %: 0.332 | 0.398 (0.394 to 0.404), 95 %: 0.426 | 0.316 (0.308 to 0.321), 95 %: 0.359 |
| List | all | 0.385 (0.372 to 0.394) | 0.778 (0.754 to 0.801) | 0.380 (0.365 to 0.387) | 0.328 (0.319 to 0.355) | 0.484 (0.475 to 0.491) | 0.356 (0.339 to 0.368) |
| List | first frame | 0.328 (0.322 to 0.332) | 0.625 (0.616 to 0.630) | 0.326 (0.314 to 0.331) | 0.315 (0.306 to 0.844) | 0.394 (0.386 to 0.901) | 0.346 (0.332 to 0.813) |
| Icons | nothing | 0.290 (0.288 to 0.302) | 0.295 (0.289 to 0.296) | 0.292 (0.287 to 0.296) | 0.614 (0.602 to 0.636) | 0.469 (0.460 to 0.483) | 0.261 (0.256 to 0.272) |
| Icons | the place | 0.254 (0.210 to 0.291), 95 %: 0.293 | 0.254 (0.214 to 0.296), 95 %: 0.298 | 0.253 (0.221 to 0.272), 95 %: 0.295 | 0.534 (0.280 to 0.592), 95 %: 0.608 | 0.435 (0.241 to 0.465), 95 %: 0.465 | 0.265 (0.247 to 0.293), 95 %: 0.308 |
| Icons | all | 0.750 (0.733 to 0.755) | 0.804 (0.789 to 0.815) | 0.741 (0.734 to 0.748) | 0.633 (0.620 to 0.637) | 0.504 (0.493 to 0.515) | 1.067 (0.930 to 1.110) |
| Icons | first frame | 0.684 (0.679 to 0.719) | 0.680 (0.677 to 0.687) | 0.682 (0.677 to 0.688) | 0.616 (0.610 to 0.632) | 0.468 (0.460 to 0.490) | 0.262 (0.255 to 0.267) |
| Map | nothing | 0.609 (0.605 to 0.622) | 0.701 (0.695 to 0.707) | 0.603 (0.602 to 0.611) | 2.090 (1.764 to 2.116) | 0.530 (0.505 to 0.542) | 2.779 (2.728 to 2.797) |
| Map | the place | 0.672 (0.544 to 0.728), 95 %: 0.750 | 0.767 (0.627 to 0.840), 95 %: 0.854 | 0.664 (0.535 to 0.731), 95 %: 0.986 | 2.019 (1.687 to 2.135), 95 %: 2.184 | 0.516 (0.479 to 0.530), 95 %: 0.605 | 4.543 (3.358 to 4.688), 95 %: 4.780 |
| Map | all | 1.005 (1.004 to 1.027) | 1.192 (1.185 to 1.210) | 1.006 (0.979 to 1.015) | 6.635 (6.280 to 7.561) | 0.579 (0.552 to 0.686) | 5.934 (5.646 to 6.729) |
| Map | first frame | 0.989 (0.976 to 0.998) | 1.119 (1.109 to 1.125) | 0.975 (0.968 to 0.992) | 4.192 (3.631 to 4.810) | 1.057 (0.921 to 1.081) | 4.525 (4.284 to 4.829) |
| Moving shapes | nothing | 0.426 (0.415 to 0.503) | 0.425 (0.417 to 0.435) | 0.421 (0.413 to 0.422) | 1.216 (0.630 to 1.280) | 1.014 (1.013 to 1.599) | 1.411 (0.909 to 1.426) |
| Moving shapes | the place | 0.420 (0.415 to 0.430), 95 %: 0.433 | 0.425 (0.416 to 0.430), 95 %: 0.437 | 0.417 (0.414 to 0.424), 95 %: 0.429 | 1.273 (1.218 to 1.322), 95 %: 1.322 | 1.638 (1.593 to 1.663), 95 %: 1.712 | 1.186 (0.896 to 1.440), 95 %: 1.448 |
| Moving shapes | what moves | 0.615 (0.599 to 0.622) | 0.613 (0.607 to 0.624) | 0.616 (0.613 to 0.618) | 1.423 (1.409 to 1.500) | 1.680 (1.600 to 1.716) | 1.393 (0.832 to 1.496) |
| Moving shapes | first frame | 0.526 (0.517 to 0.570) | 0.520 (0.512 to 0.527) | 0.516 (0.514 to 0.518) | 1.226 (0.608 to 1.276) | 1.014 (1.011 to 1.642) | 1.335 (0.782 to 1.366) |
| Mixed shapes | what moves | 0.989 (0.987 to 0.994) | 1.132 (1.117 to 1.134) | 0.985 (0.980 to 0.994) | 1.680 (1.679 to 1.743) | 2.048 (2.041 to 2.103) | 1.607 (1.601 to 1.637) |
| Mixed, repeated ground | what moves | 1.364 (1.363 to 1.369) | 1.562 (1.549 to 1.571) | 1.372 (1.364 to 1.377) | 1.695 (1.512 to 1.727) | 2.079 (2.037 to 2.135) | 1.657 (1.591 to 1.711) |
| Mixed, clip by a path | what moves | 1.087 (1.078 to 1.093) | 1.216 (1.213 to 1.231) | 1.078 (1.066 to 1.084) | 1.831 (1.812 to 1.872) | 2.045 (2.014 to 2.096) | 1.774 (1.631 to 1.835) |
| Mixed, often a rare thing | what moves | 1.388 (1.378 to 1.400) | 1.597 (1.584 to 1.612) | 1.369 (1.366 to 1.373) | 1.750 (1.522 to 1.777) | 2.017 (1.589 to 2.212) | 1.689 (1.545 to 1.773) |
| Editor | nothing | 0.205 (0.205 to 0.210) | 0.217 (0.205 to 0.218) | 0.207 (0.201 to 0.210) | 0.231 (0.225 to 0.236) | 0.246 (0.244 to 0.264) | 0.250 (0.243 to 0.255) |
| Editor | the place | 0.208 (0.203 to 0.213), 95 %: 0.216 | 0.208 (0.207 to 0.212), 95 %: 0.219 | 0.205 (0.201 to 0.210), 95 %: 0.215 | 0.231 (0.228 to 0.236), 95 %: 0.249 | 0.251 (0.244 to 0.256), 95 %: 0.271 | 0.251 (0.221 to 0.253), 95 %: 0.318 |
| Editor | all | 0.290 (0.288 to 0.299) | 0.335 (0.330 to 0.344) | 0.287 (0.281 to 0.296) | 0.268 (0.255 to 0.279) | 0.271 (0.263 to 0.318) | 0.271 (0.266 to 0.274) |
| Editor | first frame | 0.208 (0.201 to 0.219) | 0.222 (0.213 to 0.225) | 0.214 (0.211 to 0.218) | 0.241 (0.231 to 0.245) | 0.253 (0.240 to 0.269) | 0.250 (0.245 to 0.256) |
| Page | nothing | 0.286 (0.283 to 0.293) | 0.288 (0.285 to 0.297) | 0.281 (0.278 to 0.293) | 0.278 (0.254 to 0.291) | 0.312 (0.284 to 0.318) | 0.307 (0.299 to 0.317) |
| Page | the place | 0.286 (0.265 to 0.296), 95 %: 0.298 | 0.282 (0.274 to 0.285), 95 %: 0.293 | 0.278 (0.276 to 0.283), 95 %: 0.291 | 0.268 (0.254 to 0.292), 95 %: 0.294 | 0.322 (0.299 to 0.338), 95 %: 0.359 | 0.299 (0.294 to 0.318), 95 %: 0.326 |
| Page | all | 0.358 (0.354 to 0.368) | 0.401 (0.399 to 0.415) | 0.357 (0.346 to 0.374) | 0.318 (0.305 to 0.337) | 0.341 (0.334 to 0.353) | 0.333 (0.323 to 0.349) |
| Page | first frame | 0.291 (0.283 to 0.340) | 0.294 (0.280 to 0.321) | 0.281 (0.276 to 0.297) | 0.297 (0.266 to 0.887) | 0.342 (0.307 to 0.885) | 0.321 (0.295 to 0.726) |
| Cut pictures | nothing | 0.795 (0.789 to 0.808) | 0.858 (0.837 to 0.869) | 0.793 (0.791 to 0.797) | 0.826 (0.824 to 0.846) | 0.507 (0.501 to 0.511) | 0.838 (0.830 to 0.855) |
| Cut pictures | the place | 0.833 (0.817 to 0.842), 95 %: 0.848 | 0.888 (0.881 to 0.895), 95 %: 0.916 | 0.827 (0.818 to 0.834), 95 %: 0.847 | 0.827 (0.819 to 0.892), 95 %: 0.895 | 0.520 (0.512 to 0.534), 95 %: 0.537 | 0.858 (0.853 to 0.887), 95 %: 0.887 |
| Cut pictures | all | 0.945 (0.930 to 0.953) | 1.054 (1.045 to 1.063) | 0.940 (0.925 to 0.948) | 0.854 (0.842 to 0.862) | 0.661 (0.646 to 0.666) | 0.935 (0.934 to 1.009) |
| Cut pictures | first frame | 0.812 (0.799 to 0.818) | 0.871 (0.852 to 0.876) | 0.802 (0.792 to 0.815) | 0.828 (0.822 to 0.839) | 0.502 (0.468 to 0.503) | 0.832 (0.821 to 0.837) |
| Fading rows | nothing | 0.445 (0.441 to 0.446) | 0.437 (0.429 to 0.445) | 0.430 (0.425 to 0.442) | 4.960 (4.819 to 4.970) | 13.208 (12.862 to 13.687) | 13.223 (12.829 to 13.444) |
| Fading rows | the place | 0.449 (0.443 to 0.453), 95 %: 0.462 | 0.439 (0.438 to 0.454), 95 %: 0.466 | 0.431 (0.425 to 0.444), 95 %: 0.463 | 4.943 (4.830 to 4.968), 95 %: 4.984 | 12.850 (12.723 to 13.713), 95 %: 13.762 | 13.310 (12.965 to 13.640), 95 %: 13.745 |
| Fading rows | all | 0.546 (0.543 to 0.559) | 0.621 (0.607 to 0.632) | 0.528 (0.528 to 0.536) | 4.980 (4.861 to 5.012) | 13.339 (12.936 to 13.769) | 12.472 (12.342 to 13.232) |
| Fading rows | first frame | 0.505 (0.492 to 0.521) | 0.502 (0.490 to 0.510) | 0.474 (0.469 to 0.485) | 4.946 (4.826 to 4.994) | 13.054 (12.880 to 13.466) | 12.953 (12.712 to 13.281) |
| Small groups | nothing | 0.490 (0.490 to 0.496) | 0.491 (0.487 to 0.497) | 0.483 (0.475 to 0.489) | 29.670 (29.488 to 29.683) | 91.912 (90.740 to 92.880) | 91.108 (90.497 to 91.641) |
| Small groups | the place | 0.480 (0.479 to 0.481), 95 %: 0.497 | 0.485 (0.472 to 0.493), 95 %: 0.499 | 0.472 (0.466 to 0.480), 95 %: 0.484 | 29.645 (29.574 to 29.677), 95 %: 29.689 | 91.204 (89.794 to 91.988), 95 %: 97.016 | 91.307 (90.519 to 92.278), 95 %: 96.472 |
| Small groups | all | 0.548 (0.544 to 0.557) | 0.630 (0.612 to 0.646) | 0.542 (0.535 to 0.552) | 29.710 (29.587 to 29.785) | 90.939 (90.555 to 91.817) | 91.406 (91.001 to 92.418) |
| Small groups | first frame | 0.540 (0.526 to 0.541) | 0.529 (0.525 to 0.532) | 0.521 (0.514 to 0.526) | 29.592 (29.560 to 29.749) | 91.080 (90.787 to 93.278) | 91.566 (90.093 to 92.345) |
| Nested layers | nothing | 0.748 (0.742 to 0.756) | 0.749 (0.746 to 0.753) | 0.741 (0.738 to 0.743) | 0.678 (0.662 to 0.684) | 0.637 (0.625 to 0.639) | 0.634 (0.627 to 0.636) |
| Nested layers | the place | 0.755 (0.753 to 0.757), 95 %: 0.769 | 0.755 (0.735 to 0.756), 95 %: 0.762 | 0.742 (0.726 to 0.744), 95 %: 0.773 | 0.675 (0.672 to 0.679), 95 %: 0.693 | 0.632 (0.631 to 0.635), 95 %: 0.647 | 0.635 (0.621 to 0.637), 95 %: 0.642 |
| Nested layers | all | 0.766 (0.755 to 0.782) | 0.849 (0.820 to 0.857) | 0.758 (0.738 to 0.775) | 0.697 (0.691 to 0.714) | 0.641 (0.637 to 0.651) | 0.641 (0.639 to 0.644) |
| Nested layers | first frame | 0.753 (0.743 to 0.757) | 0.751 (0.750 to 0.752) | 0.739 (0.732 to 0.744) | 0.681 (0.669 to 0.685) | 0.631 (0.592 to 0.639) | 0.632 (0.629 to 0.638) |
| Blended cards | nothing | 3.658 (3.656 to 3.666) | 3.659 (3.616 to 3.663) | 3.647 (3.642 to 3.658) | 13.147 (13.125 to 13.161) | 30.076 (29.437 to 30.167) | 30.726 (30.140 to 31.135) |
| Blended cards | the place | 3.929 (3.639 to 3.950), 95 %: 3.992 | 3.862 (3.644 to 3.922), 95 %: 3.972 | 3.721 (3.605 to 3.912), 95 %: 3.912 | 13.188 (13.167 to 13.217), 95 %: 13.252 | 30.109 (29.393 to 30.826), 95 %: 32.230 | 30.548 (29.867 to 30.789), 95 %: 32.680 |
| Blended cards | all | 3.754 (3.748 to 4.069) | 3.756 (3.737 to 4.030) | 3.756 (3.667 to 3.996) | 13.219 (13.191 to 13.337) | 29.965 (29.777 to 30.825) | 31.343 (30.476 to 31.676) |
| Blended cards | first frame | 3.671 (3.668 to 3.704) | 3.674 (3.628 to 3.685) | 3.667 (3.600 to 3.677) | 13.138 (13.121 to 13.147) | 31.044 (29.220 to 31.241) | 31.135 (30.434 to 31.272) |
| Shadows | nothing | 0.916 (0.910 to 0.918) | 1.736 (1.719 to 1.749) | 0.886 (0.874 to 0.894) | 0.423 (0.417 to 0.434) | 0.419 (0.416 to 0.423) | 0.407 (0.400 to 0.413) |
| Shadows | the place | 0.907 (0.903 to 0.911), 95 %: 0.924 | 1.731 (1.721 to 1.753), 95 %: 1.757 | 0.883 (0.878 to 0.890), 95 %: 0.905 | 0.424 (0.420 to 0.434), 95 %: 0.451 | 0.412 (0.407 to 0.419), 95 %: 0.425 | 0.418 (0.407 to 0.420), 95 %: 0.433 |
| Shadows | all | 0.926 (0.905 to 0.937) | 1.795 (1.739 to 1.829) | 0.898 (0.860 to 0.914) | 6.239 (4.976 to 7.522) | 0.425 (0.414 to 0.435) | 0.425 (0.419 to 0.434) |
| Shadows | first frame | 0.911 (0.908 to 0.917) | 1.735 (1.735 to 1.743) | 0.893 (0.891 to 0.899) | 0.423 (0.419 to 0.426) | 0.415 (0.405 to 0.418) | 0.413 (0.411 to 0.417) |
| Soft icons | nothing | 0.669 (0.647 to 0.673) | 0.671 (0.653 to 0.677) | 0.653 (0.635 to 0.655) | 123.705 (123.503 to 123.844) | 135.434 (134.936 to 135.693) | 127.580 (127.306 to 127.803) |
| Soft icons | the place | 0.658 (0.625 to 0.671), 95 %: 0.683 | 0.665 (0.642 to 0.669), 95 %: 0.687 | 0.649 (0.623 to 0.659), 95 %: 0.673 | 123.646 (121.805 to 123.845), 95 %: 123.909 | 135.451 (133.246 to 135.844), 95 %: 137.038 | 127.819 (125.791 to 127.998), 95 %: 128.199 |
| Soft icons | all | 0.772 (0.757 to 0.786) | 0.832 (0.829 to 0.862) | 0.756 (0.746 to 0.769) | 128.146 (125.076 to 131.154) | 140.890 (136.475 to 144.580) | 132.128 (129.579 to 136.102) |
| Soft icons | first frame | 0.750 (0.740 to 0.756) | 0.754 (0.728 to 0.758) | 0.733 (0.703 to 0.738) | 123.520 (123.023 to 123.699) | 134.927 (134.386 to 136.977) | 127.471 (126.866 to 127.815) |
| Blurred window | nothing | 1.039 (1.031 to 1.047) | 1.167 (1.160 to 1.177) | 1.003 (0.992 to 1.013) | 0.690 (0.658 to 0.698) | 0.677 (0.665 to 0.680) | 1.418 (1.393 to 1.459) |
| Blurred window | the place | 0.978 (0.911 to 1.035), 95 %: 1.070 | 1.112 (1.044 to 1.179), 95 %: 1.180 | 0.950 (0.882 to 1.008), 95 %: 1.034 | 0.658 (0.533 to 0.678), 95 %: 0.684 | 0.626 (0.518 to 0.657), 95 %: 0.667 | 1.305 (0.535 to 1.450), 95 %: 1.474 |
| Blurred window | all | 1.225 (1.201 to 1.239) | 1.347 (1.330 to 1.367) | 1.193 (1.175 to 1.206) | 1.225 (0.967 to 1.330) | 0.688 (0.678 to 0.701) | 1.335 (1.163 to 1.365) |
| Blurred window | first frame | 1.242 (1.237 to 1.251) | 1.373 (1.354 to 1.378) | 1.210 (1.202 to 1.219) | 1.279 (0.711 to 1.378) | 0.676 (0.673 to 0.683) | 0.862 (0.755 to 1.441) |
| Slanted blur | nothing | 4.433 (4.428 to 4.444) | 4.427 (4.399 to 4.445) | 4.380 (4.370 to 4.386) | 2.111 (1.480 to 2.232) | 1.311 (1.308 to 1.322) | 2.239 (2.205 to 2.356) |
| Slanted blur | the place | 4.263 (4.096 to 4.429), 95 %: 4.429 | 4.245 (4.159 to 4.417), 95 %: 4.417 | 4.235 (4.065 to 4.363), 95 %: 4.363 | 2.052 (1.500 to 2.105), 95 %: 2.170 | 1.309 (1.182 to 1.333), 95 %: 1.341 | 2.002 (1.620 to 2.239), 95 %: 2.253 |
| Slanted blur | all | 5.291 (4.529 to 5.338) | 5.264 (4.485 to 5.325) | 5.215 (4.459 to 5.291) | 2.165 (1.838 to 2.193) | 1.341 (1.322 to 1.350) | 1.662 (1.608 to 1.787) |
| Slanted blur | first frame | 4.642 (4.620 to 4.651) | 4.638 (4.628 to 4.651) | 4.573 (4.558 to 4.582) | 2.059 (1.500 to 2.199) | 1.314 (1.300 to 1.332) | 1.603 (1.594 to 2.318) |
| Glass cards | nothing | 1.252 (1.247 to 1.259) | 1.255 (1.247 to 1.269) | 1.234 (1.232 to 1.237) | 0.780 (0.776 to 0.796) | 0.836 (0.835 to 0.841) | 1.354 (1.031 to 1.385) |
| Glass cards | the place | 1.178 (1.130 to 1.242), 95 %: 1.245 | 1.195 (1.117 to 1.241), 95 %: 1.301 | 1.180 (1.110 to 1.233), 95 %: 1.270 | 0.790 (0.745 to 0.829), 95 %: 0.847 | 0.766 (0.742 to 0.845), 95 %: 0.855 | 1.274 (0.754 to 1.415), 95 %: 1.418 |
| Glass cards | all | 1.472 (1.443 to 1.519) | 1.467 (1.444 to 1.504) | 1.451 (1.431 to 1.480) | 1.159 (1.121 to 1.346) | 0.876 (0.857 to 0.892) | 1.034 (0.917 to 1.152) |
| Glass cards | first frame | 1.426 (1.421 to 1.434) | 1.432 (1.428 to 1.435) | 1.406 (1.403 to 1.416) | 0.889 (0.854 to 1.334) | 0.836 (0.832 to 0.841) | 0.919 (0.896 to 1.388) |
| Seamless map | nothing | 3.325 (3.321 to 3.330) | 3.317 (3.309 to 3.325) | 3.316 (3.303 to 3.322) | 2.159 (2.089 to 2.271) | 0.530 (0.521 to 0.567) | 2.780 (2.733 to 2.799) |
| Seamless map | the place | 3.256 (2.727 to 3.315), 95 %: 3.325 | 3.247 (2.727 to 3.314), 95 %: 3.330 | 3.248 (2.704 to 3.328), 95 %: 3.332 | 2.068 (1.913 to 2.145), 95 %: 2.244 | 0.524 (0.428 to 0.583), 95 %: 0.583 | 4.658 (3.519 to 5.140), 95 %: 5.140 |
| Seamless map | all | 3.432 (3.387 to 3.492) | 3.422 (3.375 to 3.496) | 3.419 (3.351 to 3.480) | 6.869 (6.599 to 7.132) | 0.661 (0.552 to 0.695) | 6.041 (5.839 to 6.422) |
| Seamless map | first frame | 3.369 (3.365 to 3.435) | 3.358 (3.337 to 3.372) | 3.362 (3.351 to 3.366) | 4.310 (3.938 to 4.591) | 1.083 (1.072 to 1.113) | 4.448 (3.983 to 4.797) |
| Web article | nothing | 0.247 (0.246 to 0.250) | 0.330 (0.318 to 0.332) | 0.251 (0.239 to 0.254) | 0.236 (0.227 to 0.243) | 0.287 (0.278 to 0.316) | 0.254 (0.249 to 0.270) |
| Web article | the place | 0.224 (0.215 to 0.234), 95 %: 0.243 | 0.290 (0.245 to 0.333), 95 %: 0.337 | 0.230 (0.217 to 0.235), 95 %: 0.236 | 0.227 (0.223 to 0.236), 95 %: 0.247 | 0.294 (0.287 to 0.298), 95 %: 0.319 | 0.252 (0.245 to 0.259), 95 %: 0.273 |
| Web article | the place, by parts of a pixel | 0.226 (0.218 to 0.254), 95 %: 0.254 | 0.286 (0.247 to 0.358), 95 %: 0.362 | 0.230 (0.218 to 0.244), 95 %: 0.256 | 0.238 (0.225 to 0.245), 95 %: 0.260 | 0.283 (0.274 to 0.298), 95 %: 0.311 | 0.258 (0.244 to 0.262), 95 %: 0.277 |
| Web article | what moves | 0.319 (0.316 to 0.324) | 0.324 (0.321 to 0.330) | 0.324 (0.315 to 0.329) | 0.258 (0.246 to 0.264) | 0.288 (0.285 to 0.298) | 0.261 (0.246 to 0.269) |
| Web article | first frame | 0.337 (0.330 to 0.337) | 0.417 (0.411 to 0.421) | 0.342 (0.333 to 0.344) | 0.246 (0.236 to 0.247) | 0.296 (0.291 to 0.297) | 0.255 (0.251 to 0.258) |
| Web shop | nothing | 0.675 (0.671 to 0.684) | 1.220 (1.214 to 1.225) | 0.683 (0.680 to 0.688) | 0.358 (0.355 to 0.368) | 0.461 (0.449 to 0.466) | 0.354 (0.336 to 0.372) |
| Web shop | the place | 0.582 (0.558 to 0.671), 95 %: 0.674 | 1.183 (1.170 to 1.217), 95 %: 1.220 | 0.590 (0.559 to 0.676), 95 %: 0.678 | 0.370 (0.364 to 0.385), 95 %: 0.391 | 0.443 (0.431 to 0.475), 95 %: 0.503 | 0.353 (0.332 to 0.365), 95 %: 0.397 |
| Web shop | the place, by parts of a pixel | 0.924 (0.791 to 1.084), 95 %: 1.090 | 2.113 (2.081 to 2.154), 95 %: 2.156 | 0.851 (0.788 to 1.027), 95 %: 1.048 | 0.390 (0.364 to 0.407), 95 %: 0.417 | 0.444 (0.429 to 0.453), 95 %: 0.480 | 0.359 (0.339 to 0.377), 95 %: 0.387 |
| Web shop | what moves | 0.702 (0.693 to 0.710) | 1.252 (1.230 to 1.264) | 0.699 (0.697 to 0.704) | 0.360 (0.354 to 0.374) | 0.449 (0.441 to 0.476) | 0.370 (0.353 to 0.376) |
| Web shop | first frame | 0.925 (0.896 to 0.927) | 1.460 (1.458 to 1.566) | 0.929 (0.923 to 0.935) | 0.368 (0.362 to 0.381) | 0.461 (0.453 to 0.467) | 0.375 (0.369 to 0.379) |
| Web tables | nothing | 0.336 (0.331 to 0.337) | 0.686 (0.674 to 0.689) | 0.335 (0.331 to 0.341) | 0.377 (0.367 to 0.380) | 0.417 (0.402 to 0.437) | 0.330 (0.324 to 0.342) |
| Web tables | the place | 0.352 (0.350 to 0.355), 95 %: 0.375 | 0.705 (0.702 to 0.709), 95 %: 0.731 | 0.350 (0.339 to 0.360), 95 %: 0.374 | 0.379 (0.371 to 0.391), 95 %: 0.412 | 0.420 (0.411 to 0.432), 95 %: 0.444 | 0.338 (0.326 to 0.367), 95 %: 0.378 |
| Web tables | the place, by parts of a pixel | 0.400 (0.396 to 0.405), 95 %: 0.418 | 0.745 (0.745 to 0.747), 95 %: 0.762 | 0.393 (0.391 to 0.399), 95 %: 0.407 | 0.377 (0.371 to 0.386), 95 %: 0.426 | 0.456 (0.440 to 0.475), 95 %: 0.484 | 0.361 (0.354 to 0.378), 95 %: 0.390 |
| Web tables | what moves | 0.386 (0.380 to 0.393) | 0.727 (0.721 to 0.746) | 0.376 (0.367 to 0.387) | 0.377 (0.362 to 0.392) | 0.410 (0.396 to 0.412) | 0.330 (0.324 to 0.357) |
| Web tables | first frame | 0.384 (0.379 to 0.394) | 0.741 (0.734 to 0.743) | 0.376 (0.375 to 0.386) | 0.376 (0.373 to 0.379) | 0.420 (0.412 to 0.436) | 0.335 (0.329 to 0.346) |
| Web feed | nothing | 0.635 (0.622 to 0.641) | 0.640 (0.620 to 0.644) | 0.633 (0.621 to 0.636) | 0.307 (0.277 to 0.316) | 0.452 (0.435 to 0.458) | 0.326 (0.321 to 0.336) |
| Web feed | the place | 0.635 (0.631 to 0.650), 95 %: 0.654 | 0.636 (0.629 to 0.656), 95 %: 0.660 | 0.637 (0.630 to 0.647), 95 %: 0.650 | 0.303 (0.295 to 0.319), 95 %: 0.327 | 0.441 (0.440 to 0.447), 95 %: 0.473 | 0.322 (0.305 to 0.325), 95 %: 0.365 |
| Web feed | the place, by parts of a pixel | 0.649 (0.641 to 0.661), 95 %: 0.677 | 0.658 (0.641 to 0.667), 95 %: 0.671 | 0.651 (0.648 to 0.665), 95 %: 0.668 | 0.305 (0.302 to 0.312), 95 %: 0.315 | 0.443 (0.433 to 0.448), 95 %: 0.468 | 0.321 (0.302 to 0.329), 95 %: 0.358 |
| Web feed | what moves | 0.664 (0.641 to 0.694) | 0.674 (0.646 to 0.706) | 0.663 (0.639 to 0.686) | 0.328 (0.298 to 0.346) | 0.466 (0.448 to 0.476) | 0.344 (0.320 to 0.376) |
| Web feed | first frame | 0.736 (0.716 to 0.744) | 0.737 (0.720 to 0.745) | 0.734 (0.715 to 0.749) | 0.315 (0.303 to 0.317) | 0.467 (0.463 to 0.482) | 0.338 (0.318 to 0.340) |
| Web animations | nothing | 1.341 (1.332 to 1.345) | 1.666 (1.652 to 1.675) | 1.304 (1.286 to 1.304) | 0.660 (0.655 to 0.662) | 0.678 (0.675 to 0.681) | 0.612 (0.601 to 0.613) |
| Web animations | the place | 1.243 (0.925 to 1.342), 95 %: 1.351 | 1.707 (1.300 to 1.748), 95 %: 1.761 | 1.229 (0.915 to 1.298), 95 %: 1.302 | 0.677 (0.596 to 0.683), 95 %: 0.715 | 0.676 (0.536 to 0.682), 95 %: 0.684 | 0.615 (0.468 to 0.617), 95 %: 0.624 |
| Web animations | the place, by parts of a pixel | 1.739 (1.159 to 1.964), 95 %: 1.964 | 2.659 (2.215 to 2.678), 95 %: 2.691 | 1.723 (1.167 to 1.914), 95 %: 1.914 | 0.690 (0.563 to 0.694), 95 %: 0.716 | 0.674 (0.536 to 0.700), 95 %: 0.702 | 0.615 (0.503 to 0.621), 95 %: 0.627 |
| Web animations | what moves | 1.474 (1.270 to 1.565) | 1.758 (1.291 to 1.808) | 1.444 (1.221 to 1.489) | 1.234 (1.055 to 1.304) | 0.704 (0.675 to 0.806) | 0.633 (0.588 to 0.725) |
| Web animations | first frame | 1.391 (1.351 to 1.419) | 1.705 (1.680 to 1.757) | 1.335 (1.317 to 1.383) | 0.659 (0.653 to 0.664) | 0.684 (0.673 to 0.692) | 0.616 (0.606 to 0.628) |
| Web game | nothing | 0.878 (0.868 to 0.887) | 0.885 (0.866 to 0.892) | 0.862 (0.853 to 0.868) | 0.473 (0.462 to 0.494) | 0.716 (0.692 to 0.721) | 0.652 (0.646 to 0.667) |
| Web game | the place | 0.729 (0.424 to 0.889), 95 %: 0.891 | 0.729 (0.421 to 0.893), 95 %: 0.895 | 0.728 (0.430 to 0.876), 95 %: 0.877 | 0.468 (0.295 to 0.487), 95 %: 0.501 | 0.656 (0.288 to 0.727), 95 %: 0.761 | 0.639 (0.268 to 0.696), 95 %: 0.696 |
| Web game | the place, by parts of a pixel | 0.792 (0.459 to 0.945), 95 %: 0.946 | 0.797 (0.461 to 0.957), 95 %: 0.960 | 0.779 (0.451 to 0.925), 95 %: 0.930 | 0.659 (0.293 to 0.740), 95 %: 0.748 | 0.667 (0.265 to 0.727), 95 %: 0.741 | 0.673 (0.481 to 0.700), 95 %: 0.718 |
| Web game | what moves | 0.880 (0.875 to 0.887) | 0.886 (0.872 to 0.896) | 0.870 (0.862 to 0.877) | 0.492 (0.461 to 0.503) | 0.729 (0.709 to 0.734) | 0.682 (0.671 to 0.731) |
| Web game | first frame | 0.996 (0.990 to 0.998) | 1.000 (0.983 to 1.008) | 0.978 (0.968 to 0.982) | 0.518 (0.478 to 0.526) | 0.703 (0.690 to 0.725) | 0.663 (0.650 to 0.704) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.015 (0.015 to 0.017) | 0.015 (0.015 to 0.015) | 0.015 (0.015 to 0.015) | 0.007 (0.007 to 0.007) | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.008) |
| Nothing | the place | 0.015 (0.015 to 0.017), 95 %: 0.024 | 0.015 (0.015 to 0.016), 95 %: 0.024 | 0.015 (0.015 to 0.016), 95 %: 0.024 | 0.007 (0.007 to 0.007), 95 %: 0.010 | 0.008 (0.007 to 0.008), 95 %: 0.010 | 0.008 (0.007 to 0.008), 95 %: 0.010 |
| Nothing | all | 0.016 (0.015 to 0.017) | 0.015 (0.014 to 0.015) | 0.015 (0.015 to 0.016) | 0.007 (0.007 to 0.008) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.008) |
| Nothing | first frame | 0.016 (0.015 to 0.017) | 0.015 (0.015 to 0.015) | 0.015 (0.015 to 0.015) | 0.007 (0.007 to 0.008) | 0.007 (0.007 to 0.008) | 0.007 (0.007 to 0.008) |
| Dashboard | nothing | 0.053 (0.052 to 0.053) | 0.051 (0.050 to 0.054) | 0.056 (0.055 to 0.057) | 0.716 (0.715 to 0.720) | 0.300 (0.293 to 0.306) | 8.138 (8.128 to 8.141) |
| Dashboard | the place | 0.051 (0.049 to 0.057), 95 %: 0.068 | 0.050 (0.046 to 0.067), 95 %: 0.075 | 0.054 (0.052 to 0.060), 95 %: 0.070 | 0.506 (0.341 to 0.753), 95 %: 0.893 | 0.235 (0.201 to 0.296), 95 %: 0.319 | 5.557 (2.789 to 8.142), 95 %: 8.136 |
| Dashboard | all | 0.261 (0.247 to 0.277) | 0.284 (0.273 to 0.345) | 0.267 (0.260 to 0.379) | 8.096 (7.979 to 8.263) | 0.315 (0.311 to 0.321) | 8.387 (8.232 to 8.547) |
| Dashboard | first frame | 0.253 (0.247 to 0.263) | 0.239 (0.238 to 0.244) | 0.245 (0.239 to 0.248) | 8.027 (7.971 to 8.098) | 0.304 (0.302 to 0.310) | 8.156 (8.137 to 8.198) |
| List | nothing | 0.057 (0.056 to 0.060) | 0.054 (0.053 to 0.056) | 0.068 (0.068 to 0.069) | 0.287 (0.280 to 0.290) | 0.283 (0.281 to 0.285) | 0.349 (0.342 to 0.350) |
| List | the place | 0.059 (0.058 to 0.066), 95 %: 0.073 | 0.056 (0.055 to 0.064), 95 %: 0.104 | 0.071 (0.070 to 0.081), 95 %: 0.085 | 0.294 (0.287 to 0.302), 95 %: 0.331 | 0.309 (0.307 to 0.350), 95 %: 0.359 | 0.367 (0.359 to 0.407), 95 %: 0.415 |
| List | all | 0.136 (0.136 to 0.138) | 0.131 (0.129 to 0.133) | 0.150 (0.147 to 0.151) | 0.375 (0.360 to 0.493) | 0.397 (0.309 to 0.471) | 0.811 (0.809 to 0.906) |
| List | first frame | 0.126 (0.120 to 0.142) | 0.122 (0.111 to 0.137) | 0.131 (0.123 to 0.134) | 0.330 (0.317 to 0.348) | 0.335 (0.300 to 0.371) | 0.396 (0.382 to 0.480) |
| Icons | nothing | 0.196 (0.194 to 0.213) | 0.195 (0.191 to 0.270) | 0.214 (0.210 to 0.243) | 1.492 (1.481 to 1.498) | 1.986 (1.970 to 2.010) | 2.358 (2.340 to 2.425) |
| Icons | the place | 0.122 (0.081 to 0.142), 95 %: 0.192 | 0.111 (0.079 to 0.141), 95 %: 0.188 | 0.133 (0.088 to 0.193), 95 %: 0.246 | 0.689 (0.303 to 1.444), 95 %: 1.498 | 0.969 (0.352 to 2.002), 95 %: 2.012 | 1.515 (0.828 to 2.462), 95 %: 2.487 |
| Icons | all | 1.116 (1.084 to 1.266) | 1.193 (1.117 to 1.242) | 1.146 (1.109 to 1.567) | 1.528 (1.523 to 1.541) | 2.055 (2.047 to 2.078) | 12.865 (12.539 to 13.220) |
| Icons | first frame | 0.340 (0.327 to 0.344) | 0.339 (0.331 to 0.411) | 0.352 (0.347 to 0.381) | 1.534 (1.520 to 1.556) | 2.006 (1.999 to 2.074) | 2.433 (2.402 to 2.458) |
| Map | nothing | 0.206 (0.199 to 0.214) | 0.205 (0.196 to 0.207) | 0.206 (0.206 to 0.213) | 13.701 (13.589 to 13.863) | 1.207 (1.193 to 1.220) | 14.504 (14.395 to 15.657) |
| Map | the place | 0.319 (0.294 to 0.432), 95 %: 0.619 | 0.310 (0.272 to 0.477), 95 %: 0.615 | 0.321 (0.270 to 0.437), 95 %: 0.530 | 11.639 (5.132 to 14.499), 95 %: 41.443 | 1.244 (0.978 to 1.272), 95 %: 1.288 | 37.136 (29.060 to 38.096), 95 %: 41.415 |
| Map | all | 1.323 (1.282 to 1.452) | 1.267 (1.235 to 1.468) | 1.309 (1.264 to 1.515) | 42.480 (41.651 to 43.593) | 1.301 (1.255 to 1.347) | 43.840 (42.936 to 44.669) |
| Map | first frame | 1.555 (1.405 to 1.636) | 1.463 (1.403 to 1.492) | 1.625 (1.426 to 1.644) | 41.574 (41.313 to 41.991) | 1.246 (1.243 to 1.302) | 35.201 (34.662 to 35.336) |
| Moving shapes | nothing | 0.412 (0.398 to 0.414) | 0.426 (0.421 to 0.472) | 0.704 (0.699 to 0.704) | 4.427 (4.418 to 4.485) | 4.007 (3.927 to 4.049) | 7.399 (7.309 to 7.428) |
| Moving shapes | the place | 0.859 (0.770 to 1.051), 95 %: 1.077 | 0.955 (0.865 to 1.189), 95 %: 1.264 | 1.171 (1.165 to 1.426), 95 %: 1.533 | 4.837 (4.814 to 4.859), 95 %: 4.896 | 4.340 (4.303 to 4.354), 95 %: 4.470 | 7.787 (7.720 to 7.843), 95 %: 7.913 |
| Moving shapes | what moves | 1.254 (1.121 to 1.441) | 1.382 (1.265 to 1.644) | 1.519 (1.503 to 1.695) | 15.604 (15.577 to 15.646) | 5.085 (5.051 to 5.103) | 9.223 (9.141 to 9.269) |
| Moving shapes | first frame | 0.837 (0.830 to 0.839) | 0.889 (0.839 to 1.082) | 1.288 (1.093 to 1.317) | 4.814 (4.765 to 4.960) | 4.032 (3.940 to 4.043) | 7.490 (7.454 to 7.675) |
| Mixed shapes | what moves | 1.571 (1.557 to 1.578) | 1.561 (1.544 to 1.863) | 1.966 (1.788 to 2.076) | 18.965 (18.937 to 18.970) | 6.201 (6.188 to 6.215) | 10.499 (10.437 to 10.574) |
| Mixed, repeated ground | what moves | 1.586 (1.564 to 1.589) | 1.566 (1.562 to 1.596) | 2.125 (2.054 to 2.234) | 18.970 (18.924 to 19.050) | 6.179 (6.161 to 6.202) | 10.510 (10.465 to 11.470) |
| Mixed, clip by a path | what moves | 1.897 (1.890 to 1.903) | 1.895 (1.878 to 1.922) | 2.275 (2.128 to 2.340) | 21.481 (21.304 to 22.224) | 6.309 (6.277 to 6.328) | 11.065 (11.050 to 11.077) |
| Mixed, often a rare thing | what moves | 2.438 (2.417 to 2.517) | 2.425 (2.390 to 2.670) | 2.543 (2.491 to 2.751) | 21.070 (20.704 to 21.330) | 6.666 (6.620 to 6.759) | 11.487 (11.397 to 11.692) |
| Editor | nothing | 0.041 (0.040 to 0.042) | 0.038 (0.038 to 0.041) | 0.052 (0.051 to 0.053) | 0.296 (0.282 to 0.325) | 0.540 (0.529 to 0.566) | 0.545 (0.535 to 0.553) |
| Editor | the place | 0.044 (0.042 to 0.045), 95 %: 0.061 | 0.042 (0.041 to 0.043), 95 %: 0.058 | 0.053 (0.053 to 0.056), 95 %: 0.070 | 0.284 (0.279 to 0.289), 95 %: 0.298 | 0.571 (0.556 to 0.581), 95 %: 0.604 | 0.577 (0.570 to 0.586), 95 %: 0.605 |
| Editor | all | 0.719 (0.706 to 0.735) | 0.717 (0.702 to 0.723) | 0.723 (0.717 to 0.729) | 3.902 (2.087 to 4.731) | 5.261 (3.683 to 5.465) | 5.241 (3.877 to 5.516) |
| Editor | first frame | 0.142 (0.140 to 0.154) | 0.148 (0.140 to 0.150) | 0.151 (0.149 to 0.152) | 0.497 (0.483 to 0.507) | 0.785 (0.758 to 0.812) | 0.776 (0.761 to 0.786) |
| Page | nothing | 0.055 (0.046 to 0.057) | 0.049 (0.048 to 0.058) | 0.054 (0.047 to 0.058) | 0.264 (0.259 to 0.269) | 0.362 (0.361 to 0.368) | 0.370 (0.359 to 0.379) |
| Page | the place | 0.050 (0.046 to 0.059), 95 %: 0.080 | 0.052 (0.047 to 0.059), 95 %: 0.079 | 0.053 (0.049 to 0.060), 95 %: 0.076 | 0.243 (0.237 to 0.259), 95 %: 0.273 | 0.400 (0.371 to 0.402), 95 %: 0.421 | 0.402 (0.368 to 0.404), 95 %: 0.423 |
| Page | all | 1.802 (1.778 to 1.879) | 1.829 (1.787 to 1.967) | 1.806 (1.788 to 1.822) | 2.087 (1.896 to 2.434) | 2.482 (2.170 to 2.803) | 2.415 (2.213 to 2.839) |
| Page | first frame | 0.568 (0.553 to 0.585) | 0.594 (0.555 to 0.613) | 0.589 (0.566 to 0.610) | 0.921 (0.892 to 0.936) | 0.981 (0.967 to 1.090) | 1.015 (0.968 to 1.081) |
| Cut pictures | nothing | 0.374 (0.367 to 0.448) | 0.366 (0.361 to 0.372) | 0.465 (0.451 to 0.566) | 2.225 (2.216 to 2.564) | 1.029 (1.025 to 1.047) | 2.277 (2.258 to 2.293) |
| Cut pictures | the place | 0.394 (0.389 to 0.503), 95 %: 0.527 | 0.395 (0.389 to 0.449), 95 %: 0.523 | 0.476 (0.474 to 0.629), 95 %: 0.667 | 2.384 (2.367 to 2.473), 95 %: 2.510 | 1.165 (1.160 to 1.188), 95 %: 1.231 | 2.591 (2.449 to 2.684), 95 %: 2.817 |
| Cut pictures | all | 0.760 (0.708 to 0.939) | 0.735 (0.695 to 0.878) | 0.820 (0.789 to 1.091) | 2.410 (2.357 to 2.480) | 1.261 (1.179 to 1.284) | 3.544 (3.499 to 3.670) |
| Cut pictures | first frame | 0.531 (0.512 to 0.539) | 0.519 (0.516 to 0.701) | 0.615 (0.610 to 0.752) | 2.735 (2.217 to 3.011) | 1.037 (1.034 to 1.046) | 2.402 (2.356 to 2.679) |
| Fading rows | nothing | 0.077 (0.074 to 0.082) | 0.075 (0.074 to 0.076) | 0.098 (0.092 to 0.100) | 0.791 (0.762 to 0.846) | 0.709 (0.692 to 0.733) | 0.729 (0.717 to 0.824) |
| Fading rows | the place | 0.085 (0.082 to 0.101), 95 %: 0.117 | 0.083 (0.082 to 0.086), 95 %: 0.100 | 0.106 (0.104 to 0.122), 95 %: 0.143 | 0.758 (0.740 to 1.126), 95 %: 1.128 | 0.746 (0.688 to 0.756), 95 %: 1.000 | 0.741 (0.723 to 0.765), 95 %: 1.600 |
| Fading rows | all | 0.212 (0.211 to 0.214) | 0.210 (0.207 to 0.219) | 0.229 (0.225 to 0.233) | 0.767 (0.744 to 0.789) | 0.723 (0.687 to 0.763) | 1.896 (1.887 to 1.954) |
| Fading rows | first frame | 0.212 (0.188 to 0.223) | 0.185 (0.157 to 0.201) | 0.198 (0.176 to 0.230) | 0.873 (0.816 to 0.899) | 0.820 (0.793 to 0.848) | 0.920 (0.882 to 0.951) |
| Small groups | nothing | 0.158 (0.151 to 0.160) | 0.113 (0.112 to 0.113) | 0.133 (0.129 to 0.134) | 3.145 (3.121 to 4.349) | 2.087 (2.066 to 2.260) | 2.402 (2.296 to 2.436) |
| Small groups | the place | 0.174 (0.164 to 0.255), 95 %: 0.288 | 0.163 (0.162 to 0.176), 95 %: 0.212 | 0.185 (0.183 to 0.193), 95 %: 0.223 | 3.212 (3.131 to 3.269), 95 %: 3.294 | 2.179 (2.106 to 2.255), 95 %: 12.710 | 2.463 (2.380 to 2.581), 95 %: 13.284 |
| Small groups | all | 0.233 (0.220 to 0.236) | 0.226 (0.217 to 0.233) | 0.249 (0.233 to 0.253) | 3.151 (3.127 to 3.211) | 2.089 (2.049 to 2.185) | 4.513 (4.296 to 4.968) |
| Small groups | first frame | 0.174 (0.170 to 0.185) | 0.154 (0.153 to 0.155) | 0.172 (0.171 to 0.176) | 3.763 (3.495 to 3.995) | 2.141 (2.131 to 2.159) | 2.564 (2.459 to 2.580) |
| Nested layers | nothing | 0.057 (0.056 to 0.058) | 0.056 (0.056 to 0.057) | 0.057 (0.055 to 0.059) | 0.047 (0.046 to 0.049) | 0.042 (0.041 to 0.047) | 0.042 (0.041 to 0.043) |
| Nested layers | the place | 0.060 (0.057 to 0.060), 95 %: 0.102 | 0.057 (0.056 to 0.057), 95 %: 0.100 | 0.059 (0.057 to 0.060), 95 %: 0.102 | 0.047 (0.046 to 0.049), 95 %: 0.066 | 0.043 (0.042 to 0.051), 95 %: 0.062 | 0.042 (0.041 to 0.043), 95 %: 0.051 |
| Nested layers | all | 0.060 (0.060 to 0.064) | 0.058 (0.057 to 0.062) | 0.060 (0.059 to 0.062) | 0.048 (0.047 to 0.049) | 0.042 (0.041 to 0.061) | 0.042 (0.041 to 0.044) |
| Nested layers | first frame | 0.058 (0.057 to 0.059) | 0.056 (0.056 to 0.058) | 0.058 (0.057 to 0.058) | 0.049 (0.048 to 0.049) | 0.042 (0.041 to 0.043) | 0.042 (0.040 to 0.043) |
| Blended cards | nothing | 0.934 (0.924 to 0.959) | 1.227 (1.055 to 1.332) | 1.343 (1.086 to 1.527) | 1.556 (1.432 to 1.692) | 0.890 (0.885 to 0.893) | 1.148 (1.143 to 1.155) |
| Blended cards | the place | 1.104 (1.086 to 1.154), 95 %: 1.263 | 1.231 (1.191 to 1.382), 95 %: 1.417 | 1.229 (1.208 to 1.296), 95 %: 1.457 | 1.328 (1.290 to 1.331), 95 %: 1.399 | 0.901 (0.896 to 0.908), 95 %: 4.246 | 1.164 (1.146 to 1.170), 95 %: 4.532 |
| Blended cards | all | 1.275 (1.153 to 1.314) | 1.283 (1.144 to 1.397) | 1.296 (0.944 to 1.419) | 1.312 (1.308 to 1.317) | 0.890 (0.889 to 0.915) | 1.223 (1.212 to 1.236) |
| Blended cards | first frame | 0.847 (0.819 to 1.006) | 1.258 (1.036 to 1.395) | 1.471 (1.286 to 1.640) | 2.471 (1.633 to 3.011) | 0.899 (0.890 to 0.911) | 1.209 (1.167 to 1.312) |
| Shadows | nothing | 0.217 (0.213 to 0.228) | 0.210 (0.208 to 0.212) | 0.217 (0.216 to 0.220) | 0.207 (0.205 to 0.345) | 0.134 (0.127 to 0.147) | 0.099 (0.098 to 0.100) |
| Shadows | the place | 0.221 (0.217 to 0.321), 95 %: 0.330 | 0.220 (0.216 to 0.221), 95 %: 0.236 | 0.224 (0.223 to 0.271), 95 %: 0.285 | 0.217 (0.214 to 0.358), 95 %: 0.364 | 0.110 (0.106 to 0.113), 95 %: 0.125 | 0.106 (0.105 to 0.107), 95 %: 0.122 |
| Shadows | all | 0.215 (0.215 to 0.225) | 0.213 (0.211 to 0.213) | 0.220 (0.215 to 0.381) | 3.946 (3.636 to 4.659) | 0.099 (0.098 to 0.100) | 0.100 (0.099 to 0.101) |
| Shadows | first frame | 0.219 (0.215 to 0.234) | 0.207 (0.207 to 0.211) | 0.217 (0.215 to 0.218) | 0.213 (0.201 to 0.339) | 0.113 (0.098 to 0.120) | 0.096 (0.096 to 0.096) |
| Soft icons | nothing | 0.820 (0.787 to 0.836) | 0.845 (0.798 to 0.867) | 0.855 (0.762 to 0.869) | 8.427 (8.319 to 9.169) | 7.517 (6.819 to 7.528) | 7.327 (7.010 to 7.655) |
| Soft icons | the place | 0.927 (0.879 to 0.977), 95 %: 1.066 | 0.934 (0.920 to 0.949), 95 %: 1.059 | 0.946 (0.846 to 0.980), 95 %: 1.071 | 8.455 (8.348 to 8.541), 95 %: 8.940 | 7.163 (6.846 to 7.651), 95 %: 19.791 | 7.877 (7.768 to 8.506), 95 %: 31.882 |
| Soft icons | all | 1.106 (1.042 to 1.169) | 1.139 (1.093 to 1.173) | 1.109 (1.055 to 1.181) | 8.431 (8.312 to 8.551) | 7.085 (6.859 to 7.449) | 11.585 (11.132 to 12.318) |
| Soft icons | first frame | 0.885 (0.823 to 0.916) | 0.886 (0.810 to 0.911) | 0.914 (0.833 to 0.963) | 10.161 (10.059 to 10.631) | 7.063 (6.735 to 7.261) | 7.539 (7.370 to 8.141) |
| Blurred window | nothing | 0.097 (0.096 to 0.099) | 0.093 (0.093 to 0.106) | 0.101 (0.099 to 0.103) | 0.777 (0.764 to 0.781) | 0.343 (0.340 to 0.348) | 8.252 (8.229 to 8.270) |
| Blurred window | the place | 0.092 (0.089 to 0.103), 95 %: 0.170 | 0.093 (0.086 to 0.116), 95 %: 0.150 | 0.096 (0.088 to 0.111), 95 %: 0.149 | 0.660 (0.352 to 0.955), 95 %: 1.029 | 0.271 (0.210 to 0.359), 95 %: 0.371 | 5.829 (2.897 to 8.262), 95 %: 8.262 |
| Blurred window | all | 0.351 (0.290 to 0.363) | 0.357 (0.347 to 0.370) | 0.353 (0.337 to 0.372) | 8.190 (8.165 to 8.812) | 0.356 (0.355 to 0.359) | 8.486 (8.416 to 8.716) |
| Blurred window | first frame | 0.334 (0.292 to 0.338) | 0.314 (0.292 to 0.326) | 0.317 (0.308 to 0.372) | 8.143 (8.118 to 9.412) | 0.340 (0.338 to 0.342) | 8.266 (8.252 to 8.273) |
| Slanted blur | nothing | 0.089 (0.088 to 0.092) | 0.088 (0.085 to 0.089) | 0.090 (0.089 to 0.094) | 7.907 (7.879 to 7.931) | 0.364 (0.359 to 0.373) | 7.150 (7.138 to 7.169) |
| Slanted blur | the place | 0.089 (0.079 to 0.093), 95 %: 0.174 | 0.087 (0.084 to 0.097), 95 %: 0.404 | 0.091 (0.085 to 0.100), 95 %: 0.204 | 7.385 (5.138 to 8.030), 95 %: 8.030 | 0.381 (0.362 to 0.397), 95 %: 0.420 | 8.319 (5.676 to 8.885), 95 %: 9.047 |
| Slanted blur | all | 0.371 (0.368 to 0.394) | 0.361 (0.343 to 0.376) | 0.363 (0.347 to 0.373) | 7.899 (7.734 to 7.945) | 0.378 (0.369 to 0.518) | 9.030 (8.792 to 9.053) |
| Slanted blur | first frame | 0.377 (0.357 to 0.458) | 0.334 (0.320 to 0.352) | 0.343 (0.331 to 0.359) | 7.974 (7.961 to 8.152) | 0.368 (0.366 to 0.419) | 8.636 (8.523 to 10.461) |
| Glass cards | nothing | 0.148 (0.147 to 0.150) | 0.149 (0.147 to 0.151) | 0.153 (0.152 to 0.158) | 1.032 (1.031 to 1.040) | 0.587 (0.570 to 0.603) | 8.485 (8.456 to 8.504) |
| Glass cards | the place | 0.140 (0.120 to 0.152), 95 %: 0.194 | 0.140 (0.121 to 0.157), 95 %: 0.210 | 0.141 (0.126 to 0.156), 95 %: 0.214 | 0.942 (0.619 to 1.224), 95 %: 1.288 | 0.549 (0.450 to 0.644), 95 %: 0.683 | 5.900 (3.088 to 8.480), 95 %: 8.462 |
| Glass cards | all | 0.399 (0.394 to 0.414) | 0.390 (0.390 to 0.397) | 0.402 (0.385 to 0.433) | 8.706 (8.353 to 8.950) | 0.652 (0.634 to 0.656) | 8.723 (8.650 to 8.990) |
| Glass cards | first frame | 0.364 (0.355 to 0.390) | 0.357 (0.351 to 0.369) | 0.361 (0.346 to 0.381) | 9.028 (8.313 to 10.696) | 0.573 (0.569 to 0.580) | 9.622 (9.052 to 9.659) |
| Seamless map | nothing | 0.242 (0.241 to 0.264) | 0.266 (0.245 to 0.294) | 0.312 (0.252 to 0.320) | 13.751 (13.511 to 13.861) | 1.216 (1.198 to 1.232) | 14.414 (14.374 to 14.544) |
| Seamless map | the place | 1.549 (1.264 to 1.565), 95 %: 2.118 | 1.544 (1.272 to 1.723), 95 %: 2.290 | 1.559 (1.501 to 2.224), 95 %: 2.697 | 11.708 (5.158 to 14.469), 95 %: 41.334 | 1.263 (0.972 to 1.266), 95 %: 1.304 | 37.208 (29.305 to 38.180), 95 %: 41.015 |
| Seamless map | all | 2.703 (2.683 to 2.728) | 2.697 (2.652 to 3.177) | 2.688 (2.645 to 2.819) | 42.272 (40.873 to 46.098) | 1.312 (1.258 to 1.351) | 43.660 (43.187 to 44.706) |
| Seamless map | first frame | 2.828 (2.804 to 2.887) | 3.354 (3.173 to 3.588) | 3.352 (2.953 to 3.556) | 41.780 (41.011 to 42.039) | 1.306 (1.270 to 1.367) | 35.151 (34.897 to 35.479) |
| Web article | nothing | 0.043 (0.043 to 0.044) | 0.039 (0.038 to 0.039) | 0.044 (0.044 to 0.045) | 0.102 (0.100 to 0.103) | 0.231 (0.230 to 0.233) | 0.243 (0.238 to 0.244) |
| Web article | the place | 0.045 (0.044 to 0.047), 95 %: 0.060 | 0.038 (0.036 to 0.041), 95 %: 0.048 | 0.045 (0.044 to 0.046), 95 %: 0.059 | 0.107 (0.107 to 0.108), 95 %: 0.119 | 0.271 (0.257 to 0.290), 95 %: 0.328 | 0.285 (0.266 to 0.297), 95 %: 0.342 |
| Web article | the place, by parts of a pixel | 0.066 (0.063 to 0.067), 95 %: 0.089 | 0.056 (0.054 to 0.058), 95 %: 0.067 | 0.065 (0.062 to 0.067), 95 %: 0.085 | 0.175 (0.168 to 0.201), 95 %: 0.258 | 0.367 (0.349 to 0.391), 95 %: 0.425 | 0.373 (0.351 to 0.395), 95 %: 0.439 |
| Web article | what moves | 0.044 (0.044 to 0.045) | 0.039 (0.039 to 0.040) | 0.044 (0.043 to 0.046) | 0.119 (0.114 to 0.124) | 0.248 (0.246 to 0.257) | 0.261 (0.258 to 0.265) |
| Web article | first frame | 0.276 (0.269 to 0.286) | 0.265 (0.257 to 0.273) | 0.268 (0.266 to 0.281) | 0.163 (0.161 to 0.164) | 0.339 (0.331 to 0.383) | 0.323 (0.311 to 0.331) |
| Web shop | nothing | 0.103 (0.099 to 0.118) | 0.098 (0.097 to 0.101) | 0.105 (0.104 to 0.107) | 0.263 (0.258 to 0.266) | 0.372 (0.371 to 0.374) | 0.442 (0.438 to 0.470) |
| Web shop | the place | 0.173 (0.112 to 0.206), 95 %: 0.274 | 0.137 (0.106 to 0.168), 95 %: 0.248 | 0.172 (0.118 to 0.215), 95 %: 0.244 | 0.359 (0.336 to 0.403), 95 %: 0.417 | 0.499 (0.481 to 0.525), 95 %: 0.568 | 0.560 (0.524 to 0.575), 95 %: 0.630 |
| Web shop | the place, by parts of a pixel | 0.232 (0.149 to 0.244), 95 %: 0.289 | 0.178 (0.148 to 0.196), 95 %: 0.217 | 0.199 (0.153 to 0.253), 95 %: 0.270 | 0.633 (0.448 to 0.684), 95 %: 0.853 | 0.701 (0.636 to 0.853), 95 %: 0.970 | 0.708 (0.684 to 0.749), 95 %: 0.869 |
| Web shop | what moves | 0.134 (0.123 to 0.193) | 0.127 (0.121 to 0.133) | 0.139 (0.127 to 0.140) | 0.341 (0.316 to 0.420) | 0.498 (0.482 to 0.627) | 0.558 (0.533 to 0.567) |
| Web shop | first frame | 0.701 (0.636 to 0.763) | 0.643 (0.606 to 0.656) | 0.632 (0.609 to 0.659) | 0.355 (0.341 to 0.373) | 0.493 (0.477 to 0.647) | 0.648 (0.567 to 0.704) |
| Web tables | nothing | 0.078 (0.076 to 0.085) | 0.075 (0.074 to 0.078) | 0.087 (0.086 to 0.090) | 0.812 (0.809 to 0.823) | 0.657 (0.656 to 0.664) | 1.186 (1.171 to 1.208) |
| Web tables | the place | 0.090 (0.086 to 0.096), 95 %: 0.151 | 0.089 (0.083 to 0.094), 95 %: 0.149 | 0.099 (0.097 to 0.106), 95 %: 0.147 | 0.823 (0.822 to 0.829), 95 %: 0.852 | 0.714 (0.701 to 0.715), 95 %: 0.744 | 1.210 (1.194 to 1.244), 95 %: 1.328 |
| Web tables | the place, by parts of a pixel | 0.159 (0.155 to 0.166), 95 %: 0.188 | 0.151 (0.149 to 0.156), 95 %: 0.189 | 0.166 (0.162 to 0.170), 95 %: 0.195 | 0.974 (0.966 to 0.979), 95 %: 1.035 | 0.873 (0.859 to 0.879), 95 %: 0.918 | 1.340 (1.330 to 1.415), 95 %: 1.487 |
| Web tables | what moves | 0.135 (0.132 to 0.147) | 0.125 (0.121 to 0.131) | 0.142 (0.139 to 0.148) | 1.002 (0.979 to 1.011) | 0.669 (0.660 to 0.686) | 1.251 (1.228 to 1.325) |
| Web tables | first frame | 0.232 (0.223 to 0.258) | 0.213 (0.209 to 0.227) | 0.235 (0.218 to 0.248) | 1.280 (1.232 to 1.293) | 0.852 (0.838 to 0.884) | 1.444 (1.435 to 1.494) |
| Web feed | nothing | 0.124 (0.122 to 0.130) | 0.121 (0.120 to 0.122) | 0.125 (0.123 to 0.125) | 0.237 (0.232 to 0.240) | 0.321 (0.320 to 0.351) | 0.403 (0.394 to 0.412) |
| Web feed | the place | 0.115 (0.113 to 0.146), 95 %: 0.173 | 0.114 (0.111 to 0.124), 95 %: 0.160 | 0.118 (0.115 to 0.125), 95 %: 0.165 | 0.212 (0.209 to 0.227), 95 %: 0.245 | 0.319 (0.300 to 0.401), 95 %: 0.419 | 0.390 (0.374 to 0.405), 95 %: 0.429 |
| Web feed | the place, by parts of a pixel | 0.129 (0.127 to 0.139), 95 %: 0.166 | 0.125 (0.124 to 0.135), 95 %: 0.161 | 0.129 (0.127 to 0.141), 95 %: 0.163 | 0.253 (0.240 to 0.263), 95 %: 0.296 | 0.469 (0.362 to 0.534), 95 %: 0.581 | 0.456 (0.440 to 0.494), 95 %: 0.530 |
| Web feed | what moves | 0.142 (0.136 to 0.145) | 0.139 (0.136 to 0.144) | 0.145 (0.138 to 0.145) | 0.276 (0.259 to 0.278) | 0.464 (0.414 to 0.525) | 0.427 (0.410 to 0.431) |
| Web feed | first frame | 0.343 (0.331 to 0.410) | 0.333 (0.317 to 0.344) | 0.337 (0.314 to 0.343) | 0.300 (0.296 to 0.303) | 0.462 (0.424 to 0.473) | 0.646 (0.602 to 0.683) |
| Web animations | nothing | 0.131 (0.128 to 0.136) | 0.138 (0.122 to 0.148) | 0.131 (0.129 to 0.133) | 0.252 (0.248 to 0.419) | 0.316 (0.315 to 0.356) | 0.487 (0.483 to 0.490) |
| Web animations | the place | 0.136 (0.070 to 0.153), 95 %: 0.221 | 0.133 (0.082 to 0.151), 95 %: 0.206 | 0.139 (0.070 to 0.160), 95 %: 0.233 | 0.266 (0.235 to 0.407), 95 %: 0.479 | 0.320 (0.252 to 0.350), 95 %: 0.385 | 0.673 (0.442 to 0.722), 95 %: 0.786 |
| Web animations | the place, by parts of a pixel | 0.228 (0.138 to 0.239), 95 %: 0.280 | 0.215 (0.193 to 0.231), 95 %: 0.257 | 0.227 (0.140 to 0.236), 95 %: 0.281 | 0.346 (0.274 to 0.471), 95 %: 0.754 | 0.400 (0.305 to 0.442), 95 %: 0.940 | 0.796 (0.579 to 0.892), 95 %: 1.368 |
| Web animations | what moves | 0.394 (0.346 to 0.401) | 0.393 (0.331 to 0.407) | 0.390 (0.334 to 0.418) | 3.448 (2.776 to 5.319) | 3.305 (2.415 to 4.065) | 1.982 (1.590 to 5.154) |
| Web animations | first frame | 0.199 (0.185 to 0.221) | 0.189 (0.172 to 0.202) | 0.199 (0.190 to 0.209) | 0.290 (0.289 to 0.309) | 0.375 (0.365 to 0.403) | 0.558 (0.549 to 0.582) |
| Web game | nothing | 0.132 (0.129 to 0.134) | 0.130 (0.129 to 0.135) | 0.140 (0.138 to 0.173) | 0.400 (0.394 to 0.408) | 0.596 (0.501 to 0.658) | 0.510 (0.508 to 0.595) |
| Web game | the place | 0.147 (0.129 to 0.161), 95 %: 0.199 | 0.144 (0.126 to 0.161), 95 %: 0.190 | 0.162 (0.136 to 0.174), 95 %: 0.216 | 0.448 (0.273 to 0.534), 95 %: 0.674 | 0.604 (0.256 to 0.759), 95 %: 0.816 | 0.753 (0.240 to 1.060), 95 %: 1.128 |
| Web game | the place, by parts of a pixel | 0.212 (0.141 to 0.256), 95 %: 0.278 | 0.212 (0.137 to 0.267), 95 %: 0.285 | 0.226 (0.162 to 0.259), 95 %: 0.329 | 0.474 (0.206 to 1.281), 95 %: 1.439 | 0.614 (0.360 to 0.834), 95 %: 0.911 | 0.827 (0.266 to 1.133), 95 %: 1.255 |
| Web game | what moves | 0.148 (0.147 to 0.150) | 0.147 (0.145 to 0.156) | 0.157 (0.155 to 0.234) | 0.513 (0.444 to 0.598) | 0.747 (0.743 to 0.771) | 0.965 (0.878 to 1.046) |
| Web game | first frame | 0.386 (0.361 to 0.426) | 0.358 (0.355 to 0.365) | 0.375 (0.369 to 0.518) | 0.981 (0.972 to 1.337) | 0.573 (0.557 to 0.755) | 1.066 (1.046 to 1.127) |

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
| Blended cards | 0.00, 0.00 % | 3.78, 0.26 % | 6.30, 3.58 % | 3.78, 0.68 % | 3.78, 0.68 % |
| Shadows | 0.00, 0.00 % | 1.70, 0.00 % | 1.85, 0.00 % | 1.70, 0.00 % | 1.70, 0.00 % |
| Soft icons | 0.00, 0.00 % | 1.05, 0.00 % | 1.06, 0.00 % | 1.05, 0.00 % | 1.05, 0.00 % |
| Blurred window | 0.00, 0.00 % | 7.50, 0.00 % | 7.57, 0.00 % | 7.54, 0.00 % | 7.55, 0.00 % |
| Slanted blur | 0.00, 0.00 % | 7.15, 0.00 % | 7.17, 0.00 % | 7.11, 0.00 % | 7.15, 0.00 % |
| Glass cards | 0.00, 0.00 % | 3.44, 0.00 % | 3.42, 0.01 % | 3.40, 0.02 % | 3.40, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |
| Web article | 0.00, 0.00 % | 0.09, 0.00 % | 0.56, 0.19 % | 0.56, 0.19 % | 0.56, 0.19 % |
| Web shop | 0.00, 0.00 % | 1.37, 0.02 % | 1.71, 0.20 % | 1.71, 0.20 % | 1.71, 0.19 % |
| Web tables | 0.00, 0.00 % | 0.54, 0.00 % | 1.17, 0.36 % | 1.17, 0.36 % | 1.16, 0.36 % |
| Web feed | 0.00, 0.00 % | 0.18, 0.00 % | 0.42, 0.15 % | 0.42, 0.15 % | 0.42, 0.15 % |
| Web animations | 0.00, 0.00 % | 10.77, 1.11 % | 11.03, 1.16 % | 11.03, 1.16 % | 11.02, 1.16 % |
| Web game | 0.00, 0.00 % | 2.25, 0.01 % | 2.58, 0.19 % | 2.59, 0.19 % | 2.59, 0.19 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.524 | 0.916 | 0.240 | 1.820 | 1 | 0 |
| Map | seamless | 3.222 | 3.309 | 0.252 | 3.681 | 2 | 181892 |
| OneCell | none | 1.643 | 1.293 | 0.347 | 0.346 | 1 | 0 |
| OneCell | seamless | 39.332 | 38.381 | 0.801 | 3.328 | 2 | 10000 |
| Front | none | 0.829 | 0.788 | 0.745 | 0.730 | 1 | 0 |
| Front | seamless | 5.667 | 5.469 | 1.713 | 9.100 | 2 | 208985 |
| FrontOpaque | none | 0.241 | 0.245 | 2.349 | 2.050 | 1 | 0 |
| FrontOpaque | seamless | 0.634 | 0.790 | 2.899 | 7.935 | 2 | 3824 |
| Lines | none | 1.167 | 1.097 | 0.083 | 0.083 | 1 | 0 |
| Lines | seamless | 11.157 | 10.577 | 0.154 | 1.802 | 2 | 266674 |
| Images | none | 0.538 | 0.545 | 0.073 | 0.105 | 1 | 0 |
| Images | seamless | 1.250 | 1.401 | 0.100 | 0.265 | 2 | 37674 |
| ManyLarge | none | 94.887 | 88.916 | 0.033 | 0.036 | 1 | 0 |
| ManyLarge | seamless | 288.566 | 274.385 | 0.078 | 0.498 | 2 | 28800 |

### The creation of the pipelines

Apple M4 Pro, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 33.2 (26.7-34.5) | 0.5 (0.4-0.5) | 0.9 (0.7-1.0) |
| gradient | 34.0 (26.5-35.3) | 25.3 (25.1-25.9) | 25.3 (25.1-25.9) |
| image | 32.6 (28.5-32.8) | 49.4 (49.0-49.9) | 49.4 (49.0-49.9) |
| clip by a path | 29.4 (26.6-29.5) | 107.4 (107.0-107.8) | 107.4 (107.0-107.8) |
| all three | 26.7 (26.5-28.5) | 108.0 (107.4-108.6) | 108.0 (107.4-108.6) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 32.9 (32.8-33.3) | 72.5 (72.1-72.7) |
| only colors, same device | 1.1 (1.0-1.7) | 1.1 (1.0-84.4) |
| gradient, new device | 35.6 (35.3-36.2) | 75.3 (74.9-76.0) |
| gradient, same device | 1.1 (1.1-2.0) | 1.1 (1.1-84.0) |
| image, new device | 56.1 (55.8-56.5) | 99.4 (98.7-100.7) |
| image, same device | 1.2 (1.2-1.7) | 1.2 (1.2-83.8) |
| clip by a path, new device | 118.3 (117.4-119.0) | 157.8 (156.9-158.6) |
| clip by a path, same device | 1.2 (1.1-1.7) | 1.2 (1.1-83.9) |
| all three, new device | 114.8 (113.6-119.2) | 158.6 (156.8-162.3) |
| all three, same device | 1.5 (1.2-1.8) | 1.5 (1.2-84.3) |

## How long it took

- **The processor:** 32.3 minutes. In seconds: Animation 47, BitmapColor 51, Codec 130, Color 46, Flatten 51, Frame 45, GlyphPainting 37, GradientGamut 61, GradientPieces 311, HitTest 74, LongLine 34, Matrix 57, NewGradients 50, Paint 36, PlaneSpace 39, Point 38, PointKernel 75, Recording 36, Rect 43, ShortRun 34, Stroke 166, StrokeView 58, SvgPath 62, TextAnalysis 68, TextLayout 85, TextShaping 48, Tile 80, Video 41, VisibleImages 38
- **Apple M4 Pro:** 18.2 minutes. In seconds: Clock 4, "XenoAtom, no depth" 1, "XenoAtom, sRGB numbers" 1, "Skia Ganesh" 1, "Skia Graphite, 4 samples" 1, "Skia Graphite, exact edges" 1, Layers 147, Nothing 24, Dashboard 25, List 25, Icons 25, Map 38, "Moving shapes" 27, "Mixed shapes" 9, "Mixed, repeated ground" 9, "Mixed, clip by a path" 10, "Mixed, often a rare thing" 10, Editor 25, Page 26, "Cut pictures" 25, "Fading rows" 29, "Small groups" 62, "Nested layers" 24, "Blended cards" 36, Shadows 25, "Soft icons" 118, "Blurred window" 26, "Slanted blur" 27, "Glass cards" 26, "Seamless map" 40, "Web article" 30, "Web shop" 31, "Web tables" 31, "Web feed" 30, "Web animations" 31, "Web game" 30, "Seamless layers" 33, Pipelines 31
