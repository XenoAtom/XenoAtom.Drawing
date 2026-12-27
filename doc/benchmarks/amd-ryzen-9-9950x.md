# AMD Ryzen 9 9950X

- Processor: AMD Ryzen 9 9950X
- GPU 0: NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0
- GPU 1: AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver AMD proprietary driver 2026.04.17 (AMD proprietary shader compiler), Vulkan 1.4.315.0, which is not measured. To choose it: --adapter 1
- GPU 2: AMD Radeon RX 7600 XT, a GPU with memory of its own, driver AMD proprietary driver 2026.04.17 (LLPC), Vulkan 1.4.315.0, which is not measured. To choose it: --adapter 2

What other programs used meanwhile:

- The processor: 0.4 cores of the processor (alta 0.1, MsMpEng 0.1). The process System of Windows used 0.1 cores
- NVIDIA GeForce RTX 4070: 0.3 cores of the processor and 0.0 % of this GPU. The process System of Windows used 0.1 cores and 6.4 %

Written by `dotnet run -c Release -- all` on 2026-12-27. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks/readme.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.

## The computer

- BenchmarkDotNet v0.16.0-preview.2, Windows 11 (10.0.26300.10251)
- AMD Ryzen 9 9950X 4.29GHz, 1 CPU, 32 logical and 16 physical cores
- Memory: 61.64 GB Total, 33.17 GB Available
- .NET SDK 11.0.101
- .NET 11.0.1, SkiaSharp 4.159.0, XenoAtom.Graphics 1.3.0
- Skia: on Vulkan, with the device and the queue of ours
- Commit: c1ede48323192b1fc64a2c4597346eb057267ef8

## The processor

One thread, except where a benchmark says something else.

### Animation

| Method             | Job         | Categories  | Mean       | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------- |------------ |------------ |-----------:|----------:|----------:|------:|--------:|----------:|------------:|
| PlayPhotoGif       | All vectors | GIF, photo  | 3,232.0 μs |  47.67 μs |  24.93 μs |  0.90 |    0.01 |  35.44 KB |       15.43 |
| PlayPhotoGif_Skia  | All vectors | GIF, photo  | 3,583.7 μs |  70.56 μs |  41.99 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoGif       | No AVX-512  | GIF, photo  | 3,236.4 μs |  79.55 μs |  41.60 μs |  0.89 |    0.02 |  35.44 KB |       15.43 |
| PlayPhotoGif_Skia  | No AVX-512  | GIF, photo  | 3,645.4 μs | 102.63 μs |  53.68 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoGif       | No AVX2     | GIF, photo  | 3,087.1 μs |  52.76 μs |  31.40 μs |  0.78 |    0.08 |  35.44 KB |       15.43 |
| PlayPhotoGif_Skia  | No AVX2     | GIF, photo  | 3,975.2 μs | 598.25 μs | 395.70 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | All vectors | GIF, window |   330.0 μs |  10.92 μs |   6.50 μs |  1.12 |    0.10 |  35.44 KB |       15.43 |
| PlayWindowGif_Skia | All vectors | GIF, window |   298.4 μs |  46.13 μs |  30.51 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | No AVX-512  | GIF, window |   532.8 μs |  61.30 μs |  40.54 μs |  1.91 |    0.14 |  35.44 KB |       15.43 |
| PlayWindowGif_Skia | No AVX-512  | GIF, window |   278.9 μs |   4.12 μs |   2.45 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | No AVX2     | GIF, window |   319.2 μs |   7.98 μs |   4.75 μs |  1.15 |    0.02 |  35.44 KB |       15.43 |
| PlayWindowGif_Skia | No AVX2     | GIF, window |   277.7 μs |   1.58 μs |   0.83 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | All vectors | PNG, photo  | 7,816.7 μs |  29.35 μs |  15.35 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | No AVX-512  | PNG, photo  | 7,818.1 μs |  68.35 μs |  35.75 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | No AVX2     | PNG, photo  | 7,790.5 μs |  33.12 μs |  19.71 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | All vectors | PNG, window |   352.9 μs |   7.38 μs |   4.39 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | No AVX-512  | PNG, window |   359.3 μs |  17.00 μs |  11.25 μs |     ? |       ? |   3.48 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | No AVX2     | PNG, window |   346.8 μs |   2.89 μs |   1.72 μs |     ? |       ? |   3.48 KB |           ? |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### BitmapColor

| Method          | Job         | Categories       | Mean        | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|---------------- |------------ |----------------- |------------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg      | All vectors | JPEG, Display P3 |  7,864.7 μs | 190.12 μs | 113.14 μs |  0.50 |    0.01 | 11206122 B |    4,607.78 |
| DecodeJpeg_Skia | All vectors | JPEG, Display P3 | 15,856.7 μs | 117.95 μs |  61.69 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| DecodeJpeg      | No AVX-512  | JPEG, Display P3 |  9,649.7 μs | 368.75 μs | 192.86 μs |  0.60 |    0.01 | 11205432 B |    4,607.50 |
| DecodeJpeg_Skia | No AVX-512  | JPEG, Display P3 | 15,975.5 μs | 271.27 μs | 161.43 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| DecodeJpeg      | No AVX2     | JPEG, Display P3 | 10,509.2 μs |  95.63 μs |  56.91 μs |  0.66 |    0.01 | 11205432 B |    4,607.50 |
| DecodeJpeg_Skia | No AVX2     | JPEG, Display P3 | 15,930.0 μs | 227.25 μs | 135.23 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | All vectors | Red and blue     |    761.5 μs |  18.05 μs |  10.74 μs |     ? |       ? | 11182413 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | No AVX-512  | Red and blue     |    754.6 μs |  24.66 μs |  16.31 μs |     ? |       ? | 11182411 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | No AVX2     | Red and blue     |    774.2 μs |  24.14 μs |  15.97 μs |     ? |       ? | 11182413 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | All vectors | To linear light  |  3,557.9 μs | 643.72 μs | 383.07 μs |  0.25 |    0.03 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | All vectors | To linear light  | 14,035.3 μs | 302.73 μs | 180.15 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | No AVX-512  | To linear light  |  3,479.8 μs | 124.45 μs |  74.06 μs |  0.25 |    0.01 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | No AVX-512  | To linear light  | 13,894.2 μs | 523.95 μs | 311.79 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | No AVX2     | To linear light  |  4,804.7 μs |  47.95 μs |  25.08 μs |  0.30 |    0.00 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | No AVX2     | To linear light  | 15,832.1 μs | 338.66 μs | 177.12 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | All vectors | To sRGB          |  3,009.3 μs | 187.26 μs | 123.86 μs |  0.21 |    0.01 | 11182387 B |   49,921.37 |
| ToSrgb_Skia     | All vectors | To sRGB          | 14,455.7 μs | 246.29 μs | 146.56 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | No AVX-512  | To sRGB          |  4,756.2 μs |  85.13 μs |  56.31 μs |  0.33 |    0.00 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | No AVX-512  | To sRGB          | 14,494.8 μs | 170.42 μs |  89.13 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | No AVX2     | To sRGB          |  5,926.5 μs |  63.18 μs |  33.04 μs |  0.41 |    0.00 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | No AVX2     | To sRGB          | 14,414.1 μs | 111.35 μs |  66.26 μs |  1.00 |    0.00 |      224 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Codec

| Method                 | Job         | Categories                       | Mean       | Error      | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|----------------------- |------------ |--------------------------------- |-----------:|-----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg             | All vectors | Decode JPEG                      |   3.119 ms |  0.0820 ms | 0.0542 ms |  0.33 |    0.01 | 11203428 B |    4,606.67 |
| DecodeJpeg_Skia        | All vectors | Decode JPEG                      |   9.468 ms |  0.0902 ms | 0.0597 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | All vectors | Decode JPEG                      |   1.941 ms |  0.0283 ms | 0.0168 ms |  0.20 |    0.00 |   721664 B |      296.74 |
| DecodeJpeg_InParts     | All vectors | Decode JPEG                      |   3.099 ms |  0.0143 ms | 0.0075 ms |  0.33 |    0.00 |    21376 B |        8.79 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeJpeg             | No AVX-512  | Decode JPEG                      |   3.120 ms |  0.0903 ms | 0.0598 ms |  0.33 |    0.01 | 11203418 B |    4,606.67 |
| DecodeJpeg_Skia        | No AVX-512  | Decode JPEG                      |   9.470 ms |  0.1335 ms | 0.0795 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | No AVX-512  | Decode JPEG                      |   2.009 ms |  0.0091 ms | 0.0054 ms |  0.21 |    0.00 |   721664 B |      296.74 |
| DecodeJpeg_InParts     | No AVX-512  | Decode JPEG                      |   3.159 ms |  0.1521 ms | 0.0905 ms |  0.33 |    0.01 |    21376 B |        8.79 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeJpeg             | No AVX2     | Decode JPEG                      |   4.324 ms |  0.0388 ms | 0.0231 ms |  0.46 |    0.00 | 11203418 B |    4,606.67 |
| DecodeJpeg_Skia        | No AVX2     | Decode JPEG                      |   9.412 ms |  0.0576 ms | 0.0301 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | No AVX2     | Decode JPEG                      |   2.006 ms |  0.0077 ms | 0.0040 ms |  0.21 |    0.00 |   721664 B |      296.74 |
| DecodeJpeg_InParts     | No AVX2     | Decode JPEG                      |   4.424 ms |  0.0341 ms | 0.0226 ms |  0.47 |    0.00 |    21376 B |        8.79 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | All vectors | Decode PNG, photo                |   9.460 ms |  0.1418 ms | 0.0741 ms |  0.61 |    0.00 | 11183032 B |    4,598.29 |
| DecodePhotoPng_InParts | All vectors | Decode PNG, photo                |   9.838 ms |  0.0398 ms | 0.0208 ms |  0.64 |    0.00 |     1184 B |        0.49 |
| DecodePhotoPng_Skia    | All vectors | Decode PNG, photo                |  15.390 ms |  0.0653 ms | 0.0389 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | No AVX-512  | Decode PNG, photo                |   9.576 ms |  0.0740 ms | 0.0440 ms |  0.62 |    0.00 | 11183032 B |    4,598.29 |
| DecodePhotoPng_InParts | No AVX-512  | Decode PNG, photo                |   9.929 ms |  0.0626 ms | 0.0373 ms |  0.65 |    0.00 |     1184 B |        0.49 |
| DecodePhotoPng_Skia    | No AVX-512  | Decode PNG, photo                |  15.345 ms |  0.0715 ms | 0.0426 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | No AVX2     | Decode PNG, photo                |   9.476 ms |  0.0421 ms | 0.0251 ms |  0.62 |    0.00 | 11183032 B |    4,598.29 |
| DecodePhotoPng_InParts | No AVX2     | Decode PNG, photo                |   9.993 ms |  0.0793 ms | 0.0472 ms |  0.65 |    0.00 |     1184 B |        0.49 |
| DecodePhotoPng_Skia    | No AVX2     | Decode PNG, photo                |  15.396 ms |  0.1244 ms | 0.0823 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | All vectors | Decode PNG, window               |   2.338 ms |  0.1883 ms | 0.1246 ms |  0.70 |    0.04 | 11183188 B |    4,598.35 |
| DecodeWindowPng_Skia   | All vectors | Decode PNG, window               |   3.325 ms |  0.0915 ms | 0.0545 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | No AVX-512  | Decode PNG, window               |   2.163 ms |  0.0462 ms | 0.0305 ms |  0.65 |    0.01 | 11183188 B |    4,598.35 |
| DecodeWindowPng_Skia   | No AVX-512  | Decode PNG, window               |   3.303 ms |  0.0194 ms | 0.0101 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | No AVX2     | Decode PNG, window               |   2.180 ms |  0.1398 ms | 0.0925 ms |  0.66 |    0.03 | 11183188 B |    4,598.35 |
| DecodeWindowPng_Skia   | No AVX2     | Decode PNG, window               |   3.287 ms |  0.0253 ms | 0.0151 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | All vectors | Decode WebP                      |   6.706 ms |  0.0662 ms | 0.0394 ms |  0.95 |    0.02 | 11187899 B |    4,600.29 |
| DecodeWebP_InParts     | All vectors | Decode WebP                      |   6.717 ms |  0.0967 ms | 0.0575 ms |  0.95 |    0.02 |     5384 B |        2.21 |
| DecodeWebP_Skia        | All vectors | Decode WebP                      |   7.047 ms |  0.2080 ms | 0.1238 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | No AVX-512  | Decode WebP                      |   6.719 ms |  0.0405 ms | 0.0241 ms |  0.97 |    0.02 | 11187862 B |    4,600.27 |
| DecodeWebP_InParts     | No AVX-512  | Decode WebP                      |   6.724 ms |  0.0744 ms | 0.0443 ms |  0.97 |    0.02 |     5384 B |        2.21 |
| DecodeWebP_Skia        | No AVX-512  | Decode WebP                      |   6.929 ms |  0.2462 ms | 0.1288 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | No AVX2     | Decode WebP                      |   6.867 ms |  0.0257 ms | 0.0170 ms |  0.97 |    0.05 | 11187942 B |    4,600.31 |
| DecodeWebP_InParts     | No AVX2     | Decode WebP                      |   6.865 ms |  0.0403 ms | 0.0211 ms |  0.97 |    0.05 |     5384 B |        2.21 |
| DecodeWebP_Skia        | No AVX2     | Decode WebP                      |   7.093 ms |  0.6475 ms | 0.3853 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | All vectors | Decode WebP without loss, photo  |  31.242 ms |  0.1437 ms | 0.0855 ms |  1.09 |    0.01 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | All vectors | Decode WebP without loss, photo  |  28.779 ms |  0.2622 ms | 0.1560 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | No AVX-512  | Decode WebP without loss, photo  |  31.645 ms |  0.3132 ms | 0.1864 ms |  1.09 |    0.01 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | No AVX-512  | Decode WebP without loss, photo  |  28.910 ms |  0.2769 ms | 0.1832 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | No AVX2     | Decode WebP without loss, photo  |  31.838 ms |  0.1680 ms | 0.1111 ms |  1.11 |    0.01 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | No AVX2     | Decode WebP without loss, photo  |  28.675 ms |  0.2033 ms | 0.1344 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | All vectors | Decode WebP without loss, window |   3.016 ms |  0.0585 ms | 0.0387 ms |  0.80 |    0.01 | 11200037 B |    4,605.28 |
| DecodeWindowWebP_Skia  | All vectors | Decode WebP without loss, window |   3.757 ms |  0.0252 ms | 0.0150 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | No AVX-512  | Decode WebP without loss, window |   3.031 ms |  0.0254 ms | 0.0133 ms |  0.80 |    0.01 | 11200037 B |    4,605.28 |
| DecodeWindowWebP_Skia  | No AVX-512  | Decode WebP without loss, window |   3.800 ms |  0.0994 ms | 0.0657 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | No AVX2     | Decode WebP without loss, window |   3.104 ms |  0.0894 ms | 0.0591 ms |  0.76 |    0.02 | 11200037 B |    4,605.28 |
| DecodeWindowWebP_Skia  | No AVX2     | Decode WebP without loss, window |   4.074 ms |  0.1320 ms | 0.0873 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | All vectors | Encode JPEG                      |   4.126 ms |  0.1014 ms | 0.0530 ms |  0.16 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | All vectors | Encode JPEG                      |  25.275 ms |  0.1228 ms | 0.0642 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | No AVX-512  | Encode JPEG                      |   4.129 ms |  0.0321 ms | 0.0191 ms |  0.16 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | No AVX-512  | Encode JPEG                      |  25.330 ms |  0.3360 ms | 0.2000 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | No AVX2     | Encode JPEG                      |   5.720 ms |  0.0174 ms | 0.0091 ms |  0.23 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | No AVX2     | Encode JPEG                      |  25.404 ms |  0.3444 ms | 0.2278 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | All vectors | Encode PNG, photo                | 228.264 ms |  0.7241 ms | 0.4309 ms |  0.48 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | All vectors | Encode PNG, photo                | 478.406 ms |  1.5470 ms | 1.0233 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | No AVX-512  | Encode PNG, photo                | 240.488 ms | 10.2243 ms | 6.7627 ms |  0.50 |    0.01 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | No AVX-512  | Encode PNG, photo                | 478.902 ms |  1.0130 ms | 0.5298 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | No AVX2     | Encode PNG, photo                | 227.430 ms |  0.3494 ms | 0.2311 ms |  0.48 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | No AVX2     | Encode PNG, photo                | 477.755 ms |  0.8241 ms | 0.5451 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | All vectors | Encode PNG, window               |  21.914 ms |  0.1395 ms | 0.0730 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | All vectors | Encode PNG, window               |  59.377 ms |  0.4119 ms | 0.2451 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | No AVX-512  | Encode PNG, window               |  21.732 ms |  0.2254 ms | 0.1341 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | No AVX-512  | Encode PNG, window               |  59.430 ms |  0.5228 ms | 0.3111 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | No AVX2     | Encode PNG, window               |  21.625 ms |  0.1793 ms | 0.0938 ms |  0.36 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | No AVX2     | Encode PNG, window               |  59.452 ms |  0.8169 ms | 0.5404 ms |  1.00 |    0.00 |      320 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Color

| Method           | Job         | Mean        | Error     | StdDev    |
|----------------- |------------ |------------:|----------:|----------:|
| FromSrgb         | All vectors |   0.5265 ns | 0.0025 ns | 0.0015 ns |
| FromSrgbOneByOne | All vectors |   0.5948 ns | 0.0218 ns | 0.0114 ns |
| ToSrgb           | All vectors |   0.6426 ns | 0.0975 ns | 0.0645 ns |
| ToSrgbOneByOne   | All vectors |   1.3285 ns | 0.0097 ns | 0.0058 ns |
| ToSrgbWithPow    | All vectors |  19.1880 ns | 0.2340 ns | 0.1224 ns |
| Lerp             | All vectors |   1.0676 ns | 0.0082 ns | 0.0043 ns |
| LerpSrgb         | All vectors | 108.1592 ns | 0.3789 ns | 0.1982 ns |
| LerpOklab        | All vectors |  91.6700 ns | 0.4986 ns | 0.2608 ns |
| FromSrgb         | No AVX-512  |   0.5291 ns | 0.0037 ns | 0.0019 ns |
| FromSrgbOneByOne | No AVX-512  |   0.6068 ns | 0.0155 ns | 0.0092 ns |
| ToSrgb           | No AVX-512  |   1.2193 ns | 0.0034 ns | 0.0022 ns |
| ToSrgbOneByOne   | No AVX-512  |   1.3322 ns | 0.0067 ns | 0.0035 ns |
| ToSrgbWithPow    | No AVX-512  |  18.9443 ns | 0.6791 ns | 0.4041 ns |
| Lerp             | No AVX-512  |   1.0812 ns | 0.0176 ns | 0.0092 ns |
| LerpSrgb         | No AVX-512  | 100.1830 ns | 0.5737 ns | 0.3414 ns |
| LerpOklab        | No AVX-512  |  92.0488 ns | 4.4541 ns | 2.9461 ns |
| FromSrgb         | No AVX2     |   0.5139 ns | 0.0030 ns | 0.0016 ns |
| FromSrgbOneByOne | No AVX2     |   0.5597 ns | 0.0048 ns | 0.0028 ns |
| ToSrgb           | No AVX2     |   1.2673 ns | 0.0069 ns | 0.0041 ns |
| ToSrgbOneByOne   | No AVX2     |   1.3289 ns | 0.0048 ns | 0.0032 ns |
| ToSrgbWithPow    | No AVX2     |  19.2141 ns | 0.3391 ns | 0.2018 ns |
| Lerp             | No AVX2     |   1.0816 ns | 0.0198 ns | 0.0104 ns |
| LerpSrgb         | No AVX2     | 109.5116 ns | 1.7645 ns | 0.9228 ns |
| LerpOklab        | No AVX2     |  90.7050 ns | 2.0259 ns | 1.2056 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Flatten

| Method      | Path     | Mean         | Error         | StdDev        | Ratio | RatioSD |
|------------ |--------- |-------------:|--------------:|--------------:|------:|--------:|
| **Flatten**     | **Circle**   |     **289.4 ns** |       **1.00 ns** |       **0.66 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Circle   |   1,058.6 ns |       8.53 ns |       4.46 ns |  3.66 |    0.02 |
|             |          |              |               |               |       |         |
| **Flatten**     | **Cubics**   | **286,974.0 ns** |   **1,691.65 ns** |   **1,006.67 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Cubics   | 688,211.2 ns | 160,767.61 ns | 106,337.82 ns |  2.40 |    0.35 |
|             |          |              |               |               |       |         |
| **Flatten**     | **Polyline** |   **2,305.6 ns** |       **6.40 ns** |       **3.35 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Polyline |  57,479.1 ns |   2,943.90 ns |   1,751.87 ns | 24.93 |    0.72 |
|             |          |              |               |               |       |         |
| **Flatten**     | **Text13**   |  **12,530.4 ns** |      **93.68 ns** |      **49.00 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text13   |  39,034.9 ns |     414.43 ns |     246.62 ns |  3.12 |    0.02 |
|             |          |              |               |               |       |         |
| **Flatten**     | **Text32**   |  **19,979.5 ns** |     **144.72 ns** |      **75.69 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text32   |  47,014.7 ns |     464.01 ns |     276.12 ns |  2.35 |    0.02 |

### Frame

| Method | Scene         | Mean      | Error    | StdDev   |
|------- |-------------- |----------:|---------:|---------:|
| **Build**  | **Board**         | **230.10 μs** | **2.338 μs** | **1.391 μs** |
| **Build**  | **Dashboard**     |  **29.12 μs** | **0.143 μs** | **0.095 μs** |
| **Build**  | **Editor**        |  **22.61 μs** | **0.102 μs** | **0.061 μs** |
| **Build**  | **Icons**         | **153.88 μs** | **2.481 μs** | **1.476 μs** |
| **Build**  | **List**          |  **32.53 μs** | **0.217 μs** | **0.113 μs** |
| **Build**  | **Map**           | **164.14 μs** | **2.139 μs** | **1.273 μs** |
| **Build**  | **Moving shapes** | **379.67 μs** | **4.040 μs** | **2.404 μs** |
| **Build**  | **Page**          |  **24.19 μs** | **1.122 μs** | **0.742 μs** |

### GlyphPainting

| Method | Kind   | Mean       | Error       | StdDev      | Gen0   | Allocated |
|------- |------- |-----------:|------------:|------------:|-------:|----------:|
| **Paint**  | **Bitmap** |   **220.5 ns** |     **2.26 ns** |     **1.34 ns** |      **-** |         **-** |
| **Paint**  | **Graph**  | **6,042.3 ns** | **1,974.01 ns** | **1,305.69 ns** | **0.5131** |    **9120 B** |
| **Paint**  | **Layers** | **6,779.8 ns** |   **104.53 ns** |    **54.67 ns** | **1.2189** |   **21336 B** |

### GradientGamut

| Method       | Interpolation | BlendSpace  | Mean         | Error         | StdDev       | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------- |-------------- |------------ |-------------:|--------------:|-------------:|------:|--------:|-------:|----------:|------------:|
| **WithoutGamut** | **EncodedSrgb**   | **Linear**      |   **1,101.8 ns** |     **215.01 ns** |    **142.21 ns** |  **1.00** |    **0.00** | **0.0400** |     **736 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | Linear      |   1,135.1 ns |     190.75 ns |    126.17 ns |  1.04 |    0.16 | 0.0416 |     736 B |        1.00 |
|              |               |             |              |               |              |       |         |        |           |             |
| **WithoutGamut** | **EncodedSrgb**   | **EncodedSrgb** |     **136.4 ns** |      **38.01 ns** |     **25.14 ns** |  **1.00** |    **0.00** | **0.0279** |     **480 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | EncodedSrgb |     140.4 ns |      41.19 ns |     27.25 ns |  1.06 |    0.26 | 0.0281 |     480 B |        1.00 |
|              |               |             |              |               |              |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **Linear**      |     **167.8 ns** |      **17.52 ns** |     **11.59 ns** |  **1.00** |    **0.00** | **0.0275** |     **480 B** |        **1.00** |
| WithGamut    | Oklab         | Linear      |     173.9 ns |       1.21 ns |      0.72 ns |  1.04 |    0.07 | 0.0277 |     480 B |        1.00 |
|              |               |             |              |               |              |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **EncodedSrgb** |   **2,741.2 ns** |      **20.89 ns** |     **12.43 ns** |  **1.00** |    **0.00** | **0.1097** |    **2176 B** |        **1.00** |
| WithGamut    | Oklab         | EncodedSrgb |   2,782.3 ns |      13.17 ns |      6.89 ns |  1.02 |    0.00 | 0.1118 |    2176 B |        1.00 |
|              |               |             |              |               |              |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **Linear**      |   **6,403.3 ns** |     **545.98 ns** |    **361.13 ns** |  **1.00** |    **0.00** |      **-** |     **864 B** |        **1.00** |
| WithGamut    | Oklch         | Linear      | 632,585.6 ns | 125,283.50 ns | 82,867.28 ns | 99.08 |   13.55 |      - |    5888 B |        6.81 |
|              |               |             |              |               |              |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **EncodedSrgb** |  **43,093.0 ns** |     **203.08 ns** |    **106.21 ns** |  **1.00** |    **0.00** |      **-** |    **3200 B** |        **1.00** |
| WithGamut    | Oklch         | EncodedSrgb | 722,617.8 ns | 121,663.71 ns | 72,400.12 ns | 16.77 |    1.60 |      - |    5952 B |        1.86 |

### GradientPieces

| Method                     | Stops | Interpolation | Mean            | Error          | StdDev         | Ratio    | RatioSD | Gen0    | Gen1    | Gen2    | Allocated | Alloc Ratio |
|--------------------------- |------ |-------------- |----------------:|---------------:|---------------:|---------:|--------:|--------:|--------:|--------:|----------:|------------:|
| **Gradient**                   | **2**     | **Linear**        |        **25.28 ns** |       **0.266 ns** |       **0.139 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Linear        |        69.61 ns |       0.641 ns |       0.335 ns |     2.75 |    0.02 |  0.0284 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Linear        |     1,127.73 ns |      29.807 ns |      15.590 ns |    44.62 |    0.63 |  0.0428 |       - |       - |     800 B |        2.22 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **EncodedSrgb**   |        **25.14 ns** |       **0.215 ns** |       **0.128 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | EncodedSrgb   |       497.30 ns |      96.949 ns |      64.126 ns |    19.78 |    2.44 |  0.0299 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | EncodedSrgb   |       178.11 ns |      38.678 ns |      25.583 ns |     7.08 |    0.97 |  0.0276 |       - |       - |     480 B |        1.33 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklab**         |        **28.58 ns** |       **4.786 ns** |       **3.166 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklab         |       149.58 ns |       0.873 ns |       0.578 ns |     5.29 |    0.55 |  0.0283 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Oklab         |       914.97 ns |       6.624 ns |       3.942 ns |    32.37 |    3.34 |  0.0366 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklch**         |        **31.71 ns** |       **0.577 ns** |       **0.343 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklch         |     4,139.66 ns |      13.728 ns |       9.080 ns |   130.57 |    1.36 |  0.0413 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Oklch         |     8,020.99 ns |     437.711 ns |     228.931 ns |   253.00 |    7.28 |       - |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lab**           |        **25.82 ns** |       **0.119 ns** |       **0.071 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lab           |       451.72 ns |      69.676 ns |      46.086 ns |    17.50 |    1.70 |  0.0262 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Lab           |     3,356.64 ns |      10.109 ns |       6.687 ns |   130.02 |    0.42 |  0.0337 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lch**           |        **25.68 ns** |       **0.202 ns** |       **0.120 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lch           |     3,432.00 ns |      77.699 ns |      51.393 ns |   133.64 |    2.00 |  0.0339 |       - |       - |     672 B |        1.87 |
| Gradient_AndPiecesForSrgb  | 2     | Lch           |     8,590.68 ns |   1,446.576 ns |     956.821 ns |   334.53 |   35.58 |       - |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hsl**           |        **25.62 ns** |       **0.509 ns** |       **0.266 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hsl           |     4,764.01 ns |      18.436 ns |       9.642 ns |   185.93 |    1.82 |       - |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Hsl           |     5,220.07 ns |      16.573 ns |       8.668 ns |   203.73 |    1.99 |       - |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hwb**           |        **25.48 ns** |       **0.117 ns** |       **0.061 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hwb           |     2,677.66 ns |      62.452 ns |      32.664 ns |   105.10 |    1.23 |  0.0265 |       - |       - |     608 B |        1.69 |
| Gradient_AndPiecesForSrgb  | 2     | Hwb           |     3,999.62 ns |      13.460 ns |       7.040 ns |   156.98 |    0.44 |       - |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **DisplayP3**     |        **25.36 ns** |       **0.198 ns** |       **0.118 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | DisplayP3     |     1,948.37 ns |      42.034 ns |      25.014 ns |    76.82 |    0.99 |  0.0192 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | DisplayP3     |     3,130.68 ns |      13.099 ns |       8.664 ns |   123.44 |    0.63 |  0.0313 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **A98Rgb**        |        **31.17 ns** |       **0.086 ns** |       **0.051 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | A98Rgb        |     1,755.89 ns |      10.142 ns |       5.304 ns |    56.32 |    0.18 |  0.0175 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | A98Rgb        |     2,948.43 ns |      10.701 ns |       5.597 ns |    94.58 |    0.22 |  0.0294 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **ProPhotoRgb**   |        **25.20 ns** |       **0.104 ns** |       **0.062 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | ProPhotoRgb   |     1,760.13 ns |       6.759 ns |       4.022 ns |    69.84 |    0.22 |  0.0175 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | ProPhotoRgb   |     7,171.74 ns |     716.168 ns |     473.701 ns |   284.57 |   17.94 |       - |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Rec2020**       |        **27.12 ns** |       **1.244 ns** |       **0.823 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Rec2020       |     1,762.12 ns |      10.734 ns |       6.388 ns |    65.04 |    1.90 |  0.0176 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | Rec2020       |     4,747.96 ns |      21.297 ns |      12.674 ns |   175.24 |    5.10 |       - |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Linear**        |        **77.49 ns** |       **0.671 ns** |       **0.399 ns** |     **1.00** |    **0.00** |  **0.0556** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Linear        |       293.59 ns |       3.973 ns |       2.078 ns |     3.79 |    0.03 |  0.0852 |       - |       - |    1440 B |        1.54 |
| Gradient_AndPiecesForSrgb  | 8     | Linear        |     8,926.73 ns |      32.627 ns |      21.581 ns |   115.20 |    0.62 |  0.2675 |       - |       - |    5056 B |        5.40 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **EncodedSrgb**   |        **76.36 ns** |       **0.510 ns** |       **0.267 ns** |     **1.00** |    **0.00** |  **0.0555** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | EncodedSrgb   |     4,953.75 ns |      64.890 ns |      33.938 ns |    64.87 |    0.47 |  0.1981 |       - |       - |    3584 B |        3.83 |
| Gradient_AndPiecesForSrgb  | 8     | EncodedSrgb   |       561.97 ns |       5.400 ns |       3.214 ns |     7.36 |    0.05 |  0.0837 |       - |       - |    1440 B |        1.54 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklab**         |        **76.47 ns** |       **0.312 ns** |       **0.206 ns** |     **1.00** |    **0.00** |  **0.0559** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklab         |     1,605.01 ns |      17.231 ns |       9.012 ns |    20.99 |    0.12 |  0.1605 |       - |       - |    2880 B |        3.08 |
| Gradient_AndPiecesForSrgb  | 8     | Oklab         |    10,219.86 ns |   1,471.778 ns |     973.490 ns |   133.65 |   12.14 |  0.2119 |       - |       - |    4736 B |        5.06 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklch**         |       **117.12 ns** |      **14.198 ns** |       **9.391 ns** |     **1.00** |    **0.00** |  **0.0550** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklch         |    32,012.05 ns |   2,175.033 ns |   1,438.650 ns |   275.02 |   25.21 |       - |       - |       - |    4480 B |        4.79 |
| Gradient_AndPiecesForSrgb  | 8     | Oklch         |   179,790.85 ns |   1,038.429 ns |     617.952 ns | 1,544.61 |  125.20 |       - |       - |       - |    9600 B |       10.26 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lab**           |       **106.06 ns** |       **6.506 ns** |       **3.871 ns** |     **1.00** |    **0.00** |  **0.0557** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lab           |     4,669.87 ns |     256.127 ns |     152.417 ns |    44.09 |    2.08 |  0.1426 |       - |       - |    2816 B |        3.01 |
| Gradient_AndPiecesForSrgb  | 8     | Lab           |    44,026.73 ns |   2,968.840 ns |   1,963.704 ns |   415.63 |   23.03 |       - |       - |       - |    4672 B |        4.99 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lch**           |       **100.38 ns** |       **1.457 ns** |       **0.867 ns** |     **1.00** |    **0.00** |  **0.0558** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lch           |    28,996.57 ns |     117.318 ns |      61.360 ns |   288.89 |    2.41 |       - |       - |       - |    4288 B |        4.58 |
| Gradient_AndPiecesForSrgb  | 8     | Lch           |   152,782.81 ns |  17,767.986 ns |  11,752.423 ns | 1,522.16 |  112.38 |       - |       - |       - |    7872 B |        8.41 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hsl**           |       **119.38 ns** |       **9.548 ns** |       **6.315 ns** |     **1.00** |    **0.00** |  **0.0559** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hsl           |    49,209.69 ns |     260.524 ns |     136.259 ns |   413.30 |   22.25 |       - |       - |       - |    5120 B |        5.47 |
| Gradient_AndPiecesForSrgb  | 8     | Hsl           |    33,083.90 ns |   1,447.978 ns |     861.668 ns |   277.86 |   16.44 |       - |       - |       - |    3712 B |        3.97 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hwb**           |        **76.24 ns** |       **0.246 ns** |       **0.129 ns** |     **1.00** |    **0.00** |  **0.0552** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hwb           |    34,629.06 ns |     260.868 ns |     155.238 ns |   454.21 |    2.06 |       - |       - |       - |    4096 B |        4.38 |
| Gradient_AndPiecesForSrgb  | 8     | Hwb           |    26,398.20 ns |     139.335 ns |      82.916 ns |   346.25 |    1.17 |       - |       - |       - |    3328 B |        3.56 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **DisplayP3**     |        **88.31 ns** |      **15.891 ns** |      **10.511 ns** |     **1.00** |    **0.00** |  **0.0553** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | DisplayP3     |    18,138.02 ns |   3,240.821 ns |   2,143.603 ns |   208.14 |   33.99 |       - |       - |       - |    3136 B |        3.35 |
| Gradient_AndPiecesForSrgb  | 8     | DisplayP3     |    63,989.40 ns |   3,934.204 ns |   2,602.232 ns |   734.29 |   90.88 |       - |       - |       - |    4224 B |        4.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **A98Rgb**        |       **100.86 ns** |       **1.114 ns** |       **0.737 ns** |     **1.00** |    **0.00** |  **0.0552** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | A98Rgb        |    14,555.98 ns |     182.164 ns |     108.403 ns |   144.33 |    1.43 |  0.1453 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | A98Rgb        |    47,318.20 ns |     359.785 ns |     214.102 ns |   469.18 |    3.82 |       - |       - |       - |    4032 B |        4.31 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **ProPhotoRgb**   |        **75.88 ns** |       **0.259 ns** |       **0.154 ns** |     **1.00** |    **0.00** |  **0.0556** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | ProPhotoRgb   |    14,402.07 ns |     113.598 ns |      75.138 ns |   189.80 |    1.01 |  0.1433 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | ProPhotoRgb   |    65,776.09 ns |     370.604 ns |     220.541 ns |   866.84 |    3.22 |       - |       - |       - |    4800 B |        5.13 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Rec2020**       |        **76.75 ns** |       **0.323 ns** |       **0.169 ns** |     **1.00** |    **0.00** |  **0.0552** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Rec2020       |    11,512.40 ns |     124.367 ns |      65.046 ns |   150.00 |    0.86 |  0.1147 |       - |       - |    3008 B |        3.21 |
| Gradient_AndPiecesForSrgb  | 8     | Rec2020       |    58,882.49 ns |   9,121.866 ns |   5,428.276 ns |   767.18 |   67.17 |       - |       - |       - |    4352 B |        4.65 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Linear**        |     **3,369.45 ns** |     **271.639 ns** |     **179.672 ns** |     **1.00** |    **0.00** |  **1.4761** |  **0.1181** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Linear        |    11,967.38 ns |   3,314.382 ns |   2,192.258 ns |     3.56 |    0.65 |  2.3981 |  0.1499 |       - |   42176 B |        1.70 |
| Gradient_AndPiecesForSrgb  | 256   | Linear        |   336,563.44 ns |  27,709.866 ns |  18,328.361 ns |   100.16 |    7.53 | 28.1250 | 28.1250 | 28.1250 |  126235 B |        5.10 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **EncodedSrgb**   |     **2,174.45 ns** |      **11.218 ns** |       **6.675 ns** |     **1.00** |    **0.00** |  **1.4747** |  **0.1084** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | EncodedSrgb   |   158,761.25 ns |     942.382 ns |     560.797 ns |    73.01 |    0.32 |  3.1250 |       - |       - |   76992 B |        3.11 |
| Gradient_AndPiecesForSrgb  | 256   | EncodedSrgb   |    19,245.64 ns |     594.350 ns |     353.688 ns |     8.85 |    0.16 |  2.4547 |  0.1888 |       - |   42176 B |        1.70 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklab**         |     **2,156.88 ns** |      **10.985 ns** |       **5.745 ns** |     **1.00** |    **0.00** |  **1.4635** |  **0.1076** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklab         |    66,340.02 ns |  11,635.097 ns |   7,695.896 ns |    30.76 |    3.41 |  3.4091 |       - |       - |   57856 B |        2.34 |
| Gradient_AndPiecesForSrgb  | 256   | Oklab         |   369,672.24 ns |  55,317.597 ns |  36,589.166 ns |   171.39 |   16.20 | 25.7353 | 25.7353 | 25.7353 |  115545 B |        4.67 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklch**         |     **2,164.22 ns** |       **9.659 ns** |       **5.052 ns** |     **1.00** |    **0.00** |  **1.4647** |  **0.1093** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklch         |   967,288.36 ns |  51,714.917 ns |  34,206.216 ns |   446.95 |   15.12 |       - |       - |       - |   96448 B |        3.90 |
| Gradient_AndPiecesForSrgb  | 256   | Oklch         | 5,672,393.12 ns | 504,184.988 ns | 333,487.153 ns | 2,621.00 |  147.22 | 31.2500 | 31.2500 | 31.2500 |  232094 B |        9.38 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lab**           |     **2,484.51 ns** |      **86.348 ns** |      **57.114 ns** |     **1.00** |    **0.00** |  **1.4547** |  **0.1058** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lab           |   214,773.38 ns |  24,282.248 ns |  16,061.203 ns |    86.49 |    6.45 |  2.1552 |       - |       - |   59456 B |        2.40 |
| Gradient_AndPiecesForSrgb  | 256   | Lab           | 1,651,352.88 ns | 269,114.531 ns | 178,002.600 ns |   664.98 |   69.89 | 25.0000 | 25.0000 | 25.0000 |  112664 B |        4.55 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lch**           |     **2,555.53 ns** |     **246.591 ns** |     **163.105 ns** |     **1.00** |    **0.00** |  **1.4715** |  **0.0998** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lch           | 1,141,661.04 ns |  88,167.439 ns |  58,317.302 ns |   448.65 |   38.51 |       - |       - |       - |  101888 B |        4.12 |
| Gradient_AndPiecesForSrgb  | 256   | Lch           | 5,507,249.31 ns | 217,369.744 ns | 129,353.248 ns | 2,164.23 |  160.30 | 31.2500 | 31.2500 | 31.2500 |  222302 B |        8.98 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hsl**           |     **2,402.13 ns** |      **75.559 ns** |      **44.964 ns** |     **1.00** |    **0.00** |  **1.4768** |  **0.1001** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hsl           | 1,617,438.75 ns |  38,002.662 ns |  25,136.408 ns |   673.55 |   15.64 | 25.0000 | 25.0000 | 25.0000 |  112664 B |        4.55 |
| Gradient_AndPiecesForSrgb  | 256   | Hsl           | 1,213,230.10 ns |  69,759.806 ns |  46,141.792 ns |   505.22 |   20.44 |       - |       - |       - |   76928 B |        3.11 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hwb**           |     **2,534.92 ns** |     **181.773 ns** |     **120.232 ns** |     **1.00** |    **0.00** |  **1.4577** |  **0.1023** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hwb           | 1,454,506.38 ns |  85,867.258 ns |  56,795.874 ns |   574.96 |   33.82 |       - |       - |       - |  101312 B |        4.09 |
| Gradient_AndPiecesForSrgb  | 256   | Hwb           |   971,503.67 ns | 120,564.741 ns |  79,746.111 ns |   384.03 |   34.79 |       - |       - |       - |   67136 B |        2.71 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **DisplayP3**     |     **3,235.55 ns** |     **150.411 ns** |      **99.488 ns** |     **1.00** |    **0.00** |  **1.4618** |  **0.1070** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | DisplayP3     |   599,724.12 ns | 113,912.294 ns |  75,345.929 ns |   185.52 |   22.92 |       - |       - |       - |   65472 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | DisplayP3     | 2,088,528.75 ns | 318,105.471 ns | 210,407.073 ns |   646.06 |   65.04 |       - |       - |       - |   95424 B |        3.86 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **A98Rgb**        |     **2,167.43 ns** |      **17.477 ns** |      **11.560 ns** |     **1.00** |    **0.00** |  **1.4747** |  **0.1084** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | A98Rgb        |   571,182.71 ns |  84,807.971 ns |  56,095.222 ns |   263.54 |   24.71 |       - |       - |       - |   65600 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | A98Rgb        | 1,523,493.16 ns | 132,426.323 ns |  69,261.528 ns |   702.92 |   30.29 |       - |       - |       - |   90560 B |        3.66 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **ProPhotoRgb**   |     **2,351.99 ns** |     **340.526 ns** |     **225.237 ns** |     **1.00** |    **0.00** |  **1.4565** |  **0.1071** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | ProPhotoRgb   |   550,705.98 ns |  94,479.619 ns |  62,492.418 ns |   236.02 |   32.96 |       - |       - |       - |   62272 B |        2.52 |
| Gradient_AndPiecesForSrgb  | 256   | ProPhotoRgb   | 2,084,157.81 ns |  18,369.688 ns |   9,607.702 ns |   893.21 |   78.59 | 20.8333 | 20.8333 | 20.8333 |  113172 B |        4.57 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Rec2020**       |     **2,306.76 ns** |     **176.132 ns** |     **104.813 ns** |     **1.00** |    **0.00** |  **1.4564** |  **0.0987** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Rec2020       |   446,243.19 ns |   5,551.969 ns |   2,903.787 ns |   193.81 |    8.54 |       - |       - |       - |   63296 B |        2.56 |
| Gradient_AndPiecesForSrgb  | 256   | Rec2020       | 1,874,444.14 ns |  25,478.896 ns |  13,325.955 ns |   814.10 |   35.92 |       - |       - |       - |  105344 B |        4.26 |

### HitTest

| Method         | Path     | Mean             | Error         | StdDev        | Ratio  | RatioSD |
|--------------- |--------- |-----------------:|--------------:|--------------:|-------:|--------:|
| **Contains**       | **Circle**   |        **21.032 ns** |     **0.0931 ns** |     **0.0616 ns** |   **1.00** |    **0.00** |
| Skia           | Circle   |       137.385 ns |     1.3811 ns |     0.7224 ns |   6.53 |    0.04 |
| StrokeContains | Circle   |     1,880.128 ns |    12.5296 ns |     6.5532 ns |  89.39 |    0.39 |
| SkiaStroke     | Circle   |     1,992.637 ns |    75.8452 ns |    45.1343 ns |  94.74 |    2.05 |
|                |          |                  |               |               |        |         |
| **Contains**       | **Cubics**   |    **17,251.233 ns** |    **82.8570 ns** |    **49.3069 ns** |   **1.00** |    **0.00** |
| Skia           | Cubics   |    71,155.781 ns |   171.5590 ns |   102.0920 ns |   4.12 |    0.01 |
| StrokeContains | Cubics   |   194,686.133 ns |   999.9546 ns |   522.9956 ns |  11.29 |    0.04 |
| SkiaStroke     | Cubics   | 1,866,785.243 ns | 9,633.7460 ns | 5,732.8877 ns | 108.21 |    0.43 |
|                |          |                  |               |               |        |         |
| **Contains**       | **Polyline** |     **1,387.321 ns** |    **28.3469 ns** |    **14.8260 ns** |   **1.00** |    **0.00** |
| Skia           | Polyline |    15,385.658 ns |   177.8730 ns |   105.8494 ns |  11.09 |    0.13 |
| StrokeContains | Polyline |    88,187.292 ns | 1,023.8301 ns |   535.4829 ns |  63.57 |    0.73 |
| SkiaStroke     | Polyline |   856,194.531 ns | 6,657.7044 ns | 3,482.1081 ns | 617.22 |    6.56 |
|                |          |                  |               |               |        |         |
| **Contains**       | **Rect**     |         **8.593 ns** |     **0.4203 ns** |     **0.2501 ns** |   **1.00** |    **0.00** |
| Skia           | Rect     |        15.710 ns |     0.1174 ns |     0.0698 ns |   1.83 |    0.05 |
| StrokeContains | Rect     |       147.420 ns |     1.6404 ns |     0.8580 ns |  17.17 |    0.47 |
| SkiaStroke     | Rect     |       451.878 ns |     3.3234 ns |     1.9777 ns |  52.62 |    1.42 |
|                |          |                  |               |               |        |         |
| **Contains**       | **Text32**   |     **1,612.503 ns** |    **32.1025 ns** |    **16.7902 ns** |   **1.00** |    **0.00** |
| Skia           | Text32   |     5,989.083 ns |    57.7202 ns |    30.1888 ns |   3.71 |    0.04 |
| StrokeContains | Text32   |     8,708.653 ns |    70.8672 ns |    42.1719 ns |   5.40 |    0.06 |
| SkiaStroke     | Text32   |   198,363.260 ns | 1,079.4442 ns |   642.3600 ns | 123.03 |    1.26 |

### LongLine

| Method | Letters | Mean         | Error        | StdDev      |
|------- |-------- |-------------:|-------------:|------------:|
| **Build**  | **1000**    |     **347.8 ns** |      **2.75 ns** |     **1.63 ns** |
| **Build**  | **100000**  | **139,817.8 ns** | **11,211.18 ns** | **7,415.50 ns** |

### Matrix

| Method              | Mean       | Error     | StdDev    |
|-------------------- |-----------:|----------:|----------:|
| Multiply            |  1.0330 ns | 0.0055 ns | 0.0033 ns |
| MultiplyNumerics    |  0.9801 ns | 0.0046 ns | 0.0028 ns |
| Invert              |  5.9113 ns | 0.0233 ns | 0.0122 ns |
| InvertNumerics      |  1.6285 ns | 0.0097 ns | 0.0058 ns |
| TransformPoints     |  0.7740 ns | 0.0058 ns | 0.0039 ns |
| TransformBounds     |  1.3766 ns | 0.0469 ns | 0.0279 ns |
| CountTranslations   |  0.3903 ns | 0.0041 ns | 0.0024 ns |
| Multiply4x4         |  3.2876 ns | 0.0125 ns | 0.0065 ns |
| Multiply4x4Numerics |  2.3893 ns | 0.0064 ns | 0.0034 ns |
| Invert4x4           | 23.9704 ns | 0.1865 ns | 0.1110 ns |
| Invert4x4Numerics   | 16.5645 ns | 0.2109 ns | 0.1395 ns |
| TransformPoints4x4  |  1.0519 ns | 0.0029 ns | 0.0017 ns |

### NewGradients

| Method | Kind                 | Pieces  | Mean        | Error      | StdDev     | Gen0   | Gen1   | Allocated |
|------- |--------------------- |-------- |------------:|-----------:|-----------:|-------:|-------:|----------:|
| **Frame**  | **Old**                  | **Nothing** |    **57.77 ns** |   **3.825 ns** |   **2.276 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Light**   |    **52.78 ns** |   **0.882 ns** |   **0.462 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Srgb**    |    **66.27 ns** |  **18.453 ns** |  **12.206 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **NewWithTheSameColors** | **Nothing** |   **126.54 ns** |   **2.236 ns** |   **1.170 ns** | **0.0208** | **0.0104** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Light**   |   **131.85 ns** |   **1.728 ns** |   **1.029 ns** | **0.0208** | **0.0104** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Srgb**    |   **165.55 ns** |   **1.909 ns** |   **0.998 ns** | **0.0208** | **0.0096** |     **360 B** |
| **Frame**  | **NewWithOtherColors**   | **Nothing** |   **251.34 ns** |   **2.158 ns** |   **1.284 ns** | **0.0275** | **0.0125** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Light**   |   **259.33 ns** |  **12.428 ns** |   **7.396 ns** | **0.0275** | **0.0125** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Srgb**    | **3,235.83 ns** | **344.788 ns** | **228.056 ns** | **0.1042** | **0.0417** |    **1802 B** |

### Paint

| Method | Paint                | Mean     | Error    | StdDev   | Min      |
|------- |--------------------- |---------:|---------:|---------:|---------:|
| **Build**  | **16 stops**             | **33.65 ns** | **0.178 ns** | **0.106 ns** | **33.50 ns** |
| **Build**  | **16 st(...)turns [22]** | **41.21 ns** | **2.265 ns** | **1.498 ns** | **40.14 ns** |
| **Build**  | **Color**                | **15.32 ns** | **0.163 ns** | **0.097 ns** | **15.15 ns** |
| **Build**  | **Two colors**           | **35.31 ns** | **0.463 ns** | **0.276 ns** | **35.04 ns** |

### PlaneSpace

| Method               | Mean         | Error     | StdDev    | Allocated |
|--------------------- |-------------:|----------:|----------:|----------:|
| TenCrossingPlanes    |     27.11 μs |  1.685 μs |  1.003 μs |         - |
| WorstCase256Crossing | 14,508.74 μs | 37.229 μs | 19.472 μs |         - |
| WorstCase129Pairwise |  6,379.41 μs | 92.092 μs | 48.166 μs |         - |

### Point

| Method           | Mean      | Error     | StdDev    |
|----------------- |----------:|----------:|----------:|
| LerpF64          | 0.5973 ns | 0.0038 ns | 0.0020 ns |
| LerpF32          | 0.3505 ns | 0.0126 ns | 0.0075 ns |
| LerpVector2      | 0.3941 ns | 0.0029 ns | 0.0017 ns |
| LengthOfPolyline | 1.6128 ns | 0.0228 ns | 0.0151 ns |

### PointKernel

| Method              | Job         | Count | Mean         | Error      | StdDev     |
|-------------------- |------------ |------ |-------------:|-----------:|-----------:|
| **Translate**           | **All vectors** | **12**    |     **2.660 ns** |  **0.0093 ns** |  **0.0056 ns** |
| Scale               | All vectors | 12    |     3.787 ns |  0.0319 ns |  0.0190 ns |
| Rotate              | All vectors | 12    |     4.607 ns |  0.6686 ns |  0.4423 ns |
| RotateOneByOne      | All vectors | 12    |     7.137 ns |  0.1130 ns |  0.0591 ns |
| TranslateToF32      | All vectors | 12    |     2.815 ns |  0.0717 ns |  0.0427 ns |
| ScaleToF32          | All vectors | 12    |     3.975 ns |  0.0670 ns |  0.0398 ns |
| RotateToF32         | All vectors | 12    |     7.684 ns |  0.6794 ns |  0.4494 ns |
| RotateToF32OneByOne | All vectors | 12    |     7.796 ns |  0.1797 ns |  0.1069 ns |
| Bounds              | All vectors | 12    |     2.594 ns |  0.0331 ns |  0.0173 ns |
| BoundsOneByOne      | All vectors | 12    |    10.745 ns |  0.4034 ns |  0.2401 ns |
| Translate           | No AVX-512  | 12    |     2.797 ns |  0.0326 ns |  0.0194 ns |
| Scale               | No AVX-512  | 12    |     3.732 ns |  0.0546 ns |  0.0325 ns |
| Rotate              | No AVX-512  | 12    |     4.373 ns |  0.0346 ns |  0.0181 ns |
| RotateOneByOne      | No AVX-512  | 12    |     9.756 ns |  3.6335 ns |  2.4033 ns |
| TranslateToF32      | No AVX-512  | 12    |     3.948 ns |  1.8222 ns |  1.2053 ns |
| ScaleToF32          | No AVX-512  | 12    |     3.971 ns |  0.0446 ns |  0.0265 ns |
| RotateToF32         | No AVX-512  | 12    |     4.377 ns |  0.1898 ns |  0.1130 ns |
| RotateToF32OneByOne | No AVX-512  | 12    |     7.824 ns |  0.2794 ns |  0.1848 ns |
| Bounds              | No AVX-512  | 12    |     2.580 ns |  0.0278 ns |  0.0145 ns |
| BoundsOneByOne      | No AVX-512  | 12    |    25.399 ns |  0.0414 ns |  0.0217 ns |
| Translate           | No AVX2     | 12    |     3.667 ns |  0.0194 ns |  0.0102 ns |
| Scale               | No AVX2     | 12    |     4.133 ns |  0.0865 ns |  0.0572 ns |
| Rotate              | No AVX2     | 12    |     6.392 ns |  0.2652 ns |  0.1754 ns |
| RotateOneByOne      | No AVX2     | 12    |     7.160 ns |  0.0906 ns |  0.0474 ns |
| TranslateToF32      | No AVX2     | 12    |     3.758 ns |  0.0135 ns |  0.0081 ns |
| ScaleToF32          | No AVX2     | 12    |     4.389 ns |  0.0548 ns |  0.0363 ns |
| RotateToF32         | No AVX2     | 12    |     6.733 ns |  0.2688 ns |  0.1599 ns |
| RotateToF32OneByOne | No AVX2     | 12    |     7.614 ns |  0.0958 ns |  0.0570 ns |
| Bounds              | No AVX2     | 12    |     4.106 ns |  0.0249 ns |  0.0148 ns |
| BoundsOneByOne      | No AVX2     | 12    |    25.405 ns |  0.1034 ns |  0.0615 ns |
| **Translate**           | **All vectors** | **1000**  |    **93.746 ns** |  **2.1271 ns** |  **1.2658 ns** |
| Scale               | All vectors | 1000  |    91.743 ns |  0.6226 ns |  0.3705 ns |
| Rotate              | All vectors | 1000  |   165.038 ns |  1.5432 ns |  0.8071 ns |
| RotateOneByOne      | All vectors | 1000  |   465.595 ns |  3.2074 ns |  1.9087 ns |
| TranslateToF32      | All vectors | 1000  |   131.434 ns |  0.4033 ns |  0.2109 ns |
| ScaleToF32          | All vectors | 1000  |   137.839 ns |  0.7656 ns |  0.5064 ns |
| RotateToF32         | All vectors | 1000  |   262.161 ns |  9.6291 ns |  6.3690 ns |
| RotateToF32OneByOne | All vectors | 1000  |   593.181 ns |  3.3613 ns |  1.7580 ns |
| Bounds              | All vectors | 1000  |   122.220 ns |  0.8813 ns |  0.4610 ns |
| BoundsOneByOne      | All vectors | 1000  |   931.629 ns |  6.4874 ns |  4.2910 ns |
| Translate           | No AVX-512  | 1000  |    93.586 ns |  1.3253 ns |  0.8766 ns |
| Scale               | No AVX-512  | 1000  |    93.714 ns |  2.3979 ns |  1.2541 ns |
| Rotate              | No AVX-512  | 1000  |   165.819 ns |  2.4374 ns |  1.4504 ns |
| RotateOneByOne      | No AVX-512  | 1000  |   467.581 ns |  8.6426 ns |  4.5202 ns |
| TranslateToF32      | No AVX-512  | 1000  |   130.409 ns |  0.9061 ns |  0.5993 ns |
| ScaleToF32          | No AVX-512  | 1000  |   136.372 ns |  0.9729 ns |  0.6435 ns |
| RotateToF32         | No AVX-512  | 1000  |   250.533 ns |  0.9292 ns |  0.4860 ns |
| RotateToF32OneByOne | No AVX-512  | 1000  |   594.137 ns |  4.5014 ns |  2.6787 ns |
| Bounds              | No AVX-512  | 1000  |   122.537 ns |  0.6932 ns |  0.4125 ns |
| BoundsOneByOne      | No AVX-512  | 1000  | 2,162.077 ns |  2.3389 ns |  1.2233 ns |
| Translate           | No AVX2     | 1000  |   142.820 ns |  1.6070 ns |  0.9563 ns |
| Scale               | No AVX2     | 1000  |   154.075 ns |  1.0862 ns |  0.7185 ns |
| Rotate              | No AVX2     | 1000  |   378.321 ns |  1.5627 ns |  0.8173 ns |
| RotateOneByOne      | No AVX2     | 1000  |   464.921 ns |  3.8727 ns |  2.0255 ns |
| TranslateToF32      | No AVX2     | 1000  |   193.965 ns |  1.1973 ns |  0.7919 ns |
| ScaleToF32          | No AVX2     | 1000  |   197.500 ns |  6.0380 ns |  3.9938 ns |
| RotateToF32         | No AVX2     | 1000  |   479.119 ns | 18.5426 ns | 12.2648 ns |
| RotateToF32OneByOne | No AVX2     | 1000  |   774.270 ns | 79.4235 ns | 41.5400 ns |
| Bounds              | No AVX2     | 1000  |   249.334 ns |  4.6815 ns |  2.7859 ns |
| BoundsOneByOne      | No AVX2     | 1000  | 2,182.371 ns | 35.5510 ns | 21.1558 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Recording

| Method          | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0     | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |----------:|----------:|---------:|------:|--------:|---------:|---------:|---------:|----------:|------------:|
| Record          |  84.27 μs |  0.425 μs | 0.253 μs |  1.00 |    0.00 |        - |        - |        - |         - |          NA |
| RecordAndFinish | 129.90 μs |  3.345 μs | 1.991 μs |  1.54 |    0.02 | 117.5000 | 117.5000 | 117.5000 |  420393 B |          NA |
| Skia            | 136.27 μs | 13.241 μs | 8.758 μs |  1.62 |    0.10 |        - |        - |        - |     104 B |          NA |

### Rect

| Method       | Mean      | Error     | StdDev    |
|------------- |----------:|----------:|----------:|
| Clip         | 0.6212 ns | 0.0071 ns | 0.0037 ns |
| CountVisible | 0.7669 ns | 0.0024 ns | 0.0012 ns |
| CountHits    | 0.6265 ns | 0.0194 ns | 0.0115 ns |
| UnionOfAll   | 0.5982 ns | 0.0330 ns | 0.0219 ns |
| RoundOut     | 0.9239 ns | 0.0043 ns | 0.0028 ns |
| RoundCorners | 2.2167 ns | 0.0116 ns | 0.0069 ns |

### ShortRun

| Method         | Mean     | Error     | StdDev    |
|--------------- |---------:|----------:|----------:|
| Record         | 1.075 ms | 0.0081 ms | 0.0048 ms |
| RecordAndBuild | 3.376 ms | 0.0746 ms | 0.0444 ms |

### Stroke

| Method               | Path        | Style  | Mean             | Error          | StdDev        | Ratio | RatioSD |
|--------------------- |------------ |------- |-----------------:|---------------:|--------------:|------:|--------:|
| **Stroke**               | **Circle**      | **Dashed** |      **7,477.29 ns** |      **36.759 ns** |     **21.874 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Dashed |     15,576.11 ns |     240.786 ns |    143.288 ns |  2.08 |    0.02 |
| SkiaWithOurTolerance | Circle      | Dashed |     16,669.21 ns |     646.150 ns |    427.388 ns |  2.23 |    0.05 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Circle**      | **Round**  |      **2,265.48 ns** |      **20.463 ns** |     **13.535 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Round  |      1,476.21 ns |      11.483 ns |      6.833 ns |  0.65 |    0.00 |
| SkiaWithOurTolerance | Circle      | Round  |      3,500.63 ns |      28.229 ns |     14.764 ns |  1.55 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Circle**      | **Thin**   |      **2,211.77 ns** |      **16.575 ns** |      **9.863 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Thin   |      1,438.38 ns |      11.089 ns |      5.800 ns |  0.65 |    0.00 |
| SkiaWithOurTolerance | Circle      | Thin   |      3,505.80 ns |      26.646 ns |     13.937 ns |  1.59 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Cubics**      | **Dashed** |  **8,212,962.04 ns** |  **46,021.748 ns** | **27,386.804 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Dashed | 11,680,906.94 ns | 146,619.737 ns | 76,684.958 ns |  1.42 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Dashed | 12,337,668.75 ns |  82,013.170 ns | 42,894.474 ns |  1.50 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Cubics**      | **Round**  |  **1,396,832.50 ns** |  **69,574.970 ns** | **46,019.535 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Round  |  1,753,769.92 ns |  15,158.904 ns |  7,928.400 ns |  1.26 |    0.04 |
| SkiaWithOurTolerance | Cubics      | Round  |  2,256,464.81 ns |  86,880.670 ns | 51,701.293 ns |  1.62 |    0.06 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Cubics**      | **Thin**   |  **1,115,763.28 ns** |  **19,454.709 ns** | **10,175.189 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Thin   |  1,639,570.83 ns |   8,949.895 ns |  5,325.939 ns |  1.47 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Thin   |  2,131,475.93 ns |  17,544.505 ns | 10,440.453 ns |  1.91 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Line**        | **Dashed** |      **1,656.57 ns** |      **31.122 ns** |     **16.277 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Dashed |      2,405.40 ns |      24.033 ns |     12.570 ns |  1.45 |    0.02 |
| SkiaWithOurTolerance | Line        | Dashed |      2,541.97 ns |      35.445 ns |     21.093 ns |  1.53 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Line**        | **Round**  |         **86.72 ns** |       **2.216 ns** |      **1.318 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Round  |        228.16 ns |      23.347 ns |     13.893 ns |  2.63 |    0.16 |
| SkiaWithOurTolerance | Line        | Round  |        202.81 ns |       1.570 ns |      0.821 ns |  2.34 |    0.04 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Line**        | **Thin**   |         **79.42 ns** |       **1.509 ns** |      **0.898 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Thin   |        174.55 ns |       1.457 ns |      0.762 ns |  2.20 |    0.02 |
| SkiaWithOurTolerance | Line        | Thin   |        194.33 ns |      17.411 ns |     11.517 ns |  2.45 |    0.14 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Polyline**    | **Dashed** |    **766,622.38 ns** |  **13,435.767 ns** |  **7,995.409 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Dashed |  2,486,708.56 ns |  52,225.267 ns | 31,078.418 ns |  3.24 |    0.05 |
| SkiaWithOurTolerance | Polyline    | Dashed |  2,520,822.50 ns |  94,143.084 ns | 62,269.821 ns |  3.29 |    0.08 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Polyline**    | **Round**  |    **230,581.02 ns** |   **3,746.813 ns** |  **1,959.656 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Round  |  1,403,877.66 ns |  55,716.988 ns | 36,853.338 ns |  6.09 |    0.16 |
| SkiaWithOurTolerance | Polyline    | Round  |  1,346,238.89 ns |  10,971.513 ns |  6,528.971 ns |  5.84 |    0.05 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Polyline**    | **Thin**   |    **212,729.44 ns** |   **1,337.427 ns** |    **795.881 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Thin   |    708,358.02 ns |   4,622.235 ns |  2,750.618 ns |  3.33 |    0.02 |
| SkiaWithOurTolerance | Polyline    | Thin   |    747,945.37 ns |   2,879.703 ns |  1,713.665 ns |  3.52 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Rect**        | **Dashed** |      **2,871.38 ns** |      **26.420 ns** |     **13.818 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Dashed |     13,061.55 ns |     122.846 ns |     73.104 ns |  4.55 |    0.03 |
| SkiaWithOurTolerance | Rect        | Dashed |     13,111.59 ns |      70.026 ns |     36.625 ns |  4.57 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Rect**        | **Round**  |        **160.16 ns** |       **0.913 ns** |      **0.604 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Round  |        166.38 ns |       2.208 ns |      1.314 ns |  1.04 |    0.01 |
| SkiaWithOurTolerance | Rect        | Round  |        171.50 ns |       2.073 ns |      1.084 ns |  1.07 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Rect**        | **Thin**   |        **148.92 ns** |       **1.391 ns** |      **0.828 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Thin   |        102.67 ns |       2.695 ns |      1.604 ns |  0.69 |    0.01 |
| SkiaWithOurTolerance | Rect        | Thin   |        117.07 ns |      10.111 ns |      6.017 ns |  0.79 |    0.04 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Dashed** |      **5,126.44 ns** |      **42.812 ns** |     **22.392 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Dashed |     15,760.16 ns |     721.960 ns |    377.599 ns |  3.07 |    0.07 |
| SkiaWithOurTolerance | RoundedRect | Dashed |     15,792.29 ns |     173.373 ns |     90.677 ns |  3.08 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Round**  |      **1,203.17 ns** |      **26.904 ns** |     **16.010 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Round  |      1,585.65 ns |      17.030 ns |     10.134 ns |  1.32 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Round  |      1,752.90 ns |       9.350 ns |      4.890 ns |  1.46 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **RoundedRect** | **Thin**   |      **1,179.28 ns** |      **13.865 ns** |      **8.251 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Thin   |      1,608.76 ns |       8.524 ns |      4.458 ns |  1.36 |    0.01 |
| SkiaWithOurTolerance | RoundedRect | Thin   |      1,777.97 ns |      49.056 ns |     29.193 ns |  1.51 |    0.03 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Text32**      | **Dashed** |    **223,413.15 ns** |   **4,325.405 ns** |  **2,573.979 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Dashed |    389,466.22 ns |   4,236.082 ns |  2,520.824 ns |  1.74 |    0.02 |
| SkiaWithOurTolerance | Text32      | Dashed |    396,084.31 ns |   5,391.996 ns |  3,208.690 ns |  1.77 |    0.02 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Text32**      | **Round**  |    **134,611.70 ns** |     **625.786 ns** |    **327.298 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Round  |    198,431.33 ns |   1,507.423 ns |    897.043 ns |  1.47 |    0.01 |
| SkiaWithOurTolerance | Text32      | Round  |    209,803.25 ns |   1,353.535 ns |    707.925 ns |  1.56 |    0.01 |
|                      |             |        |                  |                |               |       |         |
| **Stroke**               | **Text32**      | **Thin**   |    **108,095.26 ns** |     **485.145 ns** |    **288.702 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Thin   |    171,492.83 ns |   1,689.190 ns |  1,005.210 ns |  1.59 |    0.01 |
| SkiaWithOurTolerance | Text32      | Thin   |    171,925.77 ns |   1,252.293 ns |    745.219 ns |  1.59 |    0.01 |

### StrokeView

| Method     | Path        | Style  | Mean            | Error           | StdDev          | Ratio |
|----------- |------------ |------- |----------------:|----------------:|----------------:|------:|
| **Everything** | **LargeChart**  | **Dashed** |  **8,121,161.5 ns** |    **48,633.76 ns** |    **28,941.17 ns** |  **1.00** |
| View       | LargeChart  | Dashed |  1,011,804.9 ns |     4,666.96 ns |     3,086.90 ns |  0.12 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeChart**  | **Solid**  |  **3,641,081.9 ns** |    **17,836.87 ns** |    **10,614.44 ns** |  **1.00** |
| View       | LargeChart  | Solid  |    913,220.7 ns |     5,461.10 ns |     3,249.81 ns |  0.25 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Dashed** |  **1,676,899.7 ns** |     **9,820.60 ns** |     **5,844.08 ns** | **1.000** |
| View       | LargeCircle | Dashed |      3,809.3 ns |        23.41 ns |        13.93 ns | 0.002 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Solid**  |     **82,757.6 ns** |     **3,057.23 ns** |     **1,819.31 ns** |  **1.00** |
| View       | LargeCircle | Solid  |        995.0 ns |        96.11 ns |        63.57 ns |  0.01 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Dashed** | **64,813,990.0 ns** | **3,059,546.09 ns** | **2,023,700.30 ns** | **1.000** |
| View       | LargeMap    | Dashed |    451,957.4 ns |    35,430.66 ns |    23,435.19 ns | 0.007 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Solid**  | **46,472,105.6 ns** |   **404,392.23 ns** |   **240,647.33 ns** | **1.000** |
| View       | LargeMap    | Solid  |    383,592.5 ns |     3,673.78 ns |     1,921.46 ns | 0.008 |

### SvgPath

| Method    | Path     | Mean           | Error         | StdDev        | Ratio | RatioSD |
|---------- |--------- |---------------:|--------------:|--------------:|------:|--------:|
| **Parse**     | **Cubics**   |    **56,907.6 ns** |     **566.15 ns** |     **296.11 ns** |  **1.00** |    **0.00** |
| SkiaParse | Cubics   |   319,595.9 ns |   2,517.17 ns |   1,316.53 ns |  5.62 |    0.04 |
| Write     | Cubics   |   228,188.3 ns |   4,789.11 ns |   2,504.80 ns |  4.01 |    0.05 |
| SkiaWrite | Cubics   | 1,202,542.0 ns |  27,082.96 ns |  17,913.70 ns | 21.13 |    0.32 |
|           |          |                |               |               |       |         |
| **Parse**     | **Icon**     |       **559.0 ns** |       **3.23 ns** |       **2.13 ns** |  **1.00** |    **0.00** |
| SkiaParse | Icon     |       929.9 ns |       8.69 ns |       5.75 ns |  1.66 |    0.01 |
| Write     | Icon     |     2,618.9 ns |      30.93 ns |      18.41 ns |  4.68 |    0.04 |
| SkiaWrite | Icon     |    11,746.2 ns |      77.65 ns |      46.21 ns | 21.01 |    0.11 |
|           |          |                |               |               |       |         |
| **Parse**     | **Polyline** |   **230,477.9 ns** |   **9,439.58 ns** |   **5,617.34 ns** |  **1.00** |    **0.00** |
| SkiaParse | Polyline |   902,703.8 ns |  76,088.65 ns |  50,327.93 ns |  3.92 |    0.23 |
| Write     | Polyline |   889,237.2 ns |  93,994.64 ns |  62,171.63 ns |  3.86 |    0.27 |
| SkiaWrite | Polyline | 4,047,790.9 ns | 312,218.58 ns | 206,513.26 ns | 17.57 |    0.95 |
|           |          |                |               |               |       |         |
| **Parse**     | **Text32**   |    **57,144.3 ns** |   **9,097.16 ns** |   **6,017.21 ns** |  **1.00** |    **0.00** |
| SkiaParse | Text32   |   274,389.5 ns |   4,585.75 ns |   2,728.90 ns |  4.85 |    0.47 |
| Write     | Text32   |   172,114.3 ns |   3,396.60 ns |   2,021.26 ns |  3.04 |    0.30 |
| SkiaWrite | Text32   |   974,329.6 ns |  64,163.53 ns |  38,182.69 ns | 17.22 |    1.79 |

### TextAnalysis

| Method     | Language | Mean      | Error     | StdDev    |
|----------- |--------- |----------:|----------:|----------:|
| **Properties** | **Arabic**   | **0.9406 ns** | **0.0039 ns** | **0.0020 ns** |
| Clusters   | Arabic   | 0.5905 ns | 0.0590 ns | 0.0390 ns |
| Words      | Arabic   | 2.8226 ns | 0.0339 ns | 0.0202 ns |
| Lines      | Arabic   | 2.3280 ns | 0.0188 ns | 0.0124 ns |
| Scripts    | Arabic   | 1.1464 ns | 0.0535 ns | 0.0280 ns |
| Directions | Arabic   | 9.0814 ns | 0.0403 ns | 0.0240 ns |
| **Properties** | **English**  | **0.9465 ns** | **0.0125 ns** | **0.0065 ns** |
| Clusters   | English  | 0.3509 ns | 0.0047 ns | 0.0025 ns |
| Words      | English  | 2.8180 ns | 0.0588 ns | 0.0350 ns |
| Lines      | English  | 1.2833 ns | 0.0329 ns | 0.0196 ns |
| Scripts    | English  | 0.7369 ns | 0.0080 ns | 0.0047 ns |
| Directions | English  | 0.2956 ns | 0.0024 ns | 0.0014 ns |
| **Properties** | **Japanese** | **0.9432 ns** | **0.0059 ns** | **0.0031 ns** |
| Clusters   | Japanese | 0.4004 ns | 0.0222 ns | 0.0147 ns |
| Words      | Japanese | 2.5211 ns | 0.0372 ns | 0.0221 ns |
| Lines      | Japanese | 4.4636 ns | 0.5179 ns | 0.3426 ns |
| Scripts    | Japanese | 6.7022 ns | 0.0318 ns | 0.0189 ns |
| Directions | Japanese | 0.3825 ns | 0.0011 ns | 0.0006 ns |

### TextLayout

| Method             | Text     | Mean          | Error         | StdDev        | Gen0   | Gen1   | Allocated |
|------------------- |--------- |--------------:|--------------:|--------------:|-------:|-------:|----------:|
| **Build**              | **Arabic**   | **21,687.802 ns** | **3,335.1953 ns** | **2,206.0252 ns** | **2.2467** | **0.2042** |   **39064 B** |
| BuildThreeWidths   | Arabic   |  7,873.607 ns |   124.7482 ns |    74.2357 ns | 2.3408 | 0.0780 |   39187 B |
| MeasureThreeWidths | Arabic   |  2,892.227 ns |    88.0319 ns |    52.3863 ns |      - |      - |         - |
| HitTest            | Arabic   |     47.956 ns |     0.8421 ns |     0.4404 ns |      - |      - |         - |
| GetCaret           | Arabic   |     16.993 ns |     0.1096 ns |     0.0573 ns |      - |      - |         - |
| **Build**              | **English**  | **14,470.879 ns** |   **209.5499 ns** |   **109.5987 ns** | **2.0396** | **0.1457** |   **35856 B** |
| BuildThreeWidths   | English  |  7,832.163 ns |   175.6795 ns |   104.5441 ns | 2.1318 | 0.1938 |   35979 B |
| MeasureThreeWidths | English  |  3,072.183 ns |    43.5720 ns |    25.9290 ns |      - |      - |         - |
| HitTest            | English  |     35.685 ns |     0.4248 ns |     0.2528 ns |      - |      - |         - |
| GetCaret           | English  |     17.767 ns |     0.1890 ns |     0.1125 ns |      - |      - |         - |
| **Build**              | **Fallback** | **55,651.991 ns** |   **571.3475 ns** |   **339.9997 ns** | **4.4248** | **0.5531** |   **76504 B** |
| BuildThreeWidths   | Fallback | 19,857.728 ns |   281.5462 ns |   167.5436 ns | 4.5204 | 0.7862 |   76792 B |
| MeasureThreeWidths | Fallback |  7,344.249 ns |   461.6738 ns |   305.3686 ns |      - |      - |         - |
| HitTest            | Fallback |     29.776 ns |     0.3056 ns |     0.1599 ns |      - |      - |         - |
| GetCaret           | Fallback |      8.487 ns |     0.1534 ns |     0.0802 ns |      - |      - |         - |
| **Build**              | **Label**    |    **624.782 ns** |     **2.6838 ns** |     **1.4037 ns** | **0.0748** |      **-** |    **1272 B** |
| BuildThreeWidths   | Label    |    205.222 ns |     2.4925 ns |     1.4832 ns | 0.0658 |      - |    1128 B |
| MeasureThreeWidths | Label    |     83.332 ns |     1.1336 ns |     0.6746 ns |      - |      - |         - |
| HitTest            | Label    |     17.343 ns |     0.3269 ns |     0.1945 ns |      - |      - |         - |
| GetCaret           | Label    |      8.223 ns |     0.2167 ns |     0.1433 ns |      - |      - |         - |

### TextShaping

| Method | Script     | Mean       | Error      | StdDev     | Gen0   | Allocated |
|------- |----------- |-----------:|-----------:|-----------:|-------:|----------:|
| **Shape**  | **Arabic**     | **170.914 ns** |  **1.0182 ns** |  **0.5325 ns** | **0.0016** |      **40 B** |
| Cached | Arabic     |   1.666 ns |  0.0166 ns |  0.0087 ns |      - |         - |
| **Shape**  | **Devanagari** | **405.609 ns** | **97.8961 ns** | **64.7522 ns** |      **-** |      **31 B** |
| Cached | Devanagari |   1.586 ns |  0.0128 ns |  0.0076 ns |      - |         - |
| **Shape**  | **Japanese**   |  **47.480 ns** |  **0.7504 ns** |  **0.4465 ns** | **0.0019** |      **36 B** |
| Cached | Japanese   |   1.572 ns |  0.0083 ns |  0.0049 ns |      - |         - |
| **Shape**  | **Latin**      |  **73.621 ns** |  **0.8374 ns** |  **0.4380 ns** | **0.0014** |      **35 B** |
| Cached | Latin      |   1.458 ns |  0.0085 ns |  0.0044 ns |      - |         - |

### Tile

| Method      | Path           | Mean            | Error          | StdDev         | Ratio | Allocated | Alloc Ratio |
|------------ |--------------- |----------------:|---------------:|---------------:|------:|----------:|------------:|
| **Tile**        | **Circle**         |       **986.43 ns** |       **8.897 ns** |       **4.654 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Circle         |       290.28 ns |       6.310 ns |       3.755 ns |  0.29 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Cubics**         | **5,407,751.56 ns** | **260,361.173 ns** | **172,212.796 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Cubics         |   303,649.11 ns |  11,432.591 ns |   7,561.951 ns |  0.06 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **DashesInPart**   |   **164,669.37 ns** |     **881.908 ns** |     **524.810 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | DashesInPart   |     2,433.08 ns |      20.635 ns |      10.793 ns |  0.01 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Mix**            |   **373,837.13 ns** |   **9,744.274 ns** |   **5,798.661 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Mix            |    23,576.07 ns |     218.550 ns |     114.306 ns |  0.06 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Polyline**       |   **143,797.37 ns** |  **15,828.745 ns** |   **9,419.432 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Polyline       |     2,323.76 ns |      13.494 ns |       8.030 ns |  0.02 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **PolylineInPart** |   **142,128.98 ns** |   **1,908.970 ns** |     **998.428 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | PolylineInPart |     2,427.51 ns |      11.935 ns |       7.894 ns |  0.02 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star192**        |     **2,586.54 ns** |      **19.736 ns** |      **11.744 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star192        |        29.01 ns |       0.316 ns |       0.188 ns |  0.01 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star48**         |       **422.20 ns** |       **6.124 ns** |       **3.203 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star48         |        28.28 ns |       0.784 ns |       0.410 ns |  0.07 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star768**        |    **10,716.18 ns** |      **67.837 ns** |      **40.369 ns** | **1.000** |         **-** |          **NA** |
| FlattenOnly | Star768        |        26.53 ns |       0.286 ns |       0.149 ns | 0.002 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Text32**         |    **34,584.79 ns** |     **532.229 ns** |     **278.366 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Text32         |    18,281.18 ns |     342.220 ns |     203.650 ns |  0.53 |         - |          NA |

### Video

| Method                           | Job         | Mean       | Error     | StdDev    | Allocated |
|--------------------------------- |------------ |-----------:|----------:|----------:|----------:|
| NV12                             | All vectors |   958.8 μs |   4.58 μs |   2.72 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | All vectors | 3,500.5 μs | 205.93 μs | 136.21 μs |         - |
| I420                             | All vectors |   975.1 μs |   8.77 μs |   5.22 μs |         - |
| P010                             | All vectors | 1,214.3 μs |   5.10 μs |   2.67 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | All vectors | 5,466.6 μs | 603.45 μs | 399.15 μs |         - |
| NV12                             | No AVX-512  | 1,014.2 μs |   9.04 μs |   4.73 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | No AVX-512  | 3,443.1 μs |  30.39 μs |  15.90 μs |         - |
| I420                             | No AVX-512  |   986.3 μs |   8.41 μs |   4.40 μs |         - |
| P010                             | No AVX-512  | 1,240.4 μs |  33.44 μs |  19.90 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | No AVX-512  | 5,386.5 μs |  18.26 μs |   9.55 μs |         - |
| NV12                             | No AVX2     | 1,090.0 μs |  52.56 μs |  31.28 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | No AVX2     | 3,529.7 μs |  29.98 μs |  19.83 μs |         - |
| I420                             | No AVX2     | 1,083.9 μs |  16.30 μs |  10.78 μs |         - |
| P010                             | No AVX2     | 1,319.0 μs |  14.39 μs |   9.52 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | No AVX2     | 6,511.0 μs |  39.32 μs |  20.57 μs |         - |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### VisibleImages

| Method | Scene     | Mean        | Error     | StdDev    | Allocated |
|------- |---------- |------------:|----------:|----------:|----------:|
| **Find**   | **Dashboard** |    **14.67 ns** |  **0.080 ns** |  **0.042 ns** |         **-** |
| **Find**   | **Page**      |    **15.33 ns** |  **0.101 ns** |  **0.053 ns** |         **-** |
| **Find**   | **Web shop**  | **2,728.25 ns** | **37.424 ns** | **19.573 ns** |         **-** |

## NVIDIA GeForce RTX 4070

NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.0119 (0.0119 to 0.0119) | 0.0117 (0.0117 to 0.0117) |
| 20 ms | 0.0119 (0.0119 to 0.0119) | 0.0117 (0.0117 to 0.0117) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.0120 (0.0117 to 0.0120) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| The least, sRGB numbers | 0.0062 (0.0060 to 0.0062) | **1.0** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| XenoAtom | 0.0134 (0.0132 to 0.0135) | **1.1** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, no depth | 0.0120 (0.0117 to 0.0120) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, sRGB numbers | 0.0078 (0.0076 to 0.0078) | **1.3** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Ganesh | 0.0059 (0.0058 to 0.0060) | **0.9** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Graphite, 4 samples | 0.0076 (0.0076 to 0.0078) | **1.2** | 0.0060 (0.0060 to 0.0060) | **1.0** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0120 (0.0117 to 0.0120) / 0.0117 (0.0117 to 0.0117) | 0.0062 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0134 (0.0132 to 0.0135) / 0.0117 (0.0117 to 0.0117) | 0.0120 (0.0117 to 0.0120) / 0.0117 (0.0117 to 0.0117) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0076 (0.0076 to 0.0078) / 0.0060 (0.0060 to 0.0060) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0135 (0.0134 to 0.0135) / 0.0117 (0.0117 to 0.0117) | 0.0122 (0.0120 to 0.0122) / 0.0118 (0.0117 to 0.0118) | 0.0135 (0.0133 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0145 (0.0145 to 0.0145) / 0.0124 (0.0124 to 0.0124) | 0.0132 (0.0130 to 0.0132) / 0.0124 (0.0124 to 0.0124) | 0.0107 (0.0107 to 0.0109) / 0.0089 (0.0088 to 0.0089) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0135 (0.0135 to 0.0135) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0135 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Oklch |  |  | 0.0145 (0.0145 to 0.0145) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0130 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0135 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0060 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0077 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Lab |  |  | 0.0135 (0.0135 to 0.0135) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0140 (0.0140 to 0.0141) / 0.0122 (0.0122 to 0.0122) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Lch |  |  | 0.0145 (0.0145 to 0.0145) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0132 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0141 (0.0140 to 0.0142) / 0.0122 (0.0122 to 0.0122) | 0.0058 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Hsl |  |  | 0.0145 (0.0145 to 0.0145) / 0.0124 (0.0124 to 0.0124) | 0.0132 (0.0132 to 0.0132) / 0.0124 (0.0124 to 0.0124) | 0.0137 (0.0137 to 0.0138) / 0.0119 (0.0119 to 0.0119) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Hwb |  |  | 0.0145 (0.0145 to 0.0146) / 0.0124 (0.0124 to 0.0124) | 0.0130 (0.0130 to 0.0132) / 0.0124 (0.0124 to 0.0124) | 0.0137 (0.0137 to 0.0138) / 0.0119 (0.0119 to 0.0119) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, DisplayP3 |  |  | 0.0145 (0.0145 to 0.0146) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0130 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0135 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0077 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, A98Rgb |  |  | 0.0145 (0.0145 to 0.0147) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0130 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0134 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, ProPhotoRgb |  |  | 0.0145 (0.0145 to 0.0145) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0132 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0135 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0077 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Rec2020 |  |  | 0.0145 (0.0145 to 0.0145) / 0.0126 (0.0126 to 0.0126) | 0.0132 (0.0130 to 0.0132) / 0.0125 (0.0125 to 0.0125) | 0.0135 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0135 (0.0135 to 0.0135) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0122) / 0.0118 (0.0118 to 0.0118) | 0.0134 (0.0134 to 0.0135) / 0.0115 (0.0115 to 0.0115) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0156 (0.0145 to 0.0156) / 0.0124 (0.0124 to 0.0125) | 0.0130 (0.0130 to 0.0132) / 0.0124 (0.0124 to 0.0124) | 0.0137 (0.0135 to 0.0137) / 0.0117 (0.0117 to 0.0117) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0130 (0.0130 to 0.0132) / 0.0109 (0.0109 to 0.0109) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0156 (0.0156 to 0.0156) / 0.0137 (0.0137 to 0.0137) | 0.0155 (0.0143 to 0.0155) / 0.0137 (0.0137 to 0.0137) | 0.0156 (0.0155 to 0.0158) / 0.0135 (0.0135 to 0.0135) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0173 (0.0172 to 0.0174) / 0.0154 (0.0154 to 0.0154) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0088 (0.0088 to 0.0088) / 0.0068 (0.0068 to 0.0068) | 0.0070 (0.0070 to 0.0072) / 0.0067 (0.0067 to 0.0067) | 0.0090 (0.0089 to 0.0091) / 0.0068 (0.0068 to 0.0068) | 0.0033 (0.0031 to 0.0033) / 0.0032 (0.0032 to 0.0032) | 0.0090 (0.0089 to 0.0090) / 0.0070 (0.0070 to 0.0070) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0161 (0.0161 to 0.0163) / 0.0143 (0.0143 to 0.0143) | 0.0161 (0.0161 to 0.0161) / 0.0142 (0.0142 to 0.0143) | 0.0158 (0.0156 to 0.0158) / 0.0139 (0.0139 to 0.0139) | 0.0086 (0.0086 to 0.0088) / 0.0085 (0.0085 to 0.0085) | 0.0218 (0.0216 to 0.0218) / 0.0201 (0.0201 to 0.0201) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0156 (0.0155 to 0.0156) / 0.0130 (0.0130 to 0.0130) | 0.0138 (0.0137 to 0.0138) / 0.0131 (0.0131 to 0.0131) | 0.0185 (0.0184 to 0.0187) / 0.0168 (0.0168 to 0.0168) | 0.0163 (0.0163 to 0.0163) / 0.0155 (0.0155 to 0.0155) | 0.0184 (0.0184 to 0.0185) / 0.0160 (0.0160 to 0.0160) |
| Alpha 0.5: image, with its own size |  |  | 0.0137 (0.0137 to 0.0137) / 0.0118 (0.0118 to 0.0118) | 0.0125 (0.0124 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0145 (0.0137 to 0.0145) / 0.0115 (0.0115 to 0.0115) | 0.0111 (0.0111 to 0.0112) / 0.0059 (0.0059 to 0.0059) | 0.0138 (0.0137 to 0.0138) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0147 (0.0145 to 0.0147) / 0.0118 (0.0118 to 0.0118) | 0.0125 (0.0124 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0163 (0.0163 to 0.0166) / 0.0145 (0.0145 to 0.0145) | 0.0062 (0.0062 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0091 (0.0091 to 0.0091) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0244 (0.0244 to 0.0246) / 0.0164 (0.0163 to 0.0164) | 0.0239 (0.0238 to 0.0239) / 0.0222 (0.0222 to 0.0223) | 0.0247 (0.0246 to 0.0247) / 0.0203 (0.0203 to 0.0203) | 0.0288 (0.0286 to 0.0290) / 0.0219 (0.0218 to 0.0220) | 0.0304 (0.0304 to 0.0306) / 0.0141 (0.0140 to 0.0141) |
| Opaque: one color |  |  | 0.0020 (0.0020 to 0.0020) / 0.0017 (0.0017 to 0.0017) | 0.0007 (0.0005 to 0.0007) / 0.0059 (0.0059 to 0.0059) | 0.0020 (0.0020 to 0.0021) / 0.0017 (0.0017 to 0.0017) | 0.0007 (0.0005 to 0.0008) / 0.0000 (-0.0000 to 0.0000) | 0.0007 (0.0007 to 0.0008) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0125 (0.0125 to 0.0127) / 0.0014 (0.0014 to 0.0015) | 0.0099 (0.0098 to 0.0099) / 0.0094 (0.0094 to 0.0094) | 0.0158 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0124 (0.0124 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0120 to 0.0122) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0125 (0.0125 to 0.0127) / 0.0014 (0.0014 to 0.0015) | 0.0099 (0.0098 to 0.0099) / 0.0094 (0.0094 to 0.0094) | 0.0147 (0.0147 to 0.0148) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Oklch |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0129 (0.0129 to 0.0129) / 0.0124 (0.0124 to 0.0124) | 0.0148 (0.0147 to 0.0148) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Lab |  |  | 0.0125 (0.0125 to 0.0127) / 0.0014 (0.0014 to 0.0015) | 0.0099 (0.0098 to 0.0099) / 0.0094 (0.0094 to 0.0094) | 0.0156 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Lch |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0129 (0.0127 to 0.0129) / 0.0124 (0.0124 to 0.0124) | 0.0158 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0072 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Hsl |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0158 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Hwb |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0158 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, DisplayP3 |  |  | 0.0151 (0.0151 to 0.0156) / 0.0014 (0.0014 to 0.0015) | 0.0140 (0.0127 to 0.0140) / 0.0123 (0.0123 to 0.0124) | 0.0140 (0.0138 to 0.0148) / 0.0015 (0.0014 to 0.0015) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, A98Rgb |  |  | 0.0151 (0.0150 to 0.0151) / 0.0014 (0.0014 to 0.0015) | 0.0140 (0.0140 to 0.0140) / 0.0123 (0.0123 to 0.0123) | 0.0138 (0.0138 to 0.0140) / 0.0015 (0.0015 to 0.0015) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, ProPhotoRgb |  |  | 0.0151 (0.0150 to 0.0151) / 0.0014 (0.0014 to 0.0015) | 0.0140 (0.0138 to 0.0140) / 0.0123 (0.0123 to 0.0124) | 0.0145 (0.0143 to 0.0146) / 0.0014 (0.0014 to 0.0015) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Rec2020 |  |  | 0.0151 (0.0150 to 0.0151) / 0.0014 (0.0014 to 0.0015) | 0.0140 (0.0140 to 0.0142) / 0.0123 (0.0123 to 0.0123) | 0.0140 (0.0138 to 0.0140) / 0.0015 (0.0014 to 0.0015) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 stops |  |  | 0.0135 (0.0135 to 0.0135) / 0.0014 (0.0014 to 0.0014) | 0.0093 (0.0091 to 0.0093) / 0.0088 (0.0088 to 0.0088) | 0.0143 (0.0143 to 0.0145) / 0.0015 (0.0014 to 0.0015) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 8 stops |  |  | 0.0150 (0.0150 to 0.0150) / 0.0015 (0.0015 to 0.0015) | 0.0140 (0.0140 to 0.0141) / 0.0122 (0.0122 to 0.0122) | 0.0140 (0.0140 to 0.0142) / 0.0015 (0.0015 to 0.0015) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0127 (0.0127 to 0.0127) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: radial, 8 stops |  |  | 0.0158 (0.0158 to 0.0158) / 0.0014 (0.0014 to 0.0015) | 0.0143 (0.0142 to 0.0143) / 0.0138 (0.0138 to 0.0138) | 0.0155 (0.0153 to 0.0155) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0169 (0.0169 to 0.0169) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: two circles, 8 stops |  |  | 0.0088 (0.0088 to 0.0088) / 0.0068 (0.0068 to 0.0068) | 0.0072 (0.0070 to 0.0072) / 0.0067 (0.0067 to 0.0067) | 0.0091 (0.0089 to 0.0091) / 0.0068 (0.0068 to 0.0068) | 0.0033 (0.0032 to 0.0034) / 0.0032 (0.0032 to 0.0032) | 0.0090 (0.0089 to 0.0090) / 0.0070 (0.0070 to 0.0070) |
| Opaque: sweep, 8 stops |  |  | 0.0163 (0.0163 to 0.0163) / 0.0015 (0.0014 to 0.0015) | 0.0148 (0.0147 to 0.0150) / 0.0143 (0.0143 to 0.0144) | 0.0156 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0085 (0.0085 to 0.0085) / 0.0083 (0.0083 to 0.0084) | 0.0215 (0.0213 to 0.0215) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 256 stops |  |  | 0.0151 (0.0151 to 0.0151) / 0.0015 (0.0015 to 0.0015) | 0.0140 (0.0138 to 0.0141) / 0.0124 (0.0124 to 0.0124) | 0.0192 (0.0192 to 0.0194) / 0.0015 (0.0015 to 0.0015) | 0.0163 (0.0163 to 0.0164) / 0.0156 (0.0156 to 0.0156) | 0.0181 (0.0181 to 0.0181) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: image, with its own size |  |  | 0.0140 (0.0138 to 0.0140) / 0.0014 (0.0014 to 0.0014) | 0.0091 (0.0089 to 0.0093) / 0.0073 (0.0073 to 0.0073) | 0.0153 (0.0153 to 0.0155) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0109 to 0.0111) / 0.0059 (0.0059 to 0.0059) | 0.0137 (0.0137 to 0.0138) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: image, enlarged 3 times |  |  | 0.0138 (0.0137 to 0.0138) / 0.0014 (0.0014 to 0.0014) | 0.0112 (0.0111 to 0.0112) / 0.0103 (0.0103 to 0.0103) | 0.0168 (0.0168 to 0.0168) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0086 (0.0086 to 0.0088) / -0.0001 (-0.0001 to -0.0001) |
| Opaque: image, reduced to 2/3 |  |  | 0.0265 (0.0264 to 0.0265) / 0.0014 (0.0014 to 0.0014) | 0.0239 (0.0239 to 0.0241) / 0.0229 (0.0229 to 0.0229) | 0.0270 (0.0270 to 0.0272) / 0.0014 (0.0014 to 0.0014) | 0.0293 (0.0293 to 0.0295) / 0.0210 (0.0210 to 0.0210) | 0.0309 (0.0308 to 0.0309) / 0.0000 (-0.0000 to 0.0000) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.017) | 0.021 (0.021 to 0.021) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Nothing | the place | 0.021 (0.021 to 0.021), 95 %: 0.022 | 0.017 (0.016 to 0.017), 95 %: 0.017 | 0.021 (0.021 to 0.021), 95 %: 0.022 | 0.011 (0.010 to 0.011), 95 %: 0.011 | 0.011 (0.010 to 0.011), 95 %: 0.011 | 0.010 (0.010 to 0.010), 95 %: 0.011 |
| Nothing | all | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.016) | 0.021 (0.021 to 0.021) | 0.011 (0.011 to 0.011) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Nothing | first frame | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.016) | 0.021 (0.021 to 0.021) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) | 0.010 (0.010 to 0.011) |
| Dashboard | nothing | 0.139 (0.138 to 0.139) | 0.124 (0.123 to 0.124) | 0.123 (0.122 to 0.123) | 0.126 (0.125 to 0.126) | 0.459 (0.458 to 0.460) | 0.793 (0.792 to 0.794) |
| Dashboard | the place | 0.115 (0.069 to 0.136), 95 %: 0.136 | 0.108 (0.076 to 0.125), 95 %: 0.126 | 0.109 (0.076 to 0.123), 95 %: 0.124 | 0.125 (0.056 to 0.128), 95 %: 0.133 | 0.377 (0.259 to 0.451), 95 %: 0.451 | 0.536 (0.293 to 0.796), 95 %: 0.796 |
| Dashboard | all | 0.336 (0.331 to 0.342) | 0.357 (0.347 to 0.366) | 0.339 (0.331 to 0.340) | 0.686 (0.658 to 0.698) | 0.429 (0.416 to 0.452) | 0.729 (0.717 to 0.784) |
| Dashboard | first frame | 0.323 (0.321 to 0.326) | 0.313 (0.312 to 0.316) | 0.325 (0.322 to 0.329) | 0.678 (0.677 to 0.679) | 0.459 (0.458 to 0.460) | 0.794 (0.792 to 0.794) |
| List | nothing | 0.133 (0.133 to 0.134) | 0.184 (0.184 to 0.185) | 0.134 (0.133 to 0.135) | 0.088 (0.087 to 0.088) | 0.475 (0.473 to 0.477) | 0.101 (0.100 to 0.101) |
| List | the place | 0.131 (0.130 to 0.132), 95 %: 0.134 | 0.181 (0.180 to 0.182), 95 %: 0.186 | 0.131 (0.131 to 0.132), 95 %: 0.134 | 0.093 (0.092 to 0.093), 95 %: 0.096 | 0.502 (0.499 to 0.505), 95 %: 0.513 | 0.108 (0.107 to 0.108), 95 %: 0.112 |
| List | all | 0.198 (0.188 to 0.206) | 0.338 (0.329 to 0.355) | 0.198 (0.190 to 0.207) | 0.136 (0.131 to 0.139) | 0.519 (0.510 to 0.542) | 0.140 (0.138 to 0.145) |
| List | first frame | 0.165 (0.164 to 0.166) | 0.264 (0.262 to 0.265) | 0.165 (0.164 to 0.167) | 0.087 (0.087 to 0.088) | 0.476 (0.473 to 0.477) | 0.101 (0.101 to 0.102) |
| Icons | nothing | 0.076 (0.076 to 0.076) | 0.061 (0.061 to 0.064) | 0.072 (0.071 to 0.072) | 0.209 (0.209 to 0.209) | 0.474 (0.473 to 0.475) | 0.104 (0.104 to 0.105) |
| Icons | the place | 0.060 (0.043 to 0.073), 95 %: 0.075 | 0.048 (0.030 to 0.059), 95 %: 0.059 | 0.059 (0.049 to 0.071), 95 %: 0.071 | 0.173 (0.073 to 0.203), 95 %: 0.203 | 0.339 (0.221 to 0.462), 95 %: 0.462 | 0.085 (0.059 to 0.105), 95 %: 0.105 |
| Icons | all | 0.485 (0.482 to 0.488) | 0.472 (0.470 to 0.476) | 0.484 (0.482 to 0.488) | 0.233 (0.229 to 0.239) | 0.596 (0.571 to 0.608) | 0.454 (0.448 to 0.466) |
| Icons | first frame | 0.320 (0.319 to 0.321) | 0.306 (0.305 to 0.308) | 0.320 (0.319 to 0.321) | 0.209 (0.209 to 0.210) | 0.474 (0.473 to 0.476) | 0.107 (0.106 to 0.107) |
| Map | nothing | 0.210 (0.210 to 0.215) | 0.199 (0.197 to 0.199) | 0.210 (0.209 to 0.210) | 1.382 (1.381 to 1.383) | 0.865 (0.864 to 0.871) | 3.392 (3.387 to 3.394) |
| Map | the place | 0.240 (0.214 to 0.286), 95 %: 0.286 | 0.230 (0.199 to 0.280), 95 %: 0.280 | 0.240 (0.220 to 0.285), 95 %: 0.286 | 1.369 (1.009 to 1.444), 95 %: 1.465 | 0.883 (0.723 to 0.915), 95 %: 0.915 | 7.742 (6.576 to 7.915), 95 %: 8.023 |
| Map | all | 0.508 (0.503 to 0.527) | 0.564 (0.557 to 0.569) | 0.508 (0.503 to 0.516) | 8.824 (8.762 to 9.154) | 1.120 (0.915 to 1.160) | 8.531 (8.497 to 8.565) |
| Map | first frame | 0.503 (0.502 to 0.514) | 0.518 (0.517 to 0.519) | 0.502 (0.501 to 0.504) | 8.928 (8.927 to 8.931) | 0.863 (0.859 to 0.866) | 8.112 (8.109 to 8.142) |
| Moving shapes | nothing | 0.121 (0.116 to 0.149) | 0.102 (0.102 to 0.105) | 0.121 (0.116 to 0.122) | 0.291 (0.291 to 0.292) | 0.900 (0.898 to 0.901) | 0.434 (0.433 to 0.434) |
| Moving shapes | the place | 0.121 (0.116 to 0.121), 95 %: 0.122 | 0.102 (0.101 to 0.103), 95 %: 0.103 | 0.120 (0.116 to 0.121), 95 %: 0.122 | 0.291 (0.291 to 0.292), 95 %: 0.292 | 0.900 (0.900 to 0.901), 95 %: 0.905 | 0.434 (0.433 to 0.435), 95 %: 0.435 |
| Moving shapes | what moves | 0.240 (0.238 to 0.240) | 0.225 (0.225 to 0.226) | 0.239 (0.238 to 0.240) | 0.329 (0.323 to 0.333) | 0.927 (0.924 to 0.931) | 0.598 (0.545 to 0.604) |
| Moving shapes | first frame | 0.205 (0.204 to 0.259) | 0.192 (0.192 to 0.195) | 0.205 (0.204 to 0.205) | 0.291 (0.291 to 0.292) | 0.901 (0.897 to 0.902) | 0.434 (0.433 to 0.435) |
| Mixed shapes | what moves | 0.369 (0.369 to 0.369) | 0.397 (0.396 to 0.398) | 0.371 (0.371 to 0.372) | 0.646 (0.641 to 0.647) | 1.364 (1.362 to 1.367) | 0.667 (0.664 to 0.671) |
| Mixed, repeated ground | what moves | 0.446 (0.444 to 0.446) | 0.496 (0.495 to 0.497) | 0.463 (0.463 to 0.464) | 0.677 (0.673 to 0.682) | 1.653 (1.643 to 1.656) | 0.706 (0.705 to 0.711) |
| Mixed, clip by a path | what moves | 0.412 (0.410 to 0.412) | 0.434 (0.434 to 0.436) | 0.414 (0.412 to 0.414) | 0.920 (0.907 to 0.943) | 1.387 (1.380 to 1.395) | 0.697 (0.690 to 0.712) |
| Mixed, often a rare thing | what moves | 0.581 (0.580 to 0.662) | 0.638 (0.635 to 0.641) | 0.583 (0.582 to 0.584) | 0.752 (0.751 to 0.753) | 1.560 (1.552 to 1.569) | 0.928 (0.928 to 0.935) |
| Editor | nothing | 0.052 (0.052 to 0.052) | 0.038 (0.038 to 0.039) | 0.050 (0.050 to 0.050) | 0.022 (0.022 to 0.022) | 0.049 (0.048 to 0.049) | 0.049 (0.049 to 0.049) |
| Editor | the place | 0.052 (0.052 to 0.052), 95 %: 0.053 | 0.039 (0.038 to 0.039), 95 %: 0.039 | 0.050 (0.050 to 0.050), 95 %: 0.051 | 0.022 (0.021 to 0.022), 95 %: 0.024 | 0.049 (0.048 to 0.050), 95 %: 0.050 | 0.049 (0.048 to 0.049), 95 %: 0.050 |
| Editor | all | 0.140 (0.134 to 0.141) | 0.135 (0.128 to 0.137) | 0.139 (0.135 to 0.141) | 0.078 (0.076 to 0.081) | 0.105 (0.104 to 0.109) | 0.104 (0.102 to 0.107) |
| Editor | first frame | 0.052 (0.052 to 0.052) | 0.039 (0.038 to 0.039) | 0.050 (0.050 to 0.050) | 0.022 (0.022 to 0.022) | 0.049 (0.048 to 0.049) | 0.049 (0.049 to 0.050) |
| Page | nothing | 0.074 (0.074 to 0.074) | 0.060 (0.059 to 0.060) | 0.069 (0.069 to 0.069) | 0.047 (0.046 to 0.047) | 0.065 (0.064 to 0.065) | 0.065 (0.065 to 0.065) |
| Page | the place | 0.074 (0.072 to 0.074), 95 %: 0.075 | 0.059 (0.051 to 0.060), 95 %: 0.060 | 0.068 (0.060 to 0.069), 95 %: 0.069 | 0.046 (0.042 to 0.047), 95 %: 0.048 | 0.064 (0.057 to 0.065), 95 %: 0.065 | 0.065 (0.057 to 0.065), 95 %: 0.066 |
| Page | all | 0.152 (0.150 to 0.157) | 0.138 (0.137 to 0.180) | 0.147 (0.147 to 0.150) | 0.088 (0.084 to 0.090) | 0.114 (0.111 to 0.115) | 0.114 (0.111 to 0.117) |
| Page | first frame | 0.098 (0.074 to 0.100) | 0.070 (0.060 to 0.087) | 0.095 (0.069 to 0.198) | 0.047 (0.046 to 0.047) | 0.064 (0.064 to 0.065) | 0.065 (0.064 to 0.066) |
| Cut pictures | nothing | 0.376 (0.376 to 0.377) | 0.396 (0.396 to 0.397) | 0.376 (0.376 to 0.377) | 0.307 (0.307 to 0.307) | 0.387 (0.386 to 0.387) | 0.383 (0.383 to 0.384) |
| Cut pictures | the place | 0.386 (0.382 to 0.392), 95 %: 0.400 | 0.407 (0.406 to 0.417), 95 %: 0.422 | 0.385 (0.379 to 0.395), 95 %: 0.400 | 0.318 (0.313 to 0.322), 95 %: 0.322 | 0.396 (0.393 to 0.405), 95 %: 0.406 | 0.393 (0.381 to 0.420), 95 %: 0.420 |
| Cut pictures | all | 0.480 (0.469 to 0.486) | 0.496 (0.489 to 0.502) | 0.477 (0.472 to 0.487) | 0.347 (0.344 to 0.349) | 0.584 (0.564 to 0.586) | 0.629 (0.615 to 0.645) |
| Cut pictures | first frame | 0.395 (0.395 to 0.396) | 0.417 (0.416 to 0.417) | 0.395 (0.395 to 0.396) | 0.307 (0.307 to 0.308) | 0.386 (0.386 to 0.388) | 0.382 (0.382 to 0.383) |
| Fading rows | nothing | 0.240 (0.239 to 0.240) | 0.220 (0.220 to 0.220) | 0.224 (0.223 to 0.224) | 1.002 (0.998 to 1.004) | 7.872 (7.229 to 7.934) | 4.590 (3.936 to 4.917) |
| Fading rows | the place | 0.242 (0.240 to 0.243), 95 %: 0.246 | 0.223 (0.221 to 0.223), 95 %: 0.227 | 0.228 (0.227 to 0.229), 95 %: 0.233 | 1.002 (1.002 to 1.004), 95 %: 1.005 | 7.900 (7.350 to 8.043), 95 %: 8.109 | 4.558 (4.213 to 4.874), 95 %: 4.934 |
| Fading rows | all | 0.375 (0.360 to 0.384) | 0.343 (0.330 to 0.348) | 0.374 (0.360 to 0.384) | 1.050 (1.037 to 1.053) | 8.110 (8.001 to 8.207) | 4.812 (4.373 to 5.033) |
| Fading rows | first frame | 0.285 (0.284 to 0.288) | 0.266 (0.265 to 0.266) | 0.270 (0.269 to 0.272) | 1.002 (1.000 to 1.004) | 7.684 (6.673 to 7.943) | 4.890 (3.919 to 4.937) |
| Small groups | nothing | 0.214 (0.213 to 0.214) | 0.194 (0.194 to 0.194) | 0.207 (0.207 to 0.208) | 5.712 (5.711 to 5.718) | 95.766 (95.245 to 104.105) | 99.833 (80.271 to 101.042) |
| Small groups | the place | 0.203 (0.201 to 0.212), 95 %: 0.213 | 0.181 (0.180 to 0.191), 95 %: 0.194 | 0.195 (0.192 to 0.206), 95 %: 0.206 | 5.704 (5.686 to 5.711), 95 %: 5.711 | 99.606 (94.651 to 120.754), 95 %: 120.754 | 104.110 (101.239 to 106.728), 95 %: 107.659 |
| Small groups | all | 0.298 (0.288 to 0.308) | 0.273 (0.264 to 0.280) | 0.297 (0.287 to 0.307) | 5.760 (5.747 to 5.770) | 99.997 (97.864 to 115.614) | 100.543 (95.911 to 107.459) |
| Small groups | first frame | 0.257 (0.257 to 0.257) | 0.237 (0.237 to 0.238) | 0.251 (0.250 to 0.252) | 5.701 (5.694 to 5.712) | 95.712 (94.465 to 100.317) | 101.115 (80.544 to 106.287) |
| Nested layers | nothing | 0.748 (0.747 to 0.750) | 0.726 (0.725 to 0.727) | 0.728 (0.726 to 0.730) | 0.327 (0.327 to 0.327) | 0.381 (0.380 to 0.381) | 0.381 (0.380 to 0.381) |
| Nested layers | the place | 0.751 (0.751 to 0.754), 95 %: 0.757 | 0.727 (0.726 to 0.728), 95 %: 0.731 | 0.731 (0.729 to 0.732), 95 %: 0.735 | 0.327 (0.327 to 0.328), 95 %: 0.329 | 0.381 (0.381 to 0.382), 95 %: 0.383 | 0.381 (0.380 to 0.381), 95 %: 0.382 |
| Nested layers | all | 0.739 (0.697 to 0.772) | 0.712 (0.669 to 0.741) | 0.727 (0.683 to 0.758) | 0.341 (0.331 to 0.351) | 0.400 (0.390 to 0.412) | 0.401 (0.390 to 0.411) |
| Nested layers | first frame | 0.749 (0.747 to 0.751) | 0.725 (0.725 to 0.726) | 0.727 (0.726 to 0.730) | 0.327 (0.327 to 0.327) | 0.381 (0.380 to 0.381) | 0.380 (0.380 to 0.381) |
| Blended cards | nothing | 0.904 (0.903 to 0.904) | 0.893 (0.892 to 0.895) | 0.904 (0.903 to 0.905) | 4.452 (4.445 to 4.455) | 25.377 (24.767 to 25.858) | 23.082 (21.853 to 23.236) |
| Blended cards | the place | 0.905 (0.903 to 0.909), 95 %: 0.942 | 0.898 (0.893 to 0.908), 95 %: 0.933 | 0.905 (0.903 to 0.908), 95 %: 0.943 | 4.453 (4.453 to 4.457), 95 %: 4.458 | 25.569 (24.710 to 25.647), 95 %: 25.737 | 23.119 (23.070 to 23.171), 95 %: 23.778 |
| Blended cards | all | 0.990 (0.933 to 1.024) | 0.969 (0.926 to 0.990) | 0.990 (0.934 to 1.025) | 4.494 (4.493 to 4.500) | 25.542 (25.397 to 25.728) | 23.124 (22.795 to 23.242) |
| Blended cards | first frame | 0.927 (0.926 to 0.938) | 0.921 (0.919 to 0.928) | 0.927 (0.927 to 0.938) | 4.437 (4.434 to 4.439) | 25.501 (23.183 to 25.571) | 23.145 (22.924 to 23.330) |
| Shadows | nothing | 0.280 (0.280 to 0.281) | 0.538 (0.538 to 0.540) | 0.272 (0.271 to 0.272) | 0.146 (0.146 to 0.146) | 0.129 (0.128 to 0.129) | 0.129 (0.129 to 0.129) |
| Shadows | the place | 0.279 (0.276 to 0.280), 95 %: 0.281 | 0.534 (0.531 to 0.540), 95 %: 0.544 | 0.271 (0.267 to 0.272), 95 %: 0.273 | 0.146 (0.144 to 0.146), 95 %: 0.147 | 0.129 (0.128 to 0.130), 95 %: 0.131 | 0.130 (0.129 to 0.131), 95 %: 0.132 |
| Shadows | all | 0.289 (0.279 to 0.292) | 0.565 (0.547 to 0.579) | 0.282 (0.271 to 0.285) | 1.752 (1.578 to 1.864) | 0.140 (0.134 to 0.142) | 0.139 (0.135 to 0.141) |
| Shadows | first frame | 0.280 (0.280 to 0.281) | 0.538 (0.537 to 0.539) | 0.272 (0.272 to 0.272) | 0.147 (0.146 to 0.147) | 0.129 (0.128 to 0.129) | 0.129 (0.129 to 0.129) |
| Soft icons | nothing | 0.197 (0.196 to 0.197) | 0.177 (0.177 to 0.179) | 0.195 (0.195 to 0.196) | 48.154 (47.977 to 48.252) | 165.070 (164.639 to 165.259) | 98.029 (93.055 to 100.922) |
| Soft icons | the place | 0.189 (0.183 to 0.197), 95 %: 0.198 | 0.172 (0.166 to 0.178), 95 %: 0.179 | 0.187 (0.181 to 0.195), 95 %: 0.196 | 47.942 (47.879 to 48.200), 95 %: 48.654 | 164.685 (160.131 to 164.989), 95 %: 166.135 | 98.551 (96.847 to 100.415), 95 %: 101.055 |
| Soft icons | all | 0.291 (0.287 to 0.296) | 0.269 (0.258 to 0.271) | 0.289 (0.284 to 0.292) | 50.885 (48.718 to 52.373) | 166.249 (163.370 to 168.703) | 103.412 (100.379 to 106.283) |
| Soft icons | first frame | 0.237 (0.236 to 0.238) | 0.219 (0.217 to 0.219) | 0.234 (0.234 to 0.234) | 48.160 (48.129 to 48.250) | 163.923 (159.174 to 164.809) | 100.972 (96.012 to 101.065) |
| Blurred window | nothing | 0.438 (0.437 to 0.439) | 0.459 (0.457 to 0.459) | 0.435 (0.435 to 0.435) | 0.231 (0.230 to 0.231) | 0.675 (0.674 to 0.675) | 0.905 (0.904 to 0.905) |
| Blurred window | the place | 0.423 (0.392 to 0.439), 95 %: 0.443 | 0.430 (0.395 to 0.460), 95 %: 0.463 | 0.421 (0.388 to 0.437), 95 %: 0.440 | 0.228 (0.174 to 0.260), 95 %: 0.260 | 0.648 (0.610 to 0.679), 95 %: 0.681 | 0.672 (0.436 to 0.905), 95 %: 0.905 |
| Blurred window | all | 0.619 (0.605 to 0.623) | 0.634 (0.629 to 0.643) | 0.608 (0.607 to 0.619) | 0.774 (0.754 to 0.798) | 0.660 (0.652 to 0.684) | 0.843 (0.836 to 0.900) |
| Blurred window | first frame | 0.624 (0.621 to 0.624) | 0.646 (0.643 to 0.646) | 0.618 (0.617 to 0.621) | 0.776 (0.776 to 0.777) | 0.674 (0.674 to 0.675) | 0.905 (0.904 to 0.906) |
| Slanted blur | nothing | 1.808 (1.781 to 1.816) | 1.792 (1.765 to 1.802) | 1.789 (1.772 to 1.805) | 1.818 (1.811 to 1.819) | 1.302 (1.289 to 1.343) | 1.843 (1.842 to 1.846) |
| Slanted blur | the place | 1.779 (1.718 to 1.794), 95 %: 1.799 | 1.733 (1.699 to 1.795), 95 %: 1.806 | 1.748 (1.724 to 1.812), 95 %: 1.812 | 1.658 (1.181 to 1.819), 95 %: 1.819 | 1.295 (1.176 to 1.326), 95 %: 1.334 | 1.860 (1.368 to 1.984), 95 %: 1.984 |
| Slanted blur | all | 2.093 (2.088 to 2.141) | 2.075 (2.068 to 2.105) | 2.093 (2.083 to 2.128) | 1.734 (1.683 to 1.780) | 1.282 (1.243 to 1.314) | 1.902 (1.845 to 1.961) |
| Slanted blur | first frame | 1.964 (1.959 to 1.972) | 1.945 (1.938 to 1.953) | 1.962 (1.951 to 1.966) | 1.818 (1.814 to 1.820) | 1.299 (1.292 to 1.333) | 1.986 (1.984 to 1.989) |
| Glass cards | nothing | 0.542 (0.541 to 0.542) | 0.535 (0.533 to 0.538) | 0.541 (0.540 to 0.542) | 0.307 (0.306 to 0.307) | 0.717 (0.716 to 0.718) | 1.033 (1.032 to 1.033) |
| Glass cards | the place | 0.509 (0.478 to 0.540), 95 %: 0.540 | 0.499 (0.464 to 0.532), 95 %: 0.533 | 0.509 (0.478 to 0.541), 95 %: 0.541 | 0.301 (0.247 to 0.332), 95 %: 0.332 | 0.612 (0.512 to 0.717), 95 %: 0.717 | 0.772 (0.524 to 1.032), 95 %: 1.032 |
| Glass cards | all | 0.709 (0.700 to 0.729) | 0.699 (0.690 to 0.719) | 0.709 (0.698 to 0.728) | 0.858 (0.838 to 0.886) | 0.676 (0.653 to 0.694) | 0.974 (0.954 to 1.028) |
| Glass cards | first frame | 0.722 (0.722 to 0.723) | 0.711 (0.709 to 0.714) | 0.721 (0.721 to 0.725) | 0.856 (0.854 to 0.858) | 0.717 (0.716 to 0.718) | 1.032 (1.031 to 1.033) |
| Seamless map | nothing | 2.188 (2.185 to 2.188) | 2.162 (2.159 to 2.168) | 2.187 (2.183 to 2.200) | 1.382 (1.382 to 1.383) | 0.863 (0.861 to 0.867) | 3.392 (3.389 to 3.395) |
| Seamless map | the place | 2.139 (1.760 to 2.180), 95 %: 2.181 | 2.116 (1.735 to 2.161), 95 %: 2.164 | 2.137 (1.764 to 2.195), 95 %: 2.195 | 1.372 (1.006 to 1.444), 95 %: 1.462 | 0.879 (0.647 to 0.884), 95 %: 0.886 | 7.744 (6.574 to 7.920), 95 %: 8.015 |
| Seamless map | all | 2.347 (2.312 to 2.378) | 2.331 (2.295 to 2.349) | 2.351 (2.322 to 2.386) | 8.830 (8.768 to 9.154) | 1.109 (0.915 to 1.115) | 8.553 (8.532 to 8.581) |
| Seamless map | first frame | 2.307 (2.301 to 2.318) | 2.278 (2.275 to 2.279) | 2.299 (2.298 to 2.312) | 8.931 (8.929 to 8.932) | 0.862 (0.861 to 0.867) | 8.114 (8.106 to 8.142) |
| Web article | nothing | 0.056 (0.056 to 0.056) | 0.073 (0.073 to 0.073) | 0.058 (0.058 to 0.059) | 0.038 (0.038 to 0.038) | 0.217 (0.216 to 0.218) | 0.062 (0.062 to 0.062) |
| Web article | the place | 0.050 (0.048 to 0.055), 95 %: 0.055 | 0.061 (0.043 to 0.072), 95 %: 0.073 | 0.050 (0.048 to 0.058), 95 %: 0.058 | 0.036 (0.036 to 0.037), 95 %: 0.038 | 0.183 (0.174 to 0.207), 95 %: 0.208 | 0.059 (0.055 to 0.060), 95 %: 0.061 |
| Web article | the place, by parts of a pixel | 0.049 (0.048 to 0.053), 95 %: 0.053 | 0.046 (0.042 to 0.079), 95 %: 0.079 | 0.051 (0.048 to 0.061), 95 %: 0.061 | 0.038 (0.037 to 0.041), 95 %: 0.041 | 0.179 (0.173 to 0.201), 95 %: 0.202 | 0.057 (0.057 to 0.060), 95 %: 0.060 |
| Web article | what moves | 0.081 (0.081 to 0.081) | 0.073 (0.072 to 0.073) | 0.085 (0.084 to 0.085) | 0.048 (0.048 to 0.048) | 0.226 (0.226 to 0.229) | 0.080 (0.080 to 0.081) |
| Web article | first frame | 0.123 (0.122 to 0.124) | 0.139 (0.137 to 0.140) | 0.125 (0.125 to 0.125) | 0.038 (0.038 to 0.039) | 0.217 (0.216 to 0.217) | 0.062 (0.061 to 0.063) |
| Web shop | nothing | 0.202 (0.202 to 0.203) | 0.378 (0.377 to 0.378) | 0.207 (0.206 to 0.207) | 0.114 (0.114 to 0.115) | 0.433 (0.431 to 0.434) | 0.128 (0.127 to 0.128) |
| Web shop | the place | 0.176 (0.160 to 0.189), 95 %: 0.202 | 0.379 (0.347 to 0.386), 95 %: 0.394 | 0.190 (0.167 to 0.192), 95 %: 0.193 | 0.136 (0.119 to 0.137), 95 %: 0.138 | 0.413 (0.385 to 0.435), 95 %: 0.441 | 0.124 (0.110 to 0.131), 95 %: 0.131 |
| Web shop | the place, by parts of a pixel | 0.243 (0.234 to 0.288), 95 %: 0.292 | 0.600 (0.573 to 0.619), 95 %: 0.619 | 0.250 (0.235 to 0.297), 95 %: 0.297 | 0.135 (0.117 to 0.137), 95 %: 0.139 | 0.406 (0.387 to 0.426), 95 %: 0.433 | 0.112 (0.107 to 0.131), 95 %: 0.131 |
| Web shop | what moves | 0.216 (0.204 to 0.218) | 0.389 (0.381 to 0.393) | 0.218 (0.216 to 0.222) | 0.115 (0.114 to 0.117) | 0.432 (0.429 to 0.433) | 0.129 (0.127 to 0.130) |
| Web shop | first frame | 0.399 (0.397 to 0.431) | 0.602 (0.577 to 0.607) | 0.423 (0.400 to 0.429) | 0.114 (0.114 to 0.115) | 0.433 (0.431 to 0.435) | 0.128 (0.127 to 0.128) |
| Web tables | nothing | 0.139 (0.139 to 0.140) | 0.315 (0.314 to 0.316) | 0.138 (0.138 to 0.138) | 0.151 (0.151 to 0.152) | 0.401 (0.400 to 0.402) | 0.166 (0.166 to 0.166) |
| Web tables | the place | 0.150 (0.143 to 0.164), 95 %: 0.175 | 0.331 (0.322 to 0.332), 95 %: 0.338 | 0.146 (0.142 to 0.155), 95 %: 0.170 | 0.154 (0.154 to 0.155), 95 %: 0.157 | 0.406 (0.404 to 0.408), 95 %: 0.418 | 0.171 (0.169 to 0.171), 95 %: 0.172 |
| Web tables | the place, by parts of a pixel | 0.175 (0.170 to 0.182), 95 %: 0.197 | 0.352 (0.350 to 0.357), 95 %: 0.363 | 0.175 (0.173 to 0.181), 95 %: 0.196 | 0.164 (0.163 to 0.165), 95 %: 0.166 | 0.466 (0.464 to 0.478), 95 %: 0.486 | 0.192 (0.191 to 0.193), 95 %: 0.193 |
| Web tables | what moves | 0.157 (0.156 to 0.160) | 0.334 (0.331 to 0.347) | 0.157 (0.156 to 0.160) | 0.166 (0.166 to 0.168) | 0.420 (0.416 to 0.424) | 0.169 (0.168 to 0.170) |
| Web tables | first frame | 0.173 (0.172 to 0.174) | 0.357 (0.356 to 0.359) | 0.172 (0.171 to 0.172) | 0.188 (0.187 to 0.188) | 0.400 (0.399 to 0.405) | 0.167 (0.166 to 0.167) |
| Web feed | nothing | 0.244 (0.244 to 0.245) | 0.234 (0.234 to 0.234) | 0.248 (0.248 to 0.249) | 0.084 (0.083 to 0.085) | 0.400 (0.398 to 0.401) | 0.114 (0.114 to 0.115) |
| Web feed | the place | 0.235 (0.234 to 0.246), 95 %: 0.246 | 0.225 (0.224 to 0.235), 95 %: 0.236 | 0.240 (0.237 to 0.249), 95 %: 0.249 | 0.085 (0.085 to 0.087), 95 %: 0.087 | 0.416 (0.404 to 0.421), 95 %: 0.422 | 0.113 (0.113 to 0.115), 95 %: 0.115 |
| Web feed | the place, by parts of a pixel | 0.251 (0.247 to 0.255), 95 %: 0.255 | 0.242 (0.236 to 0.246), 95 %: 0.247 | 0.254 (0.249 to 0.258), 95 %: 0.258 | 0.086 (0.084 to 0.088), 95 %: 0.090 | 0.416 (0.404 to 0.422), 95 %: 0.425 | 0.114 (0.113 to 0.116), 95 %: 0.116 |
| Web feed | what moves | 0.259 (0.246 to 0.264) | 0.248 (0.234 to 0.252) | 0.261 (0.247 to 0.267) | 0.087 (0.086 to 0.088) | 0.469 (0.400 to 0.474) | 0.124 (0.115 to 0.131) |
| Web feed | first frame | 0.310 (0.309 to 0.311) | 0.300 (0.299 to 0.300) | 0.312 (0.312 to 0.313) | 0.083 (0.083 to 0.084) | 0.399 (0.399 to 0.400) | 0.116 (0.115 to 0.116) |
| Web animations | nothing | 0.401 (0.399 to 0.406) | 0.481 (0.474 to 0.492) | 0.403 (0.403 to 0.411) | 0.213 (0.212 to 0.214) | 0.729 (0.725 to 0.730) | 0.289 (0.287 to 0.295) |
| Web animations | the place | 0.380 (0.227 to 0.394), 95 %: 0.395 | 0.485 (0.361 to 0.511), 95 %: 0.512 | 0.379 (0.225 to 0.397), 95 %: 0.399 | 0.223 (0.200 to 0.229), 95 %: 0.231 | 0.673 (0.517 to 0.717), 95 %: 0.729 | 0.293 (0.227 to 0.313), 95 %: 0.313 |
| Web animations | the place, by parts of a pixel | 0.526 (0.400 to 0.582), 95 %: 0.582 | 0.734 (0.581 to 0.742), 95 %: 0.743 | 0.524 (0.397 to 0.582), 95 %: 0.582 | 0.226 (0.183 to 0.229), 95 %: 0.229 | 0.679 (0.517 to 0.735), 95 %: 0.740 | 0.295 (0.211 to 0.315), 95 %: 0.315 |
| Web animations | what moves | 0.494 (0.398 to 0.581) | 0.554 (0.399 to 0.614) | 0.482 (0.396 to 0.568) | 0.386 (0.266 to 0.464) | 0.774 (0.738 to 0.907) | 0.326 (0.245 to 0.373) |
| Web animations | first frame | 0.431 (0.429 to 0.436) | 0.511 (0.506 to 0.512) | 0.428 (0.427 to 0.428) | 0.212 (0.211 to 0.213) | 0.726 (0.724 to 0.731) | 0.288 (0.286 to 0.294) |
| Web game | nothing | 0.399 (0.399 to 0.400) | 0.386 (0.386 to 0.387) | 0.398 (0.398 to 0.399) | 0.145 (0.144 to 0.146) | 0.604 (0.603 to 0.605) | 0.225 (0.225 to 0.226) |
| Web game | the place | 0.350 (0.184 to 0.401), 95 %: 0.409 | 0.367 (0.209 to 0.394), 95 %: 0.395 | 0.341 (0.185 to 0.401), 95 %: 0.406 | 0.255 (0.132 to 0.409), 95 %: 0.409 | 0.599 (0.366 to 0.610), 95 %: 0.610 | 0.225 (0.221 to 0.540), 95 %: 0.542 |
| Web game | the place, by parts of a pixel | 0.377 (0.188 to 0.429), 95 %: 0.430 | 0.373 (0.178 to 0.416), 95 %: 0.416 | 0.384 (0.190 to 0.432), 95 %: 0.432 | 0.836 (0.234 to 0.846), 95 %: 0.846 | 0.602 (0.369 to 0.617), 95 %: 0.617 | 0.553 (0.057 to 0.582), 95 %: 0.582 |
| Web game | what moves | 0.400 (0.397 to 0.406) | 0.388 (0.384 to 0.394) | 0.400 (0.396 to 0.407) | 0.145 (0.144 to 0.146) | 0.606 (0.604 to 0.607) | 0.583 (0.581 to 0.585) |
| Web game | first frame | 0.483 (0.483 to 0.488) | 0.471 (0.471 to 0.472) | 0.482 (0.482 to 0.484) | 0.842 (0.842 to 0.842) | 0.604 (0.602 to 0.608) | 0.580 (0.579 to 0.582) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.008 (0.008 to 0.011) | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.011) | 0.009 (0.009 to 0.010) | 0.009 (0.009 to 0.010) | 0.009 (0.009 to 0.010) |
| Nothing | the place | 0.008 (0.008 to 0.008), 95 %: 0.012 | 0.008 (0.008 to 0.008), 95 %: 0.011 | 0.008 (0.008 to 0.008), 95 %: 0.011 | 0.009 (0.009 to 0.009), 95 %: 0.024 | 0.009 (0.009 to 0.013), 95 %: 0.025 | 0.009 (0.009 to 0.009), 95 %: 0.017 |
| Nothing | all | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.008) | 0.008 (0.008 to 0.008) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.009) |
| Nothing | first frame | 0.008 (0.008 to 0.011) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.008) | 0.010 (0.009 to 0.011) | 0.010 (0.009 to 0.010) | 0.010 (0.009 to 0.010) |
| Dashboard | nothing | 0.060 (0.060 to 0.061) | 0.059 (0.058 to 0.059) | 0.065 (0.064 to 0.091) | 0.971 (0.970 to 1.018) | 0.383 (0.382 to 0.391) | 11.630 (11.595 to 11.706) |
| Dashboard | the place | 0.053 (0.049 to 0.057), 95 %: 0.068 | 0.050 (0.048 to 0.054), 95 %: 0.077 | 0.056 (0.052 to 0.062), 95 %: 0.099 | 0.680 (0.490 to 1.252), 95 %: 1.368 | 0.329 (0.210 to 0.391), 95 %: 0.422 | 8.021 (4.229 to 11.668), 95 %: 11.668 |
| Dashboard | all | 0.254 (0.251 to 0.267) | 0.254 (0.252 to 0.269) | 0.258 (0.255 to 0.275) | 9.582 (9.258 to 9.750) | 0.404 (0.401 to 0.500) | 11.624 (11.287 to 11.877) |
| Dashboard | first frame | 0.244 (0.241 to 0.259) | 0.246 (0.238 to 0.255) | 0.245 (0.243 to 0.253) | 9.773 (9.505 to 10.184) | 0.396 (0.395 to 0.408) | 11.647 (11.363 to 12.261) |
| List | nothing | 0.056 (0.053 to 0.084) | 0.054 (0.051 to 0.083) | 0.075 (0.072 to 0.110) | 0.310 (0.307 to 0.312) | 0.439 (0.431 to 0.444) | 0.499 (0.483 to 0.826) |
| List | the place | 0.055 (0.054 to 0.055), 95 %: 0.069 | 0.053 (0.053 to 0.053), 95 %: 0.080 | 0.073 (0.073 to 0.112), 95 %: 0.124 | 0.316 (0.315 to 0.518), 95 %: 0.539 | 0.451 (0.445 to 0.456), 95 %: 0.578 | 0.500 (0.486 to 0.786), 95 %: 0.816 |
| List | all | 0.146 (0.145 to 0.147) | 0.143 (0.142 to 0.144) | 0.164 (0.162 to 0.166) | 0.431 (0.428 to 0.439) | 0.459 (0.454 to 0.464) | 1.192 (1.162 to 1.696) |
| List | first frame | 0.152 (0.144 to 0.297) | 0.140 (0.131 to 0.148) | 0.165 (0.152 to 0.268) | 0.492 (0.452 to 0.778) | 0.589 (0.572 to 0.669) | 0.696 (0.665 to 1.057) |
| Icons | nothing | 0.199 (0.195 to 0.201) | 0.201 (0.195 to 0.204) | 0.221 (0.217 to 0.227) | 2.373 (2.345 to 2.401) | 3.824 (3.792 to 3.879) | 3.749 (3.727 to 3.802) |
| Icons | the place | 0.101 (0.084 to 0.115), 95 %: 0.190 | 0.098 (0.085 to 0.131), 95 %: 0.191 | 0.120 (0.104 to 0.121), 95 %: 0.210 | 1.118 (0.420 to 2.302), 95 %: 2.342 | 1.776 (0.576 to 3.689), 95 %: 3.718 | 2.355 (1.185 to 3.860), 95 %: 3.896 |
| Icons | all | 1.479 (1.439 to 1.635) | 1.399 (1.318 to 1.709) | 1.446 (1.384 to 1.702) | 2.390 (2.373 to 2.393) | 3.843 (3.798 to 3.848) | 18.295 (17.475 to 18.870) |
| Icons | first frame | 0.372 (0.367 to 0.374) | 0.370 (0.359 to 0.375) | 0.395 (0.379 to 0.551) | 2.387 (2.377 to 2.424) | 3.805 (3.712 to 5.484) | 3.792 (3.736 to 3.910) |
| Map | nothing | 0.271 (0.267 to 0.290) | 0.264 (0.264 to 0.285) | 0.278 (0.272 to 0.292) | 14.613 (13.690 to 14.744) | 1.869 (1.851 to 2.641) | 25.578 (25.195 to 26.079) |
| Map | the place | 0.374 (0.313 to 0.396), 95 %: 0.629 | 0.367 (0.299 to 0.392), 95 %: 0.636 | 0.390 (0.313 to 0.399), 95 %: 0.613 | 11.737 (6.737 to 15.480), 95 %: 44.846 | 1.902 (1.790 to 1.979), 95 %: 2.325 | 50.320 (41.066 to 50.384), 95 %: 52.249 |
| Map | all | 1.971 (1.689 to 2.044) | 1.883 (1.841 to 2.138) | 1.814 (1.773 to 2.023) | 47.413 (46.806 to 50.494) | 2.060 (1.942 to 2.729) | 54.357 (51.992 to 55.221) |
| Map | first frame | 2.248 (2.111 to 2.342) | 2.077 (1.931 to 2.194) | 2.165 (2.066 to 2.303) | 48.018 (46.754 to 49.712) | 2.005 (1.920 to 2.040) | 51.841 (51.110 to 52.681) |
| Moving shapes | nothing | 0.502 (0.500 to 0.505) | 0.501 (0.500 to 0.511) | 0.879 (0.876 to 0.888) | 5.947 (5.921 to 6.053) | 6.534 (6.504 to 6.699) | 11.020 (10.966 to 11.229) |
| Moving shapes | the place | 0.710 (0.708 to 0.733), 95 %: 0.878 | 0.709 (0.705 to 0.712), 95 %: 0.951 | 1.138 (1.081 to 1.150), 95 %: 1.716 | 6.460 (6.392 to 6.559), 95 %: 7.345 | 7.052 (7.027 to 7.171), 95 %: 7.536 | 11.540 (11.380 to 11.767), 95 %: 12.379 |
| Moving shapes | what moves | 1.275 (1.200 to 1.669) | 1.262 (1.237 to 1.290) | 1.653 (1.618 to 1.700) | 21.500 (21.279 to 22.058) | 7.430 (7.417 to 7.600) | 12.735 (12.624 to 12.982) |
| Moving shapes | first frame | 1.083 (1.069 to 1.125) | 1.043 (1.029 to 1.051) | 1.407 (1.395 to 1.542) | 6.025 (5.972 to 6.414) | 6.581 (6.576 to 6.694) | 11.055 (10.690 to 11.370) |
| Mixed shapes | what moves | 1.753 (1.711 to 1.782) | 1.782 (1.755 to 1.808) | 2.038 (2.022 to 2.104) | 26.131 (25.994 to 28.617) | 8.967 (8.946 to 8.989) | 15.362 (14.457 to 16.324) |
| Mixed, repeated ground | what moves | 1.781 (1.776 to 1.803) | 1.807 (1.805 to 1.906) | 2.096 (2.020 to 2.694) | 27.484 (25.394 to 35.944) | 9.048 (8.986 to 11.610) | 15.018 (14.634 to 15.900) |
| Mixed, clip by a path | what moves | 2.138 (2.118 to 2.148) | 2.145 (2.091 to 2.158) | 2.441 (2.366 to 2.489) | 30.101 (29.824 to 32.815) | 9.062 (8.985 to 9.090) | 15.992 (15.642 to 16.388) |
| Mixed, often a rare thing | what moves | 2.357 (2.331 to 2.377) | 2.360 (2.317 to 3.207) | 2.611 (2.590 to 2.637) | 30.689 (28.253 to 31.876) | 9.565 (9.521 to 9.618) | 16.385 (16.001 to 16.710) |
| Editor | nothing | 0.043 (0.042 to 0.043) | 0.041 (0.041 to 0.041) | 0.061 (0.060 to 0.065) | 0.353 (0.333 to 0.369) | 0.756 (0.727 to 1.116) | 0.736 (0.726 to 0.778) |
| Editor | the place | 0.045 (0.044 to 0.072), 95 %: 0.082 | 0.044 (0.043 to 0.044), 95 %: 0.059 | 0.062 (0.061 to 0.062), 95 %: 0.100 | 0.327 (0.323 to 0.334), 95 %: 0.377 | 0.735 (0.733 to 0.751), 95 %: 0.843 | 0.732 (0.728 to 0.742), 95 %: 0.821 |
| Editor | all | 0.600 (0.592 to 0.729) | 0.600 (0.596 to 0.604) | 0.617 (0.612 to 0.621) | 2.028 (1.756 to 2.158) | 2.748 (2.487 to 2.842) | 2.830 (2.505 to 3.354) |
| Editor | first frame | 0.185 (0.180 to 0.202) | 0.184 (0.176 to 0.278) | 0.202 (0.197 to 0.204) | 0.772 (0.764 to 0.805) | 1.169 (1.139 to 1.220) | 1.164 (1.151 to 1.779) |
| Page | nothing | 0.074 (0.072 to 0.077) | 0.072 (0.070 to 0.075) | 0.078 (0.077 to 0.089) | 0.331 (0.330 to 0.332) | 0.494 (0.488 to 0.509) | 0.497 (0.491 to 0.514) |
| Page | the place | 0.072 (0.072 to 0.074), 95 %: 0.100 | 0.071 (0.071 to 0.074), 95 %: 0.096 | 0.075 (0.073 to 0.077), 95 %: 0.103 | 0.311 (0.309 to 0.316), 95 %: 0.339 | 0.521 (0.469 to 0.525), 95 %: 0.577 | 0.521 (0.467 to 0.528), 95 %: 0.585 |
| Page | all | 1.564 (1.561 to 1.624) | 1.592 (1.565 to 1.790) | 1.582 (1.554 to 1.589) | 1.751 (1.712 to 1.761) | 2.158 (2.105 to 2.207) | 2.101 (2.055 to 2.136) |
| Page | first frame | 0.662 (0.640 to 0.672) | 0.645 (0.638 to 0.675) | 0.648 (0.633 to 1.008) | 1.329 (1.325 to 1.379) | 1.499 (1.477 to 1.545) | 1.489 (1.452 to 1.539) |
| Cut pictures | nothing | 0.463 (0.459 to 0.498) | 0.450 (0.447 to 0.748) | 0.568 (0.554 to 0.592) | 3.914 (3.819 to 3.964) | 1.417 (1.382 to 1.420) | 4.024 (3.970 to 4.044) |
| Cut pictures | the place | 0.491 (0.485 to 0.499), 95 %: 0.580 | 0.490 (0.480 to 0.840), 95 %: 0.891 | 0.584 (0.579 to 0.602), 95 %: 0.719 | 4.009 (3.993 to 4.241), 95 %: 4.679 | 1.581 (1.563 to 1.586), 95 %: 2.042 | 4.396 (4.121 to 4.797), 95 %: 4.955 |
| Cut pictures | all | 0.996 (0.920 to 1.535) | 0.988 (0.896 to 1.408) | 1.103 (1.025 to 1.184) | 4.214 (4.097 to 4.277) | 1.654 (1.496 to 2.389) | 5.701 (5.628 to 5.834) |
| Cut pictures | first frame | 0.751 (0.731 to 0.781) | 0.759 (0.737 to 1.159) | 0.833 (0.824 to 0.903) | 3.906 (3.836 to 4.437) | 1.422 (1.412 to 1.432) | 3.984 (3.953 to 4.148) |
| Fading rows | nothing | 0.072 (0.070 to 0.116) | 0.071 (0.071 to 0.114) | 0.100 (0.099 to 0.171) | 0.607 (0.602 to 1.105) | 1.086 (0.921 to 1.512) | 0.917 (0.903 to 1.204) |
| Fading rows | the place | 0.080 (0.078 to 0.130), 95 %: 0.166 | 0.079 (0.077 to 0.092), 95 %: 0.140 | 0.124 (0.106 to 0.178), 95 %: 0.212 | 0.611 (0.601 to 1.023), 95 %: 1.086 | 1.130 (0.964 to 1.508), 95 %: 9.056 | 0.993 (0.970 to 1.412), 95 %: 7.267 |
| Fading rows | all | 0.196 (0.192 to 0.288) | 0.199 (0.194 to 0.259) | 0.282 (0.222 to 0.324) | 0.613 (0.605 to 1.021) | 1.232 (1.078 to 1.422) | 2.531 (2.190 to 3.180) |
| Fading rows | first frame | 0.302 (0.214 to 0.354) | 0.264 (0.240 to 0.340) | 0.281 (0.262 to 0.409) | 0.892 (0.765 to 1.274) | 1.199 (1.194 to 1.751) | 1.114 (1.064 to 1.245) |
| Small groups | nothing | 0.107 (0.105 to 0.166) | 0.109 (0.104 to 0.149) | 0.129 (0.129 to 0.130) | 2.181 (2.141 to 2.784) | 2.404 (2.348 to 2.548) | 2.463 (2.416 to 2.503) |
| Small groups | the place | 0.165 (0.163 to 0.167), 95 %: 0.222 | 0.165 (0.161 to 0.167), 95 %: 0.222 | 0.185 (0.184 to 0.186), 95 %: 0.217 | 2.158 (2.146 to 2.320), 95 %: 2.732 | 2.428 (2.275 to 3.189), 95 %: 43.795 | 2.554 (2.491 to 5.779), 95 %: 46.590 |
| Small groups | all | 0.244 (0.238 to 0.289) | 0.242 (0.236 to 0.246) | 0.268 (0.261 to 0.270) | 2.140 (2.094 to 2.345) | 2.489 (2.337 to 3.535) | 3.979 (3.811 to 4.213) |
| Small groups | first frame | 0.149 (0.148 to 0.154) | 0.151 (0.149 to 0.280) | 0.173 (0.173 to 0.179) | 2.319 (2.163 to 3.424) | 2.344 (2.294 to 2.558) | 2.613 (2.403 to 3.057) |
| Nested layers | nothing | 0.031 (0.031 to 0.050) | 0.030 (0.030 to 0.030) | 0.032 (0.031 to 0.033) | 0.035 (0.035 to 0.035) | 0.041 (0.041 to 0.069) | 0.041 (0.041 to 0.042) |
| Nested layers | the place | 0.032 (0.032 to 0.049), 95 %: 0.093 | 0.031 (0.030 to 0.031), 95 %: 0.080 | 0.032 (0.032 to 0.033), 95 %: 0.080 | 0.035 (0.035 to 0.036), 95 %: 0.070 | 0.042 (0.041 to 0.072), 95 %: 0.112 | 0.041 (0.041 to 0.046), 95 %: 0.075 |
| Nested layers | all | 0.034 (0.034 to 0.051) | 0.032 (0.031 to 0.032) | 0.034 (0.034 to 0.035) | 0.037 (0.036 to 0.037) | 0.042 (0.042 to 0.043) | 0.042 (0.042 to 0.043) |
| Nested layers | first frame | 0.032 (0.031 to 0.041) | 0.031 (0.030 to 0.050) | 0.032 (0.031 to 0.051) | 0.036 (0.035 to 0.044) | 0.041 (0.041 to 0.057) | 0.041 (0.041 to 0.042) |
| Blended cards | nothing | 0.400 (0.395 to 0.404) | 0.396 (0.393 to 0.397) | 0.408 (0.405 to 0.422) | 0.891 (0.855 to 1.428) | 0.956 (0.935 to 1.233) | 1.205 (1.197 to 1.229) |
| Blended cards | the place | 0.416 (0.411 to 0.421), 95 %: 0.518 | 0.411 (0.411 to 0.421), 95 %: 0.568 | 0.428 (0.422 to 0.597), 95 %: 0.632 | 0.903 (0.899 to 0.916), 95 %: 1.452 | 0.953 (0.943 to 0.988), 95 %: 14.522 | 1.211 (1.192 to 1.232), 95 %: 15.212 |
| Blended cards | all | 0.459 (0.446 to 0.466) | 0.459 (0.450 to 0.462) | 0.466 (0.461 to 0.516) | 0.899 (0.895 to 0.933) | 0.933 (0.925 to 1.091) | 1.246 (1.223 to 1.310) |
| Blended cards | first frame | 0.446 (0.441 to 0.454) | 0.444 (0.441 to 0.449) | 0.453 (0.451 to 0.459) | 0.892 (0.882 to 0.919) | 0.994 (0.988 to 1.047) | 1.204 (1.195 to 1.387) |
| Shadows | nothing | 0.185 (0.183 to 0.185) | 0.185 (0.184 to 0.189) | 0.187 (0.186 to 0.190) | 0.310 (0.307 to 0.310) | 0.126 (0.125 to 0.126) | 0.126 (0.126 to 0.127) |
| Shadows | the place | 0.193 (0.192 to 0.313), 95 %: 0.318 | 0.192 (0.191 to 0.195), 95 %: 0.247 | 0.198 (0.195 to 0.201), 95 %: 0.280 | 0.315 (0.315 to 0.317), 95 %: 0.358 | 0.135 (0.134 to 0.135), 95 %: 0.154 | 0.135 (0.135 to 0.135), 95 %: 0.195 |
| Shadows | all | 0.183 (0.183 to 0.185) | 0.184 (0.182 to 0.186) | 0.187 (0.185 to 0.188) | 3.004 (2.402 to 3.105) | 0.126 (0.125 to 0.224) | 0.126 (0.125 to 0.126) |
| Shadows | first frame | 0.185 (0.183 to 0.186) | 0.186 (0.184 to 0.187) | 0.188 (0.187 to 0.188) | 0.311 (0.309 to 0.491) | 0.127 (0.126 to 0.127) | 0.126 (0.126 to 0.127) |
| Soft icons | nothing | 0.726 (0.719 to 0.875) | 0.702 (0.695 to 0.810) | 0.750 (0.727 to 1.151) | 7.102 (6.875 to 9.085) | 6.859 (6.321 to 7.740) | 6.773 (6.472 to 7.319) |
| Soft icons | the place | 0.770 (0.758 to 0.842), 95 %: 1.015 | 0.752 (0.738 to 0.760), 95 %: 1.066 | 0.776 (0.770 to 0.891), 95 %: 1.057 | 7.093 (6.794 to 7.382), 95 %: 8.569 | 6.344 (6.208 to 6.546), 95 %: 53.387 | 6.769 (6.460 to 10.784), 95 %: 49.564 |
| Soft icons | all | 0.909 (0.899 to 1.079) | 0.892 (0.886 to 0.984) | 0.954 (0.917 to 1.130) | 7.141 (6.832 to 7.537) | 6.758 (6.367 to 9.151) | 12.712 (10.679 to 15.966) |
| Soft icons | first frame | 0.803 (0.794 to 1.226) | 0.774 (0.764 to 0.910) | 0.808 (0.807 to 0.929) | 6.929 (6.630 to 9.605) | 6.551 (6.478 to 7.759) | 6.675 (6.490 to 9.831) |
| Blurred window | nothing | 0.094 (0.085 to 0.119) | 0.087 (0.082 to 0.091) | 0.092 (0.089 to 0.094) | 1.094 (1.044 to 1.103) | 0.437 (0.431 to 0.443) | 11.846 (11.802 to 12.180) |
| Blurred window | the place | 0.083 (0.069 to 0.086), 95 %: 0.144 | 0.083 (0.071 to 0.097), 95 %: 0.147 | 0.088 (0.073 to 0.095), 95 %: 0.155 | 0.921 (0.555 to 1.232), 95 %: 1.531 | 0.343 (0.246 to 0.448), 95 %: 0.652 | 9.103 (4.332 to 11.903), 95 %: 11.903 |
| Blurred window | all | 0.321 (0.306 to 0.330) | 0.322 (0.300 to 0.327) | 0.334 (0.324 to 0.391) | 9.859 (9.397 to 10.578) | 0.447 (0.444 to 0.452) | 11.866 (11.634 to 11.905) |
| Blurred window | first frame | 0.294 (0.291 to 0.309) | 0.303 (0.290 to 0.307) | 0.293 (0.285 to 0.325) | 9.769 (9.624 to 11.460) | 0.458 (0.457 to 0.482) | 11.573 (11.339 to 12.183) |
| Slanted blur | nothing | 0.093 (0.086 to 0.134) | 0.125 (0.084 to 0.136) | 0.126 (0.099 to 0.138) | 10.189 (9.930 to 10.308) | 0.461 (0.453 to 0.724) | 13.930 (13.655 to 14.950) |
| Slanted blur | the place | 0.108 (0.069 to 0.131), 95 %: 0.244 | 0.117 (0.106 to 0.123), 95 %: 0.275 | 0.096 (0.078 to 0.143), 95 %: 0.222 | 10.158 (6.720 to 12.417), 95 %: 12.417 | 0.487 (0.471 to 0.585), 95 %: 0.797 | 13.846 (9.438 to 16.921), 95 %: 16.921 |
| Slanted blur | all | 0.373 (0.310 to 0.395) | 0.352 (0.310 to 0.396) | 0.351 (0.316 to 0.399) | 10.407 (9.909 to 12.325) | 0.594 (0.460 to 0.745) | 15.272 (14.749 to 17.423) |
| Slanted blur | first frame | 0.377 (0.325 to 0.422) | 0.400 (0.316 to 0.419) | 0.412 (0.364 to 0.418) | 10.835 (9.653 to 12.534) | 0.483 (0.477 to 0.768) | 17.512 (14.562 to 19.289) |
| Glass cards | nothing | 0.150 (0.147 to 0.162) | 0.148 (0.143 to 0.199) | 0.153 (0.149 to 0.231) | 1.272 (1.269 to 1.289) | 0.632 (0.630 to 0.636) | 12.003 (11.947 to 12.443) |
| Glass cards | the place | 0.147 (0.121 to 0.176), 95 %: 0.263 | 0.140 (0.107 to 0.232), 95 %: 0.286 | 0.150 (0.121 to 0.180), 95 %: 0.269 | 1.119 (0.642 to 1.605), 95 %: 1.776 | 0.535 (0.417 to 0.648), 95 %: 0.774 | 8.384 (4.550 to 12.116), 95 %: 12.116 |
| Glass cards | all | 0.361 (0.334 to 0.396) | 0.347 (0.331 to 0.469) | 0.360 (0.340 to 0.385) | 9.742 (9.617 to 9.947) | 0.658 (0.653 to 0.663) | 12.053 (11.664 to 12.424) |
| Glass cards | first frame | 0.366 (0.332 to 0.373) | 0.345 (0.325 to 0.354) | 0.346 (0.342 to 0.360) | 9.918 (9.850 to 10.407) | 0.666 (0.661 to 0.673) | 11.552 (11.478 to 12.066) |
| Seamless map | nothing | 0.472 (0.464 to 0.576) | 0.525 (0.475 to 0.555) | 0.492 (0.485 to 0.612) | 13.969 (13.697 to 14.736) | 1.868 (1.862 to 1.895) | 25.520 (24.884 to 25.873) |
| Seamless map | the place | 1.716 (1.352 to 1.753), 95 %: 2.817 | 1.737 (1.336 to 1.747), 95 %: 3.281 | 1.730 (1.393 to 1.904), 95 %: 3.689 | 11.716 (6.622 to 14.247), 95 %: 45.092 | 1.909 (1.522 to 2.734), 95 %: 2.755 | 50.668 (42.077 to 51.098), 95 %: 52.230 |
| Seamless map | all | 3.337 (3.283 to 3.549) | 3.373 (3.322 to 3.408) | 3.469 (3.421 to 3.507) | 48.813 (47.277 to 50.025) | 2.039 (1.942 to 2.340) | 53.682 (50.767 to 55.386) |
| Seamless map | first frame | 3.507 (3.336 to 3.545) | 3.454 (3.305 to 3.605) | 3.621 (3.580 to 3.748) | 47.510 (45.590 to 50.702) | 1.972 (1.942 to 2.122) | 51.198 (50.750 to 52.278) |
| Web article | nothing | 0.035 (0.035 to 0.035) | 0.031 (0.031 to 0.031) | 0.036 (0.036 to 0.036) | 0.114 (0.114 to 0.115) | 0.268 (0.260 to 0.437) | 0.316 (0.306 to 0.316) |
| Web article | the place | 0.035 (0.035 to 0.037), 95 %: 0.046 | 0.031 (0.030 to 0.031), 95 %: 0.042 | 0.037 (0.037 to 0.038), 95 %: 0.055 | 0.122 (0.121 to 0.122), 95 %: 0.150 | 0.322 (0.306 to 0.331), 95 %: 0.426 | 0.342 (0.316 to 0.367), 95 %: 0.461 |
| Web article | the place, by parts of a pixel | 0.054 (0.053 to 0.055), 95 %: 0.071 | 0.050 (0.049 to 0.050), 95 %: 0.058 | 0.056 (0.055 to 0.056), 95 %: 0.065 | 0.239 (0.218 to 0.338), 95 %: 0.394 | 0.440 (0.411 to 0.481), 95 %: 0.705 | 0.442 (0.419 to 0.663), 95 %: 0.716 |
| Web article | what moves | 0.037 (0.036 to 0.056) | 0.032 (0.032 to 0.032) | 0.037 (0.037 to 0.037) | 0.134 (0.126 to 0.213) | 0.299 (0.275 to 0.419) | 0.294 (0.288 to 0.308) |
| Web article | first frame | 0.779 (0.758 to 0.848) | 0.760 (0.739 to 0.832) | 0.766 (0.754 to 0.782) | 0.272 (0.268 to 0.284) | 0.471 (0.466 to 0.667) | 0.487 (0.480 to 0.709) |
| Web shop | nothing | 0.082 (0.082 to 0.083) | 0.084 (0.081 to 0.093) | 0.087 (0.087 to 0.139) | 0.331 (0.328 to 0.342) | 0.519 (0.491 to 0.785) | 0.628 (0.625 to 0.658) |
| Web shop | the place | 0.131 (0.117 to 0.133), 95 %: 0.185 | 0.132 (0.113 to 0.139), 95 %: 0.237 | 0.141 (0.126 to 0.214), 95 %: 0.301 | 0.437 (0.410 to 0.606), 95 %: 0.644 | 0.646 (0.609 to 0.669), 95 %: 1.076 | 0.726 (0.692 to 0.761), 95 %: 0.860 |
| Web shop | the place, by parts of a pixel | 0.177 (0.157 to 0.203), 95 %: 0.285 | 0.170 (0.134 to 0.208), 95 %: 0.361 | 0.178 (0.167 to 0.208), 95 %: 0.247 | 0.660 (0.600 to 0.697), 95 %: 0.963 | 0.852 (0.741 to 0.891), 95 %: 1.074 | 0.934 (0.859 to 0.983), 95 %: 1.174 |
| Web shop | what moves | 0.106 (0.103 to 0.114) | 0.119 (0.104 to 0.128) | 0.115 (0.109 to 0.179) | 0.399 (0.378 to 0.627) | 0.590 (0.584 to 0.599) | 0.706 (0.682 to 0.723) |
| Web shop | first frame | 1.512 (1.497 to 1.618) | 1.421 (1.339 to 1.500) | 1.500 (1.361 to 1.515) | 0.556 (0.551 to 0.781) | 0.740 (0.734 to 0.755) | 0.878 (0.863 to 0.883) |
| Web tables | nothing | 0.076 (0.075 to 0.110) | 0.076 (0.072 to 0.083) | 0.087 (0.086 to 0.092) | 1.143 (1.131 to 1.149) | 0.975 (0.958 to 0.982) | 2.022 (1.995 to 2.026) |
| Web tables | the place | 0.089 (0.088 to 0.091), 95 %: 0.142 | 0.092 (0.088 to 0.095), 95 %: 0.182 | 0.100 (0.100 to 0.102), 95 %: 0.149 | 1.202 (1.163 to 1.216), 95 %: 1.487 | 0.927 (0.927 to 0.964), 95 %: 1.393 | 2.085 (2.024 to 2.113), 95 %: 2.625 |
| Web tables | the place, by parts of a pixel | 0.148 (0.148 to 0.151), 95 %: 0.261 | 0.147 (0.146 to 0.153), 95 %: 0.275 | 0.161 (0.159 to 0.163), 95 %: 0.188 | 1.484 (1.472 to 1.497), 95 %: 1.908 | 1.273 (1.205 to 1.636), 95 %: 1.834 | 2.316 (2.287 to 3.115), 95 %: 3.137 |
| Web tables | what moves | 0.130 (0.126 to 0.131) | 0.131 (0.126 to 0.151) | 0.142 (0.139 to 0.144) | 1.343 (1.312 to 1.360) | 0.933 (0.901 to 0.962) | 2.041 (2.020 to 2.065) |
| Web tables | first frame | 0.370 (0.361 to 0.442) | 0.366 (0.344 to 0.367) | 0.387 (0.383 to 0.463) | 1.775 (1.746 to 1.800) | 1.251 (1.245 to 1.268) | 2.325 (2.269 to 3.129) |
| Web feed | nothing | 0.085 (0.085 to 0.087) | 0.084 (0.083 to 0.084) | 0.087 (0.087 to 0.089) | 0.274 (0.272 to 0.277) | 0.430 (0.405 to 0.657) | 0.549 (0.523 to 0.823) |
| Web feed | the place | 0.077 (0.074 to 0.079), 95 %: 0.113 | 0.078 (0.073 to 0.084), 95 %: 0.128 | 0.080 (0.077 to 0.084), 95 %: 0.122 | 0.232 (0.230 to 0.235), 95 %: 0.322 | 0.385 (0.357 to 0.407), 95 %: 0.531 | 0.497 (0.477 to 0.632), 95 %: 0.750 |
| Web feed | the place, by parts of a pixel | 0.093 (0.086 to 0.156), 95 %: 0.187 | 0.089 (0.085 to 0.090), 95 %: 0.125 | 0.094 (0.088 to 0.106), 95 %: 0.163 | 0.292 (0.283 to 0.304), 95 %: 0.405 | 0.459 (0.440 to 0.495), 95 %: 0.695 | 0.561 (0.555 to 0.622), 95 %: 0.678 |
| Web feed | what moves | 0.101 (0.097 to 0.102) | 0.099 (0.099 to 0.102) | 0.108 (0.103 to 0.112) | 0.296 (0.294 to 0.303) | 0.438 (0.425 to 0.461) | 0.557 (0.549 to 0.558) |
| Web feed | first frame | 0.688 (0.675 to 0.689) | 0.673 (0.663 to 0.685) | 0.683 (0.675 to 0.686) | 0.479 (0.471 to 0.481) | 0.629 (0.624 to 0.633) | 0.764 (0.759 to 0.787) |
| Web animations | nothing | 0.095 (0.090 to 0.097) | 0.090 (0.086 to 0.131) | 0.098 (0.093 to 0.102) | 0.288 (0.287 to 0.290) | 0.407 (0.395 to 0.415) | 0.937 (0.933 to 0.963) |
| Web animations | the place | 0.102 (0.092 to 0.125), 95 %: 0.240 | 0.105 (0.095 to 0.147), 95 %: 0.258 | 0.107 (0.102 to 0.161), 95 %: 0.244 | 0.317 (0.288 to 0.323), 95 %: 0.422 | 0.398 (0.301 to 0.446), 95 %: 0.700 | 1.034 (0.742 to 1.064), 95 %: 1.346 |
| Web animations | the place, by parts of a pixel | 0.213 (0.161 to 0.251), 95 %: 0.420 | 0.206 (0.164 to 0.236), 95 %: 0.427 | 0.208 (0.155 to 0.270), 95 %: 0.438 | 0.434 (0.374 to 0.449), 95 %: 0.657 | 0.504 (0.435 to 0.555), 95 %: 1.079 | 1.192 (0.834 to 1.393), 95 %: 1.771 |
| Web animations | what moves | 0.346 (0.316 to 0.370) | 0.351 (0.311 to 0.366) | 0.362 (0.321 to 0.369) | 1.497 (1.045 to 2.800) | 1.241 (0.977 to 2.477) | 2.233 (2.100 to 3.339) |
| Web animations | first frame | 0.178 (0.157 to 0.242) | 0.156 (0.149 to 0.163) | 0.172 (0.166 to 0.177) | 0.423 (0.417 to 0.426) | 0.554 (0.519 to 0.562) | 1.133 (1.125 to 1.141) |
| Web game | nothing | 0.129 (0.126 to 0.133) | 0.127 (0.126 to 0.128) | 0.139 (0.138 to 0.188) | 0.503 (0.500 to 0.506) | 0.732 (0.707 to 1.115) | 0.744 (0.701 to 1.139) |
| Web game | the place | 0.145 (0.117 to 0.162), 95 %: 0.248 | 0.142 (0.121 to 0.226), 95 %: 0.257 | 0.133 (0.123 to 0.161), 95 %: 0.277 | 0.530 (0.256 to 1.111), 95 %: 1.202 | 0.533 (0.255 to 1.170), 95 %: 1.170 | 1.185 (0.239 to 1.700), 95 %: 1.794 |
| Web game | the place, by parts of a pixel | 0.222 (0.146 to 0.249), 95 %: 0.385 | 0.202 (0.150 to 0.255), 95 %: 0.407 | 0.214 (0.150 to 0.268), 95 %: 0.447 | 0.851 (0.190 to 2.491), 95 %: 2.794 | 0.592 (0.275 to 1.294), 95 %: 1.294 | 1.363 (0.260 to 2.428), 95 %: 2.322 |
| Web game | what moves | 0.149 (0.148 to 0.150) | 0.147 (0.147 to 0.148) | 0.158 (0.157 to 0.161) | 0.552 (0.547 to 0.571) | 0.777 (0.765 to 1.167) | 1.934 (1.898 to 2.441) |
| Web game | first frame | 0.644 (0.565 to 0.771) | 0.567 (0.561 to 0.641) | 0.580 (0.572 to 0.636) | 2.385 (2.353 to 2.431) | 0.897 (0.893 to 0.918) | 1.937 (1.918 to 1.945) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.70, 0.00 % | 13.37, 0.00 % | 13.37, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.56, 0.00 % | 14.28, 0.00 % | 14.28, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.84, 0.00 % | 13.59, 0.00 % | 13.59, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.06, 0.00 % | 0.09, 0.00 % | 0.08, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.06, 0.00 % | 0.12, 0.00 % | 0.11, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.35, 0.00 % | 3.32, 0.01 % | 3.37, 0.04 % | 3.31, 0.01 % |
| List | 0.00, 0.00 % | 0.37, 0.00 % | 0.37, 0.00 % | 0.48, 0.00 % | 0.37, 0.00 % |
| Icons | 0.00, 0.00 % | 0.98, 0.00 % | 1.17, 0.19 % | 1.17, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.14, 0.00 % | 0.22, 0.00 % | 0.42, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.73, 0.00 % | 3.75, 0.13 % | 3.89, 0.14 % | 3.71, 0.02 % |
| Mixed shapes | 0.00, 0.00 % | 2.85, 0.00 % | 3.02, 0.02 % | 2.94, 0.02 % | 2.95, 0.00 % |
| Mixed, repeated ground | 0.00, 0.00 % | 2.12, 0.00 % | 2.36, 0.01 % | 2.34, 0.01 % | 2.31, 0.00 % |
| Mixed, clip by a path | 0.00, 0.00 % | 2.84, 0.00 % | 3.01, 0.02 % | 2.93, 0.02 % | 2.94, 0.00 % |
| Mixed, often a rare thing | 0.00, 0.00 % | 2.81, 0.02 % | 3.00, 0.04 % | 2.92, 0.02 % | 2.93, 0.02 % |
| Editor | 0.00, 0.00 % | 0.22, 0.00 % | 0.91, 0.21 % | 0.91, 0.21 % | 0.91, 0.21 % |
| Page | 0.00, 0.00 % | 0.51, 0.00 % | 12.55, 7.30 % | 12.55, 7.30 % | 12.55, 7.30 % |
| Cut pictures | 0.00, 0.00 % | 0.16, 0.00 % | 0.23, 0.01 % | 0.24, 0.01 % | 0.18, 0.00 % |
| Fading rows | 0.00, 0.00 % | 8.15, 0.00 % | 8.17, 0.01 % | 8.17, 0.01 % | 8.17, 0.00 % |
| Small groups | 0.00, 0.00 % | 2.59, 0.00 % | 2.59, 0.00 % | 2.59, 0.00 % | 2.59, 0.00 % |
| Nested layers | 0.00, 0.00 % | 11.59, 0.00 % | 11.85, 0.00 % | 11.85, 0.00 % | 11.85, 0.00 % |
| Blended cards | 0.00, 0.00 % | 3.77, 0.26 % | 3.77, 0.68 % | 3.77, 0.68 % | 3.77, 0.67 % |
| Shadows | 0.00, 0.00 % | 1.76, 0.00 % | 1.86, 0.00 % | 1.72, 0.00 % | 1.72, 0.00 % |
| Soft icons | 0.00, 0.00 % | 1.08, 0.00 % | 1.07, 0.00 % | 1.07, 0.00 % | 1.07, 0.00 % |
| Blurred window | 0.00, 0.00 % | 7.54, 0.00 % | 7.64, 0.00 % | 7.63, 0.00 % | 7.59, 0.00 % |
| Slanted blur | 0.00, 0.00 % | 7.20, 0.00 % | 7.20, 0.00 % | 7.21, 0.00 % | 7.19, 0.00 % |
| Glass cards | 0.00, 0.00 % | 3.43, 0.00 % | 3.45, 0.01 % | 3.47, 0.02 % | 3.43, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |
| Web article | 0.00, 0.00 % | 0.09, 0.00 % | 0.58, 0.20 % | 0.58, 0.20 % | 0.58, 0.20 % |
| Web shop | 0.00, 0.00 % | 1.40, 0.03 % | 1.73, 0.20 % | 1.72, 0.20 % | 1.72, 0.20 % |
| Web tables | 0.00, 0.00 % | 0.55, 0.00 % | 1.17, 0.36 % | 1.17, 0.36 % | 1.16, 0.36 % |
| Web feed | 0.00, 0.00 % | 0.18, 0.00 % | 0.42, 0.15 % | 0.42, 0.15 % | 0.42, 0.15 % |
| Web animations | 0.00, 0.00 % | 10.82, 1.42 % | 11.06, 1.40 % | 11.05, 1.40 % | 11.05, 1.40 % |
| Web game | 0.00, 0.00 % | 2.25, 0.01 % | 2.59, 0.20 % | 2.60, 0.20 % | 2.60, 0.20 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.196 | 0.379 | 0.444 | 2.268 | 1 | 0 |
| Map | seamless | 2.170 | 2.218 | 0.522 | 3.123 | 2 | 180369 |
| OneCell | none | 0.103 | 0.067 | 0.510 | 0.509 | 1 | 0 |
| OneCell | seamless | 36.161 | 35.809 | 1.188 | 5.303 | 2 | 10000 |
| Front | none | 0.295 | 0.280 | 1.042 | 1.020 | 1 | 0 |
| Front | seamless | 3.926 | 3.769 | 2.142 | 10.573 | 2 | 208959 |
| FrontOpaque | none | 0.077 | 0.075 | 1.040 | 1.062 | 1 | 0 |
| FrontOpaque | seamless | 0.211 | 0.416 | 1.968 | 9.928 | 2 | 3809 |
| Lines | none | 0.345 | 0.328 | 0.123 | 0.116 | 1 | 0 |
| Lines | seamless | 6.444 | 6.114 | 0.389 | 2.298 | 2 | 267728 |
| Images | none | 0.252 | 0.432 | 0.082 | 0.110 | 1 | 0 |
| Images | seamless | 0.681 | 0.918 | 0.153 | 0.336 | 2 | 37303 |
| ManyLarge | none | 31.011 | 29.338 | 0.039 | 0.042 | 1 | 0 |
| ManyLarge | seamless | 149.723 | 143.220 | 0.143 | 0.745 | 2 | 28800 |

### The creation of the pipelines

NVIDIA GeForce RTX 4070, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 7.3 (6.3-9.1) | 0.1 (0.1-0.2) | 0.2 (0.2-0.6) |
| gradient | 6.6 (6.2-8.1) | 0.3 (0.2-0.3) | 0.3 (0.2-0.4) |
| image | 7.3 (6.3-8.5) | 0.4 (0.3-0.7) | 0.4 (0.3-0.7) |
| clip by a path | 3.6 (3.3-3.8) | 1.1 (0.7-1.7) | 1.1 (0.7-1.7) |
| all three | 3.7 (3.4-4.1) | 1.6 (1.3-1.9) | 1.6 (1.3-1.9) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 6.0 (5.6-6.3) | 6.8 (6.5-7.2) |
| only colors, same device | 1.1 (1.0-1.3) | 1.2 (1.1-1.6) |
| gradient, new device | 5.8 (5.6-8.2) | 6.6 (6.4-9.0) |
| gradient, same device | 1.2 (0.9-1.3) | 1.2 (1.0-3.6) |
| image, new device | 6.4 (6.3-8.3) | 7.8 (7.7-9.7) |
| image, same device | 1.0 (1.0-1.5) | 1.1 (1.1-1.7) |
| clip by a path, new device | 11.5 (9.8-13.5) | 12.2 (10.6-15.0) |
| clip by a path, same device | 1.3 (1.3-1.7) | 1.5 (1.5-4.2) |
| all three, new device | 12.2 (10.6-13.6) | 13.5 (11.8-14.9) |
| all three, same device | 1.7 (1.4-2.1) | 1.7 (1.5-2.4) |

## How long it took

- **The processor:** 47.8 minutes. In seconds: Animation 97, BitmapColor 112, Codec 401, Color 97, Flatten 66, Frame 59, GlyphPainting 49, GradientGamut 75, GradientPieces 352, HitTest 93, LongLine 46, Matrix 70, NewGradients 66, Paint 49, PlaneSpace 48, Point 50, PointKernel 183, Recording 49, Rect 56, ShortRun 45, Stroke 190, StrokeView 70, SvgPath 78, TextAnalysis 84, TextLayout 98, TextShaping 62, Tile 97, Video 82, VisibleImages 48
- **NVIDIA GeForce RTX 4070:** 19.0 minutes. In seconds: Clock 6, "XenoAtom, no depth" 1, "XenoAtom, sRGB numbers" 2, "Skia Ganesh" 2, "Skia Graphite, 4 samples" 1, "Skia Graphite, exact edges" 2, Layers 147, Nothing 25, Dashboard 28, List 27, Icons 27, Map 44, "Moving shapes" 30, "Mixed shapes" 12, "Mixed, repeated ground" 11, "Mixed, clip by a path" 12, "Mixed, often a rare thing" 12, Editor 27, Page 27, "Cut pictures" 26, "Fading rows" 30, "Small groups" 71, "Nested layers" 25, "Blended cards" 35, Shadows 26, "Soft icons" 100, "Blurred window" 28, "Slanted blur" 30, "Glass cards" 28, "Seamless map" 45, "Web article" 32, "Web shop" 32, "Web tables" 32, "Web feed" 32, "Web animations" 32, "Web game" 32, "Seamless layers" 34, Pipelines 29
