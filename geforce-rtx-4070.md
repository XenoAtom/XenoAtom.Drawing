# AMD Ryzen 9 9950X

- Processor: AMD Ryzen 9 9950X
- GPU 0: NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0
- GPU 1: AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver AMD proprietary driver 2026.04.17 (AMD proprietary shader compiler), Vulkan 1.4.315.0, which is not measured. To choose it: --adapter 1
- GPU 2: AMD Radeon RX 7600 XT, a GPU with memory of its own, driver AMD proprietary driver 2026.04.17 (LLPC), Vulkan 1.4.315.0, which is not measured. To choose it: --adapter 2

What other programs used meanwhile:

- The processor: 0.7 cores of the processor (msedgewebview2 0.2, MsMpEng 0.1, alta 0.1). The process System of Windows used 0.1 cores
- NVIDIA GeForce RTX 4070: 0.6 cores of the processor (msedgewebview2 0.2, alta 0.1, MsMpEng 0.1) and 0.3 % of this GPU (msedgewebview2 0.3 %). The process System of Windows used 0.1 cores and 0.5 %

Written by `dotnet run -c Release -- all` on 2026-12-30. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.

## The computer

- BenchmarkDotNet v0.16.0-preview.2, Windows 11 (10.0.26300.10251)
- AMD Ryzen 9 9950X 4.29GHz, 1 CPU, 32 logical and 16 physical cores
- Memory: 61.64 GB Total, 40.18 GB Available
- .NET SDK 11.0.101
- .NET 11.0.1, SkiaSharp 4.159.0, XenoAtom.Graphics 1.4.0
- Skia: on Vulkan, with the device and the queue of ours
- Commit: 5f237478d802cf841a7bca6279c386b045216ba0

## The processor

One thread, except where a benchmark says something else.

### Animation

| Method             | Job         | Categories  | Mean       | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------- |------------ |------------ |-----------:|----------:|----------:|------:|--------:|----------:|------------:|
| PlayPhotoGif       | All vectors | GIF, photo  | 3,075.6 μs | 201.62 μs | 133.36 μs |  0.89 |    0.04 |  35.45 KB |       15.44 |
| PlayPhotoGif_Skia  | All vectors | GIF, photo  | 3,456.8 μs |  56.87 μs |  29.74 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoGif       | No AVX-512  | GIF, photo  | 3,003.0 μs |  49.36 μs |  32.65 μs |  0.86 |    0.02 |  35.45 KB |       15.44 |
| PlayPhotoGif_Skia  | No AVX-512  | GIF, photo  | 3,496.3 μs | 102.86 μs |  68.03 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoGif       | No AVX2     | GIF, photo  | 3,198.0 μs |  88.52 μs |  52.67 μs |  0.89 |    0.05 |  35.45 KB |       15.44 |
| PlayPhotoGif_Skia  | No AVX2     | GIF, photo  | 3,594.9 μs | 340.00 μs | 224.89 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | All vectors | GIF, window |   328.9 μs |  29.87 μs |  15.62 μs |  1.21 |    0.06 |  35.45 KB |       15.44 |
| PlayWindowGif_Skia | All vectors | GIF, window |   271.9 μs |   6.62 μs |   3.46 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | No AVX-512  | GIF, window |   289.9 μs |   5.53 μs |   2.89 μs |  1.08 |    0.01 |  35.45 KB |       15.44 |
| PlayWindowGif_Skia | No AVX-512  | GIF, window |   269.4 μs |   3.71 μs |   1.94 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowGif      | No AVX2     | GIF, window |   339.1 μs |  15.08 μs |   8.97 μs |  1.21 |    0.10 |  35.45 KB |       15.44 |
| PlayWindowGif_Skia | No AVX2     | GIF, window |   281.8 μs |  43.65 μs |  25.98 μs |  1.00 |    0.00 |    2.3 KB |        1.00 |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | All vectors | PNG, photo  | 7,496.8 μs | 345.67 μs | 205.70 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | No AVX-512  | PNG, photo  | 7,511.3 μs | 134.28 μs |  70.23 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayPhotoPng       | No AVX2     | PNG, photo  | 7,852.1 μs | 600.01 μs | 396.87 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | All vectors | PNG, window |   331.1 μs |   3.12 μs |   1.63 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | No AVX-512  | PNG, window |   362.3 μs |  20.91 μs |  12.44 μs |     ? |       ? |   3.52 KB |           ? |
|                    |             |             |            |           |           |       |         |           |             |
| PlayWindowPng      | No AVX2     | PNG, window |   374.1 μs |  27.94 μs |  14.61 μs |     ? |       ? |   3.52 KB |           ? |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### BitmapColor

| Method          | Job         | Categories       | Mean        | Error       | StdDev      | Ratio | RatioSD | Allocated  | Alloc Ratio |
|---------------- |------------ |----------------- |------------:|------------:|------------:|------:|--------:|-----------:|------------:|
| DecodeJpeg      | All vectors | JPEG, Display P3 |  7,098.8 μs |   643.19 μs |   382.75 μs |  0.43 |    0.04 | 11206105 B |    4,607.77 |
| DecodeJpeg_Skia | All vectors | JPEG, Display P3 | 16,453.3 μs | 1,936.70 μs | 1,281.01 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| DecodeJpeg      | No AVX-512  | JPEG, Display P3 |  9,264.7 μs |   860.46 μs |   569.14 μs |  0.61 |    0.04 | 11205464 B |    4,607.51 |
| DecodeJpeg_Skia | No AVX-512  | JPEG, Display P3 | 15,292.2 μs |   181.66 μs |    95.01 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| DecodeJpeg      | No AVX2     | JPEG, Display P3 | 10,156.1 μs |    89.78 μs |    46.96 μs |  0.66 |    0.01 | 11205464 B |    4,607.51 |
| DecodeJpeg_Skia | No AVX2     | JPEG, Display P3 | 15,395.9 μs |   308.33 μs |   161.26 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| SwapRedBlue     | All vectors | Red and blue     |    837.1 μs |    60.97 μs |    36.28 μs |     ? |       ? | 11182411 B |           ? |
|                 |             |                  |             |             |             |       |         |            |             |
| SwapRedBlue     | No AVX-512  | Red and blue     |    803.7 μs |    36.51 μs |    19.09 μs |     ? |       ? | 11182411 B |           ? |
|                 |             |                  |             |             |             |       |         |            |             |
| SwapRedBlue     | No AVX2     | Red and blue     |    880.1 μs |   108.14 μs |    71.53 μs |     ? |       ? | 11182411 B |           ? |
|                 |             |                  |             |             |             |       |         |            |             |
| ToLinear        | All vectors | To linear light  |  3,332.9 μs |    70.92 μs |    37.09 μs |  0.24 |    0.01 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | All vectors | To linear light  | 13,815.8 μs |   702.00 μs |   367.16 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| ToLinear        | No AVX-512  | To linear light  |  3,533.9 μs |   236.20 μs |   140.56 μs |  0.23 |    0.02 | 22364535 B |   99,841.67 |
| ToLinear_Skia   | No AVX-512  | To linear light  | 15,356.1 μs | 1,951.44 μs | 1,290.75 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| ToLinear        | No AVX2     | To linear light  |  4,958.8 μs |   489.46 μs |   323.75 μs |  0.37 |    0.02 | 22364506 B |   99,841.54 |
| ToLinear_Skia   | No AVX2     | To linear light  | 13,463.2 μs |   300.76 μs |   157.30 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| ToSrgb          | All vectors | To sRGB          |  3,035.8 μs |   755.05 μs |   449.32 μs |  0.22 |    0.03 | 11182387 B |   49,921.37 |
| ToSrgb_Skia     | All vectors | To sRGB          | 13,917.8 μs |   382.66 μs |   227.71 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| ToSrgb          | No AVX-512  | To sRGB          |  4,593.0 μs |   137.68 μs |    81.93 μs |  0.33 |    0.01 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | No AVX-512  | To sRGB          | 13,777.6 μs |    87.49 μs |    57.87 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |             |             |       |         |            |             |
| ToSrgb          | No AVX2     | To sRGB          |  5,830.5 μs |   310.01 μs |   205.05 μs |  0.42 |    0.01 | 11182368 B |   49,921.29 |
| ToSrgb_Skia     | No AVX2     | To sRGB          | 13,843.8 μs |   183.23 μs |    95.83 μs |  1.00 |    0.00 |      224 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Codec

| Method                 | Job         | Categories                       | Mean       | Error      | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|----------------------- |------------ |--------------------------------- |-----------:|-----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg             | All vectors | Decode JPEG                      |   3.023 ms |  0.0779 ms | 0.0515 ms |  0.33 |    0.01 | 11203460 B |    4,606.69 |
| DecodeJpeg_Skia        | All vectors | Decode JPEG                      |   9.116 ms |  0.1577 ms | 0.0825 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | All vectors | Decode JPEG                      |   1.907 ms |  0.1169 ms | 0.0773 ms |  0.21 |    0.01 |   721696 B |      296.75 |
| DecodeJpeg_InParts     | All vectors | Decode JPEG                      |   2.949 ms |  0.0151 ms | 0.0100 ms |  0.32 |    0.00 |    21424 B |        8.81 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeJpeg             | No AVX-512  | Decode JPEG                      |   3.086 ms |  0.1051 ms | 0.0695 ms |  0.34 |    0.01 | 11203460 B |    4,606.69 |
| DecodeJpeg_Skia        | No AVX-512  | Decode JPEG                      |   9.065 ms |  0.0739 ms | 0.0387 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | No AVX-512  | Decode JPEG                      |   1.892 ms |  0.0116 ms | 0.0061 ms |  0.21 |    0.00 |   721696 B |      296.75 |
| DecodeJpeg_InParts     | No AVX-512  | Decode JPEG                      |   3.116 ms |  0.2334 ms | 0.1544 ms |  0.34 |    0.02 |    21424 B |        8.81 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeJpeg             | No AVX2     | Decode JPEG                      |   4.086 ms |  0.0585 ms | 0.0306 ms |  0.44 |    0.02 | 11203450 B |    4,606.68 |
| DecodeJpeg_Skia        | No AVX2     | Decode JPEG                      |   9.412 ms |  0.7343 ms | 0.4857 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter     | No AVX2     | Decode JPEG                      |   1.969 ms |  0.0748 ms | 0.0445 ms |  0.21 |    0.01 |   721696 B |      296.75 |
| DecodeJpeg_InParts     | No AVX2     | Decode JPEG                      |   4.362 ms |  0.2448 ms | 0.1619 ms |  0.46 |    0.03 |    21424 B |        8.81 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | All vectors | Decode PNG, photo                |   9.078 ms |  0.1915 ms | 0.1139 ms |  0.60 |    0.02 | 11183056 B |    4,598.30 |
| DecodePhotoPng_InParts | All vectors | Decode PNG, photo                |   9.461 ms |  0.0410 ms | 0.0214 ms |  0.63 |    0.02 |     1224 B |        0.50 |
| DecodePhotoPng_Skia    | All vectors | Decode PNG, photo                |  15.071 ms |  0.7575 ms | 0.5010 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | No AVX-512  | Decode PNG, photo                |   9.141 ms |  0.0399 ms | 0.0209 ms |  0.62 |    0.01 | 11183056 B |    4,598.30 |
| DecodePhotoPng_InParts | No AVX-512  | Decode PNG, photo                |   9.606 ms |  0.2248 ms | 0.1338 ms |  0.65 |    0.01 |     1224 B |        0.50 |
| DecodePhotoPng_Skia    | No AVX-512  | Decode PNG, photo                |  14.835 ms |  0.2456 ms | 0.1462 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoPng         | No AVX2     | Decode PNG, photo                |   9.053 ms |  0.0928 ms | 0.0485 ms |  0.62 |    0.00 | 11183056 B |    4,598.30 |
| DecodePhotoPng_InParts | No AVX2     | Decode PNG, photo                |   9.593 ms |  0.2875 ms | 0.1504 ms |  0.65 |    0.01 |     1224 B |        0.50 |
| DecodePhotoPng_Skia    | No AVX2     | Decode PNG, photo                |  14.669 ms |  0.0700 ms | 0.0366 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | All vectors | Decode PNG, window               |   2.057 ms |  0.0512 ms | 0.0305 ms |  0.64 |    0.01 | 11183212 B |    4,598.36 |
| DecodeWindowPng_Skia   | All vectors | Decode PNG, window               |   3.195 ms |  0.1019 ms | 0.0533 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | No AVX-512  | Decode PNG, window               |   2.150 ms |  0.1357 ms | 0.0898 ms |  0.66 |    0.04 | 11183212 B |    4,598.36 |
| DecodeWindowPng_Skia   | No AVX-512  | Decode PNG, window               |   3.253 ms |  0.2231 ms | 0.1328 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowPng        | No AVX2     | Decode PNG, window               |   2.123 ms |  0.0756 ms | 0.0450 ms |  0.66 |    0.03 | 11183212 B |    4,598.36 |
| DecodeWindowPng_Skia   | No AVX2     | Decode PNG, window               |   3.241 ms |  0.1955 ms | 0.1293 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | All vectors | Decode WebP                      |   6.497 ms |  0.0616 ms | 0.0322 ms |  0.91 |    0.08 | 11187899 B |    4,600.29 |
| DecodeWebP_InParts     | All vectors | Decode WebP                      |   6.408 ms |  0.0375 ms | 0.0196 ms |  0.90 |    0.08 |     5400 B |        2.22 |
| DecodeWebP_Skia        | All vectors | Decode WebP                      |   7.168 ms |  1.0084 ms | 0.6670 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | No AVX-512  | Decode WebP                      |   6.549 ms |  0.2989 ms | 0.1977 ms |  0.96 |    0.04 | 11187899 B |    4,600.29 |
| DecodeWebP_InParts     | No AVX-512  | Decode WebP                      |   6.490 ms |  0.3067 ms | 0.1825 ms |  0.95 |    0.04 |     5400 B |        2.22 |
| DecodeWebP_Skia        | No AVX-512  | Decode WebP                      |   6.840 ms |  0.3520 ms | 0.2095 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWebP             | No AVX2     | Decode WebP                      |   6.744 ms |  0.1161 ms | 0.0691 ms |  0.93 |    0.06 | 11187899 B |    4,600.29 |
| DecodeWebP_InParts     | No AVX2     | Decode WebP                      |   6.641 ms |  0.2005 ms | 0.1049 ms |  0.91 |    0.06 |     5400 B |        2.22 |
| DecodeWebP_Skia        | No AVX2     | Decode WebP                      |   7.308 ms |  0.9305 ms | 0.5537 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | All vectors | Decode WebP without loss, photo  |  27.093 ms |  0.4870 ms | 0.3221 ms |  0.98 |    0.01 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | All vectors | Decode WebP without loss, photo  |  27.755 ms |  0.3925 ms | 0.2335 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | No AVX-512  | Decode WebP without loss, photo  |  27.144 ms |  0.4804 ms | 0.2859 ms |  0.99 |    0.01 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | No AVX-512  | Decode WebP without loss, photo  |  27.437 ms |  0.0734 ms | 0.0384 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodePhotoWebP        | No AVX2     | Decode WebP without loss, photo  |  27.725 ms |  0.5106 ms | 0.3377 ms |  0.99 |    0.03 | 11198768 B |    4,604.76 |
| DecodePhotoWebP_Skia   | No AVX2     | Decode WebP without loss, photo  |  28.157 ms |  1.1711 ms | 0.7746 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | All vectors | Decode WebP without loss, window |   2.974 ms |  0.1865 ms | 0.1234 ms |  0.76 |    0.04 | 11200037 B |    4,605.28 |
| DecodeWindowWebP_Skia  | All vectors | Decode WebP without loss, window |   3.943 ms |  0.2729 ms | 0.1805 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | No AVX-512  | Decode WebP without loss, window |   2.869 ms |  0.1076 ms | 0.0640 ms |  0.74 |    0.03 | 11199898 B |    4,605.22 |
| DecodeWindowWebP_Skia  | No AVX-512  | Decode WebP without loss, window |   3.899 ms |  0.2291 ms | 0.1515 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| DecodeWindowWebP       | No AVX2     | Decode WebP without loss, window |   2.989 ms |  0.1574 ms | 0.1041 ms |  0.73 |    0.04 | 11200037 B |    4,605.28 |
| DecodeWindowWebP_Skia  | No AVX2     | Decode WebP without loss, window |   4.106 ms |  0.2801 ms | 0.1853 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | All vectors | Encode JPEG                      |   3.917 ms |  0.0151 ms | 0.0079 ms |  0.16 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | All vectors | Encode JPEG                      |  24.368 ms |  0.2758 ms | 0.1442 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | No AVX-512  | Encode JPEG                      |   3.939 ms |  0.0540 ms | 0.0321 ms |  0.16 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | No AVX-512  | Encode JPEG                      |  24.571 ms |  0.5382 ms | 0.3560 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeJpeg             | No AVX2     | Encode JPEG                      |   5.455 ms |  0.0263 ms | 0.0137 ms |  0.22 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia        | No AVX2     | Encode JPEG                      |  24.621 ms |  0.6817 ms | 0.4057 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | All vectors | Encode PNG, photo                | 221.087 ms |  5.6218 ms | 3.7185 ms |  0.48 |    0.01 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | All vectors | Encode PNG, photo                | 460.337 ms |  7.7741 ms | 4.6262 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | No AVX-512  | Encode PNG, photo                | 218.193 ms |  1.4563 ms | 0.7617 ms |  0.47 |    0.01 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | No AVX-512  | Encode PNG, photo                | 463.858 ms | 12.0208 ms | 7.9510 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodePhotoPng         | No AVX2     | Encode PNG, photo                | 219.373 ms |  1.7549 ms | 1.0443 ms |  0.47 |    0.01 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia    | No AVX2     | Encode PNG, photo                | 464.465 ms | 11.3383 ms | 7.4996 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | All vectors | Encode PNG, window               |  21.055 ms |  0.2353 ms | 0.1400 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | All vectors | Encode PNG, window               |  57.602 ms |  1.3497 ms | 0.7059 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | No AVX-512  | Encode PNG, window               |  21.301 ms |  0.9215 ms | 0.5484 ms |  0.34 |    0.02 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | No AVX-512  | Encode PNG, window               |  62.844 ms |  6.7796 ms | 4.4843 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                        |             |                                  |            |            |           |       |         |            |             |
| EncodeWindowPng        | No AVX2     | Encode PNG, window               |  20.836 ms |  0.1283 ms | 0.0764 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia   | No AVX2     | Encode PNG, window               |  56.899 ms |  0.2394 ms | 0.1252 ms |  1.00 |    0.00 |      320 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Color

| Method           | Job         | Mean        | Error      | StdDev    |
|----------------- |------------ |------------:|-----------:|----------:|
| FromSrgb         | All vectors |   0.5159 ns |  0.0223 ns | 0.0133 ns |
| FromSrgbOneByOne | All vectors |   0.5846 ns |  0.0152 ns | 0.0080 ns |
| ToSrgb           | All vectors |   0.5131 ns |  0.0027 ns | 0.0014 ns |
| ToSrgbOneByOne   | All vectors |   1.4088 ns |  0.1358 ns | 0.0898 ns |
| ToSrgbWithPow    | All vectors |  19.8468 ns |  1.5798 ns | 1.0450 ns |
| Lerp             | All vectors |   1.0303 ns |  0.0116 ns | 0.0061 ns |
| LerpSrgb         | All vectors | 103.0991 ns |  2.0917 ns | 1.0940 ns |
| LerpOklab        | All vectors |  87.8560 ns |  5.4242 ns | 2.8370 ns |
| FromSrgb         | No AVX-512  |   0.5671 ns |  0.1187 ns | 0.0785 ns |
| FromSrgbOneByOne | No AVX-512  |   0.6342 ns |  0.1560 ns | 0.1032 ns |
| ToSrgb           | No AVX-512  |   1.1636 ns |  0.0147 ns | 0.0077 ns |
| ToSrgbOneByOne   | No AVX-512  |   1.3242 ns |  0.0976 ns | 0.0646 ns |
| ToSrgbWithPow    | No AVX-512  |  18.4644 ns |  0.4699 ns | 0.2797 ns |
| Lerp             | No AVX-512  |   1.0377 ns |  0.0078 ns | 0.0041 ns |
| LerpSrgb         | No AVX-512  | 115.7082 ns | 12.7862 ns | 8.4573 ns |
| LerpOklab        | No AVX-512  |  86.6415 ns |  3.0458 ns | 1.8125 ns |
| FromSrgb         | No AVX2     |   0.5072 ns |  0.0337 ns | 0.0201 ns |
| FromSrgbOneByOne | No AVX2     |   0.5688 ns |  0.0040 ns | 0.0021 ns |
| ToSrgb           | No AVX2     |   1.2592 ns |  0.1185 ns | 0.0784 ns |
| ToSrgbOneByOne   | No AVX2     |   1.2851 ns |  0.0370 ns | 0.0220 ns |
| ToSrgbWithPow    | No AVX2     |  18.2798 ns |  0.0993 ns | 0.0591 ns |
| Lerp             | No AVX2     |   1.0308 ns |  0.0069 ns | 0.0036 ns |
| LerpSrgb         | No AVX2     | 103.6727 ns |  0.8023 ns | 0.4774 ns |
| LerpOklab        | No AVX2     |  87.3595 ns |  2.3890 ns | 1.5802 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Flatten

| Method      | Path     | Mean         | Error        | StdDev       | Ratio | RatioSD |
|------------ |--------- |-------------:|-------------:|-------------:|------:|--------:|
| **Flatten**     | **Circle**   |     **267.6 ns** |      **4.35 ns** |      **2.59 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Circle   |   1,172.9 ns |    186.80 ns |    123.56 ns |  4.38 |    0.44 |
|             |          |              |              |              |       |         |
| **Flatten**     | **Cubics**   | **279,514.9 ns** |  **3,394.15 ns** |  **2,019.80 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Cubics   | 847,784.4 ns | 32,055.10 ns | 19,075.47 ns |  3.03 |    0.07 |
|             |          |              |              |              |       |         |
| **Flatten**     | **Polyline** |   **2,363.5 ns** |      **7.77 ns** |      **4.06 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Polyline |  53,091.8 ns |    581.49 ns |    304.13 ns | 22.46 |    0.13 |
|             |          |              |              |              |       |         |
| **Flatten**     | **Text13**   |  **11,567.1 ns** |     **84.76 ns** |     **50.44 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text13   |  37,360.1 ns |    319.00 ns |    189.83 ns |  3.23 |    0.02 |
|             |          |              |              |              |       |         |
| **Flatten**     | **Text32**   |  **17,028.5 ns** |    **747.85 ns** |    **391.14 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text32   |  45,440.6 ns |    251.26 ns |    131.41 ns |  2.67 |    0.06 |

### Frame

| Method | Scene         | Mean      | Error     | StdDev   |
|------- |-------------- |----------:|----------:|---------:|
| **Build**  | **Board**         | **220.40 μs** | **15.310 μs** | **9.111 μs** |
| **Build**  | **Dashboard**     |  **26.63 μs** |  **0.266 μs** | **0.158 μs** |
| **Build**  | **Editor**        |  **20.85 μs** |  **0.199 μs** | **0.104 μs** |
| **Build**  | **Icons**         | **143.94 μs** |  **2.315 μs** | **1.378 μs** |
| **Build**  | **List**          |  **30.11 μs** |  **2.182 μs** | **1.298 μs** |
| **Build**  | **Map**           | **160.61 μs** |  **9.358 μs** | **5.569 μs** |
| **Build**  | **Moving shapes** | **358.60 μs** | **10.797 μs** | **5.647 μs** |
| **Build**  | **Page**          |  **20.60 μs** |  **1.329 μs** | **0.879 μs** |

### GlyphPainting

| Method | Kind   | Mean       | Error     | StdDev    | Gen0   | Allocated |
|------- |------- |-----------:|----------:|----------:|-------:|----------:|
| **Paint**  | **Bitmap** |   **213.6 ns** |   **5.41 ns** |   **3.22 ns** |      **-** |         **-** |
| **Paint**  | **Graph**  | **4,530.0 ns** |  **49.03 ns** |  **25.64 ns** | **0.5431** |    **9120 B** |
| **Paint**  | **Layers** | **6,585.7 ns** | **670.56 ns** | **350.72 ns** | **1.2199** |   **21336 B** |

### GradientGamut

| Method       | Interpolation | BlendSpace  | Mean         | Error        | StdDev       | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------- |-------------- |------------ |-------------:|-------------:|-------------:|------:|--------:|-------:|----------:|------------:|
| **WithoutGamut** | **EncodedSrgb**   | **Linear**      |   **1,018.2 ns** |     **42.38 ns** |     **28.03 ns** |  **1.00** |    **0.00** | **0.0397** |     **736 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | Linear      |   1,013.3 ns |     33.73 ns |     22.31 ns |  1.00 |    0.03 | 0.0398 |     736 B |        1.00 |
|              |               |             |              |              |              |       |         |        |           |             |
| **WithoutGamut** | **EncodedSrgb**   | **EncodedSrgb** |     **111.8 ns** |      **3.27 ns** |      **1.71 ns** |  **1.00** |    **0.00** | **0.0276** |     **480 B** |        **1.00** |
| WithGamut    | EncodedSrgb   | EncodedSrgb |     112.4 ns |      0.82 ns |      0.54 ns |  1.01 |    0.01 | 0.0282 |     480 B |        1.00 |
|              |               |             |              |              |              |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **Linear**      |     **142.5 ns** |      **6.52 ns** |      **3.88 ns** |  **1.00** |    **0.00** | **0.0279** |     **480 B** |        **1.00** |
| WithGamut    | Oklab         | Linear      |     183.2 ns |     30.48 ns |     20.16 ns |  1.29 |    0.14 | 0.0271 |     480 B |        1.00 |
|              |               |             |              |              |              |       |         |        |           |             |
| **WithoutGamut** | **Oklab**         | **EncodedSrgb** |   **2,678.3 ns** |     **30.84 ns** |     **18.35 ns** |  **1.00** |    **0.00** | **0.1062** |    **2176 B** |        **1.00** |
| WithGamut    | Oklab         | EncodedSrgb |   2,726.6 ns |      6.81 ns |      3.56 ns |  1.02 |    0.01 | 0.1092 |    2176 B |        1.00 |
|              |               |             |              |              |              |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **Linear**      |   **5,731.8 ns** |    **175.71 ns** |    **104.57 ns** |  **1.00** |    **0.00** |      **-** |     **864 B** |        **1.00** |
| WithGamut    | Oklch         | Linear      | 417,694.8 ns |  7,151.89 ns |  3,740.58 ns | 72.89 |    1.38 |      - |    5888 B |        6.81 |
|              |               |             |              |              |              |       |         |        |           |             |
| **WithoutGamut** | **Oklch**         | **EncodedSrgb** |  **43,851.7 ns** |  **3,938.16 ns** |  **2,604.85 ns** |  **1.00** |    **0.00** |      **-** |    **3200 B** |        **1.00** |
| WithGamut    | Oklch         | EncodedSrgb | 455,302.2 ns | 20,423.07 ns | 12,153.44 ns | 10.42 |    0.64 |      - |    5952 B |        1.86 |

### GradientPieces

| Method                     | Stops | Interpolation | Mean            | Error          | StdDev         | Ratio    | RatioSD | Gen0    | Gen1    | Gen2    | Allocated | Alloc Ratio |
|--------------------------- |------ |-------------- |----------------:|---------------:|---------------:|---------:|--------:|--------:|--------:|--------:|----------:|------------:|
| **Gradient**                   | **2**     | **Linear**        |        **24.61 ns** |       **0.230 ns** |       **0.137 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Linear        |        68.07 ns |       2.301 ns |       1.203 ns |     2.77 |    0.05 |  0.0281 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Linear        |     1,105.71 ns |       7.085 ns |       3.705 ns |    44.93 |    0.28 |  0.0442 |       - |       - |     800 B |        2.22 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **EncodedSrgb**   |        **24.59 ns** |       **0.411 ns** |       **0.244 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | EncodedSrgb   |       424.13 ns |       4.960 ns |       2.952 ns |    17.25 |    0.20 |  0.0296 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | EncodedSrgb   |       138.67 ns |      28.216 ns |      18.663 ns |     5.64 |    0.73 |  0.0277 |       - |       - |     480 B |        1.33 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklab**         |        **25.19 ns** |       **0.257 ns** |       **0.170 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklab         |       144.00 ns |      11.354 ns |       6.756 ns |     5.72 |    0.26 |  0.0282 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Oklab         |       902.24 ns |       9.383 ns |       4.907 ns |    35.82 |    0.29 |  0.0361 |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklch**         |        **24.60 ns** |       **0.256 ns** |       **0.152 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklch         |     3,985.01 ns |      16.170 ns |       9.622 ns |   162.00 |    1.02 |  0.0401 |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Oklch         |     7,548.64 ns |     132.156 ns |      78.644 ns |   306.88 |    3.52 |       - |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lab**           |        **24.64 ns** |       **0.191 ns** |       **0.100 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lab           |       417.96 ns |       1.907 ns |       0.998 ns |    16.96 |    0.08 |  0.0250 |       - |       - |     480 B |        1.33 |
| Gradient_AndPiecesForSrgb  | 2     | Lab           |     3,256.18 ns |      39.877 ns |      20.856 ns |   132.14 |    0.94 |  0.0324 |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Lch**           |        **24.67 ns** |       **0.212 ns** |       **0.126 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Lch           |     3,276.19 ns |      85.175 ns |      50.686 ns |   132.83 |    2.05 |  0.0325 |       - |       - |     672 B |        1.87 |
| Gradient_AndPiecesForSrgb  | 2     | Lch           |     7,472.09 ns |      28.048 ns |      18.552 ns |   302.94 |    1.63 |       - |       - |       - |     736 B |        2.04 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hsl**           |        **28.61 ns** |       **5.606 ns** |       **3.708 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hsl           |     4,594.56 ns |      66.321 ns |      39.467 ns |   162.91 |   18.98 |       - |       - |       - |     736 B |        2.04 |
| Gradient_AndPiecesForSrgb  | 2     | Hsl           |     4,971.05 ns |      24.043 ns |      12.575 ns |   176.25 |   20.50 |       - |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Hwb**           |        **26.30 ns** |       **1.439 ns** |       **0.752 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Hwb           |     2,602.87 ns |      66.958 ns |      39.845 ns |    99.06 |    2.99 |  0.0280 |       - |       - |     608 B |        1.69 |
| Gradient_AndPiecesForSrgb  | 2     | Hwb           |     3,983.62 ns |     381.664 ns |     227.122 ns |   151.60 |    9.14 |       - |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **DisplayP3**     |        **24.56 ns** |       **0.164 ns** |       **0.108 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | DisplayP3     |     1,882.77 ns |      64.641 ns |      42.756 ns |    76.65 |    1.69 |  0.0184 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | DisplayP3     |     3,019.33 ns |      33.465 ns |      17.503 ns |   122.92 |    0.85 |  0.0301 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **A98Rgb**        |        **24.45 ns** |       **0.253 ns** |       **0.132 ns** |     **1.00** |    **0.00** |  **0.0215** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | A98Rgb        |     1,709.84 ns |      47.225 ns |      28.103 ns |    69.95 |    1.15 |  0.0170 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | A98Rgb        |     2,868.87 ns |      50.675 ns |      33.519 ns |   117.36 |    1.44 |  0.0283 |       - |       - |     544 B |        1.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **ProPhotoRgb**   |        **25.34 ns** |       **0.882 ns** |       **0.525 ns** |     **1.00** |    **0.00** |  **0.0214** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | ProPhotoRgb   |     1,743.67 ns |      63.873 ns |      42.248 ns |    68.84 |    2.07 |  0.0169 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | ProPhotoRgb   |     6,300.20 ns |      40.152 ns |      21.000 ns |   248.74 |    4.86 |       - |       - |       - |     672 B |        1.87 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Rec2020**       |        **25.40 ns** |       **1.685 ns** |       **1.114 ns** |     **1.00** |    **0.00** |  **0.0213** |       **-** |       **-** |     **360 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Rec2020       |     1,702.58 ns |      17.383 ns |      10.344 ns |    67.13 |    2.72 |  0.0171 |       - |       - |     544 B |        1.51 |
| Gradient_AndPiecesForSrgb  | 2     | Rec2020       |     4,984.37 ns |     585.207 ns |     387.078 ns |   196.53 |   16.56 |       - |       - |       - |     608 B |        1.69 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Linear**        |        **75.02 ns** |       **4.700 ns** |       **2.797 ns** |     **1.00** |    **0.00** |  **0.0555** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Linear        |       321.91 ns |       2.454 ns |       1.284 ns |     4.30 |    0.15 |  0.0837 |       - |       - |    1440 B |        1.54 |
| Gradient_AndPiecesForSrgb  | 8     | Linear        |     8,802.05 ns |      54.414 ns |      28.459 ns |   117.48 |    3.99 |  0.2633 |       - |       - |    5056 B |        5.40 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **EncodedSrgb**   |        **85.90 ns** |       **8.477 ns** |       **5.607 ns** |     **1.00** |    **0.00** |  **0.0554** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | EncodedSrgb   |     4,906.95 ns |      28.123 ns |      14.709 ns |    57.35 |    3.71 |  0.1953 |       - |       - |    3584 B |        3.83 |
| Gradient_AndPiecesForSrgb  | 8     | EncodedSrgb   |       550.24 ns |       6.338 ns |       3.771 ns |     6.43 |    0.42 |  0.0855 |       - |       - |    1440 B |        1.54 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklab**         |        **83.19 ns** |      **10.699 ns** |       **7.077 ns** |     **1.00** |    **0.00** |  **0.0552** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklab         |     1,609.18 ns |       9.260 ns |       5.511 ns |    19.47 |    1.61 |  0.1603 |       - |       - |    2880 B |        3.08 |
| Gradient_AndPiecesForSrgb  | 8     | Oklab         |     9,194.43 ns |      59.723 ns |      35.540 ns |   111.26 |    9.18 |  0.2753 |       - |       - |    4736 B |        5.06 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklch**         |        **75.06 ns** |       **0.742 ns** |       **0.442 ns** |     **1.00** |    **0.00** |  **0.0554** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklch         |    29,726.47 ns |     406.953 ns |     242.171 ns |   396.07 |    3.78 |       - |       - |       - |    4480 B |        4.79 |
| Gradient_AndPiecesForSrgb  | 8     | Oklch         |   174,143.31 ns |   1,675.543 ns |     997.089 ns | 2,320.23 |   18.12 |       - |       - |       - |    9600 B |       10.26 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lab**           |        **74.34 ns** |       **0.747 ns** |       **0.494 ns** |     **1.00** |    **0.00** |  **0.0559** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lab           |     5,333.54 ns |     111.471 ns |      66.334 ns |    71.75 |    0.96 |  0.1585 |       - |       - |    2816 B |        3.01 |
| Gradient_AndPiecesForSrgb  | 8     | Lab           |    46,996.65 ns |     494.479 ns |     294.256 ns |   632.19 |    5.50 |       - |       - |       - |    4672 B |        4.99 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Lch**           |        **74.69 ns** |       **1.619 ns** |       **0.847 ns** |     **1.00** |    **0.00** |  **0.0558** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Lch           |    27,748.42 ns |     148.414 ns |      98.166 ns |   371.56 |    4.12 |       - |       - |       - |    4288 B |        4.58 |
| Gradient_AndPiecesForSrgb  | 8     | Lch           |   152,289.82 ns |   7,423.646 ns |   4,910.282 ns | 2,039.23 |   66.37 |       - |       - |       - |    7872 B |        8.41 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hsl**           |        **74.46 ns** |       **0.541 ns** |       **0.283 ns** |     **1.00** |    **0.00** |  **0.0559** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hsl           |    48,242.60 ns |   1,567.123 ns |   1,036.555 ns |   647.93 |   13.49 |       - |       - |       - |    5120 B |        5.47 |
| Gradient_AndPiecesForSrgb  | 8     | Hsl           |    31,106.97 ns |     378.462 ns |     225.217 ns |   417.79 |    3.24 |       - |       - |       - |    3712 B |        3.97 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Hwb**           |        **77.58 ns** |       **6.940 ns** |       **4.590 ns** |     **1.00** |    **0.00** |  **0.0554** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Hwb           |    33,112.26 ns |     115.494 ns |      60.406 ns |   428.09 |   23.03 |       - |       - |       - |    4096 B |        4.38 |
| Gradient_AndPiecesForSrgb  | 8     | Hwb           |    25,575.03 ns |     704.373 ns |     419.161 ns |   330.65 |   18.50 |       - |       - |       - |    3328 B |        3.56 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **DisplayP3**     |        **74.48 ns** |       **1.042 ns** |       **0.545 ns** |     **1.00** |    **0.00** |  **0.0553** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | DisplayP3     |    16,664.97 ns |     260.161 ns |     136.069 ns |   223.76 |    2.32 |  0.1658 |       - |       - |    3136 B |        3.35 |
| Gradient_AndPiecesForSrgb  | 8     | DisplayP3     |    58,048.51 ns |   1,034.297 ns |     615.493 ns |   779.42 |    9.53 |       - |       - |       - |    4224 B |        4.51 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **A98Rgb**        |        **74.06 ns** |       **0.519 ns** |       **0.309 ns** |     **1.00** |    **0.00** |  **0.0556** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | A98Rgb        |    16,455.90 ns |     612.234 ns |     404.955 ns |   222.21 |    5.29 |  0.1611 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | A98Rgb        |    50,675.61 ns |   1,098.172 ns |     653.504 ns |   684.29 |    8.79 |       - |       - |       - |    4032 B |        4.31 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **ProPhotoRgb**   |        **97.49 ns** |       **1.063 ns** |       **0.703 ns** |     **1.00** |    **0.00** |  **0.0553** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | ProPhotoRgb   |    16,720.88 ns |   1,002.067 ns |     662.805 ns |   171.52 |    6.59 |  0.1640 |       - |       - |    3200 B |        3.42 |
| Gradient_AndPiecesForSrgb  | 8     | ProPhotoRgb   |    69,934.25 ns |     296.658 ns |     176.537 ns |   717.36 |    5.20 |       - |       - |       - |    4800 B |        5.13 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Rec2020**       |        **74.26 ns** |       **1.107 ns** |       **0.659 ns** |     **1.00** |    **0.00** |  **0.0555** |       **-** |       **-** |     **936 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Rec2020       |    13,028.17 ns |      41.114 ns |      24.466 ns |   175.46 |    1.50 |  0.1299 |       - |       - |    3008 B |        3.21 |
| Gradient_AndPiecesForSrgb  | 8     | Rec2020       |    58,647.99 ns |   1,697.409 ns |   1,122.731 ns |   789.87 |   15.87 |       - |       - |       - |    4352 B |        4.65 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Linear**        |     **2,898.38 ns** |      **95.051 ns** |      **56.563 ns** |     **1.00** |    **0.00** |  **1.4601** |  **0.1145** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Linear        |    10,051.19 ns |     198.308 ns |     118.010 ns |     3.47 |    0.07 |  2.4881 |  0.1990 |       - |   42176 B |        1.70 |
| Gradient_AndPiecesForSrgb  | 256   | Linear        |   317,383.67 ns |   4,322.474 ns |   2,260.737 ns |   109.54 |    2.11 | 28.1250 | 28.1250 | 28.1250 |  126235 B |        5.10 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **EncodedSrgb**   |     **2,857.73 ns** |      **19.193 ns** |      **10.039 ns** |     **1.00** |    **0.00** |  **1.4568** |  **0.1143** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | EncodedSrgb   |   156,511.43 ns |   1,718.150 ns |     898.626 ns |    54.77 |    0.35 |  4.5732 |       - |       - |   76992 B |        3.11 |
| Gradient_AndPiecesForSrgb  | 256   | EncodedSrgb   |    19,982.10 ns |   1,364.731 ns |     902.685 ns |     6.99 |    0.30 |  2.5000 |  0.1923 |       - |   42176 B |        1.70 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklab**         |     **2,876.38 ns** |      **70.414 ns** |      **46.574 ns** |     **1.00** |    **0.00** |  **1.4508** |  **0.1138** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklab         |    57,386.46 ns |   1,056.590 ns |     628.760 ns |    19.96 |    0.37 |  3.4404 |       - |       - |   57856 B |        2.34 |
| Gradient_AndPiecesForSrgb  | 256   | Oklab         |   331,717.76 ns |  10,375.167 ns |   6,174.096 ns |   115.35 |    2.69 | 26.3158 | 26.3158 | 26.3158 |  115545 B |        4.67 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklch**         |     **2,068.48 ns** |       **9.347 ns** |       **6.182 ns** |     **1.00** |    **0.00** |  **1.4647** |  **0.1046** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklch         |   870,209.90 ns |  10,210.086 ns |   6,075.858 ns |   420.70 |    3.03 |       - |       - |       - |   96448 B |        3.90 |
| Gradient_AndPiecesForSrgb  | 256   | Oklch         | 5,061,255.31 ns | 290,639.020 ns | 192,239.716 ns | 2,446.87 |   88.89 | 31.2500 | 31.2500 | 31.2500 |  232094 B |        9.38 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lab**           |     **2,083.23 ns** |      **11.158 ns** |       **6.640 ns** |     **1.00** |    **0.00** |  **1.4637** |  **0.1046** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lab           |   222,421.70 ns |   4,077.787 ns |   2,426.626 ns |   106.77 |    1.15 |  2.1552 |       - |       - |   59456 B |        2.40 |
| Gradient_AndPiecesForSrgb  | 256   | Lab           | 1,543,345.12 ns |  17,331.265 ns |   9,064.587 ns |   740.85 |    4.67 | 15.6250 | 15.6250 | 15.6250 |  112655 B |        4.55 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Lch**           |     **2,080.62 ns** |      **29.444 ns** |      **17.521 ns** |     **1.00** |    **0.00** |  **1.4647** |  **0.1046** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Lch           |   964,027.14 ns |   5,618.402 ns |   3,716.225 ns |   463.37 |    4.07 |       - |       - |       - |  101888 B |        4.12 |
| Gradient_AndPiecesForSrgb  | 256   | Lch           | 4,775,954.69 ns | 205,141.595 ns | 135,688.463 ns | 2,295.59 |   64.86 | 31.2500 | 31.2500 | 31.2500 |  222302 B |        8.98 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hsl**           |     **2,066.32 ns** |       **7.976 ns** |       **4.746 ns** |     **1.00** |    **0.00** |  **1.4626** |  **0.1030** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hsl           | 1,368,982.81 ns |  20,856.220 ns |  10,908.206 ns |   662.52 |    5.18 | 25.0000 | 25.0000 | 25.0000 |  112664 B |        4.55 |
| Gradient_AndPiecesForSrgb  | 256   | Hsl           |   990,896.32 ns |  12,553.588 ns |   6,565.769 ns |   479.55 |    3.17 |       - |       - |       - |   76928 B |        3.11 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Hwb**           |     **2,138.67 ns** |     **122.240 ns** |      **72.743 ns** |     **1.00** |    **0.00** |  **1.4652** |  **0.1047** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Hwb           | 1,268,168.89 ns |  49,068.172 ns |  29,199.682 ns |   593.55 |   22.43 |       - |       - |       - |  101312 B |        4.09 |
| Gradient_AndPiecesForSrgb  | 256   | Hwb           |   820,956.72 ns |  23,056.446 ns |  15,250.411 ns |   384.24 |   13.66 |       - |       - |       - |   67136 B |        2.71 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **DisplayP3**     |     **2,114.75 ns** |     **111.693 ns** |      **66.467 ns** |     **1.00** |    **0.00** |  **1.4601** |  **0.1090** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | DisplayP3     |   614,726.62 ns |  45,738.182 ns |  30,252.975 ns |   290.93 |   15.97 |       - |       - |       - |   65472 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | DisplayP3     | 1,815,511.52 ns |  32,211.996 ns |  16,847.497 ns |   859.22 |   25.58 |       - |       - |       - |   95424 B |        3.86 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **A98Rgb**        |     **2,144.91 ns** |     **145.216 ns** |      **96.051 ns** |     **1.00** |    **0.00** |  **1.4747** |  **0.1039** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | A98Rgb        |   572,084.22 ns |  34,919.548 ns |  23,097.119 ns |   267.18 |   15.02 |       - |       - |       - |   65600 B |        2.65 |
| Gradient_AndPiecesForSrgb  | 256   | A98Rgb        | 1,589,869.22 ns |  38,044.778 ns |  25,164.265 ns |   742.51 |   32.41 |       - |       - |       - |   90560 B |        3.66 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **ProPhotoRgb**   |     **2,081.45 ns** |      **17.273 ns** |      **11.425 ns** |     **1.00** |    **0.00** |  **1.4762** |  **0.1040** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | ProPhotoRgb   |   521,527.26 ns |  33,030.486 ns |  21,847.622 ns |   250.57 |   10.09 |       - |       - |       - |   62272 B |        2.52 |
| Gradient_AndPiecesForSrgb  | 256   | ProPhotoRgb   | 2,290,980.63 ns | 157,394.018 ns | 104,106.398 ns | 1,100.70 |   48.03 | 20.8333 | 20.8333 | 20.8333 |  113172 B |        4.57 |
|                            |       |               |                 |                |                |          |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Rec2020**       |     **2,103.27 ns** |      **90.391 ns** |      **53.790 ns** |     **1.00** |    **0.00** |  **1.4583** |  **0.1042** |       **-** |   **24744 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Rec2020       |   500,366.95 ns |   2,917.217 ns |   1,525.761 ns |   238.03 |    5.62 |       - |       - |       - |   63296 B |        2.56 |
| Gradient_AndPiecesForSrgb  | 256   | Rec2020       | 2,002,436.56 ns |  56,939.481 ns |  37,661.941 ns |   952.60 |   28.08 |       - |       - |       - |  105344 B |        4.26 |

### Group

| Method       | Buttons | Mean        | Error      | StdDev     | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------- |-------- |------------:|-----------:|-----------:|------:|--------:|-------:|-------:|----------:|------------:|
| **Record**       | **1**       |    **68.76 ns** |   **1.517 ns** |   **0.793 ns** |  **0.53** |    **0.01** |      **-** |      **-** |         **-** |        **0.00** |
| DrawPicture  | 1       |   128.83 ns |   3.409 ns |   1.783 ns |  1.00 |    0.00 | 0.0398 |      - |     672 B |        1.00 |
| DrawRecorder | 1       |   141.19 ns |  13.674 ns |   9.045 ns |  1.10 |    0.07 |      - |      - |         - |        0.00 |
|              |         |             |            |            |       |         |        |        |           |             |
| **Record**       | **40**      | **2,058.02 ns** |  **15.555 ns** |   **9.256 ns** |  **0.83** |    **0.02** |      **-** |      **-** |         **-** |        **0.00** |
| DrawPicture  | 40      | 2,476.58 ns | 102.096 ns |  60.755 ns |  1.00 |    0.00 | 0.8562 | 0.0285 |   14400 B |        1.00 |
| DrawRecorder | 40      | 2,916.65 ns | 265.706 ns | 175.748 ns |  1.18 |    0.07 |      - |      - |         - |        0.00 |

### HitTest

| Method         | Path     | Mean             | Error           | StdDev          | Ratio  | RatioSD |
|--------------- |--------- |-----------------:|----------------:|----------------:|-------:|--------:|
| **Contains**       | **Circle**   |        **14.641 ns** |       **0.1820 ns** |       **0.0952 ns** |   **1.00** |    **0.00** |
| Skia           | Circle   |       130.649 ns |       0.7422 ns |       0.3882 ns |   8.92 |    0.06 |
| StrokeContains | Circle   |     1,688.443 ns |      13.7557 ns |       7.1945 ns | 115.33 |    0.85 |
| SkiaStroke     | Circle   |     1,902.009 ns |      22.1193 ns |      13.1628 ns | 129.92 |    1.17 |
|                |          |                  |                 |                 |        |         |
| **Contains**       | **Cubics**   |    **15,288.781 ns** |     **400.5763 ns** |     **264.9564 ns** |   **1.00** |    **0.00** |
| Skia           | Cubics   |    67,632.279 ns |     502.1286 ns |     332.1270 ns |   4.42 |    0.08 |
| StrokeContains | Cubics   |   180,386.401 ns |   1,773.6360 ns |     927.6459 ns |  11.80 |    0.20 |
| SkiaStroke     | Cubics   | 1,985,788.594 ns | 321,955.7100 ns | 212,953.7680 ns | 129.92 |   13.46 |
|                |          |                  |                 |                 |        |         |
| **Contains**       | **Polyline** |     **1,317.916 ns** |      **15.0114 ns** |       **8.9330 ns** |   **1.00** |    **0.00** |
| Skia           | Polyline |    14,960.201 ns |     231.4508 ns |     137.7327 ns |  11.35 |    0.12 |
| StrokeContains | Polyline |    68,098.854 ns |     296.7968 ns |     176.6190 ns |  51.67 |    0.36 |
| SkiaStroke     | Polyline |   833,594.940 ns |  29,227.6873 ns |  17,392.9279 ns | 632.54 |   13.16 |
|                |          |                  |                 |                 |        |         |
| **Contains**       | **Rect**     |         **6.967 ns** |       **0.0547 ns** |       **0.0286 ns** |   **1.00** |    **0.00** |
| Skia           | Rect     |        15.256 ns |       0.5261 ns |       0.2752 ns |   2.19 |    0.04 |
| StrokeContains | Rect     |       132.818 ns |       0.8762 ns |       0.4583 ns |  19.07 |    0.10 |
| SkiaStroke     | Rect     |       434.913 ns |       9.3888 ns |       5.5871 ns |  62.43 |    0.80 |
|                |          |                  |                 |                 |        |         |
| **Contains**       | **Text32**   |     **1,379.822 ns** |     **341.0388 ns** |     **225.5760 ns** |   **1.00** |    **0.00** |
| Skia           | Text32   |     5,781.132 ns |     112.3047 ns |      58.7376 ns |   4.29 |    0.62 |
| StrokeContains | Text32   |     8,713.499 ns |     650.7562 ns |     430.4349 ns |   6.46 |    0.99 |
| SkiaStroke     | Text32   |   209,683.367 ns |  22,669.5077 ns |  14,994.4758 ns | 155.44 |   24.99 |

### LongLine

| Method | Letters | Mean        | Error       | StdDev      |
|------- |-------- |------------:|------------:|------------:|
| **Build**  | **1000**    |    **337.6 ns** |     **5.33 ns** |     **3.53 ns** |
| **Build**  | **100000**  | **92,055.4 ns** | **4,250.33 ns** | **2,223.00 ns** |

### Matrix

| Method              | Mean       | Error     | StdDev    |
|-------------------- |-----------:|----------:|----------:|
| Multiply            |  0.8226 ns | 0.0730 ns | 0.0483 ns |
| MultiplyNumerics    |  0.9361 ns | 0.0050 ns | 0.0030 ns |
| Invert              |  5.6076 ns | 0.0443 ns | 0.0231 ns |
| InvertNumerics      |  1.5677 ns | 0.0484 ns | 0.0320 ns |
| TransformPoints     |  0.3766 ns | 0.0073 ns | 0.0038 ns |
| TransformBounds     |  1.2676 ns | 0.0108 ns | 0.0057 ns |
| CountTranslations   |  0.4316 ns | 0.0042 ns | 0.0025 ns |
| Multiply4x4         |  3.1278 ns | 0.0101 ns | 0.0067 ns |
| Multiply4x4Numerics |  2.2737 ns | 0.0362 ns | 0.0190 ns |
| Invert4x4           | 22.7601 ns | 0.0609 ns | 0.0319 ns |
| Invert4x4Numerics   | 15.6117 ns | 0.0508 ns | 0.0302 ns |
| TransformPoints4x4  |  0.8284 ns | 0.0252 ns | 0.0166 ns |

### NewGradients

| Method | Kind                 | Pieces  | Mean        | Error      | StdDev     | Gen0   | Gen1   | Allocated |
|------- |--------------------- |-------- |------------:|-----------:|-----------:|-------:|-------:|----------:|
| **Frame**  | **Old**                  | **Nothing** |    **50.27 ns** |   **0.534 ns** |   **0.279 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Light**   |    **50.77 ns** |   **2.272 ns** |   **1.352 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Srgb**    |    **52.05 ns** |   **3.650 ns** |   **2.172 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **NewWithTheSameColors** | **Nothing** |   **127.77 ns** |   **1.034 ns** |   **0.541 ns** | **0.0204** | **0.0102** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Light**   |   **123.46 ns** |   **2.490 ns** |   **1.302 ns** | **0.0208** | **0.0098** |     **360 B** |
| **Frame**  | **NewWithTheSameColors** | **Srgb**    |   **155.64 ns** |   **5.876 ns** |   **3.496 ns** | **0.0213** | **0.0107** |     **360 B** |
| **Frame**  | **NewWithOtherColors**   | **Nothing** |   **245.13 ns** |   **1.635 ns** |   **0.973 ns** | **0.0264** | **0.0120** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Light**   |   **257.35 ns** |   **7.090 ns** |   **4.219 ns** | **0.0275** | **0.0125** |     **480 B** |
| **Frame**  | **NewWithOtherColors**   | **Srgb**    | **2,702.56 ns** | **170.470 ns** | **112.756 ns** | **0.0938** | **0.0313** |    **1929 B** |

### Paint

| Method | Paint                | Mean     | Error    | StdDev   | Min      |
|------- |--------------------- |---------:|---------:|---------:|---------:|
| **Build**  | **16 stops**             | **33.68 ns** | **2.558 ns** | **1.692 ns** | **32.07 ns** |
| **Build**  | **16 st(...)turns [22]** | **35.66 ns** | **0.170 ns** | **0.089 ns** | **35.50 ns** |
| **Build**  | **Color**                | **11.94 ns** | **0.790 ns** | **0.413 ns** | **11.76 ns** |
| **Build**  | **Two colors**           | **30.72 ns** | **0.754 ns** | **0.449 ns** | **30.34 ns** |

### PlaneSpace

| Method               | Mean         | Error      | StdDev     | Allocated |
|--------------------- |-------------:|-----------:|-----------:|----------:|
| TenCrossingPlanes    |     25.39 μs |   0.293 μs |   0.153 μs |         - |
| WorstCase256Crossing | 13,963.92 μs | 132.371 μs |  69.233 μs |         - |
| WorstCase129Pairwise |  6,702.90 μs | 656.032 μs | 433.925 μs |         - |

### Point

| Method           | Mean      | Error     | StdDev    |
|----------------- |----------:|----------:|----------:|
| LerpF64          | 0.3811 ns | 0.0068 ns | 0.0040 ns |
| LerpF32          | 0.3786 ns | 0.0086 ns | 0.0045 ns |
| LerpVector2      | 0.3918 ns | 0.0303 ns | 0.0201 ns |
| LengthOfPolyline | 1.4998 ns | 0.0159 ns | 0.0105 ns |

### PointKernel

| Method              | Job         | Count | Mean         | Error      | StdDev     |
|-------------------- |------------ |------ |-------------:|-----------:|-----------:|
| **Translate**           | **All vectors** | **12**    |     **2.639 ns** |  **0.0632 ns** |  **0.0330 ns** |
| Scale               | All vectors | 12    |     3.777 ns |  0.1921 ns |  0.1143 ns |
| Rotate              | All vectors | 12    |     4.230 ns |  0.0374 ns |  0.0222 ns |
| RotateOneByOne      | All vectors | 12    |     7.648 ns |  0.2288 ns |  0.1362 ns |
| TranslateToF32      | All vectors | 12    |     2.736 ns |  0.0694 ns |  0.0363 ns |
| ScaleToF32          | All vectors | 12    |     3.889 ns |  0.0498 ns |  0.0260 ns |
| RotateToF32         | All vectors | 12    |     4.051 ns |  0.0207 ns |  0.0123 ns |
| RotateToF32OneByOne | All vectors | 12    |     6.036 ns |  0.1001 ns |  0.0523 ns |
| Bounds              | All vectors | 12    |     2.600 ns |  0.0583 ns |  0.0305 ns |
| BoundsOneByOne      | All vectors | 12    |     6.799 ns |  0.2973 ns |  0.1769 ns |
| Translate           | No AVX-512  | 12    |     2.543 ns |  0.0754 ns |  0.0394 ns |
| Scale               | No AVX-512  | 12    |     3.716 ns |  0.0556 ns |  0.0331 ns |
| Rotate              | No AVX-512  | 12    |     4.312 ns |  0.0375 ns |  0.0223 ns |
| RotateOneByOne      | No AVX-512  | 12    |     5.954 ns |  0.7211 ns |  0.4291 ns |
| TranslateToF32      | No AVX-512  | 12    |     2.746 ns |  0.0727 ns |  0.0380 ns |
| ScaleToF32          | No AVX-512  | 12    |     3.900 ns |  0.0406 ns |  0.0212 ns |
| RotateToF32         | No AVX-512  | 12    |     4.568 ns |  0.1949 ns |  0.1289 ns |
| RotateToF32OneByOne | No AVX-512  | 12    |     5.843 ns |  0.0404 ns |  0.0211 ns |
| Bounds              | No AVX-512  | 12    |     2.657 ns |  0.1618 ns |  0.0963 ns |
| BoundsOneByOne      | No AVX-512  | 12    |     9.004 ns |  0.0550 ns |  0.0288 ns |
| Translate           | No AVX2     | 12    |     3.571 ns |  0.3131 ns |  0.2071 ns |
| Scale               | No AVX2     | 12    |     4.226 ns |  0.3100 ns |  0.1845 ns |
| Rotate              | No AVX2     | 12    |     5.133 ns |  0.0624 ns |  0.0371 ns |
| RotateOneByOne      | No AVX2     | 12    |     5.758 ns |  0.1428 ns |  0.0850 ns |
| TranslateToF32      | No AVX2     | 12    |     3.620 ns |  0.1070 ns |  0.0637 ns |
| ScaleToF32          | No AVX2     | 12    |     5.195 ns |  0.9148 ns |  0.6051 ns |
| RotateToF32         | No AVX2     | 12    |     5.886 ns |  0.1723 ns |  0.1026 ns |
| RotateToF32OneByOne | No AVX2     | 12    |     6.058 ns |  0.4647 ns |  0.2430 ns |
| Bounds              | No AVX2     | 12    |     4.027 ns |  0.0613 ns |  0.0405 ns |
| BoundsOneByOne      | No AVX2     | 12    |     9.174 ns |  0.3394 ns |  0.2245 ns |
| **Translate**           | **All vectors** | **1000**  |    **88.252 ns** |  **2.6430 ns** |  **1.5728 ns** |
| Scale               | All vectors | 1000  |    95.400 ns |  7.8005 ns |  5.1595 ns |
| Rotate              | All vectors | 1000  |   158.210 ns |  1.0898 ns |  0.6485 ns |
| RotateOneByOne      | All vectors | 1000  |   375.593 ns |  3.6791 ns |  1.9242 ns |
| TranslateToF32      | All vectors | 1000  |   124.737 ns |  1.0292 ns |  0.6124 ns |
| ScaleToF32          | All vectors | 1000  |   131.003 ns |  1.4407 ns |  0.7535 ns |
| RotateToF32         | All vectors | 1000  |   238.512 ns |  1.7792 ns |  1.1769 ns |
| RotateToF32OneByOne | All vectors | 1000  |   381.727 ns |  3.0865 ns |  1.8367 ns |
| Bounds              | All vectors | 1000  |   116.372 ns |  0.5048 ns |  0.2640 ns |
| BoundsOneByOne      | All vectors | 1000  | 1,135.369 ns | 15.0726 ns |  9.9696 ns |
| Translate           | No AVX-512  | 1000  |    88.460 ns |  4.2424 ns |  2.8061 ns |
| Scale               | No AVX-512  | 1000  |    92.665 ns | 10.2064 ns |  6.7509 ns |
| Rotate              | No AVX-512  | 1000  |   193.011 ns |  1.5761 ns |  0.9379 ns |
| RotateOneByOne      | No AVX-512  | 1000  |   373.828 ns |  3.2482 ns |  1.6989 ns |
| TranslateToF32      | No AVX-512  | 1000  |   124.028 ns |  0.9962 ns |  0.5210 ns |
| ScaleToF32          | No AVX-512  | 1000  |   132.371 ns |  4.9902 ns |  3.3007 ns |
| RotateToF32         | No AVX-512  | 1000  |   239.023 ns |  3.8840 ns |  2.0314 ns |
| RotateToF32OneByOne | No AVX-512  | 1000  |   383.920 ns |  9.7360 ns |  5.7937 ns |
| Bounds              | No AVX-512  | 1000  |   116.126 ns |  0.4227 ns |  0.2796 ns |
| BoundsOneByOne      | No AVX-512  | 1000  | 1,503.536 ns |  9.6106 ns |  5.7191 ns |
| Translate           | No AVX2     | 1000  |   152.144 ns | 10.3090 ns |  6.8187 ns |
| Scale               | No AVX2     | 1000  |   146.158 ns |  4.4877 ns |  2.3471 ns |
| Rotate              | No AVX2     | 1000  |   317.633 ns | 25.8250 ns | 17.0816 ns |
| RotateOneByOne      | No AVX2     | 1000  |   380.517 ns |  6.9718 ns |  3.6464 ns |
| TranslateToF32      | No AVX2     | 1000  |   184.910 ns |  3.4371 ns |  2.2734 ns |
| ScaleToF32          | No AVX2     | 1000  |   188.964 ns |  1.7674 ns |  1.1690 ns |
| RotateToF32         | No AVX2     | 1000  |   398.180 ns | 31.2209 ns | 20.6507 ns |
| RotateToF32OneByOne | No AVX2     | 1000  |   381.550 ns |  2.9926 ns |  1.7809 ns |
| Bounds              | No AVX2     | 1000  |   228.591 ns |  4.8696 ns |  3.2210 ns |
| BoundsOneByOne      | No AVX2     | 1000  | 1,500.773 ns |  1.2022 ns |  0.7154 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Recording

| Method          | Mean      | Error    | StdDev   | Ratio | RatioSD | Gen0     | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |----------:|---------:|---------:|------:|--------:|---------:|---------:|---------:|----------:|------------:|
| Record          |  73.00 μs | 3.256 μs | 1.938 μs |  1.00 |    0.00 |        - |        - |        - |         - |          NA |
| RecordAndFinish | 132.70 μs | 7.755 μs | 5.129 μs |  1.82 |    0.08 | 117.3469 | 117.3469 | 117.3469 |  420393 B |          NA |
| Skia            | 127.18 μs | 1.051 μs | 0.626 μs |  1.74 |    0.04 |        - |        - |        - |     104 B |          NA |

### Rect

| Method       | Mean      | Error     | StdDev    |
|------------- |----------:|----------:|----------:|
| Clip         | 0.5934 ns | 0.0120 ns | 0.0063 ns |
| CountVisible | 0.7313 ns | 0.0030 ns | 0.0016 ns |
| CountHits    | 0.5624 ns | 0.0356 ns | 0.0212 ns |
| UnionOfAll   | 0.5581 ns | 0.0062 ns | 0.0037 ns |
| RoundOut     | 0.9169 ns | 0.0752 ns | 0.0497 ns |
| RoundCorners | 1.1632 ns | 0.0243 ns | 0.0144 ns |

### ShortRun

| Method         | Mean     | Error     | StdDev    |
|--------------- |---------:|----------:|----------:|
| Record         | 1.058 ms | 0.0560 ms | 0.0333 ms |
| RecordAndBuild | 3.590 ms | 0.5985 ms | 0.3958 ms |

### Stroke

| Method               | Path        | Style  | Mean             | Error          | StdDev         | Ratio | RatioSD |
|--------------------- |------------ |------- |-----------------:|---------------:|---------------:|------:|--------:|
| **Stroke**               | **Circle**      | **Dashed** |      **6,996.51 ns** |     **289.655 ns** |     **172.369 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Dashed |     16,267.64 ns |   2,017.194 ns |   1,334.249 ns |  2.33 |    0.19 |
| SkiaWithOurTolerance | Circle      | Dashed |     15,742.81 ns |     497.312 ns |     260.104 ns |  2.25 |    0.06 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Circle**      | **Round**  |      **2,120.62 ns** |       **4.580 ns** |       **2.396 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Round  |      1,433.41 ns |      11.986 ns |       6.269 ns |  0.68 |    0.00 |
| SkiaWithOurTolerance | Circle      | Round  |      3,356.89 ns |      50.160 ns |      29.849 ns |  1.58 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Circle**      | **Thin**   |      **2,110.95 ns** |     **115.424 ns** |      **68.687 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Thin   |      1,516.26 ns |     288.945 ns |     191.119 ns |  0.72 |    0.09 |
| SkiaWithOurTolerance | Circle      | Thin   |      3,412.76 ns |     129.391 ns |      67.674 ns |  1.62 |    0.06 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Dashed** |  **7,836,988.89 ns** | **209,708.301 ns** | **124,794.046 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Dashed | 11,513,480.25 ns | 528,577.613 ns | 314,548.059 ns |  1.47 |    0.04 |
| SkiaWithOurTolerance | Cubics      | Dashed | 12,141,886.25 ns | 271,115.622 ns | 179,326.198 ns |  1.55 |    0.03 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Round**  |  **1,433,884.17 ns** |  **45,579.798 ns** |  **27,123.807 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Round  |  1,741,124.84 ns |  83,568.104 ns |  55,275.127 ns |  1.21 |    0.04 |
| SkiaWithOurTolerance | Cubics      | Round  |  2,386,605.83 ns | 255,704.794 ns | 169,132.889 ns |  1.66 |    0.12 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Thin**   |  **1,168,697.12 ns** | **144,794.463 ns** |  **95,772.572 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Thin   |  1,621,595.00 ns |  90,007.209 ns |  59,534.196 ns |  1.40 |    0.12 |
| SkiaWithOurTolerance | Cubics      | Thin   |  2,043,827.54 ns |  10,493.791 ns |   5,488.456 ns |  1.76 |    0.13 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Dashed** |      **1,577.94 ns** |     **116.754 ns** |      **77.226 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Dashed |      2,667.54 ns |     466.246 ns |     308.393 ns |  1.69 |    0.20 |
| SkiaWithOurTolerance | Line        | Dashed |      2,426.62 ns |      20.253 ns |      10.592 ns |  1.54 |    0.07 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Round**  |         **83.51 ns** |       **8.296 ns** |       **5.487 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Round  |        191.94 ns |       4.287 ns |       2.551 ns |  2.31 |    0.14 |
| SkiaWithOurTolerance | Line        | Round  |        196.44 ns |       0.947 ns |       0.495 ns |  2.36 |    0.14 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Thin**   |         **66.34 ns** |       **2.386 ns** |       **1.578 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Thin   |        170.19 ns |       1.196 ns |       0.712 ns |  2.57 |    0.06 |
| SkiaWithOurTolerance | Line        | Thin   |        172.77 ns |       1.438 ns |       0.752 ns |  2.61 |    0.06 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Dashed** |    **639,131.32 ns** |   **3,440.179 ns** |   **2,047.196 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Dashed |  2,444,553.01 ns | 170,355.532 ns | 101,375.844 ns |  3.82 |    0.15 |
| SkiaWithOurTolerance | Polyline    | Dashed |  2,430,283.56 ns |  52,134.336 ns |  31,024.307 ns |  3.80 |    0.05 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Round**  |    **244,642.46 ns** |  **58,881.101 ns** |  **38,946.203 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Round  |  1,337,931.00 ns |  46,116.464 ns |  30,503.185 ns |  5.59 |    0.79 |
| SkiaWithOurTolerance | Polyline    | Round  |  1,284,338.00 ns |  55,812.998 ns |  36,916.843 ns |  5.36 |    0.77 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Thin**   |    **198,653.83 ns** |   **9,792.062 ns** |   **5,827.099 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Thin   |    679,911.80 ns |   7,706.786 ns |   4,030.798 ns |  3.43 |    0.09 |
| SkiaWithOurTolerance | Polyline    | Thin   |    735,520.52 ns |  50,506.883 ns |  30,055.836 ns |  3.71 |    0.17 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Dashed** |      **2,836.95 ns** |      **12.434 ns** |       **7.399 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Dashed |     14,263.31 ns |   1,539.203 ns |   1,018.088 ns |  5.03 |    0.34 |
| SkiaWithOurTolerance | Rect        | Dashed |     12,714.30 ns |     149.725 ns |      78.309 ns |  4.48 |    0.03 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Round**  |        **137.44 ns** |       **2.489 ns** |       **1.302 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Round  |        158.56 ns |       2.581 ns |       1.350 ns |  1.15 |    0.01 |
| SkiaWithOurTolerance | Rect        | Round  |        166.28 ns |       9.020 ns |       4.718 ns |  1.21 |    0.03 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Thin**   |        **139.42 ns** |      **11.161 ns** |       **7.382 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Thin   |        112.10 ns |      10.524 ns |       6.961 ns |  0.81 |    0.06 |
| SkiaWithOurTolerance | Rect        | Thin   |        111.33 ns |       8.833 ns |       5.843 ns |  0.80 |    0.06 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Dashed** |      **4,499.73 ns** |      **30.916 ns** |      **18.398 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Dashed |     15,480.68 ns |   1,244.914 ns |     740.828 ns |  3.44 |    0.16 |
| SkiaWithOurTolerance | RoundedRect | Dashed |     15,491.50 ns |     939.098 ns |     491.167 ns |  3.44 |    0.10 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Round**  |      **1,108.47 ns** |      **35.932 ns** |      **21.383 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Round  |      1,547.46 ns |      76.683 ns |      45.633 ns |  1.40 |    0.05 |
| SkiaWithOurTolerance | RoundedRect | Round  |      1,687.92 ns |      11.632 ns |       6.922 ns |  1.52 |    0.03 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Thin**   |      **1,072.88 ns** |       **7.018 ns** |       **3.671 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Thin   |      1,537.02 ns |       6.975 ns |       3.648 ns |  1.43 |    0.01 |
| SkiaWithOurTolerance | RoundedRect | Thin   |      1,836.30 ns |     250.251 ns |     165.526 ns |  1.71 |    0.15 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Dashed** |    **201,941.31 ns** |   **1,695.768 ns** |     **886.920 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Dashed |    379,911.90 ns |   4,659.086 ns |   2,436.792 ns |  1.88 |    0.01 |
| SkiaWithOurTolerance | Text32      | Dashed |    402,697.54 ns |  36,207.761 ns |  23,949.192 ns |  1.99 |    0.11 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Round**  |    **117,694.93 ns** |     **639.421 ns** |     **334.430 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Round  |    189,084.07 ns |   1,610.724 ns |     958.516 ns |  1.61 |    0.01 |
| SkiaWithOurTolerance | Text32      | Round  |    201,384.86 ns |   2,432.984 ns |   1,447.830 ns |  1.71 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Thin**   |    **102,285.61 ns** |   **4,119.491 ns** |   **2,724.788 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Thin   |    167,168.03 ns |   4,644.371 ns |   2,429.096 ns |  1.64 |    0.05 |
| SkiaWithOurTolerance | Text32      | Thin   |    166,799.14 ns |   6,424.251 ns |   3,822.969 ns |  1.63 |    0.05 |

### StrokeView

| Method     | Path        | Style  | Mean            | Error           | StdDev          | Ratio |
|----------- |------------ |------- |----------------:|----------------:|----------------:|------:|
| **Everything** | **LargeChart**  | **Dashed** |  **8,548,545.7 ns** | **1,220,248.57 ns** |   **807,118.87 ns** |  **1.00** |
| View       | LargeChart  | Dashed |    806,019.1 ns |    30,888.86 ns |    20,431.07 ns |  0.10 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeChart**  | **Solid**  |  **3,651,471.9 ns** |   **187,723.52 ns** |   **124,167.48 ns** |  **1.00** |
| View       | LargeChart  | Solid  |    778,461.5 ns |    80,991.34 ns |    48,196.65 ns |  0.21 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Dashed** |  **1,665,915.8 ns** |   **144,339.24 ns** |    **95,471.47 ns** | **1.000** |
| View       | LargeCircle | Dashed |      3,442.0 ns |        28.31 ns |        14.81 ns | 0.002 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Solid**  |     **79,716.2 ns** |     **1,979.44 ns** |     **1,035.29 ns** |  **1.00** |
| View       | LargeCircle | Solid  |        907.5 ns |       133.97 ns |        79.72 ns |  0.01 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Dashed** | **64,025,422.2 ns** | **2,888,532.30 ns** | **1,718,919.24 ns** | **1.000** |
| View       | LargeMap    | Dashed |    400,677.9 ns |     9,054.97 ns |     4,735.93 ns | 0.006 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Solid**  | **46,195,260.0 ns** | **4,437,323.23 ns** | **2,935,014.58 ns** | **1.000** |
| View       | LargeMap    | Solid  |    429,062.9 ns |    66,458.24 ns |    43,958.01 ns | 0.009 |

### SvgPath

| Method    | Path     | Mean           | Error       | StdDev       | Ratio | RatioSD |
|---------- |--------- |---------------:|------------:|-------------:|------:|--------:|
| **Parse**     | **Cubics**   |    **66,904.2 ns** | **14,874.6 ns** |  **9,838.66 ns** |  **1.00** |    **0.00** |
| SkiaParse | Cubics   |   348,197.1 ns | 56,637.3 ns | 37,462.07 ns |  5.31 |    0.91 |
| Write     | Cubics   |   220,974.8 ns |  3,915.9 ns |  2,048.08 ns |  3.37 |    0.47 |
| SkiaWrite | Cubics   | 1,212,501.2 ns | 17,018.7 ns | 10,127.55 ns | 18.47 |    2.55 |
|           |          |                |             |              |       |         |
| **Parse**     | **Icon**     |       **606.5 ns** |    **147.8 ns** |     **97.75 ns** |  **1.00** |    **0.00** |
| SkiaParse | Icon     |     1,329.7 ns |    198.1 ns |    131.06 ns |  2.24 |    0.37 |
| Write     | Icon     |     2,608.8 ns |    171.9 ns |     89.92 ns |  4.39 |    0.61 |
| SkiaWrite | Icon     |    12,053.3 ns |    360.9 ns |    214.78 ns | 20.29 |    2.75 |
|           |          |                |             |              |       |         |
| **Parse**     | **Polyline** |   **217,507.7 ns** | **22,246.9 ns** | **14,714.98 ns** |  **1.00** |    **0.00** |
| SkiaParse | Polyline |   839,032.4 ns | 15,439.3 ns | 10,212.13 ns |  3.87 |    0.25 |
| Write     | Polyline |   762,792.7 ns | 16,932.9 ns | 11,200.04 ns |  3.52 |    0.23 |
| SkiaWrite | Polyline | 3,692,878.1 ns | 27,049.3 ns | 14,147.31 ns | 17.05 |    1.08 |
|           |          |                |             |              |       |         |
| **Parse**     | **Text32**   |    **51,313.2 ns** |  **2,832.0 ns** |  **1,685.27 ns** |  **1.00** |    **0.00** |
| SkiaParse | Text32   |   278,511.9 ns | 38,890.6 ns | 25,723.71 ns |  5.43 |    0.51 |
| Write     | Text32   |   166,313.5 ns |  2,778.6 ns |  1,453.26 ns |  3.24 |    0.10 |
| SkiaWrite | Text32   |   996,482.9 ns | 29,366.0 ns | 17,475.21 ns | 19.44 |    0.67 |

### TextAnalysis

| Method     | Language | Mean      | Error     | StdDev    |
|----------- |--------- |----------:|----------:|----------:|
| **Properties** | **Arabic**   | **1.0220 ns** | **0.0779 ns** | **0.0464 ns** |
| Clusters   | Arabic   | 0.5983 ns | 0.0552 ns | 0.0328 ns |
| Words      | Arabic   | 2.7282 ns | 0.0315 ns | 0.0165 ns |
| Lines      | Arabic   | 2.2915 ns | 0.1385 ns | 0.0824 ns |
| Scripts    | Arabic   | 1.0617 ns | 0.0765 ns | 0.0455 ns |
| Directions | Arabic   | 8.9314 ns | 0.0807 ns | 0.0422 ns |
| **Properties** | **English**  | **0.9113 ns** | **0.0091 ns** | **0.0054 ns** |
| Clusters   | English  | 0.5024 ns | 0.0904 ns | 0.0598 ns |
| Words      | English  | 2.6977 ns | 0.1310 ns | 0.0779 ns |
| Lines      | English  | 1.3000 ns | 0.1781 ns | 0.1060 ns |
| Scripts    | English  | 0.7121 ns | 0.0080 ns | 0.0042 ns |
| Directions | English  | 0.3000 ns | 0.0183 ns | 0.0109 ns |
| **Properties** | **Japanese** | **0.9704 ns** | **0.1144 ns** | **0.0757 ns** |
| Clusters   | Japanese | 0.4056 ns | 0.0720 ns | 0.0429 ns |
| Words      | Japanese | 2.4491 ns | 0.0882 ns | 0.0461 ns |
| Lines      | Japanese | 4.7653 ns | 1.4575 ns | 0.9641 ns |
| Scripts    | Japanese | 6.1087 ns | 0.3984 ns | 0.2635 ns |
| Directions | Japanese | 0.3678 ns | 0.0083 ns | 0.0044 ns |

### TextLayout

| Method             | Text     | Mean           | Error          | StdDev        | Gen0    | Gen1   | Allocated |
|------------------- |--------- |---------------:|---------------:|--------------:|--------:|-------:|----------:|
| **Build**              | **Arabic**   |  **19,428.796 ns** |    **411.0024 ns** |   **214.9622 ns** |  **2.3077** | **0.1923** |   **38920 B** |
| Create             | Arabic   | 147,151.722 ns | 12,191.8026 ns | 8,064.1225 ns |  8.3333 | 1.3889 |  158256 B |
| BuildNewText       | Arabic   |  21,161.855 ns |    189.3074 ns |    99.0114 ns |  2.2993 | 0.2090 |   39056 B |
| RefillNewText      | Arabic   |  20,805.466 ns |    536.1830 ns |   319.0739 ns |       - |      - |         - |
| BuildThreeWidths   | Arabic   |   8,188.517 ns |    159.0185 ns |    83.1698 ns |  2.2698 |      - |   39187 B |
| MeasureThreeWidths | Arabic   |   3,217.048 ns |    492.4918 ns |   325.7528 ns |       - |      - |         - |
| HitTest            | Arabic   |      45.886 ns |      1.0712 ns |     0.6375 ns |       - |      - |         - |
| GetCaret           | Arabic   |      15.432 ns |      0.1162 ns |     0.0691 ns |       - |      - |         - |
| **Build**              | **English**  |  **13,966.789 ns** |    **298.0735 ns** |   **155.8982 ns** |  **2.0787** | **0.1386** |   **35712 B** |
| Create             | English  |  72,529.242 ns |    924.2289 ns |   483.3896 ns |  9.4477 | 2.1802 |  163488 B |
| BuildNewText       | English  |  74,685.850 ns |  6,898.0353 ns | 4,562.6233 ns |  2.1067 |      - |   35712 B |
| RefillNewText      | English  |  69,567.194 ns |  2,371.5725 ns | 1,568.6484 ns |       - |      - |         - |
| BuildThreeWidths   | English  |   8,554.949 ns |    484.9567 ns |   320.7689 ns |  2.0627 |      - |   35979 B |
| MeasureThreeWidths | English  |   2,916.623 ns |     28.1334 ns |    14.7143 ns |       - |      - |         - |
| HitTest            | English  |      34.837 ns |      0.1605 ns |     0.0840 ns |       - |      - |         - |
| GetCaret           | English  |      16.060 ns |      0.2734 ns |     0.1627 ns |       - |      - |         - |
| **Build**              | **Fallback** |  **55,952.083 ns** |  **6,745.0956 ns** | **4,013.8982 ns** |  **4.2373** | **0.5297** |   **76360 B** |
| Create             | Fallback | 132,484.326 ns |  7,781.2744 ns | 4,069.7569 ns | 14.3229 | 2.6042 |  256528 B |
| BuildNewText       | Fallback |  56,426.504 ns |    994.4680 ns |   520.1260 ns |  4.1274 | 0.5896 |   76360 B |
| RefillNewText      | Fallback |  58,274.211 ns | 10,087.3631 ns | 6,672.1661 ns |       - |      - |         - |
| BuildThreeWidths   | Fallback |  21,102.346 ns |  1,982.6583 ns | 1,179.8481 ns |  4.4071 | 0.8013 |   76792 B |
| MeasureThreeWidths | Fallback |   7,006.898 ns |     69.8340 ns |    41.5571 ns |       - |      - |         - |
| HitTest            | Fallback |      26.276 ns |      0.9187 ns |     0.5467 ns |       - |      - |         - |
| GetCaret           | Fallback |       8.127 ns |      0.3822 ns |     0.2528 ns |       - |      - |         - |
| **Build**              | **Label**    |     **619.628 ns** |     **16.7997 ns** |     **8.7866 ns** |  **0.0614** |      **-** |    **1128 B** |
| Create             | Label    |   2,763.409 ns |     30.9457 ns |    20.4686 ns |  0.3598 |      - |    6448 B |
| BuildNewText       | Label    |   2,539.550 ns |    247.3687 ns |   163.6191 ns |  0.0482 |      - |    1128 B |
| RefillNewText      | Label    |   2,371.237 ns |     38.9602 ns |    23.1846 ns |       - |      - |         - |
| BuildThreeWidths   | Label    |     242.345 ns |      7.0034 ns |     4.1676 ns |  0.0666 |      - |    1128 B |
| MeasureThreeWidths | Label    |      94.330 ns |     18.0502 ns |    11.9391 ns |       - |      - |         - |
| HitTest            | Label    |      17.259 ns |      0.1479 ns |     0.0773 ns |       - |      - |         - |
| GetCaret           | Label    |       8.520 ns |      0.2345 ns |     0.1227 ns |       - |      - |         - |

### TextShaping

| Method | Script     | Mean       | Error     | StdDev    | Gen0   | Allocated |
|------- |----------- |-----------:|----------:|----------:|-------:|----------:|
| **Shape**  | **Arabic**     | **166.665 ns** | **1.8276 ns** | **1.0876 ns** | **0.0016** |      **40 B** |
| Cached | Arabic     |   1.578 ns | 0.0220 ns | 0.0115 ns |      - |         - |
| **Shape**  | **Devanagari** | **332.347 ns** | **3.0495 ns** | **1.8147 ns** |      **-** |      **32 B** |
| Cached | Devanagari |   1.485 ns | 0.0123 ns | 0.0073 ns |      - |         - |
| **Shape**  | **Japanese**   |  **45.502 ns** | **0.2768 ns** | **0.1448 ns** | **0.0018** |      **37 B** |
| Cached | Japanese   |   1.492 ns | 0.0172 ns | 0.0090 ns |      - |         - |
| **Shape**  | **Latin**      |  **71.229 ns** | **0.5226 ns** | **0.3110 ns** | **0.0014** |      **35 B** |
| Cached | Latin      |   1.412 ns | 0.0525 ns | 0.0347 ns |      - |         - |

### Tile

| Method      | Path           | Mean            | Error          | StdDev        | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------ |--------------- |----------------:|---------------:|--------------:|------:|--------:|----------:|------------:|
| **Tile**        | **Circle**         |       **981.81 ns** |      **10.138 ns** |      **5.302 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Circle         |       270.14 ns |      10.430 ns |      6.207 ns |  0.28 |    0.01 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Cubics**         | **4,882,835.07 ns** | **138,947.041 ns** | **82,685.155 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Cubics         |   279,343.24 ns |   4,540.603 ns |  2,374.823 ns |  0.06 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **DashesInPart**   |   **139,984.38 ns** |   **9,099.049 ns** |  **6,018.458 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | DashesInPart   |     2,327.38 ns |      13.452 ns |      8.005 ns |  0.02 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Mix**            |   **333,368.88 ns** |  **34,370.078 ns** | **22,733.679 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Mix            |    22,636.51 ns |   1,647.491 ns |    980.395 ns |  0.07 |    0.01 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Polyline**       |   **136,569.34 ns** |   **8,648.058 ns** |  **5,146.321 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Polyline       |     2,222.41 ns |      52.350 ns |     27.380 ns |  0.02 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **PolylineInPart** |   **131,543.15 ns** |   **1,471.169 ns** |    **769.450 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | PolylineInPart |     2,321.24 ns |      26.834 ns |     14.035 ns |  0.02 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Star192**        |     **2,524.46 ns** |      **71.868 ns** |     **37.588 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Star192        |        28.10 ns |       0.387 ns |      0.231 ns |  0.01 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Star48**         |       **424.58 ns** |      **44.442 ns** |     **26.447 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Star48         |        26.56 ns |       1.481 ns |      0.882 ns |  0.06 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Star768**        |    **11,375.76 ns** |   **1,769.069 ns** |  **1,170.130 ns** | **1.000** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Star768        |        25.98 ns |       0.458 ns |      0.273 ns | 0.002 |    0.00 |         - |          NA |
|             |                |                 |                |               |       |         |           |             |
| **Tile**        | **Text32**         |    **33,379.20 ns** |   **4,022.284 ns** |  **2,660.492 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| FlattenOnly | Text32         |    16,693.68 ns |     161.007 ns |     84.210 ns |  0.50 |    0.04 |         - |          NA |

### Video

| Method                           | Job         | Mean       | Error     | StdDev    | Allocated |
|--------------------------------- |------------ |-----------:|----------:|----------:|----------:|
| NV12                             | All vectors |   915.1 μs |  13.07 μs |   7.78 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | All vectors | 3,498.1 μs | 220.71 μs | 131.34 μs |         - |
| I420                             | All vectors |   919.2 μs |  11.12 μs |   5.82 μs |         - |
| P010                             | All vectors | 1,177.3 μs |  50.72 μs |  30.18 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | All vectors | 5,281.0 μs | 134.82 μs |  80.23 μs |         - |
| NV12                             | No AVX-512  |   949.5 μs |   9.82 μs |   5.84 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | No AVX-512  | 3,745.2 μs | 201.33 μs | 105.30 μs |         - |
| I420                             | No AVX-512  |   965.5 μs |  15.80 μs |   8.27 μs |         - |
| P010                             | No AVX-512  | 1,180.5 μs |  16.92 μs |  10.07 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | No AVX-512  | 5,486.8 μs |  53.46 μs |  35.36 μs |         - |
| NV12                             | No AVX2     |   969.5 μs |  52.21 μs |  27.31 μs |         - |
| &#39;NV12 with the curve of BT.1886&#39; | No AVX2     | 3,559.6 μs |  85.03 μs |  44.47 μs |         - |
| I420                             | No AVX2     |   983.1 μs |  72.65 μs |  43.23 μs |         - |
| P010                             | No AVX2     | 1,248.5 μs |   8.90 μs |   5.29 μs |         - |
| &#39;P010 with PQ, to half floats&#39;   | No AVX2     | 6,757.1 μs | 261.35 μs | 155.53 μs |         - |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### VisibleImages

| Method | Scene     | Mean        | Error      | StdDev    | Allocated |
|------- |---------- |------------:|-----------:|----------:|----------:|
| **Find**   | **Dashboard** |    **14.84 ns** |   **0.312 ns** |  **0.163 ns** |         **-** |
| **Find**   | **Page**      |    **15.35 ns** |   **1.209 ns** |  **0.800 ns** |         **-** |
| **Find**   | **Web shop**  | **2,678.14 ns** | **163.239 ns** | **97.141 ns** |         **-** |

## NVIDIA GeForce RTX 4070

NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.0120 (0.0119 to 0.0120) | 0.0117 (0.0117 to 0.0117) |
| 20 ms | 0.0120 (0.0119 to 0.0120) | 0.0117 (0.0117 to 0.0117) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.0120 (0.0119 to 0.0120) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| The least, sRGB numbers | 0.0062 (0.0062 to 0.0062) | **1.0** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| XenoAtom | 0.0132 (0.0132 to 0.0134) | **1.1** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, no depth | 0.0119 (0.0119 to 0.0120) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, sRGB numbers | 0.0076 (0.0076 to 0.0078) | **1.2** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Ganesh | 0.0059 (0.0058 to 0.0060) | **0.9** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Graphite, 4 samples | 0.0078 (0.0076 to 0.0078) | **1.3** | 0.0060 (0.0060 to 0.0060) | **1.0** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0120 (0.0119 to 0.0120) / 0.0117 (0.0117 to 0.0117) | 0.0062 (0.0062 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0132 (0.0132 to 0.0134) / 0.0117 (0.0117 to 0.0117) | 0.0119 (0.0119 to 0.0120) / 0.0117 (0.0117 to 0.0117) | 0.0076 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0060 (0.0060 to 0.0060) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0134 (0.0134 to 0.0135) / 0.0118 (0.0117 to 0.0118) | 0.0122 (0.0120 to 0.0122) / 0.0118 (0.0118 to 0.0118) | 0.0132 (0.0132 to 0.0132) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0104 (0.0103 to 0.0104) / 0.0085 (0.0085 to 0.0085) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0080 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0135 (0.0135 to 0.0138) / 0.0118 (0.0117 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0134 (0.0132 to 0.0138) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Oklch |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0137 (0.0133 to 0.0137) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Lab |  |  | 0.0135 (0.0135 to 0.0137) / 0.0118 (0.0118 to 0.0118) | 0.0120 (0.0120 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0138 (0.0138 to 0.0138) / 0.0120 (0.0120 to 0.0120) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Lch |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0124 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0138 (0.0137 to 0.0138) / 0.0120 (0.0120 to 0.0120) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Hsl |  |  | 0.0138 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0137 (0.0134 to 0.0138) / 0.0114 (0.0114 to 0.0115) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Hwb |  |  | 0.0138 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0135 (0.0134 to 0.0137) / 0.0114 (0.0114 to 0.0115) | 0.0060 (0.0059 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, DisplayP3 |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0132 (0.0132 to 0.0138) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0080 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, A98Rgb |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0137 (0.0132 to 0.0138) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, ProPhotoRgb |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0125) / 0.0118 (0.0118 to 0.0118) | 0.0134 (0.0132 to 0.0137) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0080 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Rec2020 |  |  | 0.0137 (0.0137 to 0.0138) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0134 (0.0134 to 0.0138) / 0.0113 (0.0113 to 0.0113) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0137 (0.0135 to 0.0137) / 0.0117 (0.0117 to 0.0118) | 0.0120 (0.0120 to 0.0122) / 0.0118 (0.0118 to 0.0118) | 0.0135 (0.0130 to 0.0137) / 0.0110 (0.0110 to 0.0110) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0080) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0137 (0.0137 to 0.0137) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0134 (0.0133 to 0.0134) / 0.0115 (0.0115 to 0.0115) | 0.0062 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0132 (0.0130 to 0.0132) / 0.0110 (0.0109 to 0.0110) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0150 (0.0150 to 0.0151) / 0.0130 (0.0130 to 0.0130) | 0.0137 (0.0135 to 0.0137) / 0.0130 (0.0130 to 0.0130) | 0.0158 (0.0158 to 0.0159) / 0.0141 (0.0141 to 0.0141) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0173 (0.0173 to 0.0174) / 0.0154 (0.0154 to 0.0154) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0086 (0.0086 to 0.0086) / 0.0067 (0.0067 to 0.0067) | 0.0068 (0.0068 to 0.0070) / 0.0065 (0.0065 to 0.0065) | 0.0093 (0.0093 to 0.0093) / 0.0074 (0.0074 to 0.0074) | 0.0031 (0.0031 to 0.0033) / 0.0032 (0.0032 to 0.0032) | 0.0090 (0.0089 to 0.0091) / 0.0070 (0.0070 to 0.0070) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0158 (0.0156 to 0.0158) / 0.0139 (0.0139 to 0.0168) | 0.0145 (0.0143 to 0.0145) / 0.0139 (0.0139 to 0.0170) | 0.0165 (0.0164 to 0.0166) / 0.0149 (0.0149 to 0.0165) | 0.0086 (0.0086 to 0.0088) / 0.0086 (0.0085 to 0.0086) | 0.0218 (0.0218 to 0.0220) / 0.0201 (0.0201 to 0.0233) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0143 (0.0143 to 0.0145) / 0.0123 (0.0123 to 0.0123) | 0.0130 (0.0129 to 0.0132) / 0.0121 (0.0121 to 0.0121) | 0.0182 (0.0182 to 0.0184) / 0.0166 (0.0166 to 0.0166) | 0.0163 (0.0163 to 0.0163) / 0.0155 (0.0155 to 0.0155) | 0.0185 (0.0185 to 0.0186) / 0.0160 (0.0160 to 0.0160) |
| Alpha 0.5: image, with its own size |  |  | 0.0135 (0.0135 to 0.0137) / 0.0118 (0.0118 to 0.0118) | 0.0124 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0124) / 0.0097 (0.0097 to 0.0097) | 0.0111 (0.0111 to 0.0111) / 0.0059 (0.0059 to 0.0059) | 0.0138 (0.0137 to 0.0138) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0138 (0.0138 to 0.0138) / 0.0121 (0.0121 to 0.0121) | 0.0127 (0.0125 to 0.0127) / 0.0120 (0.0120 to 0.0121) | 0.0171 (0.0169 to 0.0172) / 0.0155 (0.0154 to 0.0155) | 0.0062 (0.0062 to 0.0064) / 0.0059 (0.0059 to 0.0059) | 0.0093 (0.0093 to 0.0094) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0243 (0.0241 to 0.0244) / 0.0211 (0.0211 to 0.0211) | 0.0233 (0.0233 to 0.0236) / 0.0233 (0.0233 to 0.0233) | 0.0267 (0.0267 to 0.0270) / 0.0253 (0.0253 to 0.0253) | 0.0290 (0.0290 to 0.0293) / 0.0216 (0.0215 to 0.0216) | 0.0308 (0.0306 to 0.0312) / 0.0127 (0.0127 to 0.0127) |
| Opaque: one color |  |  | 0.0020 (0.0018 to 0.0020) / 0.0017 (0.0017 to 0.0017) | 0.0007 (0.0005 to 0.0007) / 0.0059 (0.0059 to 0.0059) | 0.0018 (0.0018 to 0.0020) / 0.0017 (0.0017 to 0.0017) | 0.0007 (0.0005 to 0.0007) / 0.0000 (0.0000 to 0.0000) | 0.0006 (0.0005 to 0.0008) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0124 (0.0122 to 0.0124) / 0.0014 (0.0014 to 0.0014) | 0.0085 (0.0082 to 0.0085) / 0.0079 (0.0079 to 0.0079) | 0.0138 (0.0138 to 0.0140) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0142 (0.0142 to 0.0142) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0107 to 0.0117) / 0.0103 (0.0102 to 0.0103) | 0.0117 (0.0117 to 0.0120) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0124 (0.0124 to 0.0125) / 0.0014 (0.0014 to 0.0014) | 0.0083 (0.0083 to 0.0085) / 0.0079 (0.0079 to 0.0079) | 0.0135 (0.0135 to 0.0135) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Oklch |  |  | 0.0148 (0.0148 to 0.0150) / 0.0014 (0.0014 to 0.0014) | 0.0120 (0.0112 to 0.0122) / 0.0108 (0.0108 to 0.0108) | 0.0135 (0.0135 to 0.0137) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Lab |  |  | 0.0124 (0.0122 to 0.0124) / 0.0014 (0.0014 to 0.0014) | 0.0083 (0.0083 to 0.0085) / 0.0079 (0.0079 to 0.0079) | 0.0143 (0.0143 to 0.0143) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Lch |  |  | 0.0148 (0.0148 to 0.0150) / 0.0014 (0.0014 to 0.0014) | 0.0114 (0.0114 to 0.0122) / 0.0108 (0.0108 to 0.0108) | 0.0143 (0.0143 to 0.0143) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Hsl |  |  | 0.0142 (0.0142 to 0.0142) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0107 to 0.0117) / 0.0103 (0.0102 to 0.0103) | 0.0143 (0.0142 to 0.0143) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Hwb |  |  | 0.0142 (0.0140 to 0.0143) / 0.0014 (0.0014 to 0.0015) | 0.0109 (0.0107 to 0.0116) / 0.0103 (0.0102 to 0.0103) | 0.0143 (0.0143 to 0.0143) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0075 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, DisplayP3 |  |  | 0.0148 (0.0148 to 0.0148) / 0.0014 (0.0014 to 0.0014) | 0.0116 (0.0112 to 0.0124) / 0.0108 (0.0108 to 0.0108) | 0.0135 (0.0134 to 0.0135) / 0.0014 (0.0014 to 0.0015) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, A98Rgb |  |  | 0.0148 (0.0148 to 0.0150) / 0.0014 (0.0014 to 0.0014) | 0.0120 (0.0112 to 0.0124) / 0.0108 (0.0108 to 0.0109) | 0.0135 (0.0134 to 0.0137) / 0.0014 (0.0014 to 0.0015) | 0.0059 (0.0058 to 0.0060) / 0.0059 (0.0059 to 0.0060) | 0.0073 (0.0073 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, ProPhotoRgb |  |  | 0.0148 (0.0148 to 0.0148) / 0.0015 (0.0015 to 0.0015) | 0.0112 (0.0112 to 0.0114) / 0.0109 (0.0109 to 0.0109) | 0.0140 (0.0138 to 0.0140) / 0.0015 (0.0014 to 0.0015) | 0.0059 (0.0058 to 0.0060) / 0.0060 (0.0059 to 0.0060) | 0.0073 (0.0073 to 0.0075) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Rec2020 |  |  | 0.0148 (0.0148 to 0.0148) / 0.0015 (0.0015 to 0.0015) | 0.0112 (0.0112 to 0.0112) / 0.0109 (0.0109 to 0.0109) | 0.0135 (0.0135 to 0.0135) / 0.0015 (0.0015 to 0.0015) | 0.0059 (0.0059 to 0.0060) / 0.0060 (0.0060 to 0.0060) | 0.0073 (0.0073 to 0.0073) / 0.0000 (0.0000 to 0.0000) |
| Opaque: linear, 2 stops |  |  | 0.0120 (0.0120 to 0.0122) / 0.0014 (0.0014 to 0.0015) | 0.0080 (0.0078 to 0.0081) / 0.0073 (0.0073 to 0.0073) | 0.0143 (0.0143 to 0.0143) / 0.0014 (0.0014 to 0.0015) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0060) | 0.0073 (0.0073 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 8 stops |  |  | 0.0148 (0.0148 to 0.0148) / 0.0014 (0.0014 to 0.0015) | 0.0111 (0.0111 to 0.0114) / 0.0108 (0.0107 to 0.0108) | 0.0137 (0.0137 to 0.0138) / 0.0015 (0.0014 to 0.0015) | 0.0060 (0.0060 to 0.0062) / 0.0060 (0.0060 to 0.0060) | 0.0129 (0.0127 to 0.0130) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: radial, 8 stops |  |  | 0.0158 (0.0158 to 0.0158) / 0.0014 (0.0014 to 0.0015) | 0.0137 (0.0135 to 0.0137) / 0.0131 (0.0130 to 0.0131) | 0.0151 (0.0151 to 0.0151) / 0.0015 (0.0015 to 0.0015) | 0.0060 (0.0060 to 0.0062) / 0.0060 (0.0060 to 0.0060) | 0.0169 (0.0169 to 0.0171) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: two circles, 8 stops |  |  | 0.0086 (0.0086 to 0.0086) / 0.0067 (0.0067 to 0.0067) | 0.0080 (0.0070 to 0.0080) / 0.0065 (0.0065 to 0.0065) | 0.0093 (0.0093 to 0.0093) / 0.0074 (0.0074 to 0.0074) | 0.0033 (0.0032 to 0.0034) / 0.0032 (0.0032 to 0.0032) | 0.0090 (0.0089 to 0.0091) / 0.0070 (0.0070 to 0.0070) |
| Opaque: sweep, 8 stops |  |  | 0.0166 (0.0166 to 0.0168) / 0.0015 (0.0014 to 0.0015) | 0.0145 (0.0143 to 0.0146) / 0.0139 (0.0139 to 0.0139) | 0.0160 (0.0160 to 0.0160) / 0.0015 (0.0015 to 0.0015) | 0.0085 (0.0085 to 0.0085) / 0.0084 (0.0084 to 0.0084) | 0.0216 (0.0215 to 0.0218) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 256 stops |  |  | 0.0148 (0.0148 to 0.0148) / 0.0015 (0.0015 to 0.0015) | 0.0114 (0.0114 to 0.0117) / 0.0109 (0.0109 to 0.0109) | 0.0189 (0.0189 to 0.0189) / 0.0015 (0.0015 to 0.0015) | 0.0163 (0.0163 to 0.0165) / 0.0156 (0.0156 to 0.0156) | 0.0181 (0.0181 to 0.0182) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: image, with its own size |  |  | 0.0142 (0.0142 to 0.0142) / 0.0014 (0.0014 to 0.0014) | 0.0086 (0.0086 to 0.0088) / 0.0059 (0.0059 to 0.0059) | 0.0150 (0.0148 to 0.0150) / 0.0014 (0.0014 to 0.0014) | 0.0111 (0.0109 to 0.0112) / 0.0059 (0.0059 to 0.0059) | 0.0138 (0.0137 to 0.0140) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: image, enlarged 3 times |  |  | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0116 (0.0116 to 0.0117) / 0.0113 (0.0113 to 0.0113) | 0.0179 (0.0178 to 0.0179) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0063) / 0.0060 (0.0059 to 0.0060) | 0.0088 (0.0088 to 0.0089) / -0.0001 (-0.0001 to -0.0001) |
| Opaque: image, reduced to 2/3 |  |  | 0.0269 (0.0267 to 0.0272) / 0.0014 (0.0014 to 0.0014) | 0.0236 (0.0234 to 0.0236) / 0.0232 (0.0232 to 0.0232) | 0.0288 (0.0286 to 0.0288) / 0.0014 (0.0014 to 0.0014) | 0.0296 (0.0295 to 0.0296) / 0.0208 (0.0208 to 0.0210) | 0.0312 (0.0311 to 0.0316) / -0.0000 (-0.0000 to 0.0000) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.016) | 0.021 (0.021 to 0.021) | 0.011 (0.010 to 0.011) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Nothing | the place | 0.021 (0.021 to 0.021), 95 %: 0.022 | 0.016 (0.016 to 0.016), 95 %: 0.017 | 0.021 (0.021 to 0.021), 95 %: 0.021 | 0.011 (0.010 to 0.011), 95 %: 0.011 | 0.010 (0.010 to 0.011), 95 %: 0.011 | 0.011 (0.010 to 0.011), 95 %: 0.011 |
| Nothing | all | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.017) | 0.021 (0.021 to 0.021) | 0.011 (0.010 to 0.011) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Nothing | first frame | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.017) | 0.021 (0.021 to 0.021) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Dashboard | nothing | 0.139 (0.139 to 0.139) | 0.124 (0.123 to 0.124) | 0.126 (0.125 to 0.126) | 0.127 (0.125 to 0.131) | 0.458 (0.457 to 0.460) | 0.795 (0.794 to 0.985) |
| Dashboard | the place | 0.115 (0.071 to 0.140), 95 %: 0.142 | 0.105 (0.079 to 0.125), 95 %: 0.128 | 0.100 (0.060 to 0.122), 95 %: 0.125 | 0.124 (0.056 to 0.145), 95 %: 0.145 | 0.391 (0.261 to 0.452), 95 %: 0.462 | 0.539 (0.297 to 0.798), 95 %: 0.798 |
| Dashboard | all | 0.341 (0.333 to 0.342) | 0.361 (0.348 to 0.369) | 0.345 (0.335 to 0.350) | 0.678 (0.658 to 0.698) | 0.431 (0.415 to 0.450) | 0.728 (0.718 to 0.785) |
| Dashboard | first frame | 0.325 (0.322 to 0.330) | 0.314 (0.313 to 0.317) | 0.331 (0.330 to 0.334) | 0.680 (0.679 to 0.681) | 0.458 (0.458 to 0.459) | 0.794 (0.794 to 0.796) |
| List | nothing | 0.133 (0.131 to 0.134) | 0.177 (0.176 to 0.177) | 0.133 (0.132 to 0.134) | 0.088 (0.088 to 0.089) | 0.473 (0.470 to 0.476) | 0.106 (0.103 to 0.106) |
| List | the place | 0.131 (0.128 to 0.132), 95 %: 0.138 | 0.174 (0.172 to 0.175), 95 %: 0.178 | 0.130 (0.129 to 0.132), 95 %: 0.138 | 0.093 (0.093 to 0.095), 95 %: 0.096 | 0.506 (0.503 to 0.512), 95 %: 0.522 | 0.112 (0.112 to 0.115), 95 %: 0.120 |
| List | all | 0.190 (0.183 to 0.197) | 0.325 (0.316 to 0.340) | 0.192 (0.184 to 0.201) | 0.136 (0.132 to 0.140) | 0.521 (0.511 to 0.540) | 0.141 (0.139 to 0.145) |
| List | first frame | 0.163 (0.163 to 0.165) | 0.251 (0.249 to 0.252) | 0.165 (0.163 to 0.167) | 0.090 (0.089 to 0.090) | 0.482 (0.481 to 0.486) | 0.110 (0.110 to 0.112) |
| Icons | nothing | 0.077 (0.076 to 0.077) | 0.063 (0.062 to 0.064) | 0.074 (0.074 to 0.075) | 0.210 (0.209 to 0.210) | 0.486 (0.484 to 0.495) | 0.120 (0.119 to 0.121) |
| Icons | the place | 0.061 (0.047 to 0.076), 95 %: 0.076 | 0.055 (0.041 to 0.062), 95 %: 0.062 | 0.070 (0.049 to 0.074), 95 %: 0.074 | 0.172 (0.073 to 0.206), 95 %: 0.206 | 0.352 (0.222 to 0.473), 95 %: 0.473 | 0.095 (0.062 to 0.120), 95 %: 0.120 |
| Icons | all | 0.481 (0.479 to 0.485) | 0.470 (0.465 to 0.472) | 0.490 (0.484 to 0.491) | 0.234 (0.228 to 0.239) | 0.594 (0.577 to 0.611) | 0.457 (0.450 to 0.472) |
| Icons | first frame | 0.321 (0.320 to 0.322) | 0.306 (0.306 to 0.308) | 0.328 (0.328 to 0.329) | 0.209 (0.209 to 0.210) | 0.487 (0.486 to 0.488) | 0.120 (0.119 to 0.120) |
| Map | nothing | 0.211 (0.210 to 0.212) | 0.198 (0.198 to 0.204) | 0.220 (0.219 to 0.220) | 1.382 (1.380 to 1.389) | 0.872 (0.860 to 1.095) | 3.397 (3.395 to 3.400) |
| Map | the place | 0.240 (0.153 to 0.246), 95 %: 0.248 | 0.236 (0.198 to 0.281), 95 %: 0.432 | 0.249 (0.222 to 0.296), 95 %: 0.300 | 1.380 (1.008 to 1.487), 95 %: 1.612 | 0.897 (0.649 to 1.133), 95 %: 1.135 | 7.823 (6.753 to 8.089), 95 %: 8.151 |
| Map | all | 0.513 (0.506 to 0.517) | 0.563 (0.557 to 0.568) | 0.529 (0.520 to 0.536) | 9.007 (8.831 to 9.358) | 1.114 (0.920 to 1.158) | 8.798 (8.519 to 8.828) |
| Map | first frame | 0.506 (0.504 to 0.512) | 0.524 (0.522 to 0.525) | 0.526 (0.524 to 0.529) | 9.127 (8.929 to 9.144) | 0.876 (0.875 to 0.887) | 8.153 (8.117 to 8.335) |
| Moving shapes | nothing | 0.117 (0.116 to 0.140) | 0.102 (0.102 to 0.102) | 0.123 (0.123 to 0.123) | 0.284 (0.283 to 0.284) | 0.911 (0.910 to 0.913) | 0.435 (0.434 to 0.436) |
| Moving shapes | the place | 0.117 (0.116 to 0.120), 95 %: 0.132 | 0.103 (0.102 to 0.103), 95 %: 0.105 | 0.123 (0.123 to 0.123), 95 %: 0.124 | 0.284 (0.284 to 0.284), 95 %: 0.290 | 0.914 (0.911 to 0.916), 95 %: 1.102 | 0.435 (0.435 to 0.436), 95 %: 0.437 |
| Moving shapes | what moves | 0.240 (0.239 to 0.245) | 0.225 (0.224 to 0.226) | 0.247 (0.246 to 0.249) | 0.326 (0.324 to 0.331) | 0.942 (0.940 to 0.946) | 0.580 (0.547 to 0.606) |
| Moving shapes | first frame | 0.206 (0.204 to 0.243) | 0.193 (0.193 to 0.197) | 0.211 (0.210 to 0.211) | 0.284 (0.283 to 0.289) | 0.913 (0.912 to 0.915) | 0.435 (0.434 to 0.436) |
| Mixed shapes | what moves | 0.369 (0.368 to 0.369) | 0.398 (0.396 to 0.398) | 0.379 (0.377 to 0.380) | 0.645 (0.640 to 0.646) | 1.381 (1.380 to 1.385) | 0.670 (0.668 to 0.672) |
| Mixed, repeated ground | what moves | 0.445 (0.444 to 0.445) | 0.495 (0.493 to 0.496) | 0.473 (0.473 to 0.474) | 0.676 (0.673 to 0.678) | 1.652 (1.649 to 1.661) | 0.708 (0.705 to 0.716) |
| Mixed, clip by a path | what moves | 0.408 (0.406 to 0.409) | 0.431 (0.430 to 0.432) | 0.419 (0.415 to 0.421) | 0.927 (0.906 to 0.940) | 1.398 (1.395 to 1.407) | 0.697 (0.692 to 0.708) |
| Mixed, often a rare thing | what moves | 0.575 (0.573 to 0.576) | 0.629 (0.628 to 0.632) | 0.582 (0.581 to 0.583) | 0.751 (0.750 to 0.940) | 1.566 (1.562 to 1.577) | 0.933 (0.929 to 0.937) |
| Editor | nothing | 0.052 (0.052 to 0.052) | 0.038 (0.038 to 0.038) | 0.050 (0.050 to 0.050) | 0.022 (0.022 to 0.023) | 0.049 (0.049 to 0.049) | 0.049 (0.049 to 0.049) |
| Editor | the place | 0.052 (0.052 to 0.052), 95 %: 0.053 | 0.038 (0.038 to 0.039), 95 %: 0.039 | 0.050 (0.050 to 0.050), 95 %: 0.051 | 0.022 (0.022 to 0.022), 95 %: 0.023 | 0.049 (0.049 to 0.050), 95 %: 0.050 | 0.049 (0.049 to 0.049), 95 %: 0.050 |
| Editor | all | 0.141 (0.136 to 0.142) | 0.132 (0.129 to 0.137) | 0.138 (0.135 to 0.141) | 0.076 (0.075 to 0.081) | 0.105 (0.103 to 0.107) | 0.104 (0.101 to 0.111) |
| Editor | first frame | 0.052 (0.052 to 0.053) | 0.038 (0.038 to 0.039) | 0.050 (0.050 to 0.050) | 0.022 (0.022 to 0.022) | 0.049 (0.049 to 0.050) | 0.049 (0.049 to 0.049) |
| Page | nothing | 0.075 (0.074 to 0.075) | 0.066 (0.066 to 0.067) | 0.072 (0.071 to 0.072) | 0.046 (0.046 to 0.047) | 0.064 (0.064 to 0.065) | 0.064 (0.064 to 0.064) |
| Page | the place | 0.074 (0.072 to 0.074), 95 %: 0.078 | 0.059 (0.052 to 0.066), 95 %: 0.067 | 0.072 (0.061 to 0.072), 95 %: 0.073 | 0.047 (0.041 to 0.047), 95 %: 0.047 | 0.065 (0.058 to 0.065), 95 %: 0.066 | 0.064 (0.057 to 0.064), 95 %: 0.065 |
| Page | all | 0.155 (0.152 to 0.189) | 0.141 (0.136 to 0.142) | 0.151 (0.147 to 0.175) | 0.087 (0.085 to 0.090) | 0.114 (0.111 to 0.115) | 0.114 (0.111 to 0.116) |
| Page | first frame | 0.075 (0.074 to 0.097) | 0.066 (0.066 to 0.184) | 0.071 (0.070 to 0.072) | 0.047 (0.046 to 0.047) | 0.065 (0.064 to 0.065) | 0.064 (0.064 to 0.064) |
| Cut pictures | nothing | 0.316 (0.315 to 0.316) | 0.329 (0.327 to 0.330) | 0.319 (0.319 to 0.321) | 0.309 (0.309 to 0.309) | 0.394 (0.392 to 0.401) | 0.384 (0.383 to 0.384) |
| Cut pictures | the place | 0.323 (0.320 to 0.333), 95 %: 0.339 | 0.343 (0.333 to 0.347), 95 %: 0.511 | 0.328 (0.323 to 0.336), 95 %: 0.344 | 0.320 (0.314 to 0.324), 95 %: 0.324 | 0.404 (0.401 to 0.417), 95 %: 0.422 | 0.399 (0.385 to 0.421), 95 %: 0.424 |
| Cut pictures | all | 0.429 (0.426 to 0.430) | 0.444 (0.443 to 0.447) | 0.434 (0.428 to 0.437) | 0.349 (0.344 to 0.350) | 0.587 (0.567 to 0.589) | 0.629 (0.621 to 0.643) |
| Cut pictures | first frame | 0.335 (0.334 to 0.338) | 0.347 (0.346 to 0.347) | 0.338 (0.338 to 0.340) | 0.309 (0.309 to 0.309) | 0.394 (0.393 to 0.401) | 0.384 (0.382 to 0.384) |
| Fading rows | nothing | 0.240 (0.240 to 0.240) | 0.220 (0.220 to 0.221) | 0.226 (0.225 to 0.226) | 0.187 (0.186 to 0.190) | 0.467 (0.463 to 0.470) | 0.279 (0.277 to 0.284) |
| Fading rows | the place | 0.242 (0.240 to 0.244), 95 %: 0.248 | 0.222 (0.222 to 0.225), 95 %: 0.227 | 0.229 (0.228 to 0.233), 95 %: 0.235 | 0.190 (0.187 to 0.192), 95 %: 0.202 | 0.472 (0.467 to 0.473), 95 %: 0.477 | 0.282 (0.280 to 0.287), 95 %: 0.292 |
| Fading rows | all | 0.373 (0.359 to 0.385) | 0.341 (0.332 to 0.348) | 0.373 (0.361 to 0.387) | 0.261 (0.256 to 0.265) | 0.597 (0.588 to 0.613) | 0.461 (0.456 to 0.466) |
| Fading rows | first frame | 0.285 (0.284 to 0.288) | 0.266 (0.265 to 0.268) | 0.271 (0.270 to 0.272) | 0.198 (0.196 to 0.198) | 0.473 (0.472 to 0.475) | 0.282 (0.281 to 0.283) |
| Small groups | nothing | 0.214 (0.214 to 0.214) | 0.195 (0.194 to 0.195) | 0.208 (0.208 to 0.209) | 0.572 (0.569 to 0.582) | 1.503 (1.501 to 1.518) | 0.912 (0.911 to 1.287) |
| Small groups | the place | 0.207 (0.202 to 0.212), 95 %: 0.214 | 0.185 (0.180 to 0.192), 95 %: 0.390 | 0.200 (0.195 to 0.207), 95 %: 0.409 | 0.568 (0.564 to 0.574), 95 %: 0.580 | 1.454 (1.412 to 1.875), 95 %: 1.875 | 0.907 (0.898 to 0.967), 95 %: 1.091 |
| Small groups | all | 0.299 (0.288 to 0.309) | 0.272 (0.264 to 0.280) | 0.301 (0.289 to 0.308) | 0.614 (0.603 to 0.620) | 1.539 (1.445 to 1.548) | 1.467 (1.461 to 1.492) |
| Small groups | first frame | 0.257 (0.257 to 0.258) | 0.238 (0.236 to 0.238) | 0.252 (0.252 to 0.252) | 0.573 (0.570 to 0.580) | 1.513 (1.501 to 1.520) | 0.913 (0.913 to 0.914) |
| Nested layers | nothing | 0.751 (0.749 to 0.753) | 0.726 (0.725 to 0.726) | 0.731 (0.727 to 0.733) | 0.327 (0.327 to 0.327) | 0.380 (0.379 to 0.380) | 0.381 (0.380 to 0.381) |
| Nested layers | the place | 0.752 (0.752 to 0.752), 95 %: 0.758 | 0.726 (0.725 to 0.728), 95 %: 0.925 | 0.730 (0.727 to 0.731), 95 %: 0.737 | 0.328 (0.327 to 0.328), 95 %: 0.329 | 0.380 (0.379 to 0.381), 95 %: 0.383 | 0.381 (0.381 to 0.383), 95 %: 0.564 |
| Nested layers | all | 0.736 (0.693 to 0.773) | 0.711 (0.669 to 0.742) | 0.724 (0.682 to 0.763) | 0.342 (0.332 to 0.350) | 0.400 (0.390 to 0.411) | 0.400 (0.391 to 0.412) |
| Nested layers | first frame | 0.754 (0.750 to 0.756) | 0.726 (0.723 to 0.727) | 0.729 (0.728 to 0.731) | 0.327 (0.326 to 0.327) | 0.380 (0.379 to 0.380) | 0.381 (0.380 to 0.381) |
| Blended cards | nothing | 0.406 (0.406 to 0.407) | 0.394 (0.393 to 0.396) | 0.407 (0.406 to 0.408) | 0.341 (0.340 to 0.343) | 0.531 (0.531 to 0.532) | 0.537 (0.534 to 0.538) |
| Blended cards | the place | 0.406 (0.406 to 0.407), 95 %: 0.412 | 0.397 (0.396 to 0.399), 95 %: 0.581 | 0.408 (0.407 to 0.408), 95 %: 0.593 | 0.342 (0.341 to 0.342), 95 %: 0.348 | 0.533 (0.531 to 0.534), 95 %: 0.541 | 0.537 (0.533 to 0.539), 95 %: 0.547 |
| Blended cards | all | 0.416 (0.408 to 0.428) | 0.406 (0.392 to 0.420) | 0.416 (0.411 to 0.432) | 0.376 (0.373 to 0.381) | 0.545 (0.542 to 0.551) | 0.558 (0.551 to 0.562) |
| Blended cards | first frame | 0.416 (0.415 to 0.416) | 0.405 (0.404 to 0.415) | 0.416 (0.415 to 0.417) | 0.340 (0.339 to 0.341) | 0.533 (0.532 to 0.536) | 0.537 (0.536 to 0.538) |
| Shadows | nothing | 0.259 (0.259 to 0.260) | 0.509 (0.509 to 0.510) | 0.257 (0.256 to 0.258) | 0.147 (0.147 to 0.148) | 0.130 (0.129 to 0.130) | 0.129 (0.129 to 0.130) |
| Shadows | the place | 0.256 (0.255 to 0.260), 95 %: 0.262 | 0.512 (0.507 to 0.514), 95 %: 0.882 | 0.257 (0.254 to 0.258), 95 %: 0.259 | 0.146 (0.145 to 0.149), 95 %: 0.347 | 0.130 (0.130 to 0.132), 95 %: 0.134 | 0.131 (0.130 to 0.132), 95 %: 0.329 |
| Shadows | all | 0.268 (0.257 to 0.270) | 0.541 (0.518 to 0.550) | 0.265 (0.256 to 0.267) | 1.855 (1.745 to 1.946) | 0.139 (0.136 to 0.142) | 0.139 (0.136 to 0.142) |
| Shadows | first frame | 0.260 (0.260 to 0.260) | 0.510 (0.510 to 0.512) | 0.257 (0.256 to 0.258) | 0.147 (0.146 to 0.148) | 0.130 (0.130 to 0.131) | 0.130 (0.128 to 0.131) |
| Soft icons | nothing | 0.193 (0.192 to 0.193) | 0.175 (0.175 to 0.178) | 0.193 (0.193 to 0.193) | 1.825 (1.804 to 1.850) | 2.743 (2.732 to 2.746) | 1.990 (1.980 to 1.999) |
| Soft icons | the place | 0.187 (0.180 to 0.190), 95 %: 0.193 | 0.174 (0.169 to 0.176), 95 %: 0.354 | 0.188 (0.180 to 0.191), 95 %: 0.194 | 1.812 (1.629 to 1.830), 95 %: 1.984 | 2.732 (2.486 to 2.741), 95 %: 3.117 | 1.999 (1.804 to 2.070), 95 %: 2.267 |
| Soft icons | all | 0.290 (0.284 to 0.296) | 0.270 (0.263 to 0.281) | 0.290 (0.282 to 0.295) | 2.006 (1.878 to 2.118) | 2.883 (2.858 to 2.895) | 2.941 (2.924 to 3.353) |
| Soft icons | first frame | 0.240 (0.239 to 0.241) | 0.224 (0.223 to 0.224) | 0.241 (0.241 to 0.241) | 1.821 (1.815 to 1.835) | 2.743 (2.741 to 2.746) | 1.991 (1.989 to 1.998) |
| Blurred window | nothing | 0.440 (0.440 to 0.441) | 0.460 (0.459 to 0.461) | 0.440 (0.437 to 0.440) | 0.230 (0.230 to 0.231) | 0.674 (0.673 to 0.675) | 0.905 (0.904 to 0.906) |
| Blurred window | the place | 0.415 (0.381 to 0.444), 95 %: 0.612 | 0.433 (0.399 to 0.466), 95 %: 0.468 | 0.411 (0.380 to 0.440), 95 %: 0.477 | 0.229 (0.197 to 0.263), 95 %: 0.267 | 0.652 (0.603 to 0.684), 95 %: 0.689 | 0.670 (0.437 to 1.054), 95 %: 1.054 |
| Blurred window | all | 0.618 (0.609 to 0.625) | 0.639 (0.629 to 0.649) | 0.620 (0.611 to 0.624) | 0.778 (0.755 to 0.797) | 0.658 (0.651 to 0.685) | 0.845 (0.835 to 1.038) |
| Blurred window | first frame | 0.625 (0.623 to 0.628) | 0.647 (0.646 to 0.649) | 0.624 (0.623 to 0.628) | 0.776 (0.776 to 0.777) | 0.674 (0.673 to 0.676) | 0.905 (0.904 to 0.906) |
| Slanted blur | nothing | 1.777 (1.772 to 1.781) | 1.759 (1.726 to 1.761) | 1.774 (1.759 to 1.784) | 1.813 (1.813 to 1.816) | 1.300 (1.292 to 1.331) | 1.848 (1.845 to 1.849) |
| Slanted blur | the place | 1.730 (1.706 to 1.768), 95 %: 1.916 | 1.710 (1.644 to 1.753), 95 %: 1.891 | 1.728 (1.708 to 1.774), 95 %: 1.959 | 1.658 (1.184 to 1.976), 95 %: 1.976 | 1.285 (1.186 to 1.314), 95 %: 1.526 | 1.865 (1.371 to 1.989), 95 %: 1.991 |
| Slanted blur | all | 2.090 (2.077 to 2.128) | 2.079 (2.055 to 2.100) | 2.097 (2.079 to 2.120) | 1.735 (1.687 to 1.779) | 1.262 (1.242 to 1.288) | 1.905 (1.846 to 1.963) |
| Slanted blur | first frame | 1.930 (1.926 to 1.937) | 1.914 (1.908 to 1.920) | 1.926 (1.921 to 1.929) | 1.815 (1.813 to 1.815) | 1.296 (1.286 to 1.326) | 1.990 (1.986 to 1.996) |
| Glass cards | nothing | 0.519 (0.517 to 0.522) | 0.509 (0.508 to 0.512) | 0.514 (0.513 to 0.516) | 0.307 (0.304 to 0.309) | 0.711 (0.708 to 0.720) | 1.036 (1.034 to 1.037) |
| Glass cards | the place | 0.490 (0.455 to 0.519), 95 %: 0.879 | 0.477 (0.443 to 0.507), 95 %: 0.513 | 0.481 (0.448 to 0.516), 95 %: 0.704 | 0.308 (0.247 to 0.338), 95 %: 0.458 | 0.608 (0.501 to 0.705), 95 %: 0.720 | 0.777 (0.532 to 1.037), 95 %: 1.037 |
| Glass cards | all | 0.690 (0.684 to 0.714) | 0.679 (0.674 to 0.700) | 0.687 (0.682 to 0.707) | 0.859 (0.840 to 0.884) | 0.679 (0.659 to 0.695) | 0.971 (0.957 to 1.027) |
| Glass cards | first frame | 0.704 (0.697 to 0.708) | 0.690 (0.688 to 0.692) | 0.694 (0.693 to 0.695) | 0.861 (0.859 to 0.862) | 0.717 (0.714 to 0.719) | 1.035 (1.033 to 1.037) |
| Seamless map | nothing | 2.180 (2.172 to 2.182) | 2.165 (2.154 to 2.168) | 2.178 (2.176 to 2.182) | 1.385 (1.383 to 1.387) | 0.878 (0.867 to 0.921) | 3.401 (3.397 to 3.608) |
| Seamless map | the place | 2.134 (1.763 to 2.182), 95 %: 2.386 | 2.122 (1.726 to 2.161), 95 %: 2.324 | 2.133 (1.751 to 2.182), 95 %: 2.182 | 1.372 (1.022 to 1.565), 95 %: 1.565 | 0.889 (0.656 to 1.282), 95 %: 1.282 | 7.935 (6.571 to 8.113), 95 %: 8.198 |
| Seamless map | all | 2.347 (2.313 to 2.366) | 2.324 (2.280 to 2.342) | 2.353 (2.308 to 2.362) | 9.016 (8.770 to 9.165) | 1.114 (0.920 to 1.120) | 8.802 (8.550 to 9.113) |
| Seamless map | first frame | 2.287 (2.285 to 2.289) | 2.274 (2.264 to 2.277) | 2.293 (2.287 to 2.296) | 8.941 (8.932 to 9.142) | 0.880 (0.879 to 1.062) | 8.151 (8.118 to 8.330) |
| Web article | nothing | 0.056 (0.056 to 0.056) | 0.071 (0.071 to 0.071) | 0.058 (0.058 to 0.058) | 0.039 (0.039 to 0.039) | 0.219 (0.218 to 0.221) | 0.061 (0.061 to 0.062) |
| Web article | the place | 0.051 (0.049 to 0.056), 95 %: 0.058 | 0.046 (0.042 to 0.069), 95 %: 0.069 | 0.050 (0.048 to 0.055), 95 %: 0.056 | 0.037 (0.035 to 0.039), 95 %: 0.039 | 0.183 (0.172 to 0.214), 95 %: 0.369 | 0.058 (0.056 to 0.063), 95 %: 0.063 |
| Web article | the place, by parts of a pixel | 0.050 (0.048 to 0.059), 95 %: 0.059 | 0.052 (0.042 to 0.069), 95 %: 0.069 | 0.053 (0.049 to 0.064), 95 %: 0.065 | 0.038 (0.037 to 0.041), 95 %: 0.042 | 0.181 (0.175 to 0.198), 95 %: 0.203 | 0.058 (0.057 to 0.060), 95 %: 0.061 |
| Web article | what moves | 0.080 (0.080 to 0.080) | 0.071 (0.071 to 0.071) | 0.085 (0.084 to 0.085) | 0.048 (0.048 to 0.048) | 0.228 (0.227 to 0.232) | 0.079 (0.079 to 0.083) |
| Web article | first frame | 0.127 (0.125 to 0.130) | 0.141 (0.139 to 0.142) | 0.128 (0.127 to 0.130) | 0.039 (0.039 to 0.040) | 0.220 (0.218 to 0.221) | 0.066 (0.062 to 0.067) |
| Web shop | nothing | 0.194 (0.194 to 0.201) | 0.342 (0.341 to 0.345) | 0.206 (0.206 to 0.206) | 0.116 (0.115 to 0.117) | 0.431 (0.430 to 0.443) | 0.129 (0.129 to 0.135) |
| Web shop | the place | 0.173 (0.165 to 0.185), 95 %: 0.212 | 0.333 (0.312 to 0.340), 95 %: 0.346 | 0.175 (0.171 to 0.191), 95 %: 0.201 | 0.137 (0.121 to 0.141), 95 %: 0.142 | 0.418 (0.383 to 0.432), 95 %: 0.441 | 0.125 (0.110 to 0.130), 95 %: 0.136 |
| Web shop | the place, by parts of a pixel | 0.264 (0.234 to 0.295), 95 %: 0.433 | 0.547 (0.533 to 0.554), 95 %: 0.554 | 0.245 (0.232 to 0.289), 95 %: 0.297 | 0.137 (0.121 to 0.139), 95 %: 0.140 | 0.411 (0.390 to 0.439), 95 %: 0.439 | 0.116 (0.110 to 0.130), 95 %: 0.138 |
| Web shop | what moves | 0.206 (0.196 to 0.215) | 0.355 (0.349 to 0.357) | 0.209 (0.208 to 0.223) | 0.117 (0.116 to 0.119) | 0.429 (0.428 to 0.450) | 0.130 (0.127 to 0.133) |
| Web shop | first frame | 0.416 (0.393 to 0.429) | 0.547 (0.544 to 0.567) | 0.404 (0.396 to 0.406) | 0.117 (0.117 to 0.119) | 0.437 (0.434 to 0.442) | 0.135 (0.133 to 0.135) |
| Web tables | nothing | 0.130 (0.130 to 0.133) | 0.238 (0.238 to 0.239) | 0.130 (0.129 to 0.131) | 0.154 (0.153 to 0.154) | 0.409 (0.401 to 0.415) | 0.170 (0.169 to 0.171) |
| Web tables | the place | 0.146 (0.139 to 0.149), 95 %: 0.173 | 0.250 (0.240 to 0.256), 95 %: 0.265 | 0.155 (0.137 to 0.162), 95 %: 0.326 | 0.156 (0.155 to 0.158), 95 %: 0.159 | 0.407 (0.404 to 0.421), 95 %: 0.430 | 0.174 (0.173 to 0.175), 95 %: 0.177 |
| Web tables | the place, by parts of a pixel | 0.172 (0.164 to 0.181), 95 %: 0.192 | 0.278 (0.274 to 0.282), 95 %: 0.287 | 0.167 (0.162 to 0.172), 95 %: 0.344 | 0.166 (0.166 to 0.168), 95 %: 0.169 | 0.477 (0.468 to 0.481), 95 %: 0.505 | 0.194 (0.194 to 0.196), 95 %: 0.198 |
| Web tables | what moves | 0.149 (0.143 to 0.163) | 0.255 (0.254 to 0.257) | 0.147 (0.145 to 0.149) | 0.170 (0.166 to 0.171) | 0.421 (0.419 to 0.430) | 0.173 (0.172 to 0.174) |
| Web tables | first frame | 0.168 (0.165 to 0.171) | 0.284 (0.283 to 0.285) | 0.165 (0.164 to 0.169) | 0.194 (0.192 to 0.196) | 0.417 (0.416 to 0.421) | 0.171 (0.169 to 0.172) |
| Web feed | nothing | 0.247 (0.247 to 0.248) | 0.235 (0.234 to 0.237) | 0.250 (0.249 to 0.251) | 0.084 (0.084 to 0.085) | 0.403 (0.401 to 0.403) | 0.120 (0.119 to 0.121) |
| Web feed | the place | 0.239 (0.238 to 0.246), 95 %: 0.425 | 0.227 (0.225 to 0.237), 95 %: 0.237 | 0.241 (0.240 to 0.247), 95 %: 0.269 | 0.086 (0.085 to 0.088), 95 %: 0.090 | 0.419 (0.406 to 0.420), 95 %: 0.428 | 0.120 (0.118 to 0.124), 95 %: 0.314 |
| Web feed | the place, by parts of a pixel | 0.254 (0.250 to 0.257), 95 %: 0.257 | 0.244 (0.239 to 0.245), 95 %: 0.246 | 0.257 (0.255 to 0.257), 95 %: 0.258 | 0.087 (0.086 to 0.091), 95 %: 0.281 | 0.420 (0.414 to 0.424), 95 %: 0.433 | 0.120 (0.119 to 0.122), 95 %: 0.312 |
| Web feed | what moves | 0.260 (0.248 to 0.266) | 0.252 (0.235 to 0.261) | 0.262 (0.249 to 0.270) | 0.088 (0.086 to 0.090) | 0.470 (0.404 to 0.476) | 0.129 (0.119 to 0.131) |
| Web feed | first frame | 0.313 (0.311 to 0.314) | 0.302 (0.301 to 0.306) | 0.317 (0.315 to 0.349) | 0.085 (0.084 to 0.085) | 0.404 (0.402 to 0.413) | 0.120 (0.119 to 0.121) |
| Web animations | nothing | 0.394 (0.389 to 0.396) | 0.462 (0.461 to 0.465) | 0.403 (0.401 to 0.406) | 0.184 (0.183 to 0.185) | 0.670 (0.669 to 0.672) | 0.248 (0.247 to 0.254) |
| Web animations | the place | 0.370 (0.213 to 0.384), 95 %: 0.401 | 0.467 (0.341 to 0.489), 95 %: 0.506 | 0.377 (0.223 to 0.399), 95 %: 0.415 | 0.190 (0.165 to 0.196), 95 %: 0.196 | 0.583 (0.447 to 0.656), 95 %: 0.661 | 0.231 (0.145 to 0.266), 95 %: 0.278 |
| Web animations | the place, by parts of a pixel | 0.504 (0.322 to 0.530), 95 %: 0.534 | 0.698 (0.553 to 0.706), 95 %: 0.900 | 0.517 (0.394 to 0.577), 95 %: 0.580 | 0.195 (0.161 to 0.196), 95 %: 0.201 | 0.575 (0.442 to 0.677), 95 %: 0.681 | 0.239 (0.146 to 0.270), 95 %: 0.270 |
| Web animations | what moves | 0.514 (0.396 to 0.571) | 0.542 (0.398 to 0.597) | 0.529 (0.413 to 0.566) | 0.356 (0.287 to 0.447) | 0.685 (0.677 to 0.833) | 0.285 (0.198 to 0.335) |
| Web animations | first frame | 0.416 (0.413 to 0.417) | 0.483 (0.481 to 0.492) | 0.424 (0.423 to 0.426) | 0.184 (0.183 to 0.186) | 0.673 (0.670 to 0.679) | 0.250 (0.249 to 0.265) |
| Web game | nothing | 0.359 (0.359 to 0.362) | 0.348 (0.347 to 0.348) | 0.358 (0.358 to 0.359) | 0.145 (0.145 to 0.147) | 0.604 (0.603 to 0.609) | 0.226 (0.226 to 0.228) |
| Web game | the place | 0.343 (0.217 to 0.367), 95 %: 0.378 | 0.327 (0.199 to 0.353), 95 %: 0.354 | 0.341 (0.212 to 0.366), 95 %: 0.370 | 0.260 (0.132 to 0.327), 95 %: 0.341 | 0.587 (0.372 to 0.609), 95 %: 0.632 | 0.223 (0.059 to 0.544), 95 %: 0.544 |
| Web game | the place, by parts of a pixel | 0.348 (0.187 to 0.389), 95 %: 0.392 | 0.365 (0.221 to 0.383), 95 %: 0.385 | 0.342 (0.193 to 0.392), 95 %: 0.393 | 0.837 (0.239 to 0.853), 95 %: 0.854 | 0.604 (0.403 to 0.626), 95 %: 0.922 | 0.559 (0.059 to 0.588), 95 %: 0.591 |
| Web game | what moves | 0.357 (0.355 to 0.362) | 0.348 (0.343 to 0.349) | 0.359 (0.355 to 0.361) | 0.145 (0.145 to 0.146) | 0.609 (0.605 to 0.618) | 0.586 (0.584 to 0.587) |
| Web game | first frame | 0.451 (0.449 to 0.451) | 0.439 (0.438 to 0.439) | 0.451 (0.450 to 0.456) | 0.845 (0.844 to 0.848) | 0.617 (0.610 to 0.622) | 0.583 (0.582 to 0.586) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.008 (0.008 to 0.011) | 0.008 (0.007 to 0.010) | 0.008 (0.008 to 0.011) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.013) | 0.009 (0.009 to 0.012) |
| Nothing | the place | 0.008 (0.008 to 0.011), 95 %: 0.018 | 0.008 (0.007 to 0.010), 95 %: 0.015 | 0.008 (0.008 to 0.011), 95 %: 0.019 | 0.009 (0.009 to 0.011), 95 %: 0.033 | 0.009 (0.009 to 0.013), 95 %: 0.037 | 0.009 (0.009 to 0.013), 95 %: 0.037 |
| Nothing | all | 0.008 (0.008 to 0.011) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.010) | 0.010 (0.009 to 0.011) | 0.009 (0.009 to 0.013) | 0.009 (0.009 to 0.012) |
| Nothing | first frame | 0.010 (0.008 to 0.011) | 0.008 (0.007 to 0.010) | 0.008 (0.008 to 0.008) | 0.010 (0.009 to 0.011) | 0.010 (0.009 to 0.013) | 0.009 (0.009 to 0.010) |
| Dashboard | nothing | 0.064 (0.059 to 0.084) | 0.058 (0.058 to 0.061) | 0.064 (0.063 to 0.091) | 0.964 (0.959 to 0.980) | 0.388 (0.388 to 0.391) | 11.828 (11.695 to 11.871) |
| Dashboard | the place | 0.057 (0.050 to 0.069), 95 %: 0.098 | 0.051 (0.048 to 0.055), 95 %: 0.084 | 0.060 (0.058 to 0.079), 95 %: 0.106 | 0.728 (0.505 to 1.441), 95 %: 1.515 | 0.335 (0.232 to 0.397), 95 %: 0.473 | 8.248 (4.243 to 11.997), 95 %: 11.997 |
| Dashboard | all | 0.257 (0.257 to 0.312) | 0.255 (0.255 to 0.257) | 0.266 (0.262 to 0.281) | 9.706 (9.667 to 10.170) | 0.419 (0.407 to 0.659) | 11.735 (11.484 to 15.000) |
| Dashboard | first frame | 0.253 (0.249 to 0.338) | 0.248 (0.241 to 0.296) | 0.252 (0.248 to 0.257) | 9.761 (9.708 to 9.903) | 0.401 (0.399 to 0.450) | 11.812 (11.656 to 12.162) |
| List | nothing | 0.055 (0.054 to 0.057) | 0.055 (0.052 to 0.083) | 0.073 (0.072 to 0.112) | 0.312 (0.311 to 0.504) | 0.435 (0.435 to 0.439) | 0.493 (0.487 to 0.843) |
| List | the place | 0.055 (0.055 to 0.057), 95 %: 0.097 | 0.054 (0.053 to 0.085), 95 %: 0.115 | 0.074 (0.073 to 0.076), 95 %: 0.117 | 0.319 (0.319 to 0.546), 95 %: 0.564 | 0.455 (0.449 to 0.700), 95 %: 0.739 | 0.500 (0.495 to 0.507), 95 %: 0.748 |
| List | all | 0.153 (0.152 to 0.192) | 0.158 (0.149 to 0.193) | 0.171 (0.171 to 0.172) | 0.437 (0.435 to 0.453) | 0.466 (0.459 to 0.695) | 1.135 (1.103 to 1.168) |
| List | first frame | 0.170 (0.137 to 0.285) | 0.156 (0.131 to 0.270) | 0.191 (0.169 to 0.309) | 0.534 (0.521 to 0.848) | 0.645 (0.624 to 0.674) | 0.731 (0.722 to 0.755) |
| Icons | nothing | 0.196 (0.194 to 0.316) | 0.192 (0.191 to 0.195) | 0.217 (0.215 to 0.339) | 2.260 (2.244 to 2.370) | 3.693 (3.650 to 3.716) | 3.609 (3.553 to 3.655) |
| Icons | the place | 0.101 (0.092 to 0.117), 95 %: 0.193 | 0.104 (0.080 to 0.113), 95 %: 0.192 | 0.114 (0.102 to 0.131), 95 %: 0.221 | 1.071 (0.449 to 3.432), 95 %: 3.366 | 1.751 (0.568 to 3.609), 95 %: 3.636 | 2.276 (1.109 to 4.826), 95 %: 4.589 |
| Icons | all | 1.391 (1.145 to 1.450) | 1.170 (1.162 to 1.381) | 1.195 (1.188 to 1.464) | 2.285 (2.279 to 2.335) | 3.670 (3.649 to 5.097) | 17.645 (17.250 to 18.134) |
| Icons | first frame | 0.376 (0.362 to 0.393) | 0.379 (0.369 to 0.418) | 0.400 (0.385 to 0.564) | 2.326 (2.288 to 2.379) | 3.723 (3.681 to 3.780) | 3.674 (3.622 to 3.737) |
| Map | nothing | 0.254 (0.251 to 0.352) | 0.247 (0.246 to 0.249) | 0.257 (0.256 to 0.257) | 14.603 (14.289 to 19.507) | 1.881 (1.855 to 1.895) | 25.293 (25.068 to 27.698) |
| Map | the place | 0.366 (0.307 to 0.386), 95 %: 0.540 | 0.359 (0.302 to 0.388), 95 %: 0.567 | 0.369 (0.309 to 0.391), 95 %: 0.618 | 12.195 (7.138 to 14.975), 95 %: 44.303 | 1.879 (1.531 to 2.709), 95 %: 2.717 | 49.774 (41.092 to 50.844), 95 %: 51.529 |
| Map | all | 1.520 (1.463 to 1.598) | 1.565 (1.532 to 1.843) | 1.540 (1.497 to 1.858) | 47.955 (46.325 to 54.340) | 2.040 (1.898 to 2.183) | 53.735 (52.028 to 54.466) |
| Map | first frame | 2.021 (1.926 to 2.101) | 2.082 (2.017 to 2.128) | 2.011 (1.827 to 2.072) | 48.462 (46.651 to 49.452) | 2.180 (2.063 to 2.979) | 51.400 (49.954 to 57.390) |
| Moving shapes | nothing | 0.500 (0.496 to 0.503) | 0.501 (0.497 to 0.503) | 0.875 (0.871 to 0.877) | 5.855 (5.801 to 6.066) | 6.323 (6.245 to 6.400) | 10.838 (10.711 to 11.741) |
| Moving shapes | the place | 0.701 (0.678 to 0.707), 95 %: 1.110 | 0.702 (0.682 to 0.713), 95 %: 1.052 | 1.070 (1.055 to 1.143), 95 %: 1.572 | 6.509 (6.189 to 8.306), 95 %: 9.247 | 6.823 (6.773 to 7.024), 95 %: 7.079 | 11.374 (11.045 to 11.714), 95 %: 11.857 |
| Moving shapes | what moves | 1.091 (1.083 to 1.106) | 1.547 (1.085 to 1.607) | 1.457 (1.448 to 1.473) | 21.157 (20.507 to 27.759) | 7.208 (7.168 to 7.850) | 12.725 (12.362 to 12.902) |
| Moving shapes | first frame | 0.935 (0.927 to 0.986) | 0.966 (0.910 to 1.245) | 1.311 (1.258 to 1.724) | 5.873 (5.803 to 6.409) | 6.590 (6.355 to 6.797) | 11.378 (11.000 to 14.432) |
| Mixed shapes | what moves | 1.466 (1.458 to 2.165) | 1.463 (1.446 to 1.513) | 1.883 (1.728 to 2.457) | 27.034 (26.602 to 27.303) | 8.693 (8.584 to 8.934) | 14.752 (14.043 to 15.044) |
| Mixed, repeated ground | what moves | 1.512 (1.491 to 1.988) | 1.498 (1.463 to 2.184) | 1.891 (1.798 to 2.731) | 27.884 (26.813 to 36.494) | 8.874 (8.777 to 8.978) | 14.228 (13.999 to 15.469) |
| Mixed, clip by a path | what moves | 1.871 (1.851 to 1.924) | 1.835 (1.797 to 1.885) | 2.132 (2.106 to 2.736) | 31.750 (30.803 to 33.761) | 8.986 (8.695 to 10.643) | 16.439 (15.865 to 22.731) |
| Mixed, often a rare thing | what moves | 2.031 (2.011 to 2.260) | 2.015 (1.986 to 2.725) | 2.282 (2.258 to 3.331) | 30.852 (29.966 to 32.258) | 9.507 (9.366 to 9.701) | 16.392 (15.628 to 17.179) |
| Editor | nothing | 0.042 (0.041 to 0.072) | 0.041 (0.041 to 0.043) | 0.060 (0.060 to 0.060) | 0.358 (0.343 to 0.525) | 0.732 (0.721 to 0.745) | 0.751 (0.718 to 1.158) |
| Editor | the place | 0.044 (0.043 to 0.070), 95 %: 0.084 | 0.043 (0.043 to 0.068), 95 %: 0.081 | 0.061 (0.061 to 0.062), 95 %: 0.099 | 0.330 (0.323 to 0.333), 95 %: 0.468 | 0.742 (0.729 to 1.129), 95 %: 1.164 | 0.738 (0.731 to 1.068), 95 %: 1.162 |
| Editor | all | 0.607 (0.603 to 0.631) | 0.602 (0.597 to 0.609) | 0.628 (0.621 to 0.692) | 1.872 (1.690 to 2.392) | 2.775 (2.430 to 4.308) | 2.565 (2.533 to 3.902) |
| Editor | first frame | 0.198 (0.190 to 0.348) | 0.189 (0.187 to 0.195) | 0.199 (0.194 to 0.347) | 0.786 (0.771 to 1.039) | 1.220 (1.199 to 2.263) | 1.234 (1.119 to 1.593) |
| Page | nothing | 0.072 (0.072 to 0.076) | 0.071 (0.071 to 0.075) | 0.076 (0.076 to 0.076) | 0.332 (0.330 to 0.350) | 0.495 (0.487 to 0.749) | 0.489 (0.487 to 0.541) |
| Page | the place | 0.073 (0.072 to 0.077), 95 %: 0.114 | 0.071 (0.071 to 0.073), 95 %: 0.105 | 0.076 (0.073 to 0.078), 95 %: 0.108 | 0.312 (0.306 to 0.320), 95 %: 0.401 | 0.523 (0.472 to 0.527), 95 %: 0.736 | 0.520 (0.469 to 0.542), 95 %: 0.717 |
| Page | all | 1.498 (1.477 to 1.865) | 1.480 (1.467 to 1.485) | 1.495 (1.479 to 1.507) | 1.659 (1.590 to 1.759) | 2.042 (1.992 to 2.925) | 2.041 (2.024 to 2.134) |
| Page | first frame | 0.682 (0.663 to 0.801) | 0.623 (0.608 to 0.671) | 0.621 (0.612 to 0.686) | 1.297 (1.271 to 1.995) | 1.464 (1.442 to 2.143) | 1.437 (1.432 to 1.471) |
| Cut pictures | nothing | 0.489 (0.463 to 0.796) | 0.451 (0.449 to 0.470) | 0.561 (0.555 to 0.708) | 3.747 (3.712 to 5.491) | 1.319 (1.310 to 1.322) | 3.920 (3.841 to 4.109) |
| Cut pictures | the place | 0.492 (0.486 to 0.615), 95 %: 0.848 | 0.496 (0.486 to 0.800), 95 %: 0.840 | 0.599 (0.594 to 1.011), 95 %: 1.043 | 3.944 (3.919 to 5.180), 95 %: 5.384 | 1.508 (1.495 to 1.512), 95 %: 1.793 | 4.221 (4.057 to 5.636), 95 %: 5.665 |
| Cut pictures | all | 1.015 (0.933 to 1.064) | 0.980 (0.948 to 1.562) | 1.104 (1.011 to 1.135) | 4.216 (3.908 to 5.601) | 1.575 (1.424 to 2.403) | 5.596 (5.456 to 5.764) |
| Cut pictures | first frame | 0.796 (0.760 to 0.808) | 0.756 (0.737 to 0.988) | 0.851 (0.835 to 0.930) | 3.845 (3.742 to 5.177) | 1.349 (1.340 to 2.143) | 3.909 (3.872 to 4.044) |
| Fading rows | nothing | 0.067 (0.066 to 0.110) | 0.067 (0.066 to 0.105) | 0.096 (0.096 to 0.100) | 0.547 (0.545 to 0.558) | 0.858 (0.856 to 0.942) | 0.834 (0.824 to 1.150) |
| Fading rows | the place | 0.075 (0.074 to 0.075), 95 %: 0.125 | 0.073 (0.073 to 0.111), 95 %: 0.133 | 0.103 (0.103 to 0.104), 95 %: 0.173 | 0.546 (0.543 to 0.899), 95 %: 0.946 | 0.858 (0.853 to 1.338), 95 %: 1.372 | 0.846 (0.837 to 1.327), 95 %: 1.385 |
| Fading rows | all | 0.199 (0.197 to 0.207) | 0.195 (0.194 to 0.219) | 0.228 (0.225 to 0.274) | 0.582 (0.577 to 0.596) | 0.871 (0.865 to 1.136) | 2.027 (1.997 to 2.826) |
| Fading rows | first frame | 0.286 (0.243 to 0.371) | 0.252 (0.238 to 0.314) | 0.286 (0.272 to 0.316) | 0.806 (0.776 to 0.876) | 1.160 (1.114 to 1.187) | 1.125 (1.061 to 1.636) |
| Small groups | nothing | 0.105 (0.104 to 0.106) | 0.103 (0.102 to 0.108) | 0.128 (0.128 to 0.130) | 1.774 (1.743 to 1.780) | 2.214 (2.180 to 2.233) | 2.175 (2.142 to 2.808) |
| Small groups | the place | 0.168 (0.166 to 0.171), 95 %: 0.250 | 0.167 (0.166 to 0.245), 95 %: 0.281 | 0.189 (0.186 to 0.194), 95 %: 0.269 | 1.807 (1.792 to 1.943), 95 %: 2.812 | 2.237 (2.190 to 2.983), 95 %: 3.481 | 2.202 (2.163 to 2.256), 95 %: 2.517 |
| Small groups | all | 0.255 (0.245 to 0.338) | 0.246 (0.243 to 0.253) | 0.274 (0.269 to 0.277) | 1.825 (1.786 to 1.929) | 2.211 (2.165 to 3.354) | 3.411 (3.349 to 3.576) |
| Small groups | first frame | 0.154 (0.152 to 0.216) | 0.150 (0.148 to 0.154) | 0.175 (0.174 to 0.319) | 1.800 (1.774 to 2.143) | 2.186 (2.177 to 2.207) | 2.184 (2.132 to 2.369) |
| Nested layers | nothing | 0.052 (0.044 to 0.059) | 0.057 (0.036 to 0.057) | 0.038 (0.036 to 0.048) | 0.036 (0.036 to 0.055) | 0.047 (0.044 to 0.074) | 0.048 (0.042 to 0.077) |
| Nested layers | the place | 0.060 (0.035 to 0.060), 95 %: 0.100 | 0.059 (0.037 to 0.059), 95 %: 0.109 | 0.044 (0.038 to 0.060), 95 %: 0.099 | 0.036 (0.036 to 0.061), 95 %: 0.098 | 0.044 (0.042 to 0.076), 95 %: 0.134 | 0.046 (0.043 to 0.076), 95 %: 0.126 |
| Nested layers | all | 0.055 (0.037 to 0.063) | 0.058 (0.033 to 0.059) | 0.054 (0.039 to 0.063) | 0.041 (0.038 to 0.064) | 0.044 (0.043 to 0.052) | 0.050 (0.044 to 0.076) |
| Nested layers | first frame | 0.058 (0.041 to 0.061) | 0.036 (0.032 to 0.057) | 0.058 (0.033 to 0.060) | 0.042 (0.037 to 0.063) | 0.055 (0.047 to 0.074) | 0.050 (0.045 to 0.078) |
| Blended cards | nothing | 0.219 (0.218 to 0.221) | 0.218 (0.217 to 0.366) | 0.230 (0.228 to 0.231) | 0.754 (0.753 to 1.190) | 0.827 (0.825 to 0.842) | 1.036 (1.022 to 1.040) |
| Blended cards | the place | 0.238 (0.232 to 0.405), 95 %: 0.430 | 0.235 (0.234 to 0.237), 95 %: 0.366 | 0.244 (0.243 to 0.368), 95 %: 0.467 | 0.773 (0.770 to 0.889), 95 %: 1.214 | 0.845 (0.841 to 0.919), 95 %: 1.229 | 1.040 (1.032 to 1.046), 95 %: 1.388 |
| Blended cards | all | 0.280 (0.277 to 0.284) | 0.282 (0.279 to 0.491) | 0.298 (0.288 to 0.308) | 0.769 (0.759 to 0.986) | 0.814 (0.804 to 0.817) | 1.077 (1.058 to 1.657) |
| Blended cards | first frame | 0.269 (0.264 to 0.351) | 0.264 (0.258 to 0.265) | 0.276 (0.270 to 0.283) | 0.795 (0.766 to 0.892) | 0.839 (0.832 to 0.844) | 1.052 (1.039 to 1.070) |
| Shadows | nothing | 0.032 (0.031 to 0.050) | 0.035 (0.031 to 0.052) | 0.036 (0.035 to 0.036) | 0.313 (0.312 to 0.317) | 0.126 (0.126 to 0.204) | 0.126 (0.126 to 0.131) |
| Shadows | the place | 0.038 (0.037 to 0.056), 95 %: 0.083 | 0.045 (0.042 to 0.062), 95 %: 0.087 | 0.042 (0.042 to 0.064), 95 %: 0.097 | 0.319 (0.318 to 0.348), 95 %: 0.517 | 0.136 (0.135 to 0.220), 95 %: 0.246 | 0.135 (0.135 to 0.135), 95 %: 0.207 |
| Shadows | all | 0.032 (0.032 to 0.037) | 0.036 (0.035 to 0.056) | 0.036 (0.035 to 0.036) | 3.146 (2.975 to 3.354) | 0.126 (0.125 to 0.128) | 0.126 (0.125 to 0.127) |
| Shadows | first frame | 0.032 (0.032 to 0.033) | 0.048 (0.036 to 0.052) | 0.036 (0.036 to 0.036) | 0.320 (0.312 to 0.490) | 0.127 (0.127 to 0.128) | 0.127 (0.126 to 0.127) |
| Soft icons | nothing | 0.332 (0.325 to 0.358) | 0.319 (0.316 to 0.464) | 0.352 (0.343 to 0.496) | 5.991 (5.723 to 8.666) | 6.047 (5.936 to 8.021) | 6.098 (5.972 to 6.987) |
| Soft icons | the place | 0.382 (0.380 to 0.385), 95 %: 0.486 | 0.374 (0.370 to 0.505), 95 %: 0.543 | 0.402 (0.394 to 0.545), 95 %: 0.592 | 5.856 (5.460 to 7.520), 95 %: 7.593 | 5.959 (5.709 to 7.741), 95 %: 7.774 | 6.285 (5.755 to 6.382), 95 %: 6.617 |
| Soft icons | all | 0.514 (0.510 to 0.519) | 0.500 (0.496 to 0.559) | 0.530 (0.528 to 0.552) | 5.985 (5.835 to 6.128) | 5.940 (5.886 to 6.033) | 9.222 (9.141 to 9.416) |
| Soft icons | first frame | 0.401 (0.397 to 0.402) | 0.384 (0.374 to 0.498) | 0.415 (0.406 to 0.587) | 8.385 (5.956 to 10.943) | 6.079 (5.894 to 7.798) | 6.172 (6.054 to 6.238) |
| Blurred window | nothing | 0.084 (0.083 to 0.095) | 0.082 (0.082 to 0.132) | 0.096 (0.087 to 0.130) | 1.058 (1.050 to 1.063) | 0.438 (0.434 to 0.440) | 11.954 (11.712 to 12.196) |
| Blurred window | the place | 0.084 (0.071 to 0.115), 95 %: 0.163 | 0.080 (0.068 to 0.098), 95 %: 0.168 | 0.095 (0.073 to 0.128), 95 %: 0.166 | 0.966 (0.689 to 1.191), 95 %: 1.403 | 0.421 (0.221 to 0.455), 95 %: 0.606 | 8.705 (4.243 to 12.063), 95 %: 12.063 |
| Blurred window | all | 0.307 (0.294 to 0.366) | 0.320 (0.314 to 0.323) | 0.316 (0.312 to 0.335) | 9.675 (9.613 to 10.013) | 0.452 (0.448 to 0.722) | 11.821 (11.460 to 12.701) |
| Blurred window | first frame | 0.312 (0.301 to 0.319) | 0.302 (0.290 to 0.388) | 0.307 (0.294 to 0.347) | 9.970 (9.891 to 9.998) | 0.469 (0.460 to 0.619) | 12.086 (11.822 to 13.817) |
| Slanted blur | nothing | 0.123 (0.085 to 0.144) | 0.121 (0.088 to 0.137) | 0.134 (0.103 to 0.141) | 10.084 (9.829 to 10.454) | 0.462 (0.458 to 0.551) | 13.733 (13.606 to 18.308) |
| Slanted blur | the place | 0.114 (0.090 to 0.123), 95 %: 0.232 | 0.114 (0.093 to 0.122), 95 %: 0.246 | 0.102 (0.093 to 0.143), 95 %: 0.278 | 9.928 (6.562 to 11.512), 95 %: 11.512 | 0.488 (0.413 to 0.817), 95 %: 0.864 | 14.101 (9.730 to 15.539), 95 %: 15.539 |
| Slanted blur | all | 0.339 (0.329 to 0.404) | 0.354 (0.299 to 0.378) | 0.354 (0.304 to 0.387) | 9.927 (9.720 to 12.295) | 0.477 (0.469 to 0.795) | 15.250 (15.174 to 15.941) |
| Slanted blur | first frame | 0.363 (0.346 to 0.407) | 0.337 (0.313 to 0.423) | 0.337 (0.322 to 0.348) | 10.459 (10.014 to 10.942) | 0.494 (0.486 to 0.526) | 15.586 (15.354 to 21.059) |
| Glass cards | nothing | 0.152 (0.145 to 0.242) | 0.150 (0.145 to 0.222) | 0.151 (0.149 to 0.175) | 1.231 (1.224 to 1.290) | 0.654 (0.641 to 0.764) | 12.214 (12.104 to 16.626) |
| Glass cards | the place | 0.150 (0.108 to 0.221), 95 %: 0.278 | 0.140 (0.101 to 0.159), 95 %: 0.253 | 0.138 (0.111 to 0.151), 95 %: 0.235 | 1.100 (0.658 to 1.606), 95 %: 1.697 | 0.548 (0.437 to 0.661), 95 %: 0.768 | 8.508 (4.577 to 12.643), 95 %: 12.643 |
| Glass cards | all | 0.407 (0.340 to 0.472) | 0.350 (0.330 to 0.365) | 0.356 (0.342 to 0.398) | 10.113 (9.998 to 10.332) | 0.670 (0.664 to 0.673) | 12.207 (11.693 to 16.746) |
| Glass cards | first frame | 0.369 (0.336 to 0.517) | 0.356 (0.336 to 0.448) | 0.336 (0.334 to 0.345) | 10.187 (10.103 to 10.225) | 0.679 (0.673 to 0.686) | 12.277 (12.109 to 15.696) |
| Seamless map | nothing | 0.471 (0.453 to 0.652) | 0.479 (0.447 to 0.502) | 0.474 (0.457 to 0.494) | 14.225 (13.998 to 17.657) | 1.822 (1.807 to 1.829) | 26.601 (25.223 to 29.638) |
| Seamless map | the place | 1.635 (1.330 to 1.938), 95 %: 2.292 | 1.663 (1.336 to 1.693), 95 %: 2.817 | 1.651 (1.375 to 1.674), 95 %: 2.276 | 12.294 (7.096 to 18.391), 95 %: 45.201 | 1.868 (1.456 to 2.503), 95 %: 2.547 | 49.853 (40.876 to 58.480), 95 %: 58.480 |
| Seamless map | all | 3.120 (2.986 to 4.169) | 3.130 (3.054 to 3.366) | 3.048 (3.003 to 4.269) | 47.877 (45.980 to 63.432) | 2.014 (1.869 to 2.697) | 53.592 (52.796 to 54.832) |
| Seamless map | first frame | 3.419 (3.344 to 3.857) | 3.429 (3.334 to 3.503) | 3.390 (3.344 to 3.669) | 47.980 (47.389 to 50.329) | 2.052 (2.035 to 2.104) | 52.353 (51.064 to 55.631) |
| Web article | nothing | 0.036 (0.036 to 0.039) | 0.032 (0.032 to 0.049) | 0.037 (0.037 to 0.058) | 0.118 (0.116 to 0.205) | 0.272 (0.262 to 0.475) | 0.276 (0.274 to 0.285) |
| Web article | the place | 0.036 (0.036 to 0.036), 95 %: 0.058 | 0.032 (0.031 to 0.041), 95 %: 0.053 | 0.044 (0.037 to 0.061), 95 %: 0.087 | 0.123 (0.123 to 0.127), 95 %: 0.217 | 0.320 (0.297 to 0.355), 95 %: 0.487 | 0.331 (0.310 to 0.354), 95 %: 0.470 |
| Web article | the place, by parts of a pixel | 0.055 (0.054 to 0.055), 95 %: 0.098 | 0.049 (0.049 to 0.085), 95 %: 0.094 | 0.057 (0.056 to 0.102), 95 %: 0.122 | 0.250 (0.232 to 0.332), 95 %: 0.423 | 0.436 (0.408 to 0.593), 95 %: 0.714 | 0.450 (0.438 to 0.469), 95 %: 0.652 |
| Web article | what moves | 0.036 (0.036 to 0.036) | 0.036 (0.032 to 0.050) | 0.038 (0.037 to 0.061) | 0.143 (0.132 to 0.221) | 0.287 (0.282 to 0.292) | 0.311 (0.297 to 0.482) |
| Web article | first frame | 0.759 (0.753 to 0.804) | 0.756 (0.724 to 0.798) | 0.767 (0.747 to 0.786) | 0.289 (0.276 to 0.404) | 0.473 (0.456 to 0.547) | 0.475 (0.462 to 0.490) |
| Web shop | nothing | 0.089 (0.088 to 0.139) | 0.084 (0.084 to 0.090) | 0.094 (0.091 to 0.096) | 0.336 (0.332 to 0.339) | 0.506 (0.498 to 0.798) | 0.636 (0.630 to 0.647) |
| Web shop | the place | 0.128 (0.124 to 0.166), 95 %: 0.247 | 0.125 (0.115 to 0.140), 95 %: 0.229 | 0.133 (0.129 to 0.156), 95 %: 0.216 | 0.433 (0.414 to 0.442), 95 %: 0.574 | 0.662 (0.632 to 0.986), 95 %: 1.008 | 0.713 (0.683 to 1.141), 95 %: 1.167 |
| Web shop | the place, by parts of a pixel | 0.192 (0.159 to 0.309), 95 %: 0.350 | 0.160 (0.130 to 0.164), 95 %: 0.228 | 0.168 (0.166 to 0.203), 95 %: 0.299 | 0.704 (0.628 to 0.736), 95 %: 1.109 | 0.915 (0.767 to 1.341), 95 %: 1.495 | 0.947 (0.873 to 0.992), 95 %: 1.345 |
| Web shop | what moves | 0.117 (0.114 to 0.127) | 0.123 (0.104 to 0.166) | 0.122 (0.118 to 0.138) | 0.407 (0.382 to 0.635) | 0.598 (0.576 to 0.841) | 0.729 (0.702 to 1.160) |
| Web shop | first frame | 1.446 (1.422 to 1.471) | 1.382 (1.337 to 1.462) | 1.417 (1.402 to 1.435) | 0.541 (0.535 to 0.553) | 0.729 (0.708 to 0.737) | 0.872 (0.834 to 1.260) |
| Web tables | nothing | 0.077 (0.076 to 0.099) | 0.071 (0.071 to 0.108) | 0.087 (0.086 to 0.135) | 1.075 (1.073 to 1.685) | 0.913 (0.911 to 1.239) | 2.007 (1.946 to 2.062) |
| Web tables | the place | 0.092 (0.088 to 0.152), 95 %: 0.184 | 0.088 (0.085 to 0.091), 95 %: 0.158 | 0.103 (0.101 to 0.143), 95 %: 0.195 | 1.110 (1.107 to 1.124), 95 %: 1.430 | 0.938 (0.934 to 1.295), 95 %: 1.424 | 2.025 (1.988 to 2.361), 95 %: 2.741 |
| Web tables | the place, by parts of a pixel | 0.148 (0.146 to 0.163), 95 %: 0.270 | 0.143 (0.141 to 0.210), 95 %: 0.248 | 0.162 (0.160 to 0.162), 95 %: 0.235 | 1.405 (1.387 to 1.409), 95 %: 1.761 | 1.207 (1.194 to 1.716), 95 %: 1.811 | 2.275 (2.222 to 3.072), 95 %: 3.266 |
| Web tables | what moves | 0.135 (0.127 to 0.143) | 0.127 (0.124 to 0.181) | 0.141 (0.139 to 0.143) | 1.266 (1.230 to 1.281) | 0.967 (0.905 to 1.404) | 2.128 (1.981 to 2.773) |
| Web tables | first frame | 0.472 (0.387 to 0.505) | 0.350 (0.345 to 0.510) | 0.376 (0.367 to 0.537) | 1.747 (1.733 to 1.767) | 1.256 (1.206 to 1.889) | 2.280 (2.189 to 3.271) |
| Web feed | nothing | 0.087 (0.086 to 0.087) | 0.085 (0.084 to 0.086) | 0.088 (0.087 to 0.090) | 0.277 (0.276 to 0.278) | 0.420 (0.400 to 0.593) | 0.537 (0.529 to 0.595) |
| Web feed | the place | 0.083 (0.078 to 0.128), 95 %: 0.176 | 0.080 (0.076 to 0.093), 95 %: 0.164 | 0.085 (0.081 to 0.137), 95 %: 0.180 | 0.233 (0.230 to 0.238), 95 %: 0.361 | 0.396 (0.374 to 0.408), 95 %: 0.541 | 0.492 (0.476 to 0.524), 95 %: 0.700 |
| Web feed | the place, by parts of a pixel | 0.095 (0.089 to 0.131), 95 %: 0.182 | 0.091 (0.087 to 0.092), 95 %: 0.156 | 0.097 (0.091 to 0.145), 95 %: 0.193 | 0.293 (0.288 to 0.304), 95 %: 0.418 | 0.456 (0.448 to 0.690), 95 %: 0.755 | 0.572 (0.551 to 0.954), 95 %: 0.986 |
| Web feed | what moves | 0.102 (0.102 to 0.105) | 0.102 (0.101 to 0.106) | 0.107 (0.105 to 0.111) | 0.301 (0.297 to 0.304) | 0.450 (0.436 to 0.682) | 0.562 (0.545 to 0.575) |
| Web feed | first frame | 0.676 (0.662 to 0.751) | 0.658 (0.651 to 0.681) | 0.661 (0.649 to 0.702) | 0.461 (0.455 to 0.493) | 0.623 (0.607 to 0.847) | 0.739 (0.730 to 0.750) |
| Web animations | nothing | 0.146 (0.094 to 0.163) | 0.091 (0.088 to 0.144) | 0.101 (0.098 to 0.161) | 0.290 (0.289 to 0.510) | 0.423 (0.395 to 0.684) | 0.981 (0.977 to 1.469) |
| Web animations | the place | 0.103 (0.096 to 0.159), 95 %: 0.272 | 0.100 (0.092 to 0.151), 95 %: 0.227 | 0.132 (0.109 to 0.176), 95 %: 0.271 | 0.325 (0.294 to 0.485), 95 %: 0.574 | 0.407 (0.305 to 0.679), 95 %: 0.723 | 1.080 (0.984 to 1.109), 95 %: 1.363 |
| Web animations | the place, by parts of a pixel | 0.227 (0.204 to 0.299), 95 %: 0.424 | 0.221 (0.130 to 0.344), 95 %: 0.407 | 0.239 (0.170 to 0.310), 95 %: 0.418 | 0.445 (0.325 to 0.467), 95 %: 0.705 | 0.538 (0.401 to 0.843), 95 %: 0.997 | 1.301 (1.199 to 1.535), 95 %: 1.943 |
| Web animations | what moves | 0.393 (0.341 to 0.529) | 0.352 (0.320 to 0.454) | 0.379 (0.335 to 0.382) | 1.469 (0.838 to 2.933) | 1.699 (0.986 to 2.550) | 2.588 (2.097 to 3.170) |
| Web animations | first frame | 0.182 (0.162 to 0.312) | 0.156 (0.153 to 0.280) | 0.193 (0.167 to 0.355) | 0.422 (0.419 to 0.440) | 0.533 (0.520 to 0.765) | 1.133 (1.108 to 1.593) |
| Web game | nothing | 0.124 (0.122 to 0.196) | 0.126 (0.123 to 0.204) | 0.133 (0.133 to 0.219) | 0.511 (0.506 to 0.823) | 0.711 (0.701 to 0.810) | 0.727 (0.723 to 0.754) |
| Web game | the place | 0.141 (0.115 to 0.147), 95 %: 0.203 | 0.144 (0.118 to 0.152), 95 %: 0.216 | 0.151 (0.126 to 0.264), 95 %: 0.281 | 0.536 (0.260 to 1.131), 95 %: 1.215 | 0.550 (0.297 to 0.782), 95 %: 0.985 | 0.784 (0.332 to 1.621), 95 %: 1.842 |
| Web game | the place, by parts of a pixel | 0.217 (0.146 to 0.344), 95 %: 0.442 | 0.204 (0.149 to 0.243), 95 %: 0.307 | 0.234 (0.148 to 0.252), 95 %: 0.346 | 0.777 (0.192 to 2.615), 95 %: 2.909 | 0.699 (0.274 to 0.890), 95 %: 1.131 | 1.389 (0.266 to 2.029), 95 %: 2.224 |
| Web game | what moves | 0.143 (0.143 to 0.149) | 0.147 (0.143 to 0.149) | 0.155 (0.154 to 0.157) | 0.559 (0.551 to 0.574) | 0.791 (0.776 to 1.262) | 1.776 (1.770 to 2.471) |
| Web game | first frame | 0.737 (0.572 to 0.819) | 0.747 (0.572 to 0.799) | 0.579 (0.575 to 0.588) | 2.384 (2.359 to 3.805) | 0.860 (0.845 to 0.877) | 1.857 (1.778 to 2.687) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.70, 0.00 % | 13.37, 0.00 % | 13.37, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.55, 0.00 % | 14.28, 0.00 % | 14.28, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.84, 0.00 % | 13.59, 0.00 % | 13.59, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.05, 0.00 % | 0.07, 0.00 % | 0.07, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.06, 0.00 % | 0.11, 0.00 % | 0.10, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.35, 0.00 % | 3.32, 0.01 % | 3.37, 0.04 % | 3.31, 0.01 % |
| List | 0.00, 0.00 % | 0.37, 0.00 % | 0.37, 0.00 % | 0.48, 0.00 % | 0.37, 0.00 % |
| Icons | 0.00, 0.00 % | 0.98, 0.00 % | 1.17, 0.19 % | 1.17, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.14, 0.00 % | 0.22, 0.00 % | 0.42, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.73, 0.00 % | 3.75, 0.13 % | 3.89, 0.14 % | 3.71, 0.02 % |
| Mixed shapes | 0.00, 0.00 % | 2.85, 0.00 % | 3.03, 0.02 % | 2.94, 0.02 % | 2.96, 0.00 % |
| Mixed, repeated ground | 0.00, 0.00 % | 2.12, 0.00 % | 2.37, 0.01 % | 2.34, 0.01 % | 2.31, 0.00 % |
| Mixed, clip by a path | 0.00, 0.00 % | 2.84, 0.00 % | 3.02, 0.02 % | 2.93, 0.02 % | 2.95, 0.00 % |
| Mixed, often a rare thing | 0.00, 0.00 % | 2.81, 0.02 % | 3.01, 0.04 % | 2.92, 0.02 % | 2.94, 0.02 % |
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
| Web animations | 0.00, 0.00 % | 10.82, 1.42 % | 11.06, 1.46 % | 11.05, 1.46 % | 11.05, 1.46 % |
| Web game | 0.00, 0.00 % | 2.25, 0.01 % | 2.59, 0.20 % | 2.60, 0.20 % | 2.60, 0.20 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.196 | 0.379 | 0.439 | 2.537 | 1 | 0 |
| Map | seamless | 2.158 | 2.209 | 0.608 | 3.210 | 2 | 179951 |
| OneCell | none | 0.103 | 0.066 | 0.492 | 0.497 | 1 | 0 |
| OneCell | seamless | 36.006 | 35.201 | 1.140 | 4.016 | 2 | 10000 |
| Front | none | 0.296 | 0.281 | 1.060 | 1.026 | 1 | 0 |
| Front | seamless | 3.889 | 3.736 | 2.409 | 9.671 | 2 | 209483 |
| FrontOpaque | none | 0.077 | 0.075 | 1.063 | 0.993 | 1 | 0 |
| FrontOpaque | seamless | 0.210 | 0.417 | 1.924 | 9.032 | 2 | 3911 |
| Lines | none | 0.346 | 0.330 | 0.121 | 0.125 | 1 | 0 |
| Lines | seamless | 7.377 | 7.014 | 0.445 | 2.308 | 2 | 267165 |
| Images | none | 0.247 | 0.394 | 0.121 | 0.123 | 1 | 0 |
| Images | seamless | 0.691 | 0.973 | 0.171 | 0.344 | 2 | 37807 |
| ManyLarge | none | 31.844 | 30.034 | 0.039 | 0.046 | 1 | 0 |
| ManyLarge | seamless | 192.229 | 184.657 | 0.169 | 0.781 | 2 | 28800 |

### The creation of the pipelines

NVIDIA GeForce RTX 4070, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 7.3 (6.3-10.4) | 0.2 (0.1-0.2) | 0.3 (0.3-0.6) |
| gradient | 6.9 (6.3-9.2) | 0.3 (0.2-0.5) | 0.3 (0.2-0.8) |
| image | 7.1 (6.4-8.7) | 0.4 (0.4-0.7) | 0.4 (0.4-0.7) |
| clip by a path | 3.9 (3.5-4.5) | 1.3 (0.9-2.1) | 1.3 (0.9-2.1) |
| all three | 3.7 (3.5-4.6) | 1.6 (1.0-2.0) | 1.6 (1.0-2.0) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 6.3 (5.8-7.2) | 7.0 (6.6-8.2) |
| only colors, same device | 1.0 (0.9-1.2) | 1.1 (1.0-3.3) |
| gradient, new device | 6.3 (5.7-8.1) | 7.2 (6.5-8.8) |
| gradient, same device | 1.0 (0.9-1.2) | 1.1 (1.0-3.4) |
| image, new device | 6.6 (6.5-7.5) | 8.1 (7.9-9.1) |
| image, same device | 1.1 (1.0-1.4) | 1.2 (1.1-1.5) |
| clip by a path, new device | 10.2 (9.6-11.5) | 10.7 (10.3-12.3) |
| clip by a path, same device | 1.3 (1.3-1.6) | 1.5 (1.4-3.6) |
| all three, new device | 11.5 (10.6-14.5) | 12.8 (11.9-16.1) |
| all three, same device | 1.4 (1.3-1.7) | 1.5 (1.4-3.7) |

## How long it took

- **The processor:** 49.7 minutes. In seconds: Animation 101, BitmapColor 115, Codec 396, Color 98, Flatten 62, Frame 61, GlyphPainting 48, GradientGamut 74, GradientPieces 352, Group 57, HitTest 93, LongLine 44, Matrix 67, NewGradients 65, Paint 50, PlaneSpace 48, Point 51, PointKernel 190, Recording 47, Rect 55, ShortRun 47, Stroke 192, StrokeView 81, SvgPath 79, TextAnalysis 84, TextLayout 138, TextShaping 59, Tile 97, Video 82, VisibleImages 48
- **NVIDIA GeForce RTX 4070:** 17.1 minutes. In seconds: Clock 6, "XenoAtom, no depth" 2, "XenoAtom, sRGB numbers" 2, "Skia Ganesh" 2, "Skia Graphite, 4 samples" 1, "Skia Graphite, exact edges" 2, Layers 148, Nothing 25, Dashboard 28, List 27, Icons 27, Map 45, "Moving shapes" 31, "Mixed shapes" 11, "Mixed, repeated ground" 11, "Mixed, clip by a path" 12, "Mixed, often a rare thing" 12, Editor 27, Page 27, "Cut pictures" 27, "Fading rows" 27, "Small groups" 26, "Nested layers" 26, "Blended cards" 27, Shadows 26, "Soft icons" 29, "Blurred window" 28, "Slanted blur" 31, "Glass cards" 29, "Seamless map" 46, "Web article" 32, "Web shop" 32, "Web tables" 32, "Web feed" 32, "Web animations" 32, "Web game" 32, "Seamless layers" 34, Pipelines 29
