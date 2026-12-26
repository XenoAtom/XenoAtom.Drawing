# AMD Ryzen 9 9950X

- Processor: AMD Ryzen 9 9950X
- GPU 0: NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0
- GPU 1: AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver AMD proprietary driver 2026.04.17 (AMD proprietary shader compiler), Vulkan 1.4.315.0
- GPU 2: AMD Radeon RX 7600 XT, a GPU with memory of its own, driver AMD proprietary driver 2026.04.17 (LLPC), Vulkan 1.4.315.0

What other programs used meanwhile:

- The processor: 0.4 cores of the processor (MsMpEng 0.1, alta 0.1)
- NVIDIA GeForce RTX 4070: 0.4 cores of the processor (System 0.1, alta 0.1) and 9.4 % of this GPU (System 9.4 %)
- AMD Radeon(TM) Graphics: 0.7 cores of the processor (System 0.4, alta 0.1) and 5.3 % of this GPU (System 5.3 %)
- AMD Radeon RX 7600 XT: 0.5 cores of the processor (System 0.1, alta 0.1) and 12.6 % of this GPU (System 12.6 %)

> [!WARNING]
> Other programs used too much of the computer during these parts, so they must be measured again:
>
> - Fading rows on NVIDIA GeForce RTX 4070: 0.5 cores of the processor (alta 0.1, System 0.1) and 18.5 % of this GPU (System 18.5 %)
> - Small groups on NVIDIA GeForce RTX 4070: 0.6 cores of the processor (System 0.3) and 44.5 % of this GPU (System 44.4 %, msedge 0.1 %)
> - Blended cards on NVIDIA GeForce RTX 4070: 0.4 cores of the processor (System 0.2) and 32.4 % of this GPU (System 32.4 %)
> - Soft icons on NVIDIA GeForce RTX 4070: 0.5 cores of the processor (System 0.2, alta 0.1) and 22.9 % of this GPU (System 22.9 %)
> - Pipelines on NVIDIA GeForce RTX 4070: 0.4 cores of the processor (System 0.1, MsMpEng 0.1, alta 0.1) and 5.2 % of this GPU (System 5.2 %)
> - Fading rows on AMD Radeon(TM) Graphics: 0.5 cores of the processor (System 0.2, alta 0.1) and 9.6 % of this GPU (System 9.6 %)
> - Small groups on AMD Radeon(TM) Graphics: 1.2 cores of the processor (System 0.9, alta 0.1) and 10.3 % of this GPU (System 10.3 %)
> - Blended cards on AMD Radeon(TM) Graphics: 0.7 cores of the processor (System 0.3, alta 0.1) and 8.3 % of this GPU (System 8.3 %)
> - Soft icons on AMD Radeon(TM) Graphics: 4.1 cores of the processor (System 0.1) and 2.8 % of this GPU (System 2.8 %)
> - Fading rows on AMD Radeon RX 7600 XT: 0.4 cores of the processor (System 0.2) and 18.9 % of this GPU (System 18.9 %)
> - Small groups on AMD Radeon RX 7600 XT: 0.7 cores of the processor (System 0.4, alta 0.1) and 46.7 % of this GPU (System 46.7 %)
> - Blended cards on AMD Radeon RX 7600 XT: 0.8 cores of the processor (System 0.3, alta 0.1, MsMpEng 0.1) and 35.0 % of this GPU (System 35.0 %)
> - Soft icons on AMD Radeon RX 7600 XT: 0.5 cores of the processor (System 0.2, alta 0.1) and 20.6 % of this GPU (System 20.6 %)
> - Pipelines on AMD Radeon RX 7600 XT: 0.5 cores of the processor (System 0.1, MsMpEng 0.1, alta 0.1) and 8.4 % of this GPU (System 8.4 %)

Written by `dotnet run -c Release -- all` on 2026-12-26. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks/readme.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.

## The computer

- BenchmarkDotNet v0.16.0-preview.2, Windows 11 (10.0.26300.10251)
- AMD Ryzen 9 9950X 4.29GHz, 1 CPU, 32 logical and 16 physical cores
- Memory: 61.64 GB Total, 36.02 GB Available
- .NET SDK 11.0.101
- .NET 11.0.1, SkiaSharp 4.159.0, XenoAtom.Graphics 1.2.1
- Skia: on Vulkan, with the device and the queue of ours
- Commit: 13dba7cd12fdedc567669f6da2b169c251886052

## What did not run

- Soft icons on AMD Radeon(TM) Graphics: This has only the numbers of our renderer, because the first try with all of them failed: It was not done after 20 minutes.

## The processor

One thread, except where a benchmark says something else.

### BitmapColor

| Method          | Job         | Categories       | Mean        | Error     | StdDev    | Ratio | RatioSD | Allocated  | Alloc Ratio |
|---------------- |------------ |----------------- |------------:|----------:|----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg      | All vectors | JPEG, Display P3 |  9,775.4 μs | 594.50 μs | 393.22 μs |  0.60 |    0.03 | 11208144 B |    4,608.61 |
| DecodeJpeg_Skia | All vectors | JPEG, Display P3 | 16,166.2 μs | 588.93 μs | 389.54 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| DecodeJpeg      | No AVX-512  | JPEG, Display P3 | 10,986.6 μs |  83.90 μs |  43.88 μs |  0.69 |    0.00 | 11208144 B |    4,608.61 |
| DecodeJpeg_Skia | No AVX-512  | JPEG, Display P3 | 15,876.0 μs | 189.96 μs |  99.35 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| DecodeJpeg      | No AVX2     | JPEG, Display P3 | 12,024.1 μs |  98.43 μs |  58.57 μs |  0.75 |    0.01 | 11208144 B |    4,608.61 |
| DecodeJpeg_Skia | No AVX2     | JPEG, Display P3 | 16,104.5 μs | 475.60 μs | 314.58 μs |  1.00 |    0.00 |     2432 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | All vectors | Red and blue     |    807.8 μs |  41.62 μs |  24.77 μs |     ? |       ? | 11182389 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | No AVX-512  | Red and blue     |    828.5 μs |  42.30 μs |  25.17 μs |     ? |       ? | 11182387 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| SwapRedBlue     | No AVX2     | Red and blue     |    803.7 μs |  41.59 μs |  24.75 μs |     ? |       ? | 11182389 B |           ? |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | All vectors | To linear light  |  7,162.4 μs | 169.81 μs | 112.32 μs |  0.51 |    0.01 | 22364435 B |   99,841.23 |
| ToLinear_Skia   | All vectors | To linear light  | 13,944.2 μs | 136.16 μs |  81.03 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | No AVX-512  | To linear light  | 10,409.9 μs |  89.02 μs |  52.97 μs |  0.75 |    0.00 | 22364435 B |   99,841.23 |
| ToLinear_Skia   | No AVX-512  | To linear light  | 13,893.5 μs | 129.75 μs |  67.86 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToLinear        | No AVX2     | To linear light  |  9,839.3 μs |  72.22 μs |  47.77 μs |  0.71 |    0.00 | 22364418 B |   99,841.15 |
| ToLinear_Skia   | No AVX2     | To linear light  | 13,874.6 μs | 134.84 μs |  70.52 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | All vectors | To sRGB          |  3,954.0 μs |  75.72 μs |  45.06 μs |  0.27 |    0.00 | 11182344 B |   49,921.18 |
| ToSrgb_Skia     | All vectors | To sRGB          | 14,443.7 μs | 195.83 μs | 116.54 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | No AVX-512  | To sRGB          |  6,000.0 μs |  63.14 μs |  41.77 μs |  0.41 |    0.01 | 11182344 B |   49,921.18 |
| ToSrgb_Skia     | No AVX-512  | To sRGB          | 14,555.1 μs | 714.02 μs | 424.90 μs |  1.00 |    0.00 |      224 B |        1.00 |
|                 |             |                  |             |           |           |       |         |            |             |
| ToSrgb          | No AVX2     | To sRGB          |  6,998.6 μs |  70.70 μs |  46.77 μs |  0.49 |    0.00 | 11182235 B |   49,920.69 |
| ToSrgb_Skia     | No AVX2     | To sRGB          | 14,415.6 μs | 141.40 μs |  93.53 μs |  1.00 |    0.00 |      224 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Codec

| Method               | Job         | Categories         | Mean       | Error      | StdDev     | Ratio | RatioSD | Allocated  | Alloc Ratio |
|--------------------- |------------ |------------------- |-----------:|-----------:|-----------:|------:|--------:|-----------:|------------:|
| DecodeJpeg           | All vectors | Decode JPEG        |   4.552 ms |  0.1249 ms |  0.0826 ms |  0.48 |    0.01 | 11204864 B |    4,607.26 |
| DecodeJpeg_Skia      | All vectors | Decode JPEG        |   9.423 ms |  0.1483 ms |  0.0883 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter   | All vectors | Decode JPEG        |   2.018 ms |  0.0197 ms |  0.0117 ms |  0.21 |    0.00 |   721360 B |      296.61 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodeJpeg           | No AVX-512  | Decode JPEG        |   4.645 ms |  0.0400 ms |  0.0209 ms |  0.49 |    0.00 | 11204864 B |    4,607.26 |
| DecodeJpeg_Skia      | No AVX-512  | Decode JPEG        |   9.465 ms |  0.0902 ms |  0.0472 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter   | No AVX-512  | Decode JPEG        |   2.046 ms |  0.0184 ms |  0.0096 ms |  0.22 |    0.00 |   721360 B |      296.61 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodeJpeg           | No AVX2     | Decode JPEG        |   4.655 ms |  0.0913 ms |  0.0604 ms |  0.49 |    0.01 | 11204864 B |    4,607.26 |
| DecodeJpeg_Skia      | No AVX2     | Decode JPEG        |   9.410 ms |  0.0816 ms |  0.0540 ms |  1.00 |    0.00 |     2432 B |        1.00 |
| DecodeJpeg_Quarter   | No AVX2     | Decode JPEG        |   2.036 ms |  0.0149 ms |  0.0098 ms |  0.22 |    0.00 |   721360 B |      296.61 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodePhotoPng       | All vectors | Decode PNG, photo  |  13.268 ms |  0.3952 ms |  0.2352 ms |  0.87 |    0.01 | 11182656 B |    4,598.13 |
| DecodePhotoPng_Skia  | All vectors | Decode PNG, photo  |  15.333 ms |  0.1083 ms |  0.0645 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodePhotoPng       | No AVX-512  | Decode PNG, photo  |  13.440 ms |  0.7943 ms |  0.4154 ms |  0.84 |    0.03 | 11182656 B |    4,598.13 |
| DecodePhotoPng_Skia  | No AVX-512  | Decode PNG, photo  |  16.071 ms |  0.5102 ms |  0.3375 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodePhotoPng       | No AVX2     | Decode PNG, photo  |  13.448 ms |  0.1381 ms |  0.0914 ms |  0.87 |    0.01 | 11182656 B |    4,598.13 |
| DecodePhotoPng_Skia  | No AVX2     | Decode PNG, photo  |  15.378 ms |  0.1525 ms |  0.1009 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodeWindowPng      | All vectors | Decode PNG, window |   2.303 ms |  0.0360 ms |  0.0214 ms |  0.68 |    0.01 | 11183986 B |    4,598.68 |
| DecodeWindowPng_Skia | All vectors | Decode PNG, window |   3.391 ms |  0.1191 ms |  0.0709 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodeWindowPng      | No AVX-512  | Decode PNG, window |   2.266 ms |  0.0850 ms |  0.0506 ms |  0.67 |    0.02 | 11184086 B |    4,598.72 |
| DecodeWindowPng_Skia | No AVX-512  | Decode PNG, window |   3.400 ms |  0.1178 ms |  0.0779 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| DecodeWindowPng      | No AVX2     | Decode PNG, window |   2.292 ms |  0.0411 ms |  0.0245 ms |  0.68 |    0.02 | 11183991 B |    4,598.68 |
| DecodeWindowPng_Skia | No AVX2     | Decode PNG, window |   3.391 ms |  0.1214 ms |  0.0803 ms |  1.00 |    0.00 |     2432 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeJpeg           | All vectors | Encode JPEG        |   8.277 ms |  1.3343 ms |  0.8825 ms |  0.33 |    0.03 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia      | All vectors | Encode JPEG        |  25.259 ms |  0.3168 ms |  0.1657 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeJpeg           | No AVX-512  | Encode JPEG        |   7.521 ms |  0.0708 ms |  0.0422 ms |  0.30 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia      | No AVX-512  | Encode JPEG        |  25.243 ms |  0.2627 ms |  0.1563 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeJpeg           | No AVX2     | Encode JPEG        |   8.049 ms |  0.0873 ms |  0.0578 ms |  0.32 |    0.00 |   725616 B |    2,267.55 |
| EncodeJpeg_Skia      | No AVX2     | Encode JPEG        |  25.326 ms |  0.3635 ms |  0.2163 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodePhotoPng       | All vectors | Encode PNG, photo  | 228.654 ms |  1.2761 ms |  0.7594 ms |  0.47 |    0.01 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia  | All vectors | Encode PNG, photo  | 484.025 ms | 16.9717 ms | 11.2257 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodePhotoPng       | No AVX-512  | Encode PNG, photo  | 227.851 ms |  0.8458 ms |  0.5033 ms |  0.48 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia  | No AVX-512  | Encode PNG, photo  | 477.216 ms |  3.8324 ms |  2.2806 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodePhotoPng       | No AVX2     | Encode PNG, photo  | 227.757 ms |  0.7936 ms |  0.4722 ms |  0.48 |    0.00 | 10927712 B |   34,149.10 |
| EncodePhotoPng_Skia  | No AVX2     | Encode PNG, photo  | 477.566 ms |  2.4456 ms |  1.4554 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeWindowPng      | All vectors | Encode PNG, window |  21.997 ms |  0.2325 ms |  0.1216 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia | All vectors | Encode PNG, window |  59.127 ms |  0.6039 ms |  0.3159 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeWindowPng      | No AVX-512  | Encode PNG, window |  22.119 ms |  0.5125 ms |  0.2680 ms |  0.37 |    0.01 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia | No AVX-512  | Encode PNG, window |  59.687 ms |  2.0928 ms |  1.2454 ms |  1.00 |    0.00 |      320 B |        1.00 |
|                      |             |                    |            |            |            |       |         |            |             |
| EncodeWindowPng      | No AVX2     | Encode PNG, window |  22.011 ms |  0.2285 ms |  0.1512 ms |  0.37 |    0.00 |   636184 B |    1,988.08 |
| EncodeWindowPng_Skia | No AVX2     | Encode PNG, window |  59.485 ms |  0.8032 ms |  0.4780 ms |  1.00 |    0.00 |      320 B |        1.00 |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Color

| Method           | Job         | Mean       | Error     | StdDev    |
|----------------- |------------ |-----------:|----------:|----------:|
| FromSrgb         | All vectors |  0.5266 ns | 0.0021 ns | 0.0012 ns |
| FromSrgbOneByOne | All vectors |  0.5638 ns | 0.0068 ns | 0.0041 ns |
| ToSrgb           | All vectors |  0.6061 ns | 0.0099 ns | 0.0059 ns |
| ToSrgbOneByOne   | All vectors |  1.8066 ns | 0.0760 ns | 0.0398 ns |
| ToSrgbWithPow    | All vectors | 19.0939 ns | 0.1968 ns | 0.1029 ns |
| Lerp             | All vectors |  1.0741 ns | 0.0116 ns | 0.0060 ns |
| LerpSrgb         | All vectors | 92.1832 ns | 1.3039 ns | 0.7759 ns |
| LerpOklab        | All vectors | 65.9480 ns | 0.8683 ns | 0.4542 ns |
| FromSrgb         | No AVX-512  |  0.5274 ns | 0.0057 ns | 0.0030 ns |
| FromSrgbOneByOne | No AVX-512  |  0.6033 ns | 0.0163 ns | 0.0085 ns |
| ToSrgb           | No AVX-512  |  1.3076 ns | 0.0306 ns | 0.0182 ns |
| ToSrgbOneByOne   | No AVX-512  |  1.8033 ns | 0.0111 ns | 0.0058 ns |
| ToSrgbWithPow    | No AVX-512  | 19.0832 ns | 0.1432 ns | 0.0749 ns |
| Lerp             | No AVX-512  |  1.0676 ns | 0.0064 ns | 0.0038 ns |
| LerpSrgb         | No AVX-512  | 93.6181 ns | 0.4927 ns | 0.2577 ns |
| LerpOklab        | No AVX-512  | 65.3491 ns | 0.6206 ns | 0.3246 ns |
| FromSrgb         | No AVX2     |  0.5136 ns | 0.0025 ns | 0.0013 ns |
| FromSrgbOneByOne | No AVX2     |  0.5559 ns | 0.0122 ns | 0.0072 ns |
| ToSrgb           | No AVX2     |  1.7166 ns | 0.0761 ns | 0.0453 ns |
| ToSrgbOneByOne   | No AVX2     |  1.8054 ns | 0.0175 ns | 0.0104 ns |
| ToSrgbWithPow    | No AVX2     | 20.0702 ns | 1.8371 ns | 1.2151 ns |
| Lerp             | No AVX2     |  1.0761 ns | 0.0177 ns | 0.0092 ns |
| LerpSrgb         | No AVX2     | 94.1040 ns | 1.7828 ns | 1.0609 ns |
| LerpOklab        | No AVX2     | 64.0778 ns | 2.5462 ns | 1.3317 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Flatten

| Method      | Path     | Mean         | Error       | StdDev      | Ratio | RatioSD |
|------------ |--------- |-------------:|------------:|------------:|------:|--------:|
| **Flatten**     | **Circle**   |     **291.8 ns** |     **8.64 ns** |     **5.72 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Circle   |   1,042.4 ns |    12.52 ns |     8.28 ns |  3.57 |    0.07 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Cubics**   | **285,263.6 ns** | **2,207.96 ns** | **1,154.80 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Cubics   | 622,843.3 ns | 2,526.42 ns | 1,503.43 ns |  2.18 |    0.01 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Polyline** |   **2,262.7 ns** |    **16.49 ns** |     **9.82 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Polyline |  54,725.6 ns |   611.41 ns |   363.84 ns | 24.19 |    0.18 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text13**   |  **12,988.6 ns** |    **79.75 ns** |    **41.71 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text13   |  39,611.9 ns | 1,350.51 ns |   803.67 ns |  3.05 |    0.06 |
|             |          |              |             |             |       |         |
| **Flatten**     | **Text32**   |  **18,600.7 ns** |   **193.13 ns** |   **101.01 ns** |  **1.00** |    **0.00** |
| SkiaMeasure | Text32   |  47,478.8 ns |   961.78 ns |   503.03 ns |  2.55 |    0.03 |

### Frame

| Method | Scene         | Mean      | Error    | StdDev   |
|------- |-------------- |----------:|---------:|---------:|
| **Build**  | **Board**         | **232.02 μs** | **2.580 μs** | **1.535 μs** |
| **Build**  | **Dashboard**     |  **30.40 μs** | **0.466 μs** | **0.244 μs** |
| **Build**  | **Editor**        |  **27.54 μs** | **0.230 μs** | **0.120 μs** |
| **Build**  | **Icons**         | **204.19 μs** | **2.099 μs** | **1.098 μs** |
| **Build**  | **List**          |  **32.80 μs** | **0.671 μs** | **0.399 μs** |
| **Build**  | **Map**           | **200.44 μs** | **2.448 μs** | **1.457 μs** |
| **Build**  | **Moving shapes** | **405.14 μs** | **3.985 μs** | **2.084 μs** |
| **Build**  | **Page**          |  **49.11 μs** | **3.423 μs** | **2.037 μs** |

### GlyphPainting

| Method | Kind   | Mean       | Error     | StdDev   | Gen0   | Allocated |
|------- |------- |-----------:|----------:|---------:|-------:|----------:|
| **Paint**  | **Bitmap** |   **160.2 ns** |   **6.16 ns** |  **3.67 ns** |      **-** |         **-** |
| **Paint**  | **Graph**  | **4,611.1 ns** | **129.67 ns** | **77.16 ns** | **0.5074** |    **8960 B** |
| **Paint**  | **Layers** | **6,537.1 ns** |  **45.43 ns** | **23.76 ns** | **1.2097** |   **21176 B** |

### GradientPieces

| Method                     | Stops | Interpolation | Mean          | Error         | StdDev        | Ratio | RatioSD | Gen0    | Gen1    | Gen2    | Allocated | Alloc Ratio |
|--------------------------- |------ |-------------- |--------------:|--------------:|--------------:|------:|--------:|--------:|--------:|--------:|----------:|------------:|
| **Gradient**                   | **2**     | **Linear**        |      **77.03 ns** |      **0.807 ns** |      **0.422 ns** |  **1.00** |    **0.00** |  **0.0168** |       **-** |       **-** |     **288 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Linear        |      92.38 ns |      0.735 ns |      0.437 ns |  1.20 |    0.01 |  0.0241 |       - |       - |     408 B |        1.42 |
| Gradient_AndPiecesForSrgb  | 2     | Linear        |     979.72 ns |      4.513 ns |      2.686 ns | 12.72 |    0.07 |  0.0391 |       - |       - |     728 B |        2.53 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **EncodedSrgb**   |     **126.05 ns** |      **0.656 ns** |      **0.390 ns** |  **1.00** |    **0.00** |  **0.0163** |       **-** |       **-** |     **288 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | EncodedSrgb   |     399.55 ns |      2.046 ns |      1.217 ns |  3.17 |    0.01 |  0.0280 |       - |       - |     472 B |        1.64 |
| Gradient_AndPiecesForSrgb  | 2     | EncodedSrgb   |     146.05 ns |      0.657 ns |      0.391 ns |  1.16 |    0.00 |  0.0233 |       - |       - |     408 B |        1.42 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **2**     | **Oklab**         |     **127.60 ns** |      **1.249 ns** |      **0.653 ns** |  **1.00** |    **0.00** |  **0.0165** |       **-** |       **-** |     **288 B** |        **1.00** |
| Gradient_AndPiecesForLight | 2     | Oklab         |     154.49 ns |      1.269 ns |      0.664 ns |  1.21 |    0.01 |  0.0231 |       - |       - |     408 B |        1.42 |
| Gradient_AndPiecesForSrgb  | 2     | Oklab         |     855.35 ns |     60.375 ns |     39.934 ns |  6.70 |    0.30 |  0.0332 |       - |       - |     600 B |        2.08 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Linear**        |     **247.86 ns** |      **2.685 ns** |      **1.404 ns** |  **1.00** |    **0.00** |  **0.0344** |       **-** |       **-** |     **576 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Linear        |     318.40 ns |      4.382 ns |      2.608 ns |  1.28 |    0.01 |  0.0632 |       - |       - |    1080 B |        1.88 |
| Gradient_AndPiecesForSrgb  | 8     | Linear        |   7,617.35 ns |    183.374 ns |    121.291 ns | 30.73 |    0.49 |  0.2254 |       - |       - |    4696 B |        8.15 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **EncodedSrgb**   |     **456.23 ns** |      **4.672 ns** |      **2.780 ns** |  **1.00** |    **0.00** |  **0.0318** |       **-** |       **-** |     **576 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | EncodedSrgb   |   4,248.55 ns |     26.377 ns |     13.796 ns |  9.31 |    0.06 |  0.1693 |       - |       - |    3224 B |        5.60 |
| Gradient_AndPiecesForSrgb  | 8     | EncodedSrgb   |     528.94 ns |      2.982 ns |      1.559 ns |  1.16 |    0.01 |  0.0633 |       - |       - |    1080 B |        1.88 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **8**     | **Oklab**         |     **452.11 ns** |      **9.563 ns** |      **5.002 ns** |  **1.00** |    **0.00** |  **0.0313** |       **-** |       **-** |     **576 B** |        **1.00** |
| Gradient_AndPiecesForLight | 8     | Oklab         |   1,253.69 ns |     21.297 ns |     11.139 ns |  2.77 |    0.04 |  0.1501 |       - |       - |    2520 B |        4.38 |
| Gradient_AndPiecesForSrgb  | 8     | Oklab         |   7,799.63 ns |     56.394 ns |     29.495 ns | 17.25 |    0.19 |  0.2323 |       - |       - |    4376 B |        7.60 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Linear**        |   **7,521.33 ns** |     **53.589 ns** |     **31.890 ns** |  **1.00** |    **0.00** |  **0.6753** |       **-** |       **-** |   **12480 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Linear        |  10,291.85 ns |     80.794 ns |     53.440 ns |  1.37 |    0.01 |  1.7305 |       - |       - |   29912 B |        2.40 |
| Gradient_AndPiecesForSrgb  | 256   | Linear        | 277,405.76 ns | 15,615.643 ns | 10,328.781 ns | 36.88 |    1.32 | 28.6458 | 28.6458 | 28.6458 |  113972 B |        9.13 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **EncodedSrgb**   |  **14,267.43 ns** |    **155.623 ns** |     **92.609 ns** |  **1.00** |    **0.00** |  **0.7184** |       **-** |       **-** |   **12480 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | EncodedSrgb   | 131,708.40 ns |  2,430.170 ns |  1,446.155 ns |  9.23 |    0.11 |  3.7500 |       - |       - |   64728 B |        5.19 |
| Gradient_AndPiecesForSrgb  | 256   | EncodedSrgb   |  17,035.02 ns |    211.586 ns |    125.911 ns |  1.19 |    0.01 |  1.7030 |       - |       - |   29912 B |        2.40 |
|                            |       |               |               |               |               |       |         |         |         |         |           |             |
| **Gradient**                   | **256**   | **Oklab**         |  **14,075.97 ns** |    **450.456 ns** |    **268.059 ns** |  **1.00** |    **0.00** |  **0.7007** |       **-** |       **-** |   **12480 B** |        **1.00** |
| Gradient_AndPiecesForLight | 256   | Oklab         |  39,118.97 ns |    291.107 ns |    152.255 ns |  2.78 |    0.05 |  2.3438 |       - |       - |   45592 B |        3.65 |
| Gradient_AndPiecesForSrgb  | 256   | Oklab         | 274,151.49 ns |  2,884.028 ns |  1,508.402 ns | 19.48 |    0.36 | 27.1739 | 27.1739 | 27.1739 |  103282 B |        8.28 |

### HitTest

| Method         | Path     | Mean             | Error          | StdDev         | Ratio  | RatioSD |
|--------------- |--------- |-----------------:|---------------:|---------------:|-------:|--------:|
| **Contains**       | **Circle**   |        **20.677 ns** |      **0.1348 ns** |      **0.0802 ns** |   **1.00** |    **0.00** |
| Skia           | Circle   |       138.937 ns |      3.7090 ns |      2.4533 ns |   6.72 |    0.12 |
| StrokeContains | Circle   |     1,845.516 ns |     51.9796 ns |     34.3813 ns |  89.26 |    1.62 |
| SkiaStroke     | Circle   |     1,961.050 ns |     11.6511 ns |      6.0937 ns |  94.84 |    0.45 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Cubics**   |    **17,207.500 ns** |    **476.1160 ns** |    **314.9212 ns** |   **1.00** |    **0.00** |
| Skia           | Cubics   |    70,936.994 ns |    254.1776 ns |    151.2570 ns |   4.12 |    0.07 |
| StrokeContains | Cubics   |   193,701.392 ns |    872.8938 ns |    456.5403 ns |  11.26 |    0.20 |
| SkiaStroke     | Cubics   | 1,856,470.660 ns | 12,101.9082 ns |  7,201.6515 ns | 107.92 |    1.91 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Polyline** |     **1,462.229 ns** |     **33.6704 ns** |     **20.0367 ns** |   **1.00** |    **0.00** |
| Skia           | Polyline |    16,603.042 ns |  2,440.0593 ns |  1,613.9482 ns |  11.36 |    1.06 |
| StrokeContains | Polyline |    84,447.361 ns |  2,309.2675 ns |  1,374.2081 ns |  57.76 |    1.17 |
| SkiaStroke     | Polyline |   866,796.230 ns | 71,591.3938 ns | 42,602.8902 ns | 592.89 |   28.70 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Rect**     |         **8.523 ns** |      **0.0401 ns** |      **0.0238 ns** |   **1.00** |    **0.00** |
| Skia           | Rect     |        15.644 ns |      0.0813 ns |      0.0425 ns |   1.84 |    0.01 |
| StrokeContains | Rect     |       149.074 ns |      1.9248 ns |      1.0067 ns |  17.49 |    0.12 |
| SkiaStroke     | Rect     |       446.384 ns |      2.2800 ns |      1.3568 ns |  52.37 |    0.21 |
|                |          |                  |                |                |        |         |
| **Contains**       | **Text32**   |     **1,653.838 ns** |    **107.2220 ns** |     **63.8061 ns** |   **1.00** |    **0.00** |
| Skia           | Text32   |     6,066.220 ns |    235.3712 ns |    155.6835 ns |   3.67 |    0.16 |
| StrokeContains | Text32   |     8,165.556 ns |     64.3331 ns |     33.6474 ns |   4.94 |    0.17 |
| SkiaStroke     | Text32   |   200,873.828 ns |  4,022.0252 ns |  2,103.5970 ns | 121.61 |    4.42 |

### LongLine

| Method | Letters | Mean         | Error       | StdDev      |
|------- |-------- |-------------:|------------:|------------:|
| **Build**  | **1000**    |     **342.7 ns** |     **1.99 ns** |     **1.18 ns** |
| **Build**  | **100000**  | **112,654.1 ns** | **3,522.74 ns** | **1,842.46 ns** |

### Matrix

| Method            | Mean      | Error     | StdDev    |
|------------------ |----------:|----------:|----------:|
| Multiply          | 1.0281 ns | 0.0054 ns | 0.0032 ns |
| MultiplyNumerics  | 0.9788 ns | 0.0081 ns | 0.0043 ns |
| Invert            | 5.8889 ns | 0.0248 ns | 0.0130 ns |
| InvertNumerics    | 1.6360 ns | 0.0420 ns | 0.0278 ns |
| TransformPoints   | 0.4650 ns | 0.0034 ns | 0.0021 ns |
| TransformBounds   | 1.3573 ns | 0.0122 ns | 0.0064 ns |
| CountTranslations | 0.3700 ns | 0.0297 ns | 0.0177 ns |

### NewGradients

| Method | Kind                 | Pieces  | Mean        | Error      | StdDev     | Gen0   | Gen1   | Allocated |
|------- |--------------------- |-------- |------------:|-----------:|-----------:|-------:|-------:|----------:|
| **Frame**  | **Old**                  | **Nothing** |    **53.70 ns** |   **0.897 ns** |   **0.534 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Light**   |    **52.60 ns** |   **0.486 ns** |   **0.254 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **Old**                  | **Srgb**    |    **52.44 ns** |   **0.419 ns** |   **0.219 ns** |      **-** |      **-** |         **-** |
| **Frame**  | **NewWithTheSameColors** | **Nothing** |   **157.33 ns** |   **2.527 ns** |   **1.322 ns** | **0.0172** | **0.0156** |     **288 B** |
| **Frame**  | **NewWithTheSameColors** | **Light**   |   **155.76 ns** |   **8.274 ns** |   **5.473 ns** | **0.0160** | **0.0144** |     **288 B** |
| **Frame**  | **NewWithTheSameColors** | **Srgb**    |   **189.86 ns** |  **21.178 ns** |  **14.008 ns** | **0.0156** | **0.0069** |     **288 B** |
| **Frame**  | **NewWithOtherColors**   | **Nothing** |   **192.60 ns** |  **13.107 ns** |   **8.669 ns** | **0.0239** | **0.0110** |     **408 B** |
| **Frame**  | **NewWithOtherColors**   | **Light**   |   **195.59 ns** |  **12.129 ns** |   **8.023 ns** | **0.0227** | **0.0114** |     **408 B** |
| **Frame**  | **NewWithOtherColors**   | **Srgb**    | **2,094.59 ns** | **155.603 ns** | **102.922 ns** | **0.1042** | **0.0417** |    **1798 B** |

### Paint

| Method | Paint                | Mean     | Error    | StdDev   | Min      |
|------- |--------------------- |---------:|---------:|---------:|---------:|
| **Build**  | **16 stops**             | **34.97 ns** | **0.360 ns** | **0.188 ns** | **34.70 ns** |
| **Build**  | **16 st(...)turns [22]** | **43.56 ns** | **3.324 ns** | **2.198 ns** | **41.63 ns** |
| **Build**  | **Color**                | **15.48 ns** | **0.354 ns** | **0.211 ns** | **15.23 ns** |
| **Build**  | **Two colors**           | **35.36 ns** | **0.327 ns** | **0.195 ns** | **35.14 ns** |

### Point

| Method           | Mean      | Error     | StdDev    |
|----------------- |----------:|----------:|----------:|
| LerpF64          | 0.5922 ns | 0.0036 ns | 0.0019 ns |
| LerpF32          | 0.3928 ns | 0.0024 ns | 0.0016 ns |
| LerpVector2      | 0.3954 ns | 0.0110 ns | 0.0057 ns |
| LengthOfPolyline | 1.5919 ns | 0.0255 ns | 0.0168 ns |

### PointKernel

| Method              | Job         | Count | Mean         | Error      | StdDev     |
|-------------------- |------------ |------ |-------------:|-----------:|-----------:|
| **Translate**           | **All vectors** | **12**    |     **2.670 ns** |  **0.0268 ns** |  **0.0140 ns** |
| Scale               | All vectors | 12    |     3.786 ns |  0.0544 ns |  0.0324 ns |
| Rotate              | All vectors | 12    |     4.246 ns |  0.0422 ns |  0.0221 ns |
| RotateOneByOne      | All vectors | 12    |     7.196 ns |  0.2479 ns |  0.1475 ns |
| TranslateToF32      | All vectors | 12    |     6.429 ns |  0.0243 ns |  0.0145 ns |
| ScaleToF32          | All vectors | 12    |     3.942 ns |  0.0943 ns |  0.0493 ns |
| RotateToF32         | All vectors | 12    |     4.195 ns |  0.0475 ns |  0.0249 ns |
| RotateToF32OneByOne | All vectors | 12    |     7.648 ns |  0.0811 ns |  0.0424 ns |
| Bounds              | All vectors | 12    |     2.598 ns |  0.0695 ns |  0.0363 ns |
| BoundsOneByOne      | All vectors | 12    |    10.722 ns |  0.3324 ns |  0.2199 ns |
| Translate           | No AVX-512  | 12    |     2.763 ns |  0.0346 ns |  0.0206 ns |
| Scale               | No AVX-512  | 12    |     3.706 ns |  0.1442 ns |  0.0858 ns |
| Rotate              | No AVX-512  | 12    |     4.372 ns |  0.0594 ns |  0.0354 ns |
| RotateOneByOne      | No AVX-512  | 12    |     7.427 ns |  0.2198 ns |  0.1308 ns |
| TranslateToF32      | No AVX-512  | 12    |     2.886 ns |  0.0780 ns |  0.0408 ns |
| ScaleToF32          | No AVX-512  | 12    |     3.945 ns |  0.0198 ns |  0.0104 ns |
| RotateToF32         | No AVX-512  | 12    |     4.241 ns |  0.1209 ns |  0.0719 ns |
| RotateToF32OneByOne | No AVX-512  | 12    |     7.704 ns |  0.1070 ns |  0.0636 ns |
| Bounds              | No AVX-512  | 12    |     2.754 ns |  0.1653 ns |  0.0983 ns |
| BoundsOneByOne      | No AVX-512  | 12    |    25.364 ns |  0.1332 ns |  0.0792 ns |
| Translate           | No AVX2     | 12    |     6.910 ns |  0.0416 ns |  0.0275 ns |
| Scale               | No AVX2     | 12    |     4.133 ns |  0.0703 ns |  0.0465 ns |
| Rotate              | No AVX2     | 12    |     6.184 ns |  0.2020 ns |  0.1202 ns |
| RotateOneByOne      | No AVX2     | 12    |     7.345 ns |  0.1315 ns |  0.0688 ns |
| TranslateToF32      | No AVX2     | 12    |     3.735 ns |  0.0290 ns |  0.0152 ns |
| ScaleToF32          | No AVX2     | 12    |     4.507 ns |  0.1914 ns |  0.1139 ns |
| RotateToF32         | No AVX2     | 12    |     6.870 ns |  0.3714 ns |  0.2456 ns |
| RotateToF32OneByOne | No AVX2     | 12    |     7.660 ns |  0.0734 ns |  0.0486 ns |
| Bounds              | No AVX2     | 12    |     4.196 ns |  0.0602 ns |  0.0398 ns |
| BoundsOneByOne      | No AVX2     | 12    |    25.334 ns |  0.1597 ns |  0.0950 ns |
| **Translate**           | **All vectors** | **1000**  |    **93.896 ns** |  **1.9503 ns** |  **1.2900 ns** |
| Scale               | All vectors | 1000  |    90.195 ns |  2.7758 ns |  1.6518 ns |
| Rotate              | All vectors | 1000  |   180.449 ns | 11.9934 ns |  7.1371 ns |
| RotateOneByOne      | All vectors | 1000  |   479.679 ns | 15.7663 ns |  9.3823 ns |
| TranslateToF32      | All vectors | 1000  |   131.731 ns |  0.8935 ns |  0.4673 ns |
| ScaleToF32          | All vectors | 1000  |   136.053 ns |  0.9929 ns |  0.5193 ns |
| RotateToF32         | All vectors | 1000  |   250.169 ns |  1.6235 ns |  0.9661 ns |
| RotateToF32OneByOne | All vectors | 1000  |   591.674 ns |  3.4280 ns |  1.7929 ns |
| Bounds              | All vectors | 1000  |   124.500 ns |  5.6157 ns |  3.7144 ns |
| BoundsOneByOne      | All vectors | 1000  |   926.862 ns |  4.4999 ns |  2.9764 ns |
| Translate           | No AVX-512  | 1000  |    91.412 ns |  0.3299 ns |  0.2182 ns |
| Scale               | No AVX-512  | 1000  |    88.444 ns |  1.0968 ns |  0.5737 ns |
| Rotate              | No AVX-512  | 1000  |   165.037 ns |  1.9407 ns |  1.1549 ns |
| RotateOneByOne      | No AVX-512  | 1000  |   461.491 ns | 17.9112 ns |  9.3679 ns |
| TranslateToF32      | No AVX-512  | 1000  |   132.046 ns |  2.2219 ns |  1.3222 ns |
| ScaleToF32          | No AVX-512  | 1000  |   137.411 ns |  0.6575 ns |  0.3913 ns |
| RotateToF32         | No AVX-512  | 1000  |   250.573 ns |  1.0639 ns |  0.6331 ns |
| RotateToF32OneByOne | No AVX-512  | 1000  |   594.094 ns |  9.8019 ns |  5.8329 ns |
| Bounds              | No AVX-512  | 1000  |   122.680 ns |  2.0839 ns |  1.2401 ns |
| BoundsOneByOne      | No AVX-512  | 1000  | 2,149.472 ns | 13.5480 ns |  8.9612 ns |
| Translate           | No AVX2     | 1000  |   142.411 ns |  0.7384 ns |  0.4394 ns |
| Scale               | No AVX2     | 1000  |   171.293 ns | 10.6828 ns |  7.0660 ns |
| Rotate              | No AVX2     | 1000  |   376.431 ns |  2.3634 ns |  1.2361 ns |
| RotateOneByOne      | No AVX2     | 1000  |   469.112 ns | 12.3561 ns |  8.1728 ns |
| TranslateToF32      | No AVX2     | 1000  |   195.572 ns |  3.9515 ns |  2.6137 ns |
| ScaleToF32          | No AVX2     | 1000  |   198.428 ns |  1.0438 ns |  0.5459 ns |
| RotateToF32         | No AVX2     | 1000  |   467.942 ns |  2.4782 ns |  1.6391 ns |
| RotateToF32OneByOne | No AVX2     | 1000  |   602.740 ns | 25.6199 ns | 15.2460 ns |
| Bounds              | No AVX2     | 1000  |   238.280 ns |  0.6479 ns |  0.4286 ns |
| BoundsOneByOne      | No AVX2     | 1000  | 2,151.442 ns |  6.6184 ns |  3.4615 ns |

- All vectors : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
- No AVX-512  : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
- No AVX2     : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v2

### Recording

| Method          | Mean      | Error    | StdDev   | Ratio | RatioSD | Gen0     | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |----------:|---------:|---------:|------:|--------:|---------:|---------:|---------:|----------:|------------:|
| Record          |  82.50 μs | 0.810 μs | 0.482 μs |  1.00 |    0.00 |        - |        - |        - |         - |          NA |
| RecordAndFinish | 134.09 μs | 4.708 μs | 3.114 μs |  1.63 |    0.04 | 117.1875 | 117.1875 | 117.1875 |  420361 B |          NA |
| Skia            | 131.91 μs | 1.079 μs | 0.642 μs |  1.60 |    0.01 |        - |        - |        - |     104 B |          NA |

### Rect

| Method       | Mean      | Error     | StdDev    |
|------------- |----------:|----------:|----------:|
| Clip         | 0.6162 ns | 0.0034 ns | 0.0018 ns |
| CountVisible | 0.7642 ns | 0.0042 ns | 0.0022 ns |
| CountHits    | 0.4468 ns | 0.0135 ns | 0.0089 ns |
| UnionOfAll   | 0.5807 ns | 0.0022 ns | 0.0013 ns |
| RoundOut     | 0.9226 ns | 0.0082 ns | 0.0049 ns |
| RoundCorners | 2.1913 ns | 0.0650 ns | 0.0430 ns |

### ShortRun

| Method         | Mean       | Error    | StdDev   |
|--------------- |-----------:|---------:|---------:|
| Record         |   954.7 μs | 23.69 μs | 12.39 μs |
| RecordAndBuild | 2,949.5 μs | 30.27 μs | 18.01 μs |

### Stroke

| Method               | Path        | Style  | Mean             | Error          | StdDev         | Ratio | RatioSD |
|--------------------- |------------ |------- |-----------------:|---------------:|---------------:|------:|--------:|
| **Stroke**               | **Circle**      | **Dashed** |      **7,381.43 ns** |      **35.812 ns** |      **18.730 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Dashed |     16,064.28 ns |     190.824 ns |      99.805 ns |  2.18 |    0.01 |
| SkiaWithOurTolerance | Circle      | Dashed |     16,203.43 ns |     163.240 ns |      97.142 ns |  2.20 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Circle**      | **Round**  |      **2,239.72 ns** |      **10.249 ns** |       **5.360 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Round  |      1,440.48 ns |       8.420 ns |       5.010 ns |  0.64 |    0.00 |
| SkiaWithOurTolerance | Circle      | Round  |      3,468.56 ns |      34.898 ns |      20.767 ns |  1.55 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Circle**      | **Thin**   |      **2,285.16 ns** |     **107.048 ns** |      **55.988 ns** |  **1.00** |    **0.00** |
| Skia                 | Circle      | Thin   |      1,527.92 ns |     146.794 ns |      97.095 ns |  0.67 |    0.04 |
| SkiaWithOurTolerance | Circle      | Thin   |      3,487.17 ns |      24.673 ns |      12.904 ns |  1.53 |    0.04 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Dashed** |  **8,019,662.39 ns** |  **43,191.760 ns** |  **25,702.723 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Dashed | 11,829,822.22 ns | 198,043.125 ns | 117,852.287 ns |  1.48 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Dashed | 12,711,563.89 ns | 539,592.159 ns | 321,102.639 ns |  1.59 |    0.04 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Round**  |  **1,358,480.56 ns** |  **10,557.238 ns** |   **6,282.443 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Round  |  1,748,613.09 ns |  17,145.289 ns |   8,967.317 ns |  1.29 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Round  |  2,211,868.06 ns |  14,571.447 ns |   8,671.235 ns |  1.63 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Cubics**      | **Thin**   |  **1,121,269.53 ns** |   **7,566.604 ns** |   **3,957.480 ns** |  **1.00** |    **0.00** |
| Skia                 | Cubics      | Thin   |  1,628,995.14 ns |  11,135.280 ns |   6,626.427 ns |  1.45 |    0.01 |
| SkiaWithOurTolerance | Cubics      | Thin   |  2,270,298.38 ns |  43,413.739 ns |  25,834.820 ns |  2.02 |    0.02 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Dashed** |      **1,604.89 ns** |      **15.400 ns** |      **10.186 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Dashed |      2,422.57 ns |      67.049 ns |      39.900 ns |  1.51 |    0.03 |
| SkiaWithOurTolerance | Line        | Dashed |      2,554.06 ns |     124.765 ns |      65.255 ns |  1.59 |    0.04 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Round**  |         **82.45 ns** |       **0.467 ns** |       **0.244 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Round  |        202.56 ns |      14.702 ns |       9.724 ns |  2.46 |    0.11 |
| SkiaWithOurTolerance | Line        | Round  |        205.75 ns |       2.200 ns |       1.309 ns |  2.50 |    0.02 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Line**        | **Thin**   |         **71.80 ns** |       **2.752 ns** |       **1.820 ns** |  **1.00** |    **0.00** |
| Skia                 | Line        | Thin   |        175.27 ns |       4.883 ns |       2.906 ns |  2.44 |    0.07 |
| SkiaWithOurTolerance | Line        | Thin   |        178.46 ns |       2.839 ns |       1.485 ns |  2.49 |    0.06 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Dashed** |    **700,448.07 ns** |   **3,285.167 ns** |   **1,954.950 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Dashed |  2,471,394.91 ns |  84,983.328 ns |  50,572.216 ns |  3.53 |    0.07 |
| SkiaWithOurTolerance | Polyline    | Dashed |  2,518,062.29 ns | 111,710.008 ns |  73,889.253 ns |  3.59 |    0.10 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Round**  |    **218,779.33 ns** |   **7,066.560 ns** |   **4,205.197 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Round  |  1,335,984.72 ns |  94,417.570 ns |  56,186.382 ns |  6.11 |    0.27 |
| SkiaWithOurTolerance | Polyline    | Round  |  1,355,086.13 ns |  85,961.274 ns |  44,959.408 ns |  6.20 |    0.22 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Polyline**    | **Thin**   |    **208,145.77 ns** |   **1,207.414 ns** |     **718.513 ns** |  **1.00** |    **0.00** |
| Skia                 | Polyline    | Thin   |    716,482.56 ns |  27,908.517 ns |  16,607.911 ns |  3.44 |    0.08 |
| SkiaWithOurTolerance | Polyline    | Thin   |    750,883.72 ns |   5,023.783 ns |   2,989.573 ns |  3.61 |    0.02 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Dashed** |      **3,330.81 ns** |   **1,022.937 ns** |     **676.610 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Dashed |     13,107.46 ns |     169.096 ns |     100.626 ns |  4.07 |    0.69 |
| SkiaWithOurTolerance | Rect        | Dashed |     13,534.49 ns |     311.199 ns |     185.189 ns |  4.20 |    0.71 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Round**  |        **146.96 ns** |       **0.530 ns** |       **0.277 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Round  |        163.39 ns |       1.833 ns |       1.091 ns |  1.11 |    0.01 |
| SkiaWithOurTolerance | Rect        | Round  |        170.10 ns |       2.441 ns |       1.452 ns |  1.16 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Rect**        | **Thin**   |        **139.45 ns** |       **0.875 ns** |       **0.458 ns** |  **1.00** |    **0.00** |
| Skia                 | Rect        | Thin   |        103.20 ns |       0.933 ns |       0.488 ns |  0.74 |    0.00 |
| SkiaWithOurTolerance | Rect        | Thin   |        110.53 ns |       1.368 ns |       0.715 ns |  0.79 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Dashed** |      **5,109.85 ns** |      **40.032 ns** |      **23.822 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Dashed |     15,445.37 ns |     142.884 ns |      85.028 ns |  3.02 |    0.02 |
| SkiaWithOurTolerance | RoundedRect | Dashed |     16,083.79 ns |     148.664 ns |      77.754 ns |  3.15 |    0.02 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Round**  |      **1,193.45 ns** |       **4.794 ns** |       **2.853 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Round  |      1,567.19 ns |      10.229 ns |       6.766 ns |  1.31 |    0.01 |
| SkiaWithOurTolerance | RoundedRect | Round  |      1,737.68 ns |       6.872 ns |       3.594 ns |  1.46 |    0.00 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **RoundedRect** | **Thin**   |      **1,132.53 ns** |       **4.254 ns** |       **2.531 ns** |  **1.00** |    **0.00** |
| Skia                 | RoundedRect | Thin   |      1,589.59 ns |       5.562 ns |       3.310 ns |  1.40 |    0.00 |
| SkiaWithOurTolerance | RoundedRect | Thin   |      1,758.71 ns |      10.024 ns |       5.243 ns |  1.55 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Dashed** |    **219,191.33 ns** |   **1,632.184 ns** |     **971.287 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Dashed |    429,942.21 ns |  43,122.111 ns |  28,522.607 ns |  1.96 |    0.12 |
| SkiaWithOurTolerance | Text32      | Dashed |    395,908.33 ns |   3,762.137 ns |   2,238.787 ns |  1.81 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Round**  |    **130,026.67 ns** |     **800.525 ns** |     **418.690 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Round  |    198,080.15 ns |   3,145.139 ns |   1,644.969 ns |  1.52 |    0.01 |
| SkiaWithOurTolerance | Text32      | Round  |    211,069.44 ns |   3,057.643 ns |   1,819.554 ns |  1.62 |    0.01 |
|                      |             |        |                  |                |                |       |         |
| **Stroke**               | **Text32**      | **Thin**   |    **109,675.14 ns** |     **417.577 ns** |     **218.401 ns** |  **1.00** |    **0.00** |
| Skia                 | Text32      | Thin   |    171,412.30 ns |   2,145.680 ns |   1,122.232 ns |  1.56 |    0.01 |
| SkiaWithOurTolerance | Text32      | Thin   |    172,950.53 ns |   3,148.331 ns |   1,646.638 ns |  1.58 |    0.01 |

### StrokeView

| Method     | Path        | Style  | Mean            | Error           | StdDev          | Ratio |
|----------- |------------ |------- |----------------:|----------------:|----------------:|------:|
| **Everything** | **LargeChart**  | **Dashed** |  **7,583,125.0 ns** |    **36,522.60 ns** |    **21,734.02 ns** |  **1.00** |
| View       | LargeChart  | Dashed |    962,334.2 ns |     7,104.96 ns |     3,716.03 ns |  0.13 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeChart**  | **Solid**  |  **3,463,401.0 ns** |    **10,685.75 ns** |     **6,358.92 ns** |  **1.00** |
| View       | LargeChart  | Solid  |    880,083.0 ns |     3,719.79 ns |     1,945.52 ns |  0.25 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Dashed** |  **1,653,695.1 ns** |     **9,317.93 ns** |     **5,544.95 ns** | **1.000** |
| View       | LargeCircle | Dashed |      3,774.0 ns |        45.14 ns |        23.61 ns | 0.002 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeCircle** | **Solid**  |     **82,626.7 ns** |       **456.66 ns** |       **271.75 ns** |  **1.00** |
| View       | LargeCircle | Solid  |        955.2 ns |        46.34 ns |        27.58 ns |  0.01 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Dashed** | **63,929,265.0 ns** | **3,113,765.45 ns** | **2,059,563.06 ns** | **1.000** |
| View       | LargeMap    | Dashed |    407,876.8 ns |    36,810.81 ns |    21,905.52 ns | 0.006 |
|            |             |        |                 |                 |                 |       |
| **Everything** | **LargeMap**    | **Solid**  | **46,377,580.0 ns** |   **314,084.22 ns** |   **207,747.26 ns** | **1.000** |
| View       | LargeMap    | Solid  |    371,359.4 ns |     1,803.04 ns |     1,072.96 ns | 0.008 |

### SvgPath

| Method    | Path     | Mean           | Error        | StdDev       | Ratio | RatioSD |
|---------- |--------- |---------------:|-------------:|-------------:|------:|--------:|
| **Parse**     | **Cubics**   |    **56,909.2 ns** |    **420.09 ns** |    **249.99 ns** |  **1.00** |    **0.00** |
| SkiaParse | Cubics   |   329,055.5 ns | 12,125.49 ns |  8,020.26 ns |  5.78 |    0.14 |
| Write     | Cubics   |   228,561.7 ns |  5,397.56 ns |  3,212.00 ns |  4.02 |    0.06 |
| SkiaWrite | Cubics   | 1,198,899.1 ns | 25,035.04 ns | 16,559.13 ns | 21.07 |    0.29 |
|           |          |                |              |              |       |         |
| **Parse**     | **Icon**     |       **542.8 ns** |      **3.99 ns** |      **2.09 ns** |  **1.00** |    **0.00** |
| SkiaParse | Icon     |       985.9 ns |    105.33 ns |     69.67 ns |  1.82 |    0.12 |
| Write     | Icon     |     2,596.2 ns |     23.47 ns |     12.27 ns |  4.78 |    0.03 |
| SkiaWrite | Icon     |    11,865.6 ns |    199.15 ns |    104.16 ns | 21.86 |    0.20 |
|           |          |                |              |              |       |         |
| **Parse**     | **Polyline** |   **208,772.5 ns** |  **6,039.55 ns** |  **3,994.79 ns** |  **1.00** |    **0.00** |
| SkiaParse | Polyline |   869,292.7 ns | 28,375.63 ns | 18,768.72 ns |  4.17 |    0.12 |
| Write     | Polyline |   793,805.4 ns | 33,481.16 ns | 22,145.71 ns |  3.80 |    0.12 |
| SkiaWrite | Polyline | 3,602,557.8 ns | 95,000.97 ns | 62,837.26 ns | 17.26 |    0.43 |
|           |          |                |              |              |       |         |
| **Parse**     | **Text32**   |    **52,567.3 ns** |  **2,271.17 ns** |  **1,502.24 ns** |  **1.00** |    **0.00** |
| SkiaParse | Text32   |   276,981.3 ns |  6,968.52 ns |  4,609.24 ns |  5.27 |    0.16 |
| Write     | Text32   |   172,374.4 ns |  2,808.21 ns |  1,671.12 ns |  3.28 |    0.09 |
| SkiaWrite | Text32   |   947,586.9 ns | 22,121.47 ns | 14,631.98 ns | 18.04 |    0.55 |

### TextAnalysis

| Method     | Language | Mean       | Error     | StdDev    |
|----------- |--------- |-----------:|----------:|----------:|
| **Properties** | **Arabic**   |  **0.9399 ns** | **0.0046 ns** | **0.0031 ns** |
| Clusters   | Arabic   |  2.7133 ns | 0.1681 ns | 0.1001 ns |
| Words      | Arabic   |  2.7763 ns | 0.0230 ns | 0.0152 ns |
| Lines      | Arabic   |  4.8736 ns | 0.2959 ns | 0.1957 ns |
| Scripts    | Arabic   |  1.6738 ns | 0.0143 ns | 0.0075 ns |
| Directions | Arabic   |  8.9242 ns | 0.1993 ns | 0.1186 ns |
| **Properties** | **English**  |  **0.9384 ns** | **0.0069 ns** | **0.0036 ns** |
| Clusters   | English  |  2.4300 ns | 0.0197 ns | 0.0130 ns |
| Words      | English  |  2.7950 ns | 0.0582 ns | 0.0304 ns |
| Lines      | English  |  4.8852 ns | 0.0423 ns | 0.0252 ns |
| Scripts    | English  |  1.4045 ns | 0.0131 ns | 0.0078 ns |
| Directions | English  |  0.2968 ns | 0.0032 ns | 0.0019 ns |
| **Properties** | **Japanese** |  **0.9803 ns** | **0.0807 ns** | **0.0480 ns** |
| Clusters   | Japanese |  2.4303 ns | 0.0349 ns | 0.0183 ns |
| Words      | Japanese |  2.5717 ns | 0.0322 ns | 0.0169 ns |
| Lines      | Japanese | 10.1228 ns | 0.1293 ns | 0.0770 ns |
| Scripts    | Japanese |  6.9450 ns | 0.0657 ns | 0.0391 ns |
| Directions | Japanese |  0.3808 ns | 0.0037 ns | 0.0019 ns |

### TextLayout

| Method      | Text     | Mean          | Error         | StdDev        | Gen0   | Gen1   | Allocated |
|------------ |--------- |--------------:|--------------:|--------------:|-------:|-------:|----------:|
| **Build**       | **Arabic**   | **27,822.074 ns** | **2,251.7461 ns** | **1,489.3906 ns** | **2.2124** |      **-** |   **38344 B** |
| ChangeWidth | Arabic   |  7,619.095 ns |   106.0017 ns |    55.4410 ns | 2.2755 | 0.2275 |   38240 B |
| HitTest     | Arabic   |     48.053 ns |     0.5817 ns |     0.3462 ns |      - |      - |         - |
| GetCaret    | Arabic   |     15.990 ns |     0.1085 ns |     0.0568 ns |      - |      - |         - |
| **Build**       | **English**  | **22,353.292 ns** |   **146.9239 ns** |    **97.1811 ns** | **2.0018** |      **-** |   **34976 B** |
| ChangeWidth | English  |  7,610.881 ns |   371.2794 ns |   194.1863 ns | 2.0579 | 0.1524 |   34872 B |
| HitTest     | English  |     36.093 ns |     1.8465 ns |     1.0988 ns |      - |      - |         - |
| GetCaret    | English  |     16.398 ns |     0.2772 ns |     0.1450 ns |      - |      - |         - |
| **Build**       | **Fallback** | **66,040.381 ns** |   **812.7130 ns** |   **483.6325 ns** | **3.9894** |      **-** |   **67944 B** |
| ChangeWidth | Fallback | 19,980.929 ns |   241.2427 ns |   126.1746 ns | 3.9557 | 0.5934 |   68236 B |
| HitTest     | Fallback |     27.238 ns |     0.2872 ns |     0.1709 ns |      - |      - |         - |
| GetCaret    | Fallback |      7.166 ns |     0.1208 ns |     0.0632 ns |      - |      - |         - |
| **Build**       | **Label**    |    **719.549 ns** |     **5.6851 ns** |     **3.7603 ns** | **0.0645** |      **-** |    **1192 B** |
| ChangeWidth | Label    |    217.018 ns |     3.4465 ns |     2.0510 ns | 0.0629 |      - |    1088 B |
| HitTest     | Label    |     17.274 ns |     0.1214 ns |     0.0635 ns |      - |      - |         - |
| GetCaret    | Label    |      7.547 ns |     0.1289 ns |     0.0674 ns |      - |      - |         - |

### TextShaping

| Method | Script     | Mean       | Error     | StdDev    | Gen0   | Allocated |
|------- |----------- |-----------:|----------:|----------:|-------:|----------:|
| **Shape**  | **Arabic**     | **161.082 ns** | **1.3101 ns** | **0.6852 ns** | **0.0016** |      **36 B** |
| Cached | Arabic     |   1.137 ns | 0.0136 ns | 0.0071 ns |      - |         - |
| **Shape**  | **Devanagari** | **339.822 ns** | **3.4874 ns** | **1.8240 ns** |      **-** |      **27 B** |
| Cached | Devanagari |   1.041 ns | 0.0127 ns | 0.0066 ns |      - |         - |
| **Shape**  | **Japanese**   |  **40.184 ns** | **0.6022 ns** | **0.3584 ns** | **0.0016** |      **32 B** |
| Cached | Japanese   |   1.100 ns | 0.0562 ns | 0.0335 ns |      - |         - |
| **Shape**  | **Latin**      |  **75.260 ns** | **2.6329 ns** | **1.7415 ns** | **0.0015** |      **31 B** |
| Cached | Latin      |   1.038 ns | 0.0131 ns | 0.0068 ns |      - |         - |

### Tile

| Method      | Path           | Mean            | Error          | StdDev         | Ratio | Allocated | Alloc Ratio |
|------------ |--------------- |----------------:|---------------:|---------------:|------:|----------:|------------:|
| **Tile**        | **Circle**         |     **1,007.50 ns** |       **6.483 ns** |       **3.391 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Circle         |       290.62 ns |       3.445 ns |       2.050 ns |  0.29 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Cubics**         | **6,828,720.62 ns** | **287,961.653 ns** | **190,468.804 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Cubics         |   285,863.03 ns |   2,533.833 ns |   1,325.244 ns |  0.04 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **DashesInPart**   |   **160,027.65 ns** |   **1,308.759 ns** |     **684.506 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | DashesInPart   |     2,416.74 ns |     130.178 ns |      68.086 ns |  0.02 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Mix**            |   **358,366.23 ns** |   **5,132.296 ns** |   **2,684.290 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Mix            |    23,705.23 ns |     262.904 ns |     156.450 ns |  0.07 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Polyline**       |   **141,795.97 ns** |   **1,982.779 ns** |   **1,179.920 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Polyline       |     2,468.00 ns |      19.702 ns |      11.724 ns |  0.02 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **PolylineInPart** |   **142,345.92 ns** |   **1,805.869 ns** |     **944.504 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | PolylineInPart |     2,551.67 ns |     102.680 ns |      67.916 ns |  0.02 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star192**        |     **2,590.34 ns** |      **10.778 ns** |       **5.637 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star192        |        28.35 ns |       1.357 ns |       0.898 ns |  0.01 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star48**         |       **421.36 ns** |       **1.950 ns** |       **1.020 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Star48         |        27.92 ns |       1.621 ns |       1.072 ns |  0.07 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Star768**        |    **11,045.37 ns** |      **81.060 ns** |      **42.396 ns** | **1.000** |         **-** |          **NA** |
| FlattenOnly | Star768        |        27.43 ns |       0.114 ns |       0.068 ns | 0.002 |         - |          NA |
|             |                |                 |                |                |       |           |             |
| **Tile**        | **Text32**         |    **34,347.17 ns** |     **313.903 ns** |     **186.799 ns** |  **1.00** |         **-** |          **NA** |
| FlattenOnly | Text32         |    18,555.65 ns |     147.552 ns |      77.172 ns |  0.54 |         - |          NA |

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
| The least | 0.0120 (0.0119 to 0.0122) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| The least, sRGB numbers | 0.0062 (0.0062 to 0.0063) | **1.0** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| XenoAtom | 0.0132 (0.0132 to 0.0134) | **1.1** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, no depth | 0.0119 (0.0117 to 0.0119) | **1.0** | 0.0117 (0.0117 to 0.0117) | **1.0** |
| XenoAtom, sRGB numbers | 0.0076 (0.0076 to 0.0078) | **1.2** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Ganesh | 0.0059 (0.0057 to 0.0060) | **0.9** | 0.0059 (0.0059 to 0.0059) | **1.0** |
| Skia Graphite, 4 samples | 0.0077 (0.0076 to 0.0078) | **1.2** | 0.0060 (0.0060 to 0.0060) | **1.0** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0120 (0.0119 to 0.0122) / 0.0117 (0.0117 to 0.0117) | 0.0062 (0.0062 to 0.0063) / 0.0059 (0.0059 to 0.0059) | 0.0132 (0.0132 to 0.0134) / 0.0117 (0.0117 to 0.0117) | 0.0119 (0.0117 to 0.0119) / 0.0117 (0.0117 to 0.0117) | 0.0076 (0.0076 to 0.0078) / 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0057 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0077 (0.0076 to 0.0078) / 0.0060 (0.0060 to 0.0060) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0137 (0.0135 to 0.0138) / 0.0118 (0.0118 to 0.0119) | 0.0124 (0.0122 to 0.0124) / 0.0117 (0.0117 to 0.0118) | 0.0135 (0.0134 to 0.0135) / 0.0117 (0.0117 to 0.0117) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0148 (0.0148 to 0.0148) / 0.0128 (0.0128 to 0.0128) | 0.0134 (0.0133 to 0.0135) / 0.0128 (0.0128 to 0.0128) | 0.0116 (0.0116 to 0.0116) / 0.0097 (0.0097 to 0.0098) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0078 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0137 (0.0137 to 0.0137) / 0.0119 (0.0119 to 0.0119) | 0.0122 (0.0122 to 0.0124) / 0.0118 (0.0118 to 0.0118) | 0.0135 (0.0135 to 0.0137) / 0.0117 (0.0117 to 0.0117) | 0.0059 (0.0059 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0135 (0.0134 to 0.0135) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0122 to 0.0122) / 0.0118 (0.0118 to 0.0118) | 0.0137 (0.0137 to 0.0138) / 0.0119 (0.0119 to 0.0119) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0078 (0.0077 to 0.0078) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0150 (0.0150 to 0.0150) / 0.0130 (0.0130 to 0.0130) | 0.0135 (0.0134 to 0.0135) / 0.0130 (0.0130 to 0.0130) | 0.0135 (0.0135 to 0.0138) / 0.0119 (0.0119 to 0.0119) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0130 (0.0130 to 0.0130) / 0.0109 (0.0109 to 0.0109) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0176 (0.0176 to 0.0177) / 0.0146 (0.0146 to 0.0146) | 0.0151 (0.0151 to 0.0153) / 0.0146 (0.0146 to 0.0146) | 0.0156 (0.0155 to 0.0156) / 0.0138 (0.0138 to 0.0138) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0173 (0.0172 to 0.0174) / 0.0153 (0.0153 to 0.0153) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0085 (0.0085 to 0.0086) / 0.0067 (0.0067 to 0.0067) | 0.0072 (0.0072 to 0.0072) / 0.0066 (0.0066 to 0.0066) | 0.0081 (0.0080 to 0.0083) / 0.0062 (0.0062 to 0.0062) | 0.0033 (0.0033 to 0.0034) / 0.0032 (0.0032 to 0.0032) | 0.0090 (0.0088 to 0.0091) / 0.0070 (0.0070 to 0.0070) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0172 (0.0171 to 0.0177) / 0.0153 (0.0152 to 0.0153) | 0.0159 (0.0156 to 0.0161) / 0.0153 (0.0153 to 0.0153) | 0.0161 (0.0160 to 0.0169) / 0.0143 (0.0142 to 0.0143) | 0.0088 (0.0086 to 0.0088) / 0.0085 (0.0085 to 0.0085) | 0.0218 (0.0217 to 0.0218) / 0.0201 (0.0200 to 0.0201) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0155 (0.0155 to 0.0156) / 0.0134 (0.0134 to 0.0134) | 0.0140 (0.0138 to 0.0142) / 0.0135 (0.0134 to 0.0135) | 0.0184 (0.0182 to 0.0184) / 0.0167 (0.0167 to 0.0167) | 0.0164 (0.0161 to 0.0164) / 0.0155 (0.0155 to 0.0155) | 0.0184 (0.0182 to 0.0185) / 0.0160 (0.0160 to 0.0160) |
| Alpha 0.5: image, with its own size |  |  | 0.0148 (0.0148 to 0.0148) / 0.0118 (0.0118 to 0.0118) | 0.0122 (0.0120 to 0.0122) / 0.0118 (0.0118 to 0.0118) | 0.0166 (0.0165 to 0.0166) / 0.0135 (0.0135 to 0.0135) | 0.0112 (0.0112 to 0.0114) / 0.0059 (0.0059 to 0.0059) | 0.0138 (0.0138 to 0.0140) / 0.0059 (0.0059 to 0.0059) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0155 (0.0155 to 0.0156) / 0.0124 (0.0124 to 0.0124) | 0.0137 (0.0135 to 0.0137) / 0.0123 (0.0123 to 0.0123) | 0.0189 (0.0189 to 0.0189) / 0.0164 (0.0164 to 0.0164) | 0.0062 (0.0062 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0093 (0.0091 to 0.0093) / 0.0058 (0.0058 to 0.0059) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0254 (0.0254 to 0.0256) / 0.0185 (0.0184 to 0.0185) | 0.0239 (0.0239 to 0.0241) / 0.0229 (0.0229 to 0.0229) | 0.0272 (0.0270 to 0.0273) / 0.0222 (0.0222 to 0.0222) | 0.0283 (0.0283 to 0.0285) / 0.0209 (0.0208 to 0.0210) | 0.0303 (0.0303 to 0.0303) / 0.0127 (0.0127 to 0.0127) |
| Opaque: one color |  |  | 0.0076 (0.0076 to 0.0077) / 0.0014 (0.0014 to 0.0014) | 0.0064 (0.0062 to 0.0065) / 0.0059 (0.0059 to 0.0059) | 0.0077 (0.0076 to 0.0078) / 0.0014 (0.0014 to 0.0014) | 0.0007 (0.0007 to 0.0007) / -0.0000 (-0.0000 to 0.0000) | 0.0005 (0.0005 to 0.0006) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0135 (0.0135 to 0.0137) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0107 to 0.0109) / 0.0104 (0.0104 to 0.0104) | 0.0156 (0.0155 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0155 (0.0155 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0127 (0.0127 to 0.0128) / 0.0123 (0.0123 to 0.0123) | 0.0127 (0.0127 to 0.0129) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0135 (0.0135 to 0.0137) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0107 to 0.0109) / 0.0104 (0.0104 to 0.0104) | 0.0155 (0.0153 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0059 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0073) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 stops |  |  | 0.0129 (0.0129 to 0.0130) / 0.0014 (0.0014 to 0.0014) | 0.0101 (0.0099 to 0.0101) / 0.0097 (0.0096 to 0.0097) | 0.0158 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0059 (0.0058 to 0.0059) / 0.0059 (0.0059 to 0.0059) | 0.0073 (0.0073 to 0.0075) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 8 stops |  |  | 0.0158 (0.0158 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0135 (0.0133 to 0.0135) / 0.0129 (0.0129 to 0.0129) | 0.0156 (0.0156 to 0.0158) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0127 (0.0127 to 0.0127) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: radial, 8 stops |  |  | 0.0168 (0.0168 to 0.0169) / 0.0014 (0.0014 to 0.0014) | 0.0161 (0.0159 to 0.0161) / 0.0146 (0.0146 to 0.0146) | 0.0156 (0.0156 to 0.0156) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0168 (0.0168 to 0.0169) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: two circles, 8 stops |  |  | 0.0085 (0.0085 to 0.0086) / 0.0068 (0.0067 to 0.0068) | 0.0072 (0.0072 to 0.0072) / 0.0066 (0.0066 to 0.0066) | 0.0081 (0.0080 to 0.0083) / 0.0063 (0.0063 to 0.0063) | 0.0034 (0.0033 to 0.0034) / 0.0032 (0.0032 to 0.0032) | 0.0089 (0.0089 to 0.0091) / 0.0070 (0.0070 to 0.0070) |
| Opaque: sweep, 8 stops |  |  | 0.0174 (0.0174 to 0.0174) / 0.0014 (0.0014 to 0.0014) | 0.0161 (0.0159 to 0.0161) / 0.0153 (0.0153 to 0.0153) | 0.0163 (0.0161 to 0.0163) / 0.0014 (0.0014 to 0.0014) | 0.0085 (0.0085 to 0.0085) / 0.0083 (0.0083 to 0.0083) | 0.0215 (0.0213 to 0.0215) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 256 stops |  |  | 0.0156 (0.0156 to 0.0158) / 0.0015 (0.0014 to 0.0015) | 0.0135 (0.0134 to 0.0135) / 0.0129 (0.0129 to 0.0129) | 0.0192 (0.0192 to 0.0194) / 0.0015 (0.0014 to 0.0015) | 0.0163 (0.0161 to 0.0163) / 0.0155 (0.0155 to 0.0155) | 0.0179 (0.0179 to 0.0179) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: image, with its own size |  |  | 0.0161 (0.0160 to 0.0161) / 0.0014 (0.0014 to 0.0014) | 0.0116 (0.0116 to 0.0116) / 0.0094 (0.0094 to 0.0094) | 0.0179 (0.0179 to 0.0179) / 0.0014 (0.0014 to 0.0014) | 0.0109 (0.0109 to 0.0109) / 0.0059 (0.0059 to 0.0059) | 0.0138 (0.0138 to 0.0138) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: image, enlarged 3 times |  |  | 0.0168 (0.0168 to 0.0169) / 0.0014 (0.0014 to 0.0014) | 0.0138 (0.0137 to 0.0138) / 0.0123 (0.0123 to 0.0123) | 0.0200 (0.0199 to 0.0200) / 0.0014 (0.0014 to 0.0014) | 0.0060 (0.0060 to 0.0062) / 0.0059 (0.0059 to 0.0059) | 0.0088 (0.0088 to 0.0088) / -0.0001 (-0.0001 to -0.0001) |
| Opaque: image, reduced to 2/3 |  |  | 0.0278 (0.0277 to 0.0278) / 0.0014 (0.0014 to 0.0014) | 0.0241 (0.0239 to 0.0241) / 0.0231 (0.0231 to 0.0231) | 0.0290 (0.0290 to 0.0291) / 0.0014 (0.0014 to 0.0014) | 0.0290 (0.0290 to 0.0291) / 0.0219 (0.0219 to 0.0219) | 0.0309 (0.0308 to 0.0309) / 0.0000 (0.0000 to 0.0000) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.016) | 0.021 (0.021 to 0.021) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) | 0.010 (0.010 to 0.011) |
| Nothing | the place | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.017) | 0.021 (0.021 to 0.021) | 0.010 (0.010 to 0.011) | 0.010 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Nothing | all | 0.021 (0.021 to 0.021) | 0.016 (0.016 to 0.016) | 0.021 (0.021 to 0.021) | 0.010 (0.010 to 0.011) | 0.010 (0.010 to 0.011) | 0.010 (0.010 to 0.011) |
| Nothing | first frame | 0.021 (0.021 to 0.021) | 0.017 (0.016 to 0.017) | 0.021 (0.021 to 0.021) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) | 0.011 (0.010 to 0.011) |
| Dashboard | nothing | 0.145 (0.145 to 0.145) | 0.163 (0.162 to 0.163) | 0.136 (0.136 to 0.137) | 0.125 (0.125 to 0.126) | 0.461 (0.460 to 0.461) | 0.793 (0.793 to 0.794) |
| Dashboard | the place | 0.103 (0.100 to 0.106) | 0.143 (0.134 to 0.157) | 0.089 (0.082 to 0.137) | 0.108 (0.091 to 0.114) | 0.434 (0.413 to 0.455) | 0.508 (0.436 to 0.533) |
| Dashboard | all | 0.348 (0.346 to 0.352) | 0.373 (0.369 to 0.374) | 0.346 (0.345 to 0.350) | 0.693 (0.691 to 0.693) | 0.431 (0.429 to 0.432) | 0.738 (0.730 to 0.742) |
| Dashboard | first frame | 0.340 (0.339 to 0.401) | 0.363 (0.362 to 0.368) | 0.343 (0.340 to 0.347) | 0.678 (0.677 to 0.679) | 0.460 (0.459 to 0.462) | 0.793 (0.792 to 0.794) |
| List | nothing | 0.134 (0.134 to 0.134) | 0.231 (0.231 to 0.232) | 0.134 (0.134 to 0.134) | 0.087 (0.087 to 0.087) | 0.472 (0.471 to 0.473) | 0.101 (0.100 to 0.101) |
| List | the place | 0.132 (0.130 to 0.134) | 0.228 (0.225 to 0.230) | 0.132 (0.130 to 0.134) | 0.093 (0.092 to 0.094) | 0.503 (0.502 to 0.506) | 0.108 (0.108 to 0.110) |
| List | all | 0.198 (0.192 to 0.203) | 0.338 (0.336 to 0.354) | 0.201 (0.197 to 0.208) | 0.135 (0.131 to 0.137) | 0.536 (0.504 to 0.540) | 0.140 (0.138 to 0.142) |
| List | first frame | 0.163 (0.163 to 0.164) | 0.299 (0.298 to 0.300) | 0.163 (0.163 to 0.163) | 0.087 (0.087 to 0.088) | 0.473 (0.471 to 0.475) | 0.101 (0.101 to 0.103) |
| Icons | nothing | 0.115 (0.114 to 0.115) | 0.105 (0.104 to 0.105) | 0.114 (0.114 to 0.115) | 0.210 (0.209 to 0.210) | 0.480 (0.479 to 0.482) | 0.106 (0.105 to 0.106) |
| Icons | the place | 0.102 (0.101 to 0.107) | 0.075 (0.075 to 0.079) | 0.091 (0.087 to 0.093) | 0.204 (0.201 to 0.206) | 0.367 (0.360 to 0.373) | 0.092 (0.087 to 0.094) |
| Icons | all | 0.534 (0.533 to 0.536) | 0.526 (0.524 to 0.529) | 0.540 (0.538 to 0.542) | 0.229 (0.229 to 0.230) | 0.585 (0.584 to 0.589) | 0.455 (0.455 to 0.457) |
| Icons | first frame | 0.406 (0.406 to 0.408) | 0.393 (0.391 to 0.393) | 0.406 (0.406 to 0.406) | 0.209 (0.209 to 0.209) | 0.481 (0.479 to 0.482) | 0.108 (0.108 to 0.120) |
| Map | nothing | 0.391 (0.384 to 0.418) | 0.261 (0.260 to 0.262) | 0.242 (0.241 to 0.242) | 1.383 (1.383 to 1.385) | 0.865 (0.861 to 1.108) | 3.396 (3.393 to 3.399) |
| Map | the place | 0.411 (0.216 to 0.458) | 0.287 (0.242 to 0.295) | 0.262 (0.246 to 0.268) | 1.264 (0.967 to 1.429) | 0.901 (0.870 to 0.974) | 7.511 (5.394 to 8.018) |
| Map | all | 0.584 (0.574 to 0.588) | 0.645 (0.638 to 0.652) | 0.586 (0.578 to 0.591) | 8.835 (8.768 to 9.187) | 0.937 (0.920 to 1.153) | 8.560 (8.542 to 8.592) |
| Map | first frame | 0.881 (0.868 to 0.946) | 0.636 (0.635 to 0.636) | 0.573 (0.571 to 0.573) | 8.930 (8.926 to 8.933) | 0.861 (0.860 to 0.866) | 8.113 (8.110 to 8.118) |
| Moving shapes | nothing | 0.260 (0.258 to 0.270) | 0.179 (0.179 to 0.180) | 0.196 (0.196 to 0.196) | 0.292 (0.292 to 0.292) | 0.905 (0.903 to 0.909) | 0.435 (0.434 to 0.435) |
| Moving shapes | the place | 0.196 (0.196 to 0.258) | 0.180 (0.179 to 0.181) | 0.196 (0.196 to 0.196) | 0.292 (0.292 to 0.292) | 0.905 (0.902 to 0.907) | 0.435 (0.434 to 0.435) |
| Moving shapes | all | 0.305 (0.304 to 0.305) | 0.291 (0.290 to 0.292) | 0.305 (0.304 to 0.307) | 0.326 (0.325 to 0.329) | 0.931 (0.928 to 0.936) | 0.550 (0.545 to 0.597) |
| Moving shapes | first frame | 0.371 (0.367 to 0.385) | 0.271 (0.270 to 0.271) | 0.285 (0.285 to 0.285) | 0.292 (0.291 to 0.293) | 0.907 (0.904 to 0.908) | 0.435 (0.434 to 0.435) |
| Editor | nothing | 0.082 (0.081 to 0.082) | 0.074 (0.074 to 0.075) | 0.080 (0.080 to 0.080) | 0.022 (0.022 to 0.022) | 0.049 (0.048 to 0.049) | 0.049 (0.049 to 0.049) |
| Editor | the place | 0.082 (0.082 to 0.082) | 0.074 (0.074 to 0.074) | 0.080 (0.079 to 0.080) | 0.022 (0.022 to 0.024) | 0.049 (0.048 to 0.049) | 0.049 (0.048 to 0.049) |
| Editor | all | 0.140 (0.136 to 0.142) | 0.132 (0.131 to 0.136) | 0.137 (0.134 to 0.142) | 0.081 (0.080 to 0.084) | 0.104 (0.101 to 0.109) | 0.106 (0.104 to 0.108) |
| Editor | first frame | 0.082 (0.081 to 0.082) | 0.074 (0.074 to 0.075) | 0.080 (0.079 to 0.080) | 0.023 (0.022 to 0.023) | 0.049 (0.049 to 0.049) | 0.049 (0.048 to 0.049) |
| Page | nothing | 0.110 (0.110 to 0.110) | 0.102 (0.095 to 0.103) | 0.107 (0.105 to 0.107) | 0.047 (0.047 to 0.047) | 0.065 (0.064 to 0.065) | 0.065 (0.064 to 0.065) |
| Page | the place | 0.107 (0.106 to 0.110) | 0.102 (0.093 to 0.102) | 0.105 (0.102 to 0.107) | 0.046 (0.039 to 0.046) | 0.064 (0.064 to 0.065) | 0.065 (0.059 to 0.065) |
| Page | all | 0.148 (0.147 to 0.151) | 0.138 (0.134 to 0.141) | 0.147 (0.147 to 0.151) | 0.089 (0.084 to 0.090) | 0.113 (0.112 to 0.114) | 0.115 (0.114 to 0.118) |
| Page | first frame | 0.110 (0.110 to 0.120) | 0.102 (0.096 to 0.222) | 0.105 (0.105 to 0.234) | 0.047 (0.046 to 0.047) | 0.064 (0.064 to 0.065) | 0.065 (0.064 to 0.065) |
| Cut pictures | nothing | 0.408 (0.407 to 0.409) | 0.431 (0.430 to 0.433) | 0.407 (0.406 to 0.409) | 0.307 (0.307 to 0.308) | 0.391 (0.390 to 0.392) | 0.383 (0.382 to 0.383) |
| Cut pictures | the place | 0.416 (0.412 to 0.429) | 0.449 (0.438 to 0.455) | 0.428 (0.413 to 0.428) | 0.321 (0.320 to 0.322) | 0.400 (0.395 to 0.408) | 0.394 (0.382 to 0.395) |
| Cut pictures | all | 0.482 (0.472 to 0.486) | 0.511 (0.499 to 0.512) | 0.486 (0.475 to 0.490) | 0.346 (0.343 to 0.350) | 0.579 (0.557 to 0.586) | 0.626 (0.625 to 0.647) |
| Cut pictures | first frame | 0.427 (0.427 to 0.428) | 0.450 (0.449 to 0.451) | 0.429 (0.428 to 0.430) | 0.307 (0.307 to 0.308) | 0.391 (0.390 to 0.393) | 0.383 (0.383 to 0.384) |
| Fading rows | nothing | 0.321 (0.320 to 0.322) | 0.284 (0.284 to 0.285) | 0.322 (0.321 to 0.322) | 0.993 (0.993 to 0.993) | 7.931 (7.860 to 7.972) | 4.727 (4.635 to 4.761) |
| Fading rows | the place | 0.326 (0.325 to 0.329) | 0.288 (0.288 to 0.290) | 0.326 (0.324 to 0.328) | 0.998 (0.997 to 1.002) | 7.893 (7.850 to 7.958) | 4.710 (4.430 to 4.856) |
| Fading rows | all | 0.426 (0.409 to 0.432) | 0.389 (0.380 to 0.397) | 0.422 (0.410 to 0.433) | 1.044 (1.039 to 1.050) | 7.972 (7.880 to 8.045) | 4.851 (4.798 to 4.915) |
| Fading rows | first frame | 0.369 (0.368 to 0.369) | 0.332 (0.332 to 0.333) | 0.369 (0.368 to 0.370) | 0.992 (0.992 to 0.993) | 7.854 (7.721 to 7.928) | 4.503 (4.239 to 4.713) |
| Small groups | nothing | 0.316 (0.316 to 0.317) | 0.280 (0.279 to 0.281) | 0.315 (0.314 to 0.316) | 5.710 (5.710 to 5.712) | 101.772 (95.453 to 107.989) | 85.393 (81.454 to 89.151) |
| Small groups | the place | 0.298 (0.296 to 0.302) | 0.269 (0.262 to 0.270) | 0.304 (0.294 to 0.313) | 5.707 (5.692 to 5.711) | 99.756 (95.362 to 110.497) | 87.976 (78.543 to 90.011) |
| Small groups | all | 0.352 (0.345 to 0.371) | 0.321 (0.312 to 0.335) | 0.362 (0.346 to 0.369) | 5.761 (5.749 to 5.768) | 100.089 (95.929 to 108.234) | 89.899 (83.987 to 91.731) |
| Small groups | first frame | 0.356 (0.356 to 0.357) | 0.321 (0.320 to 0.321) | 0.356 (0.354 to 0.356) | 5.709 (5.688 to 5.709) | 96.225 (95.303 to 109.952) | 83.494 (73.299 to 89.436) |
| Nested layers | nothing | 0.823 (0.819 to 0.825) | 0.788 (0.787 to 0.791) | 0.813 (0.809 to 0.815) | 0.326 (0.326 to 0.327) | 0.381 (0.381 to 0.382) | 0.383 (0.382 to 0.383) |
| Nested layers | the place | 0.824 (0.823 to 0.826) | 0.791 (0.790 to 0.795) | 0.814 (0.812 to 0.817) | 0.327 (0.327 to 0.327) | 0.381 (0.381 to 0.382) | 0.383 (0.382 to 0.384) |
| Nested layers | all | 0.794 (0.736 to 0.825) | 0.747 (0.713 to 0.763) | 0.779 (0.731 to 0.815) | 0.345 (0.331 to 0.352) | 0.403 (0.386 to 0.409) | 0.403 (0.394 to 0.409) |
| Nested layers | first frame | 0.821 (0.819 to 0.823) | 0.788 (0.786 to 0.789) | 0.815 (0.809 to 0.818) | 0.327 (0.326 to 0.327) | 0.381 (0.381 to 0.381) | 0.382 (0.382 to 0.383) |
| Blended cards | nothing | 0.932 (0.926 to 0.932) | 0.916 (0.911 to 0.919) | 0.931 (0.926 to 0.932) | 4.449 (4.445 to 4.470) | 25.613 (24.920 to 25.728) | 23.053 (20.993 to 23.279) |
| Blended cards | the place | 0.932 (0.932 to 0.944) | 0.925 (0.915 to 0.927) | 0.933 (0.932 to 0.940) | 4.458 (4.453 to 4.471) | 25.605 (24.563 to 25.732) | 22.992 (22.761 to 23.039) |
| Blended cards | all | 0.983 (0.968 to 1.043) | 0.971 (0.951 to 1.008) | 0.979 (0.962 to 0.990) | 4.514 (4.493 to 4.515) | 25.681 (25.506 to 25.857) | 23.216 (22.670 to 23.449) |
| Blended cards | first frame | 0.955 (0.953 to 0.957) | 0.944 (0.944 to 0.944) | 0.956 (0.955 to 0.957) | 4.450 (4.445 to 4.453) | 25.368 (24.603 to 25.685) | 23.027 (21.863 to 23.161) |
| Shadows | nothing | 0.301 (0.301 to 0.302) | 0.593 (0.592 to 0.594) | 0.295 (0.295 to 0.296) | 0.146 (0.146 to 0.147) | 0.129 (0.129 to 0.129) | 0.129 (0.129 to 0.129) |
| Shadows | the place | 0.297 (0.296 to 0.299) | 0.590 (0.581 to 0.594) | 0.291 (0.289 to 0.292) | 0.146 (0.144 to 0.146) | 0.129 (0.129 to 0.131) | 0.130 (0.130 to 0.131) |
| Shadows | all | 0.297 (0.297 to 0.298) | 0.576 (0.568 to 0.580) | 0.287 (0.284 to 0.288) | 1.619 (1.524 to 1.721) | 0.141 (0.134 to 0.142) | 0.141 (0.141 to 0.141) |
| Shadows | first frame | 0.301 (0.300 to 0.301) | 0.593 (0.592 to 0.594) | 0.296 (0.295 to 0.296) | 0.147 (0.147 to 0.147) | 0.129 (0.129 to 0.129) | 0.129 (0.129 to 0.130) |
| Soft icons | nothing | 0.240 (0.239 to 0.241) | 0.213 (0.212 to 0.220) | 0.238 (0.235 to 0.239) | 48.187 (47.920 to 48.227) | 164.410 (159.838 to 164.929) | 99.968 (95.787 to 100.760) |
| Soft icons | the place | 0.234 (0.224 to 0.240) | 0.212 (0.201 to 0.214) | 0.231 (0.224 to 0.238) | 48.105 (47.879 to 48.305) | 159.683 (159.273 to 164.889) | 100.138 (93.886 to 101.222) |
| Soft icons | all | 0.307 (0.296 to 0.314) | 0.282 (0.267 to 0.292) | 0.301 (0.301 to 0.317) | 50.450 (50.184 to 52.783) | 167.382 (165.980 to 169.333) | 103.110 (100.651 to 105.650) |
| Soft icons | first frame | 0.291 (0.290 to 0.295) | 0.263 (0.263 to 0.264) | 0.288 (0.287 to 0.290) | 48.218 (47.984 to 48.367) | 164.253 (164.128 to 164.899) | 101.109 (93.040 to 101.460) |
| Blurred window | nothing | 0.440 (0.439 to 0.544) | 0.459 (0.459 to 0.459) | 0.436 (0.435 to 0.436) | 0.230 (0.230 to 0.231) | 0.674 (0.673 to 0.674) | 0.905 (0.905 to 0.905) |
| Blurred window | the place | 0.440 (0.390 to 0.507) | 0.422 (0.404 to 0.462) | 0.416 (0.390 to 0.439) | 0.191 (0.169 to 0.231) | 0.666 (0.590 to 0.687) | 0.657 (0.438 to 0.860) |
| Blurred window | all | 0.637 (0.628 to 0.639) | 0.650 (0.646 to 0.660) | 0.631 (0.626 to 0.636) | 0.768 (0.754 to 0.796) | 0.669 (0.652 to 0.682) | 0.852 (0.837 to 0.902) |
| Blurred window | first frame | 0.640 (0.637 to 0.780) | 0.660 (0.657 to 0.661) | 0.636 (0.634 to 0.639) | 0.775 (0.773 to 0.776) | 0.674 (0.672 to 0.674) | 0.905 (0.904 to 0.906) |
| Glass cards | nothing | 0.544 (0.544 to 0.545) | 0.539 (0.539 to 0.539) | 0.542 (0.542 to 0.543) | 0.306 (0.306 to 0.308) | 0.717 (0.716 to 0.718) | 1.031 (1.031 to 1.033) |
| Glass cards | the place | 0.541 (0.500 to 0.544) | 0.490 (0.483 to 0.532) | 0.537 (0.488 to 0.540) | 0.291 (0.262 to 0.303) | 0.607 (0.468 to 0.717) | 0.877 (0.575 to 0.944) |
| Glass cards | all | 0.739 (0.734 to 0.751) | 0.735 (0.712 to 0.746) | 0.731 (0.730 to 0.751) | 0.868 (0.844 to 0.888) | 0.669 (0.666 to 0.685) | 0.975 (0.956 to 1.027) |
| Glass cards | first frame | 0.735 (0.733 to 0.932) | 0.722 (0.721 to 0.727) | 0.733 (0.731 to 0.734) | 0.856 (0.855 to 0.857) | 0.717 (0.716 to 0.717) | 1.032 (1.031 to 1.032) |
| Seamless map | nothing | 3.512 (2.256 to 3.777) | 2.173 (2.172 to 2.174) | 2.202 (2.201 to 2.202) | 1.383 (1.382 to 1.385) | 0.860 (0.860 to 1.115) | 3.395 (3.394 to 3.399) |
| Seamless map | the place | 2.143 (1.780 to 2.202) | 2.112 (1.589 to 2.164) | 2.154 (1.574 to 2.183) | 1.357 (0.908 to 1.443) | 0.877 (0.704 to 1.145) | 7.888 (7.392 to 8.079) |
| Seamless map | all | 2.356 (2.330 to 2.389) | 2.339 (2.293 to 2.369) | 2.373 (2.322 to 2.388) | 8.852 (8.756 to 8.932) | 0.955 (0.912 to 1.119) | 8.564 (8.533 to 8.576) |
| Seamless map | first frame | 3.876 (3.639 to 3.956) | 2.289 (2.283 to 2.293) | 2.310 (2.308 to 2.314) | 8.929 (8.927 to 8.931) | 0.861 (0.859 to 0.861) | 8.112 (8.108 to 8.118) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.008 (0.008 to 0.008) | 0.007 (0.007 to 0.011) | 0.008 (0.008 to 0.012) | 0.009 (0.008 to 0.009) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.011) |
| Nothing | the place | 0.008 (0.008 to 0.011) | 0.007 (0.007 to 0.011) | 0.008 (0.008 to 0.012) | 0.009 (0.008 to 0.009) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.012) |
| Nothing | all | 0.008 (0.008 to 0.012) | 0.007 (0.007 to 0.010) | 0.008 (0.008 to 0.010) | 0.009 (0.008 to 0.009) | 0.009 (0.009 to 0.009) | 0.009 (0.009 to 0.011) |
| Nothing | first frame | 0.008 (0.008 to 0.008) | 0.007 (0.007 to 0.011) | 0.008 (0.008 to 0.011) | 0.009 (0.009 to 0.009) | 0.010 (0.009 to 0.010) | 0.010 (0.009 to 0.011) |
| Dashboard | nothing | 0.060 (0.060 to 0.061) | 0.078 (0.078 to 0.079) | 0.065 (0.064 to 0.067) | 0.958 (0.955 to 1.025) | 0.385 (0.383 to 0.636) | 11.850 (11.806 to 14.857) |
| Dashboard | the place | 0.050 (0.049 to 0.067) | 0.065 (0.063 to 0.066) | 0.055 (0.052 to 0.061) | 0.667 (0.661 to 0.736) | 0.244 (0.191 to 0.371) | 8.055 (6.668 to 8.324) |
| Dashboard | all | 0.255 (0.252 to 0.265) | 0.276 (0.267 to 0.285) | 0.256 (0.252 to 0.258) | 9.493 (1.054 to 9.974) | 0.402 (0.401 to 0.684) | 11.742 (11.529 to 11.946) |
| Dashboard | first frame | 0.252 (0.245 to 0.256) | 0.262 (0.262 to 0.273) | 0.245 (0.243 to 0.251) | 9.434 (9.361 to 9.567) | 0.423 (0.415 to 0.446) | 11.385 (11.260 to 11.572) |
| List | nothing | 0.051 (0.051 to 0.051) | 0.051 (0.051 to 0.080) | 0.074 (0.070 to 0.103) | 0.310 (0.307 to 0.504) | 0.474 (0.431 to 0.715) | 0.488 (0.486 to 0.694) |
| List | the place | 0.052 (0.052 to 0.082) | 0.052 (0.052 to 0.081) | 0.071 (0.071 to 0.109) | 0.325 (0.317 to 0.532) | 0.455 (0.448 to 0.701) | 0.497 (0.494 to 0.786) |
| List | all | 0.137 (0.136 to 0.173) | 0.137 (0.136 to 0.184) | 0.155 (0.154 to 0.199) | 0.435 (0.425 to 0.692) | 0.463 (0.454 to 0.737) | 1.170 (1.155 to 1.237) |
| List | first frame | 0.208 (0.204 to 0.223) | 0.151 (0.134 to 0.208) | 0.145 (0.141 to 0.176) | 0.577 (0.537 to 0.785) | 0.653 (0.630 to 1.040) | 0.776 (0.718 to 1.051) |
| Icons | nothing | 0.236 (0.234 to 0.241) | 0.237 (0.233 to 0.283) | 0.261 (0.256 to 0.264) | 2.368 (2.358 to 2.389) | 3.846 (3.798 to 3.900) | 3.788 (3.763 to 3.803) |
| Icons | the place | 0.121 (0.119 to 0.122) | 0.125 (0.119 to 0.176) | 0.140 (0.139 to 0.168) | 0.435 (0.375 to 0.452) | 2.952 (2.802 to 4.039) | 2.939 (2.741 to 3.074) |
| Icons | all | 1.352 (1.240 to 1.422) | 1.328 (1.314 to 1.552) | 1.394 (1.277 to 1.425) | 2.387 (2.383 to 2.418) | 3.821 (3.807 to 3.918) | 18.267 (17.596 to 19.528) |
| Icons | first frame | 0.423 (0.391 to 0.433) | 0.384 (0.370 to 0.389) | 0.401 (0.399 to 0.424) | 2.465 (2.437 to 3.715) | 4.001 (3.954 to 4.204) | 3.995 (3.900 to 4.067) |
| Map | nothing | 0.304 (0.301 to 0.402) | 0.321 (0.300 to 0.342) | 0.314 (0.306 to 0.319) | 14.712 (14.579 to 16.760) | 1.868 (1.847 to 1.873) | 25.458 (25.283 to 26.464) |
| Map | the place | 0.418 (0.304 to 0.422) | 0.403 (0.323 to 0.420) | 0.416 (0.325 to 0.438) | 12.221 (6.777 to 15.473) | 1.877 (1.331 to 1.908) | 46.645 (37.272 to 50.273) |
| Map | all | 1.729 (1.699 to 1.885) | 1.835 (1.691 to 1.892) | 1.787 (1.708 to 1.860) | 48.065 (47.803 to 50.659) | 1.962 (1.930 to 2.072) | 53.057 (50.947 to 54.597) |
| Map | first frame | 2.232 (2.132 to 2.602) | 2.174 (2.115 to 2.256) | 2.209 (1.937 to 2.269) | 48.092 (46.414 to 58.813) | 2.229 (2.013 to 2.313) | 51.765 (50.282 to 52.443) |
| Moving shapes | nothing | 0.541 (0.535 to 0.580) | 0.547 (0.532 to 0.758) | 0.927 (0.899 to 0.935) | 5.943 (5.883 to 7.986) | 6.527 (6.496 to 6.554) | 11.024 (10.942 to 12.617) |
| Moving shapes | the place | 0.747 (0.734 to 1.139) | 0.753 (0.730 to 0.754) | 1.179 (1.166 to 1.670) | 6.402 (6.365 to 7.297) | 7.004 (6.992 to 7.031) | 11.582 (11.492 to 16.094) |
| Moving shapes | all | 1.164 (1.104 to 1.543) | 1.217 (1.127 to 1.314) | 1.595 (1.593 to 1.639) | 20.967 (20.696 to 22.179) | 7.452 (7.417 to 7.553) | 12.856 (12.611 to 13.033) |
| Moving shapes | first frame | 1.063 (1.018 to 1.222) | 1.169 (1.010 to 1.195) | 1.401 (1.346 to 1.422) | 6.007 (5.959 to 6.652) | 6.728 (6.635 to 6.827) | 11.319 (11.221 to 11.606) |
| Editor | nothing | 0.043 (0.042 to 0.044) | 0.042 (0.042 to 0.069) | 0.061 (0.060 to 0.061) | 0.331 (0.317 to 0.448) | 0.719 (0.699 to 0.731) | 0.727 (0.720 to 1.184) |
| Editor | the place | 0.045 (0.044 to 0.049) | 0.045 (0.043 to 0.058) | 0.063 (0.062 to 0.065) | 0.329 (0.321 to 0.466) | 0.725 (0.720 to 0.731) | 0.724 (0.720 to 0.739) |
| Editor | all | 0.349 (0.346 to 0.352) | 0.354 (0.348 to 0.357) | 0.366 (0.364 to 0.369) | 2.016 (1.887 to 2.071) | 2.554 (2.420 to 3.798) | 2.711 (2.470 to 3.825) |
| Editor | first frame | 0.176 (0.174 to 0.335) | 0.176 (0.161 to 0.190) | 0.198 (0.193 to 0.312) | 1.053 (0.978 to 1.425) | 1.441 (1.399 to 2.005) | 1.485 (1.419 to 1.818) |
| Page | nothing | 0.076 (0.075 to 0.077) | 0.077 (0.075 to 0.092) | 0.086 (0.081 to 0.105) | 0.323 (0.321 to 0.326) | 0.478 (0.476 to 0.503) | 0.478 (0.470 to 0.493) |
| Page | the place | 0.086 (0.075 to 0.103) | 0.081 (0.079 to 0.082) | 0.083 (0.078 to 0.093) | 0.313 (0.309 to 0.316) | 0.504 (0.498 to 0.523) | 0.518 (0.512 to 0.521) |
| Page | all | 0.712 (0.703 to 1.018) | 0.713 (0.704 to 0.730) | 0.710 (0.709 to 0.721) | 1.774 (1.641 to 1.834) | 2.146 (2.107 to 2.173) | 2.135 (2.081 to 2.205) |
| Page | first frame | 0.619 (0.593 to 0.628) | 0.608 (0.596 to 0.863) | 0.631 (0.594 to 0.668) | 1.556 (1.498 to 1.608) | 1.669 (1.656 to 1.758) | 1.652 (1.617 to 1.724) |
| Cut pictures | nothing | 0.527 (0.448 to 0.767) | 0.437 (0.436 to 0.457) | 0.552 (0.543 to 0.640) | 3.757 (3.745 to 3.843) | 1.409 (1.392 to 1.419) | 3.997 (3.958 to 4.339) |
| Cut pictures | the place | 0.491 (0.483 to 0.892) | 0.483 (0.468 to 0.504) | 0.589 (0.574 to 0.753) | 3.909 (3.882 to 4.034) | 1.573 (1.565 to 1.600) | 4.218 (4.157 to 4.304) |
| Cut pictures | all | 0.956 (0.911 to 1.077) | 1.026 (0.920 to 1.272) | 1.098 (1.055 to 1.229) | 4.068 (3.917 to 4.165) | 1.662 (1.562 to 1.746) | 5.700 (5.639 to 5.817) |
| Cut pictures | first frame | 0.756 (0.722 to 1.061) | 0.726 (0.712 to 0.849) | 0.830 (0.819 to 0.844) | 3.807 (3.774 to 3.853) | 1.453 (1.433 to 1.467) | 4.019 (3.987 to 4.047) |
| Fading rows | nothing | 0.075 (0.073 to 0.076) | 0.074 (0.071 to 0.076) | 0.106 (0.101 to 0.106) | 0.612 (0.606 to 0.614) | 0.930 (0.911 to 1.008) | 0.932 (0.899 to 1.510) |
| Fading rows | the place | 0.080 (0.078 to 0.081) | 0.079 (0.077 to 0.121) | 0.107 (0.107 to 0.112) | 0.611 (0.609 to 0.614) | 1.037 (0.936 to 1.543) | 0.988 (0.920 to 1.030) |
| Fading rows | all | 0.191 (0.187 to 0.201) | 0.188 (0.185 to 0.238) | 0.216 (0.216 to 0.222) | 0.620 (0.618 to 0.627) | 0.916 (0.904 to 0.969) | 2.300 (2.222 to 2.339) |
| Fading rows | first frame | 0.306 (0.250 to 0.343) | 0.223 (0.203 to 0.240) | 0.277 (0.235 to 0.318) | 0.832 (0.799 to 0.941) | 1.268 (1.100 to 1.403) | 1.151 (1.093 to 1.452) |
| Small groups | nothing | 0.111 (0.110 to 0.196) | 0.108 (0.106 to 0.109) | 0.133 (0.132 to 0.212) | 2.138 (2.113 to 2.154) | 2.449 (2.311 to 2.487) | 3.033 (2.512 to 3.592) |
| Small groups | the place | 0.159 (0.156 to 0.237) | 0.157 (0.153 to 0.158) | 0.183 (0.181 to 0.189) | 2.159 (2.129 to 2.173) | 2.387 (2.336 to 2.918) | 2.774 (2.445 to 3.654) |
| Small groups | all | 0.241 (0.238 to 0.258) | 0.242 (0.236 to 0.246) | 0.264 (0.259 to 0.269) | 2.149 (2.132 to 2.165) | 2.435 (2.390 to 3.237) | 4.037 (3.831 to 4.535) |
| Small groups | first frame | 0.150 (0.146 to 0.272) | 0.167 (0.152 to 0.264) | 0.185 (0.173 to 0.207) | 2.199 (2.164 to 2.277) | 2.598 (2.348 to 3.069) | 2.578 (2.483 to 2.698) |
| Nested layers | nothing | 0.033 (0.032 to 0.036) | 0.031 (0.030 to 0.057) | 0.032 (0.032 to 0.059) | 0.036 (0.036 to 0.036) | 0.042 (0.041 to 0.048) | 0.047 (0.042 to 0.050) |
| Nested layers | the place | 0.037 (0.033 to 0.059) | 0.031 (0.031 to 0.052) | 0.033 (0.032 to 0.061) | 0.037 (0.036 to 0.041) | 0.042 (0.042 to 0.062) | 0.042 (0.042 to 0.053) |
| Nested layers | all | 0.033 (0.033 to 0.043) | 0.032 (0.031 to 0.032) | 0.034 (0.033 to 0.061) | 0.039 (0.038 to 0.046) | 0.043 (0.043 to 0.071) | 0.043 (0.043 to 0.043) |
| Nested layers | first frame | 0.032 (0.032 to 0.035) | 0.031 (0.030 to 0.035) | 0.037 (0.033 to 0.059) | 0.037 (0.036 to 0.039) | 0.043 (0.042 to 0.070) | 0.043 (0.042 to 0.046) |
| Blended cards | nothing | 0.409 (0.397 to 0.415) | 0.406 (0.393 to 0.618) | 0.421 (0.409 to 0.627) | 0.905 (0.858 to 1.061) | 0.946 (0.930 to 1.017) | 1.217 (1.203 to 1.450) |
| Blended cards | the place | 0.419 (0.412 to 0.438) | 0.413 (0.406 to 0.422) | 0.418 (0.412 to 0.442) | 0.904 (0.868 to 1.041) | 0.994 (0.956 to 1.120) | 1.239 (1.226 to 1.741) |
| Blended cards | all | 0.463 (0.454 to 0.464) | 0.465 (0.450 to 0.466) | 0.471 (0.461 to 0.481) | 0.907 (0.878 to 0.916) | 0.951 (0.929 to 0.978) | 1.286 (1.218 to 1.361) |
| Blended cards | first frame | 0.450 (0.440 to 0.458) | 0.446 (0.437 to 0.682) | 0.459 (0.444 to 0.476) | 0.899 (0.888 to 1.480) | 0.991 (0.959 to 0.997) | 1.224 (1.208 to 1.313) |
| Shadows | nothing | 0.188 (0.185 to 0.226) | 0.190 (0.186 to 0.192) | 0.189 (0.189 to 0.191) | 0.307 (0.305 to 0.365) | 0.125 (0.125 to 0.126) | 0.126 (0.125 to 0.126) |
| Shadows | the place | 0.195 (0.193 to 0.247) | 0.202 (0.195 to 0.270) | 0.198 (0.197 to 0.198) | 0.314 (0.313 to 0.418) | 0.134 (0.134 to 0.135) | 0.133 (0.133 to 0.134) |
| Shadows | all | 0.187 (0.186 to 0.188) | 0.194 (0.189 to 0.211) | 0.190 (0.190 to 0.192) | 3.046 (3.000 to 3.168) | 0.126 (0.125 to 0.129) | 0.127 (0.125 to 0.127) |
| Shadows | first frame | 0.191 (0.188 to 0.192) | 0.191 (0.186 to 0.229) | 0.190 (0.190 to 0.192) | 0.315 (0.311 to 0.328) | 0.130 (0.130 to 0.131) | 0.131 (0.128 to 0.132) |
| Soft icons | nothing | 0.727 (0.709 to 0.731) | 0.702 (0.690 to 0.714) | 0.726 (0.718 to 0.734) | 7.020 (6.667 to 7.277) | 6.642 (6.438 to 7.553) | 6.696 (6.515 to 7.692) |
| Soft icons | the place | 0.743 (0.736 to 0.748) | 0.727 (0.724 to 0.729) | 0.766 (0.758 to 1.059) | 6.894 (6.796 to 10.390) | 6.702 (6.426 to 7.702) | 7.326 (6.939 to 8.880) |
| Soft icons | all | 0.899 (0.890 to 0.997) | 0.903 (0.883 to 0.912) | 0.922 (0.912 to 0.934) | 7.334 (6.898 to 9.614) | 6.404 (6.301 to 7.662) | 10.545 (10.225 to 16.389) |
| Soft icons | first frame | 0.825 (0.783 to 0.852) | 0.765 (0.752 to 0.781) | 0.791 (0.787 to 0.813) | 7.061 (6.721 to 7.226) | 7.726 (6.457 to 13.388) | 6.668 (6.553 to 7.409) |
| Blurred window | nothing | 0.086 (0.085 to 0.130) | 0.085 (0.084 to 0.141) | 0.091 (0.090 to 0.126) | 1.103 (1.091 to 1.108) | 0.428 (0.427 to 0.435) | 12.244 (11.927 to 17.134) |
| Blurred window | the place | 0.088 (0.069 to 0.123) | 0.078 (0.073 to 0.099) | 0.088 (0.072 to 0.091) | 0.725 (0.439 to 1.046) | 0.429 (0.233 to 0.476) | 8.365 (4.684 to 11.815) |
| Blurred window | all | 0.325 (0.322 to 0.357) | 0.339 (0.311 to 0.373) | 0.324 (0.320 to 0.347) | 9.796 (9.402 to 10.043) | 0.447 (0.442 to 0.740) | 12.042 (11.726 to 12.554) |
| Blurred window | first frame | 0.329 (0.318 to 0.425) | 0.304 (0.288 to 0.311) | 0.299 (0.292 to 0.308) | 10.136 (9.602 to 11.041) | 0.489 (0.487 to 0.854) | 11.832 (11.491 to 12.321) |
| Glass cards | nothing | 0.150 (0.149 to 0.158) | 0.150 (0.149 to 0.218) | 0.155 (0.153 to 0.159) | 1.279 (1.265 to 1.285) | 0.635 (0.632 to 0.644) | 12.310 (12.216 to 12.761) |
| Glass cards | the place | 0.132 (0.106 to 0.162) | 0.150 (0.126 to 0.180) | 0.155 (0.126 to 0.162) | 0.921 (0.903 to 1.276) | 0.465 (0.418 to 0.615) | 10.267 (5.717 to 11.136) |
| Glass cards | all | 0.363 (0.349 to 0.371) | 0.358 (0.340 to 0.379) | 0.350 (0.348 to 0.358) | 9.813 (1.362 to 10.184) | 0.656 (0.655 to 0.662) | 12.216 (11.925 to 12.453) |
| Glass cards | first frame | 0.385 (0.373 to 0.431) | 0.339 (0.330 to 0.358) | 0.347 (0.342 to 0.455) | 10.042 (9.752 to 10.521) | 0.694 (0.685 to 0.733) | 12.193 (12.015 to 12.290) |
| Seamless map | nothing | 0.541 (0.524 to 0.579) | 0.537 (0.504 to 0.613) | 0.534 (0.514 to 0.737) | 14.565 (14.271 to 14.808) | 1.870 (1.856 to 1.892) | 25.399 (25.255 to 25.670) |
| Seamless map | the place | 1.682 (1.327 to 1.762) | 1.720 (1.251 to 1.743) | 1.698 (1.250 to 1.889) | 11.915 (6.569 to 14.212) | 1.902 (1.559 to 1.910) | 49.221 (33.012 to 50.710) |
| Seamless map | all | 3.358 (3.280 to 3.537) | 3.375 (3.321 to 3.484) | 3.461 (3.380 to 3.848) | 48.518 (46.839 to 61.126) | 2.018 (1.910 to 2.083) | 53.872 (53.196 to 70.698) |
| Seamless map | first frame | 3.650 (3.550 to 3.871) | 3.496 (3.309 to 3.947) | 3.604 (3.573 to 3.691) | 51.218 (48.219 to 52.514) | 2.188 (2.178 to 3.265) | 50.215 (49.900 to 52.617) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.70, 0.00 % | 13.37, 0.00 % | 13.37, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.56, 0.00 % | 14.28, 0.00 % | 14.28, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.83, 0.00 % | 13.61, 0.00 % | 13.61, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.06, 0.00 % | 0.09, 0.00 % | 0.08, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.05, 0.00 % | 0.32, 0.00 % | 0.32, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.35, 0.00 % | 3.32, 0.01 % | 3.37, 0.04 % | 3.31, 0.01 % |
| List | 0.00, 0.00 % | 0.37, 0.00 % | 0.37, 0.00 % | 0.48, 0.00 % | 0.37, 0.00 % |
| Icons | 0.00, 0.00 % | 0.98, 0.00 % | 1.17, 0.19 % | 1.17, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.14, 0.00 % | 0.22, 0.00 % | 0.42, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.73, 0.00 % | 3.75, 0.13 % | 3.89, 0.14 % | 3.71, 0.02 % |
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
| Glass cards | 0.00, 0.00 % | 3.43, 0.00 % | 3.45, 0.01 % | 3.47, 0.02 % | 3.43, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.227 | 0.454 | 0.468 | 1.765 | 1 | 0 |
| Map | seamless | 2.176 | 2.226 | 0.562 | 3.070 | 2 | 180369 |
| OneCell | none | 0.103 | 0.086 | 0.518 | 0.513 | 1 | 0 |
| OneCell | seamless | 36.189 | 35.653 | 1.421 | 4.031 | 2 | 10000 |
| Front | none | 0.386 | 0.363 | 1.379 | 1.066 | 1 | 0 |
| Front | seamless | 3.930 | 3.769 | 2.711 | 10.725 | 2 | 209328 |
| FrontOpaque | none | 0.076 | 0.073 | 1.079 | 1.212 | 1 | 0 |
| FrontOpaque | seamless | 0.212 | 0.418 | 2.564 | 9.857 | 2 | 3809 |
| Lines | none | 0.400 | 0.382 | 0.120 | 0.121 | 1 | 0 |
| Lines | seamless | 6.443 | 6.115 | 0.392 | 2.423 | 2 | 267728 |
| Images | none | 0.228 | 0.298 | 0.083 | 0.117 | 1 | 0 |
| Images | seamless | 0.821 | 0.976 | 0.156 | 0.349 | 2 | 37940 |
| ManyLarge | none | 34.382 | 32.264 | 0.053 | 0.039 | 1 | 0 |
| ManyLarge | seamless | 149.428 | 142.889 | 0.160 | 0.730 | 2 | 28800 |

### The creation of the pipelines

NVIDIA GeForce RTX 4070, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 8.4 (6.9-9.5) | 0.1 (0.1-0.3) | 0.3 (0.2-0.8) |
| gradient | 7.9 (7.0-9.0) | 0.2 (0.2-0.3) | 0.3 (0.2-0.7) |
| image | 7.7 (7.2-10.0) | 0.4 (0.3-0.9) | 0.5 (0.3-0.9) |
| clip by a path | 4.0 (3.7-7.5) | 1.2 (0.8-1.6) | 1.2 (0.8-1.6) |
| all three | 4.1 (3.8-4.6) | 1.5 (1.3-2.0) | 1.5 (1.3-2.0) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 6.0 (5.8-6.5) | 6.6 (6.3-7.0) |
| only colors, same device | 0.8 (0.8-1.1) | 1.0 (1.0-3.4) |
| gradient, new device | 6.2 (5.9-8.0) | 6.8 (6.5-8.6) |
| gradient, same device | 0.8 (0.8-1.3) | 1.0 (1.0-3.2) |
| image, new device | 7.4 (7.1-8.9) | 8.5 (8.1-10.4) |
| image, same device | 1.4 (1.0-1.7) | 1.5 (1.1-3.5) |
| clip by a path, new device | 8.6 (8.4-10.1) | 9.0 (8.7-10.5) |
| clip by a path, same device | 1.0 (1.0-1.2) | 1.2 (1.1-3.1) |
| all three, new device | 9.3 (8.6-10.8) | 10.3 (9.6-11.9) |
| all three, same device | 1.0 (1.0-1.2) | 1.2 (1.2-3.2) |

## AMD Radeon(TM) Graphics

AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver AMD proprietary driver 2026.04.17 (AMD proprietary shader compiler), Vulkan 1.4.315.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.1114 (0.1102 to 0.1130) | 0.1128 (0.1127 to 0.1128) |
| 20 ms | 0.1110 (0.1104 to 0.1125) | 0.1128 (0.1127 to 0.1128) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.1117 (0.1114 to 0.1134) | **1.0** | 0.1127 (0.1127 to 0.1128) | **1.0** |
| The least, sRGB numbers | 0.1105 (0.1102 to 0.1117) | **1.0** | 0.1127 (0.1126 to 0.1128) | **1.0** |
| XenoAtom | 0.1172 (0.1127 to 0.1181) | **1.0** | 0.1190 (0.1189 to 0.1192) | **1.1** |
| XenoAtom, no depth | 0.1126 (0.1119 to 0.1133) | **1.0** | 0.1132 (0.1130 to 0.1133) | **1.0** |
| XenoAtom, sRGB numbers | 0.1173 (0.1122 to 0.1187) | **1.1** | 0.1177 (0.1176 to 0.1178) | **1.0** |
| Skia Ganesh | 0.1120 (0.1105 to 0.1126) | **1.0** | 0.1128 (0.1127 to 0.1129) | **1.0** |
| Skia Graphite, 4 samples | 0.1227 (0.1218 to 0.1233) | **1.1** | 0.1123 (0.1122 to 0.1124) | **1.0** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.1117 (0.1114 to 0.1134) / 0.1127 (0.1127 to 0.1128) | 0.1105 (0.1102 to 0.1117) / 0.1127 (0.1126 to 0.1128) | 0.1172 (0.1127 to 0.1181) / 0.1190 (0.1189 to 0.1192) | 0.1126 (0.1119 to 0.1133) / 0.1132 (0.1130 to 0.1133) | 0.1173 (0.1122 to 0.1187) / 0.1177 (0.1176 to 0.1178) | 0.1120 (0.1105 to 0.1126) / 0.1128 (0.1127 to 0.1129) | 0.1227 (0.1218 to 0.1233) / 0.1123 (0.1122 to 0.1124) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.2638 (0.2626 to 0.2646) / 0.2628 (0.2627 to 0.2631) | 0.2587 (0.2580 to 0.2614) / 0.2625 (0.2622 to 0.2631) | 0.3066 (0.3048 to 0.3082) / 0.3053 (0.3049 to 0.3056) | 0.1116 (0.1102 to 0.1131) / 0.1127 (0.1126 to 0.1129) | 0.1276 (0.1263 to 0.1283) / 0.1241 (0.1241 to 0.1244) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.3489 (0.3437 to 0.3496) / 0.3473 (0.3463 to 0.3479) | 0.3443 (0.3430 to 0.3474) / 0.3478 (0.3465 to 0.3480) | 0.2225 (0.2184 to 0.2233) / 0.2201 (0.2197 to 0.2203) | 0.1103 (0.1043 to 0.1136) / 0.1127 (0.1127 to 0.1128) | 0.1273 (0.1253 to 0.1285) / 0.1242 (0.1241 to 0.1244) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.2644 (0.2632 to 0.2655) / 0.2626 (0.2619 to 0.2630) | 0.2617 (0.2576 to 0.2636) / 0.2629 (0.2622 to 0.2632) | 0.3069 (0.3048 to 0.3079) / 0.3052 (0.3043 to 0.3054) | 0.1101 (0.1075 to 0.1145) / 0.1126 (0.1126 to 0.1127) | 0.1273 (0.1261 to 0.1279) / 0.1243 (0.1241 to 0.1244) |
| Alpha 0.5: linear, 2 stops |  |  | 0.2208 (0.2190 to 0.2221) / 0.2188 (0.2183 to 0.2191) | 0.2148 (0.2002 to 0.2192) / 0.2190 (0.2186 to 0.2192) | 0.3098 (0.3070 to 0.3103) / 0.3070 (0.3068 to 0.3072) | 0.1088 (0.0943 to 0.1112) / 0.1128 (0.1127 to 0.1129) | 0.1275 (0.1267 to 0.1298) / 0.1256 (0.1256 to 0.1258) |
| Alpha 0.5: linear, 8 stops |  |  | 0.3659 (0.3641 to 0.3684) / 0.3656 (0.3647 to 0.3659) | 0.3643 (0.3603 to 0.3666) / 0.3661 (0.3649 to 0.3663) | 0.3063 (0.3012 to 0.3089) / 0.3063 (0.3055 to 0.3064) | 0.1228 (0.1204 to 0.1260) / 0.1270 (0.1270 to 0.1270) | 0.3273 (0.3262 to 0.3287) / 0.3245 (0.3238 to 0.3248) |
| Alpha 0.5: radial, 8 stops |  |  | 0.4680 (0.4599 to 0.4697) / 0.4668 (0.4661 to 0.4684) | 0.4646 (0.4644 to 0.4671) / 0.4667 (0.4665 to 0.4689) | 0.3847 (0.3804 to 0.3858) / 0.3836 (0.3835 to 0.3852) | 0.1553 (0.1520 to 0.1570) / 0.1568 (0.1567 to 0.1571) | 0.4380 (0.4355 to 0.4390) / 0.4366 (0.4351 to 0.4370) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.1803 (0.1674 to 0.1837) / 0.1817 (0.1813 to 0.1821) | 0.1783 (0.1769 to 0.1802) / 0.1817 (0.1814 to 0.1821) | 0.1776 (0.1750 to 0.1784) / 0.1755 (0.1752 to 0.1758) | 0.0617 (0.0479 to 0.0642) / 0.0662 (0.0661 to 0.0662) | 0.2365 (0.2359 to 0.2374) / 0.2343 (0.2335 to 0.2345) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.5320 (0.5301 to 0.5343) / 0.5330 (0.5313 to 0.5338) | 0.5265 (0.5128 to 0.5326) / 0.5339 (0.5319 to 0.5341) | 0.4429 (0.4416 to 0.4476) / 0.4451 (0.4443 to 0.4455) | 0.3252 (0.3233 to 0.3266) / 0.3281 (0.3279 to 0.3284) | 0.5363 (0.5355 to 0.5395) / 0.5396 (0.5384 to 0.5398) |
| Alpha 0.5: linear, 256 stops |  |  | 0.3629 (0.3451 to 0.3650) / 0.3624 (0.3618 to 0.3628) | 0.3597 (0.3491 to 0.3612) / 0.3622 (0.3621 to 0.3628) | 0.4468 (0.4419 to 0.4509) / 0.4460 (0.4452 to 0.4468) | 0.4214 (0.4189 to 0.4223) / 0.4249 (0.4246 to 0.4252) | 0.4714 (0.4703 to 0.4720) / 0.4687 (0.4678 to 0.4696) |
| Alpha 0.5: image, with its own size |  |  | 0.2334 (0.2329 to 0.2343) / 0.2378 (0.2372 to 0.2380) | 0.2250 (0.2082 to 0.2275) / 0.2338 (0.2336 to 0.2343) | 0.3860 (0.3730 to 0.3884) / 0.3893 (0.3890 to 0.3896) | 0.1730 (0.1621 to 0.1781) / 0.1096 (0.1095 to 0.1099) | 0.1577 (0.1571 to 0.1586) / 0.1105 (0.1104 to 0.1105) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.3130 (0.3127 to 0.3136) / 0.3096 (0.3088 to 0.3098) | 0.3095 (0.3068 to 0.3103) / 0.3094 (0.3087 to 0.3097) | 0.5090 (0.5049 to 0.5092) / 0.5065 (0.5046 to 0.5070) | 0.1257 (0.1139 to 0.1287) / 0.1119 (0.1118 to 0.1122) | 0.1228 (0.1221 to 0.1245) / 0.1123 (0.1122 to 0.1123) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.5075 (0.5040 to 0.5077) / 0.5063 (0.5043 to 0.5069) | 0.5010 (0.4896 to 0.5056) / 0.5064 (0.5049 to 0.5066) | 0.6999 (0.6934 to 0.7024) / 0.7000 (0.6991 to 0.7012) | 0.2059 (0.2003 to 0.2072) / 0.1160 (0.1159 to 0.1161) | 0.2529 (0.2518 to 0.2530) / 0.1156 (0.1154 to 0.1158) |
| Opaque: one color |  |  | 0.0922 (0.0913 to 0.0934) / 0.0419 (0.0405 to 0.0435) | 0.0563 (0.0560 to 0.0567) / 0.0686 (0.0685 to 0.0687) | 0.0834 (0.0812 to 0.0837) / 0.0407 (0.0403 to 0.0409) | 0.0417 (0.0400 to 0.0423) / -0.0000 (-0.0000 to 0.0000) | 0.0415 (0.0412 to 0.0417) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Linear |  |  | 0.3505 (0.3501 to 0.3508) / 0.0253 (0.0252 to 0.0253) | 0.2620 (0.2607 to 0.2632) / 0.2631 (0.2630 to 0.2631) | 0.4137 (0.4123 to 0.4163) / 0.0244 (0.0244 to 0.0244) | 0.0568 (0.0562 to 0.0575) / 0.0563 (0.0563 to 0.0564) | 0.1262 (0.1252 to 0.1270) / -0.0000 (-0.0001 to 0.0000) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.4244 (0.4227 to 0.4254) / 0.0243 (0.0242 to 0.0244) | 0.3470 (0.3467 to 0.3475) / 0.3479 (0.3477 to 0.3483) | 0.3200 (0.3028 to 0.3221) / 0.0256 (0.0256 to 0.0256) | 0.0564 (0.0561 to 0.0582) / 0.0564 (0.0563 to 0.0564) | 0.1259 (0.1256 to 0.1268) / -0.0000 (-0.0001 to -0.0000) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.3506 (0.3489 to 0.3510) / 0.0252 (0.0252 to 0.0253) | 0.2622 (0.2619 to 0.2626) / 0.2629 (0.2628 to 0.2632) | 0.3941 (0.3918 to 0.3953) / 0.0246 (0.0246 to 0.0246) | 0.0570 (0.0567 to 0.0584) / 0.0563 (0.0563 to 0.0564) | 0.1263 (0.1254 to 0.1283) / -0.0000 (-0.0001 to -0.0000) |
| Opaque: linear, 2 stops |  |  | 0.3143 (0.3135 to 0.3157) / 0.0257 (0.0256 to 0.0257) | 0.2192 (0.2179 to 0.2196) / 0.2191 (0.2186 to 0.2196) | 0.3971 (0.3942 to 0.3975) / 0.0245 (0.0245 to 0.0246) | 0.0832 (0.0827 to 0.0864) / 0.0844 (0.0843 to 0.0846) | 0.1274 (0.1264 to 0.1298) / -0.0000 (-0.0001 to 0.0000) |
| Opaque: linear, 8 stops |  |  | 0.4454 (0.4438 to 0.4458) / 0.0239 (0.0239 to 0.0239) | 0.3650 (0.3623 to 0.3664) / 0.3662 (0.3651 to 0.3665) | 0.3960 (0.3941 to 0.4011) / 0.0247 (0.0246 to 0.0247) | 0.0932 (0.0910 to 0.0949) / 0.0941 (0.0940 to 0.0941) | 0.3270 (0.3253 to 0.3286) / -0.0000 (-0.0001 to 0.0000) |
| Opaque: radial, 8 stops |  |  | 0.5154 (0.5141 to 0.5167) / 0.0228 (0.0227 to 0.0228) | 0.4665 (0.4659 to 0.4678) / 0.4684 (0.4667 to 0.4688) | 0.4546 (0.4387 to 0.4564) / 0.0238 (0.0237 to 0.0239) | 0.1431 (0.1423 to 0.1437) / 0.1441 (0.1440 to 0.1443) | 0.4372 (0.4371 to 0.4374) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: two circles, 8 stops |  |  | 0.1805 (0.1685 to 0.1852) / 0.1817 (0.1817 to 0.1819) | 0.1812 (0.1807 to 0.1821) / 0.1818 (0.1817 to 0.1820) | 0.1747 (0.1712 to 0.1769) / 0.1757 (0.1755 to 0.1758) | 0.0621 (0.0613 to 0.0643) / 0.0652 (0.0651 to 0.0652) | 0.2354 (0.2352 to 0.2366) / 0.2344 (0.2340 to 0.2347) |
| Opaque: sweep, 8 stops |  |  | 0.5832 (0.5822 to 0.5846) / 0.0215 (0.0214 to 0.0216) | 0.5323 (0.5303 to 0.5330) / 0.5336 (0.5335 to 0.5339) | 0.5074 (0.5062 to 0.5126) / 0.0228 (0.0228 to 0.0229) | 0.3154 (0.3134 to 0.3155) / 0.3175 (0.3164 to 0.3180) | 0.5388 (0.5311 to 0.5409) / -0.0000 (-0.0001 to 0.0000) |
| Opaque: linear, 256 stops |  |  | 0.4401 (0.4366 to 0.4416) / 0.0241 (0.0241 to 0.0241) | 0.3618 (0.3606 to 0.3631) / 0.3622 (0.3616 to 0.3629) | 0.6120 (0.6083 to 0.6165) / 0.0227 (0.0226 to 0.0227) | 0.3983 (0.3973 to 0.3989) / 0.4058 (0.4052 to 0.4061) | 0.4736 (0.4720 to 0.4745) / 0.0000 (-0.0000 to 0.0001) |
| Opaque: image, with its own size |  |  | 0.3979 (0.3966 to 0.3990) / 0.0205 (0.0204 to 0.0206) | 0.2317 (0.2308 to 0.2325) / 0.2449 (0.2447 to 0.2452) | 0.5415 (0.5370 to 0.5439) / 0.0189 (0.0188 to 0.0189) | 0.1197 (0.1193 to 0.1209) / 0.0571 (0.0571 to 0.0572) | 0.1614 (0.1607 to 0.1631) / -0.0001 (-0.0001 to 0.0000) |
| Opaque: image, enlarged 3 times |  |  | 0.4454 (0.4451 to 0.4474) / 0.0225 (0.0224 to 0.0226) | 0.3105 (0.3092 to 0.3122) / 0.3104 (0.3102 to 0.3109) | 0.6316 (0.6255 to 0.6344) / 0.0188 (0.0187 to 0.0188) | 0.0889 (0.0880 to 0.0935) / 0.0753 (0.0753 to 0.0753) | 0.1155 (0.1139 to 0.1181) / 0.0000 (-0.0001 to 0.0001) |
| Opaque: image, reduced to 2/3 |  |  | 0.8563 (0.8558 to 0.8569) / 0.0148 (0.0147 to 0.0148) | 0.5068 (0.5055 to 0.5077) / 0.5096 (0.5092 to 0.5099) | 0.9953 (0.9799 to 1.0004) / 0.0133 (0.0132 to 0.0134) | 0.2191 (0.2058 to 0.2198) / 0.1241 (0.1240 to 0.1242) | 0.2644 (0.2633 to 0.2665) / -0.0001 (-0.0002 to 0.0001) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.053 (0.044 to 0.059) | 0.053 (0.046 to 0.059) | 0.053 (0.052 to 0.055) | 0.051 (0.045 to 0.052) | 0.052 (0.049 to 0.054) | 0.052 (0.048 to 0.054) |
| Nothing | the place | 0.051 (0.044 to 0.054) | 0.053 (0.053 to 0.054) | 0.052 (0.051 to 0.056) | 0.052 (0.045 to 0.055) | 0.053 (0.052 to 0.055) | 0.054 (0.048 to 0.058) |
| Nothing | all | 0.051 (0.049 to 0.058) | 0.053 (0.045 to 0.055) | 0.052 (0.046 to 0.053) | 0.051 (0.042 to 0.063) | 0.052 (0.050 to 0.055) | 0.053 (0.049 to 0.056) |
| Nothing | first frame | 0.052 (0.043 to 0.053) | 0.052 (0.050 to 0.056) | 0.051 (0.045 to 0.052) | 0.051 (0.050 to 0.055) | 0.052 (0.048 to 0.054) | 0.055 (0.052 to 0.055) |
| Dashboard | nothing | 3.626 (3.607 to 3.666) | 3.708 (3.627 to 3.777) | 3.637 (3.602 to 3.638) | 2.631 (2.627 to 2.635) | 5.547 (5.514 to 5.608) | 5.739 (5.717 to 5.765) |
| Dashboard | the place | 2.312 (0.989 to 3.325) | 3.269 (1.883 to 3.780) | 2.544 (1.256 to 3.469) | 2.223 (1.123 to 2.631) | 4.249 (2.557 to 5.229) | 3.838 (2.225 to 5.686) |
| Dashboard | all | 9.830 (9.481 to 10.181) | 9.795 (9.600 to 10.118) | 9.724 (9.487 to 9.893) | 4.622 (4.498 to 4.726) | 5.572 (5.440 to 5.773) | 5.332 (5.225 to 5.624) |
| Dashboard | first frame | 9.285 (9.219 to 9.312) | 9.532 (9.365 to 9.676) | 9.235 (9.216 to 9.285) | 4.585 (4.572 to 4.604) | 5.542 (5.510 to 5.629) | 5.746 (5.722 to 5.866) |
| List | nothing | 3.353 (3.344 to 3.356) | 9.480 (9.466 to 9.596) | 3.311 (3.301 to 3.323) | 1.232 (1.230 to 1.235) | 4.150 (4.147 to 4.155) | 1.844 (1.839 to 1.849) |
| List | the place | 3.377 (3.329 to 3.436) | 9.612 (9.563 to 9.648) | 3.361 (3.284 to 3.390) | 1.262 (1.257 to 1.269) | 4.593 (4.545 to 4.623) | 2.086 (2.069 to 2.121) |
| List | all | 5.001 (4.608 to 5.037) | 10.985 (10.858 to 11.015) | 5.013 (4.736 to 5.063) | 1.265 (1.257 to 1.272) | 6.070 (6.070 to 6.073) | 2.559 (2.410 to 2.692) |
| List | first frame | 3.928 (3.903 to 3.975) | 10.135 (10.046 to 10.157) | 3.903 (3.901 to 3.940) | 1.232 (1.230 to 1.238) | 4.158 (4.147 to 4.159) | 1.844 (1.842 to 1.848) |
| Icons | nothing | 2.970 (2.952 to 3.008) | 2.732 (2.725 to 2.763) | 2.925 (2.884 to 2.945) | 3.087 (3.081 to 3.184) | 6.403 (6.389 to 6.467) | 1.778 (1.777 to 1.790) |
| Icons | the place | 2.229 (0.992 to 2.766) | 1.923 (0.748 to 2.584) | 2.160 (1.597 to 2.797) | 2.332 (1.183 to 2.764) | 2.839 (2.307 to 6.190) | 1.262 (0.765 to 1.927) |
| Icons | all | 18.799 (18.588 to 19.272) | 18.588 (18.388 to 18.866) | 18.910 (18.692 to 19.127) | 3.183 (3.149 to 3.220) | 7.288 (6.645 to 7.409) | 3.937 (3.828 to 4.075) |
| Icons | first frame | 16.865 (16.832 to 16.893) | 16.652 (16.594 to 16.659) | 16.830 (16.761 to 16.840) | 3.088 (3.086 to 3.173) | 6.410 (6.384 to 6.513) | 1.786 (1.776 to 1.793) |
| Map | nothing | 8.726 (8.626 to 17.358) | 9.952 (9.910 to 17.161) | 8.638 (8.599 to 14.474) | 18.099 (18.057 to 18.165) | 8.633 (8.628 to 8.688) | 27.729 (27.616 to 28.311) |
| Map | the place | 8.613 (7.146 to 8.766) | 9.994 (7.361 to 10.202) | 8.804 (5.692 to 8.902) | 18.135 (17.839 to 18.207) | 8.658 (8.341 to 8.666) | 42.045 (39.413 to 43.039) |
| Map | all | 21.821 (21.432 to 21.891) | 24.203 (23.859 to 24.357) | 21.668 (21.294 to 22.151) | 42.119 (41.877 to 42.193) | 8.803 (8.774 to 11.280) | 46.453 (46.176 to 46.688) |
| Map | first frame | 21.281 (21.262 to 21.303) | 23.787 (23.718 to 23.911) | 21.242 (21.203 to 21.284) | 42.377 (42.334 to 42.440) | 8.640 (8.625 to 8.815) | 44.992 (44.739 to 45.600) |
| Moving shapes | nothing | 8.304 (8.253 to 8.345) | 8.100 (8.081 to 8.105) | 8.237 (8.213 to 8.264) | 2.531 (2.497 to 2.559) | 13.862 (13.835 to 13.991) | 5.542 (5.531 to 5.549) |
| Moving shapes | the place | 8.298 (8.261 to 8.315) | 8.095 (8.072 to 8.119) | 8.259 (8.221 to 8.322) | 2.502 (2.498 to 2.512) | 13.887 (13.839 to 13.907) | 5.535 (5.521 to 5.583) |
| Moving shapes | all | 11.680 (11.562 to 11.746) | 11.470 (11.427 to 11.506) | 11.611 (11.530 to 11.665) | 3.358 (3.309 to 3.366) | 14.288 (14.234 to 14.327) | 6.243 (6.193 to 6.270) |
| Moving shapes | first frame | 10.982 (10.963 to 11.020) | 10.831 (10.801 to 10.861) | 10.906 (10.850 to 10.934) | 2.520 (2.509 to 2.535) | 13.897 (13.818 to 13.998) | 5.548 (5.510 to 5.558) |
| Editor | nothing | 1.172 (1.161 to 1.188) | 1.027 (1.021 to 1.050) | 1.030 (1.007 to 1.202) | 0.524 (0.518 to 0.538) | 0.716 (0.711 to 0.754) | 0.707 (0.706 to 0.712) |
| Editor | the place | 1.180 (1.153 to 1.219) | 1.031 (1.020 to 1.081) | 1.026 (1.016 to 1.073) | 0.522 (0.518 to 0.584) | 0.709 (0.707 to 0.778) | 0.707 (0.703 to 0.708) |
| Editor | all | 1.803 (1.746 to 1.851) | 1.732 (1.694 to 1.761) | 1.707 (1.620 to 1.769) | 0.663 (0.641 to 0.670) | 1.477 (1.418 to 1.501) | 1.471 (1.423 to 1.515) |
| Editor | first frame | 1.185 (1.180 to 1.188) | 1.042 (1.034 to 1.053) | 1.039 (1.033 to 1.105) | 0.531 (0.516 to 0.533) | 0.714 (0.707 to 0.893) | 0.712 (0.708 to 0.749) |
| Page | nothing | 2.343 (2.235 to 3.543) | 2.290 (2.122 to 3.472) | 2.011 (1.973 to 3.258) | 0.426 (0.422 to 0.428) | 0.540 (0.537 to 0.542) | 0.536 (0.531 to 0.539) |
| Page | the place | 2.241 (2.147 to 2.264) | 2.165 (1.799 to 2.191) | 1.953 (1.808 to 1.972) | 0.424 (0.393 to 0.428) | 0.537 (0.455 to 0.546) | 0.532 (0.482 to 0.542) |
| Page | all | 2.734 (2.715 to 2.757) | 2.669 (2.644 to 2.692) | 2.476 (2.463 to 2.498) | 0.847 (0.821 to 0.895) | 1.707 (1.644 to 1.761) | 1.652 (1.623 to 1.742) |
| Page | first frame | 2.322 (2.232 to 3.509) | 2.292 (2.165 to 3.470) | 2.004 (1.970 to 3.269) | 0.425 (0.420 to 0.426) | 0.542 (0.538 to 0.543) | 0.537 (0.536 to 0.539) |
| Cut pictures | nothing | 18.488 (18.466 to 18.531) | 19.519 (19.442 to 19.557) | 18.432 (18.393 to 18.466) | 4.370 (4.343 to 4.416) | 5.143 (5.090 to 5.181) | 8.505 (8.483 to 8.540) |
| Cut pictures | the place | 19.274 (19.242 to 19.520) | 20.508 (20.450 to 20.687) | 19.274 (19.228 to 19.384) | 4.464 (4.450 to 4.524) | 5.234 (5.215 to 5.348) | 8.680 (8.628 to 8.711) |
| Cut pictures | all | 21.895 (21.432 to 22.706) | 22.868 (22.372 to 23.112) | 21.994 (21.308 to 22.530) | 4.503 (4.485 to 4.539) | 7.014 (6.901 to 7.095) | 10.254 (10.066 to 10.425) |
| Cut pictures | first frame | 18.556 (18.529 to 18.588) | 19.492 (19.462 to 19.555) | 18.480 (18.456 to 18.487) | 4.405 (4.377 to 4.443) | 5.128 (5.091 to 5.183) | 8.518 (8.487 to 8.584) |
| Fading rows | nothing | 6.816 (6.797 to 6.938) | 6.524 (6.516 to 6.572) | 6.727 (6.721 to 6.737) | 22.805 (22.800 to 22.828) | 52.292 (50.811 to 52.310) | 42.222 (42.154 to 42.604) |
| Fading rows | the place | 6.849 (6.700 to 6.935) | 6.524 (6.490 to 6.630) | 6.742 (6.675 to 6.816) | 22.913 (22.899 to 22.956) | 50.904 (50.473 to 51.434) | 42.721 (42.292 to 43.441) |
| Fading rows | all | 9.104 (8.651 to 9.185) | 8.444 (8.169 to 9.024) | 8.740 (8.405 to 9.154) | 22.949 (22.908 to 23.023) | 54.454 (52.831 to 54.687) | 44.209 (43.795 to 44.471) |
| Fading rows | first frame | 7.885 (7.866 to 8.039) | 7.618 (7.598 to 7.758) | 7.829 (7.803 to 7.878) | 22.822 (22.774 to 22.855) | 51.470 (50.815 to 51.506) | 42.215 (41.276 to 42.351) |
| Small groups | nothing | 9.236 (9.221 to 9.264) | 12.541 (12.337 to 12.596) | 8.502 (8.442 to 8.575) | 130.307 (130.201 to 130.433) | 741.532 (740.029 to 749.073) | 273.890 (271.432 to 277.865) |
| Small groups | the place | 8.864 (8.522 to 9.188) | 11.948 (11.704 to 12.423) | 8.297 (7.920 to 8.492) | 130.154 (129.864 to 130.236) | 741.968 (702.836 to 745.666) | 273.365 (270.474 to 275.152) |
| Small groups | all | 10.097 (9.553 to 10.362) | 13.152 (12.247 to 13.412) | 9.413 (9.002 to 9.506) | 130.327 (129.940 to 130.374) | 745.538 (739.063 to 747.910) | 274.948 (274.166 to 277.127) |
| Small groups | first frame | 10.063 (9.980 to 10.178) | 13.400 (13.335 to 13.453) | 9.382 (9.347 to 9.469) | 130.257 (129.950 to 130.357) | 743.189 (740.264 to 749.706) | 274.746 (271.427 to 277.024) |
| Nested layers | nothing | 10.766 (10.732 to 10.788) | 10.492 (10.465 to 10.521) | 10.693 (10.639 to 10.713) | 6.436 (6.424 to 6.437) | 8.271 (8.258 to 8.362) | 8.282 (8.268 to 8.286) |
| Nested layers | the place | 10.889 (10.820 to 10.917) | 10.623 (10.541 to 10.640) | 10.772 (10.717 to 10.890) | 6.439 (6.427 to 6.458) | 8.289 (8.257 to 8.534) | 8.302 (8.286 to 8.327) |
| Nested layers | all | 10.271 (10.186 to 10.764) | 10.057 (9.972 to 10.580) | 10.318 (9.808 to 10.724) | 6.413 (6.226 to 6.450) | 8.969 (8.599 to 9.010) | 9.016 (8.691 to 9.082) |
| Nested layers | first frame | 10.800 (10.784 to 10.838) | 10.506 (10.500 to 10.526) | 10.687 (10.663 to 10.737) | 6.421 (6.411 to 6.430) | 8.253 (8.250 to 8.363) | 8.287 (8.274 to 8.349) |
| Blended cards | nothing | 9.921 (9.892 to 10.137) | 10.060 (10.043 to 10.123) | 9.987 (9.872 to 10.029) | 81.249 (81.129 to 81.261) | 233.292 (232.932 to 234.127) | 196.737 (194.594 to 197.629) |
| Blended cards | the place | 9.940 (9.882 to 10.041) | 10.060 (10.029 to 10.073) | 9.958 (9.882 to 10.038) | 81.260 (81.190 to 81.305) | 235.831 (235.792 to 239.866) | 203.556 (200.423 to 206.260) |
| Blended cards | all | 10.412 (10.381 to 10.828) | 10.456 (10.414 to 10.847) | 10.526 (10.512 to 10.915) | 81.116 (80.565 to 81.319) | 239.098 (236.309 to 242.718) | 202.361 (200.824 to 210.129) |
| Blended cards | first frame | 9.996 (9.981 to 10.070) | 10.017 (9.993 to 10.229) | 9.976 (9.955 to 9.987) | 81.221 (80.987 to 81.276) | 233.794 (231.821 to 238.442) | 197.014 (196.544 to 198.364) |
| Shadows | nothing | 12.085 (12.050 to 12.086) | 24.354 (24.343 to 24.382) | 11.719 (11.710 to 11.736) | 3.276 (3.275 to 3.308) | 3.905 (3.900 to 3.910) | 3.901 (3.894 to 3.921) |
| Shadows | the place | 11.859 (11.756 to 12.035) | 24.270 (23.952 to 24.351) | 11.560 (11.463 to 11.603) | 3.268 (3.249 to 3.292) | 3.899 (3.845 to 3.928) | 3.864 (3.840 to 3.906) |
| Shadows | all | 11.773 (11.498 to 11.878) | 23.246 (22.466 to 23.887) | 11.316 (10.935 to 11.503) | 10.199 (9.636 to 10.373) | 3.861 (3.721 to 3.929) | 3.926 (3.804 to 3.987) |
| Shadows | first frame | 12.068 (12.056 to 12.085) | 24.344 (24.330 to 24.402) | 11.717 (11.703 to 11.735) | 3.279 (3.276 to 3.306) | 3.901 (3.900 to 3.906) | 3.901 (3.894 to 3.919) |
| Soft icons | nothing | 6.462 (6.448 to 6.471) |  |  |  |  |  |
| Soft icons | the place | 6.099 (5.888 to 6.449) |  |  |  |  |  |
| Soft icons | all | 8.296 (8.204 to 8.443) |  |  |  |  |  |
| Soft icons | first frame | 8.201 (8.178 to 8.219) |  |  |  |  |  |
| Blurred window | nothing | 12.409 (12.392 to 12.567) | 14.160 (14.127 to 14.173) | 12.113 (12.087 to 12.121) | 4.334 (4.323 to 4.339) | 8.964 (8.947 to 8.980) | 10.298 (10.224 to 10.379) |
| Blurred window | the place | 12.352 (11.754 to 12.768) | 14.168 (13.206 to 14.530) | 12.089 (10.960 to 12.444) | 3.789 (2.604 to 4.156) | 7.864 (6.714 to 8.896) | 8.340 (7.953 to 10.387) |
| Blurred window | all | 18.249 (18.015 to 18.540) | 19.788 (19.714 to 20.218) | 17.933 (17.814 to 18.221) | 6.335 (6.092 to 6.462) | 9.257 (9.110 to 9.492) | 10.095 (10.020 to 10.293) |
| Blurred window | first frame | 18.504 (18.430 to 18.639) | 20.249 (20.226 to 20.305) | 18.170 (18.142 to 18.193) | 6.313 (6.267 to 6.349) | 8.979 (8.967 to 9.046) | 10.368 (10.235 to 10.671) |
| Glass cards | nothing | 15.471 (15.431 to 15.513) | 15.476 (15.466 to 15.612) | 15.250 (15.231 to 15.255) | 4.521 (4.517 to 4.527) | 8.137 (8.108 to 8.175) | 8.297 (8.276 to 8.327) |
| Glass cards | the place | 15.224 (14.130 to 15.418) | 15.050 (13.706 to 15.381) | 14.491 (13.367 to 14.947) | 3.851 (2.911 to 4.326) | 6.789 (5.262 to 8.144) | 6.424 (5.836 to 8.291) |
| Glass cards | all | 21.077 (21.039 to 21.671) | 21.140 (21.089 to 21.869) | 21.076 (20.829 to 21.813) | 6.428 (6.379 to 6.482) | 8.140 (7.905 to 8.408) | 7.771 (7.615 to 7.989) |
| Glass cards | first frame | 21.122 (21.026 to 21.166) | 21.085 (21.060 to 21.182) | 20.845 (20.810 to 20.996) | 6.474 (6.436 to 6.562) | 8.144 (8.125 to 8.170) | 8.295 (8.283 to 8.329) |
| Seamless map | nothing | 98.507 (98.413 to 98.573) | 98.495 (98.195 to 98.537) | 98.469 (98.320 to 98.601) | 18.072 (18.053 to 18.420) | 8.617 (8.616 to 8.622) | 27.785 (27.649 to 28.088) |
| Seamless map | the place | 89.030 (82.780 to 95.261) | 82.540 (75.678 to 96.672) | 76.139 (68.154 to 97.663) | 18.031 (11.829 to 18.365) | 8.620 (8.480 to 8.651) | 42.540 (40.001 to 43.049) |
| Seamless map | all | 100.269 (99.491 to 101.526) | 99.499 (99.061 to 101.270) | 100.959 (98.808 to 102.072) | 42.001 (41.914 to 42.152) | 11.271 (8.756 to 11.294) | 46.468 (46.243 to 46.953) |
| Seamless map | first frame | 98.740 (98.414 to 98.810) | 98.681 (98.552 to 98.746) | 98.772 (98.744 to 98.800) | 42.538 (42.325 to 42.644) | 8.625 (8.609 to 8.668) | 44.858 (44.721 to 44.977) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.007 (0.007 to 0.008) | 0.007 (0.007 to 0.009) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.007) | 0.008 (0.007 to 0.008) | 0.008 (0.008 to 0.008) |
| Nothing | the place | 0.007 (0.007 to 0.009) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.010) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.008) |
| Nothing | all | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.009) | 0.008 (0.007 to 0.008) | 0.008 (0.007 to 0.008) |
| Nothing | first frame | 0.007 (0.007 to 0.008) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.007) | 0.007 (0.007 to 0.010) | 0.008 (0.007 to 0.011) | 0.008 (0.008 to 0.008) |
| Dashboard | nothing | 0.088 (0.076 to 0.111) | 0.108 (0.104 to 0.162) | 0.082 (0.066 to 0.112) | 1.013 (0.995 to 1.088) | 0.473 (0.465 to 0.611) | 12.128 (12.054 to 12.249) |
| Dashboard | the place | 0.074 (0.054 to 0.083) | 0.097 (0.061 to 0.118) | 0.085 (0.058 to 0.106) | 0.966 (0.556 to 1.617) | 0.462 (0.214 to 0.546) | 8.198 (4.437 to 12.259) |
| Dashboard | all | 0.353 (0.283 to 0.406) | 0.305 (0.299 to 0.334) | 0.321 (0.293 to 0.402) | 9.718 (9.658 to 10.007) | 0.661 (0.526 to 0.735) | 12.137 (11.720 to 13.545) |
| Dashboard | first frame | 0.380 (0.367 to 0.832) | 0.365 (0.296 to 0.399) | 0.310 (0.297 to 0.495) | 9.793 (9.754 to 10.232) | 0.525 (0.505 to 0.755) | 12.007 (11.768 to 14.531) |
| List | nothing | 0.088 (0.081 to 0.125) | 0.079 (0.077 to 0.111) | 0.108 (0.081 to 0.133) | 0.384 (0.377 to 0.390) | 0.644 (0.620 to 0.650) | 0.677 (0.651 to 0.710) |
| List | the place | 0.080 (0.078 to 0.091) | 0.069 (0.056 to 0.125) | 0.106 (0.105 to 0.137) | 0.375 (0.367 to 0.380) | 0.615 (0.594 to 0.799) | 0.619 (0.574 to 0.666) |
| List | all | 0.204 (0.198 to 0.403) | 0.280 (0.160 to 0.327) | 0.247 (0.233 to 0.258) | 0.465 (0.461 to 0.726) | 0.656 (0.596 to 0.868) | 1.275 (1.250 to 1.288) |
| List | first frame | 0.243 (0.153 to 0.264) | 0.135 (0.121 to 0.168) | 0.174 (0.166 to 0.214) | 0.574 (0.541 to 0.672) | 0.763 (0.744 to 1.032) | 0.836 (0.814 to 0.890) |
| Icons | nothing | 0.354 (0.279 to 0.419) | 0.280 (0.242 to 0.340) | 0.295 (0.285 to 0.531) | 2.365 (2.361 to 3.079) | 5.023 (4.949 to 5.101) | 3.805 (3.765 to 3.838) |
| Icons | the place | 0.174 (0.106 to 0.324) | 0.225 (0.098 to 0.374) | 0.228 (0.118 to 0.441) | 1.265 (0.537 to 2.970) | 1.655 (0.621 to 3.035) | 2.418 (1.215 to 3.830) |
| Icons | all | 1.113 (1.058 to 1.663) | 1.553 (1.258 to 1.809) | 1.292 (1.104 to 1.569) | 2.388 (2.382 to 3.774) | 4.964 (4.809 to 6.365) | 19.485 (18.162 to 26.317) |
| Icons | first frame | 0.620 (0.454 to 0.910) | 0.465 (0.410 to 0.620) | 0.494 (0.451 to 0.578) | 2.479 (2.443 to 3.752) | 5.067 (4.883 to 7.595) | 3.968 (3.953 to 4.000) |
| Map | nothing | 0.412 (0.318 to 0.580) | 0.353 (0.313 to 0.498) | 0.368 (0.338 to 0.467) | 17.675 (15.152 to 23.878) | 2.186 (1.990 to 3.148) | 28.298 (26.583 to 29.914) |
| Map | the place | 0.525 (0.442 to 1.212) | 0.475 (0.374 to 0.933) | 0.448 (0.410 to 0.465) | 16.628 (14.504 to 22.260) | 2.295 (2.156 to 3.219) | 49.632 (44.943 to 55.149) |
| Map | all | 1.794 (1.668 to 2.377) | 1.588 (1.562 to 2.213) | 1.887 (1.423 to 2.397) | 46.787 (46.164 to 67.748) | 2.290 (2.183 to 3.110) | 55.679 (53.818 to 61.908) |
| Map | first frame | 2.388 (2.210 to 2.572) | 2.278 (1.919 to 2.750) | 2.179 (1.983 to 2.785) | 47.852 (46.946 to 72.792) | 2.324 (2.205 to 3.449) | 53.536 (52.709 to 58.415) |
| Moving shapes | nothing | 0.565 (0.524 to 0.834) | 0.526 (0.513 to 0.800) | 0.919 (0.876 to 1.205) | 6.207 (6.187 to 6.257) | 9.132 (8.979 to 12.162) | 12.565 (12.510 to 12.838) |
| Moving shapes | the place | 0.759 (0.716 to 1.080) | 0.748 (0.720 to 1.383) | 1.220 (1.112 to 1.641) | 6.726 (6.656 to 9.940) | 9.585 (9.378 to 9.622) | 13.077 (12.937 to 13.223) |
| Moving shapes | all | 1.380 (1.132 to 1.405) | 1.176 (1.067 to 1.326) | 1.753 (1.734 to 2.124) | 25.266 (24.256 to 33.961) | 9.884 (9.819 to 9.985) | 14.451 (14.313 to 20.829) |
| Moving shapes | first frame | 1.226 (1.127 to 2.097) | 1.089 (0.968 to 1.161) | 1.429 (1.396 to 1.746) | 6.350 (6.315 to 9.592) | 8.962 (8.886 to 9.069) | 13.181 (12.846 to 19.644) |
| Editor | nothing | 0.072 (0.056 to 0.095) | 0.077 (0.049 to 0.096) | 0.113 (0.065 to 0.141) | 0.459 (0.331 to 0.662) | 0.856 (0.828 to 1.508) | 0.831 (0.827 to 1.352) |
| Editor | the place | 0.081 (0.078 to 0.101) | 0.080 (0.073 to 0.100) | 0.122 (0.102 to 0.134) | 0.341 (0.330 to 0.588) | 0.832 (0.808 to 1.453) | 0.821 (0.814 to 0.844) |
| Editor | all | 0.424 (0.386 to 0.602) | 0.380 (0.376 to 0.674) | 0.427 (0.396 to 0.740) | 2.229 (2.038 to 3.905) | 2.836 (2.716 to 5.040) | 2.866 (2.731 to 3.092) |
| Editor | first frame | 0.195 (0.171 to 0.302) | 0.185 (0.178 to 0.381) | 0.203 (0.190 to 0.577) | 1.067 (1.045 to 2.045) | 1.790 (1.518 to 3.213) | 1.516 (1.485 to 2.915) |
| Page | nothing | 0.522 (0.105 to 0.662) | 0.512 (0.103 to 0.550) | 0.530 (0.109 to 0.549) | 0.267 (0.266 to 0.288) | 0.501 (0.499 to 0.530) | 0.523 (0.493 to 0.524) |
| Page | the place | 0.499 (0.139 to 0.636) | 0.509 (0.114 to 0.599) | 0.153 (0.118 to 0.507) | 0.235 (0.221 to 0.263) | 0.545 (0.532 to 0.550) | 0.537 (0.478 to 0.544) |
| Page | all | 0.734 (0.727 to 0.796) | 0.740 (0.732 to 0.896) | 0.735 (0.710 to 0.752) | 1.672 (1.637 to 1.819) | 2.155 (2.149 to 2.901) | 2.265 (2.141 to 2.303) |
| Page | first frame | 0.595 (0.585 to 0.893) | 0.581 (0.576 to 0.600) | 0.605 (0.582 to 0.609) | 1.505 (1.488 to 1.550) | 1.722 (1.584 to 2.377) | 1.733 (1.696 to 1.751) |
| Cut pictures | nothing | 0.515 (0.473 to 0.869) | 0.492 (0.470 to 0.502) | 0.634 (0.573 to 0.673) | 4.064 (4.037 to 5.124) | 1.712 (1.577 to 2.245) | 4.601 (4.380 to 5.540) |
| Cut pictures | the place | 0.530 (0.514 to 0.829) | 0.515 (0.497 to 0.553) | 0.623 (0.591 to 0.651) | 4.349 (4.251 to 5.598) | 1.904 (1.707 to 2.317) | 5.044 (4.427 to 6.197) |
| Cut pictures | all | 1.161 (0.962 to 1.577) | 1.101 (0.970 to 1.380) | 1.082 (1.042 to 1.651) | 4.311 (4.204 to 6.063) | 2.148 (1.630 to 2.704) | 6.840 (6.616 to 8.573) |
| Cut pictures | first frame | 1.253 (0.797 to 1.744) | 0.800 (0.793 to 1.046) | 0.913 (0.904 to 0.936) | 4.104 (3.965 to 4.740) | 1.602 (1.535 to 1.962) | 4.569 (4.508 to 4.802) |
| Fading rows | nothing | 0.115 (0.106 to 0.137) | 0.122 (0.077 to 0.141) | 0.112 (0.111 to 0.163) | 0.657 (0.652 to 0.675) | 1.200 (1.185 to 1.290) | 1.138 (1.087 to 1.405) |
| Fading rows | the place | 0.127 (0.121 to 0.143) | 0.122 (0.081 to 0.305) | 0.167 (0.155 to 0.220) | 0.659 (0.652 to 1.032) | 1.210 (1.194 to 1.248) | 1.306 (1.125 to 1.342) |
| Fading rows | all | 0.271 (0.240 to 0.637) | 0.328 (0.274 to 0.335) | 0.342 (0.259 to 0.370) | 0.656 (0.653 to 0.966) | 1.334 (1.245 to 1.930) | 2.620 (2.576 to 2.682) |
| Fading rows | first frame | 0.411 (0.370 to 0.908) | 0.273 (0.208 to 0.353) | 0.323 (0.242 to 0.330) | 0.933 (0.796 to 1.102) | 1.528 (1.461 to 2.046) | 1.458 (1.409 to 1.793) |
| Small groups | nothing | 0.245 (0.217 to 0.267) | 0.224 (0.214 to 0.238) | 0.267 (0.253 to 0.280) | 2.203 (2.090 to 2.460) | 2.571 (2.533 to 4.252) | 4.492 (4.074 to 4.739) |
| Small groups | the place | 0.275 (0.258 to 0.315) | 0.252 (0.185 to 0.264) | 0.308 (0.186 to 0.325) | 2.177 (2.147 to 2.269) | 2.603 (2.451 to 2.998) | 4.178 (2.855 to 4.264) |
| Small groups | all | 0.410 (0.312 to 0.543) | 0.417 (0.361 to 0.433) | 0.472 (0.360 to 0.484) | 2.472 (2.156 to 3.294) | 2.561 (2.550 to 2.625) | 6.090 (6.008 to 6.463) |
| Small groups | first frame | 0.420 (0.342 to 0.719) | 0.315 (0.257 to 0.331) | 0.348 (0.345 to 0.360) | 3.657 (2.743 to 3.859) | 2.593 (2.521 to 3.994) | 4.024 (3.928 to 4.040) |
| Nested layers | nothing | 0.051 (0.033 to 0.058) | 0.050 (0.039 to 0.062) | 0.052 (0.038 to 0.066) | 0.066 (0.046 to 0.072) | 0.080 (0.061 to 0.185) | 0.085 (0.064 to 0.119) |
| Nested layers | the place | 0.054 (0.039 to 0.063) | 0.053 (0.044 to 0.078) | 0.056 (0.040 to 0.063) | 0.073 (0.046 to 0.074) | 0.088 (0.064 to 0.105) | 0.080 (0.062 to 0.106) |
| Nested layers | all | 0.058 (0.035 to 0.071) | 0.051 (0.043 to 0.059) | 0.067 (0.035 to 0.073) | 0.066 (0.047 to 0.074) | 0.085 (0.067 to 0.193) | 0.085 (0.059 to 0.087) |
| Nested layers | first frame | 0.078 (0.060 to 0.558) | 0.055 (0.041 to 0.059) | 0.052 (0.041 to 0.067) | 0.066 (0.062 to 0.099) | 0.092 (0.068 to 0.107) | 0.088 (0.085 to 0.114) |
| Blended cards | nothing | 0.509 (0.439 to 0.780) | 0.457 (0.433 to 0.491) | 0.457 (0.422 to 0.472) | 0.958 (0.922 to 1.409) | 1.093 (1.010 to 1.240) | 1.482 (1.455 to 2.667) |
| Blended cards | the place | 0.462 (0.453 to 0.595) | 0.489 (0.474 to 0.668) | 0.476 (0.454 to 0.482) | 0.923 (0.916 to 1.442) | 1.051 (1.001 to 1.462) | 1.475 (1.449 to 2.519) |
| Blended cards | all | 0.626 (0.527 to 0.889) | 0.688 (0.529 to 0.775) | 0.518 (0.492 to 0.544) | 0.939 (0.903 to 0.953) | 1.022 (1.010 to 1.248) | 1.455 (1.437 to 2.781) |
| Blended cards | first frame | 0.734 (0.647 to 3.329) | 0.604 (0.493 to 0.712) | 0.529 (0.495 to 0.720) | 0.960 (0.945 to 1.468) | 1.105 (1.053 to 1.602) | 1.482 (1.432 to 2.617) |
| Shadows | nothing | 0.192 (0.191 to 0.271) | 0.270 (0.202 to 0.289) | 0.191 (0.189 to 0.266) | 0.351 (0.344 to 0.419) | 0.244 (0.193 to 0.324) | 0.255 (0.177 to 0.307) |
| Shadows | the place | 0.203 (0.198 to 0.305) | 0.297 (0.194 to 0.365) | 0.203 (0.201 to 0.291) | 0.371 (0.354 to 0.520) | 0.203 (0.186 to 0.259) | 0.230 (0.204 to 0.255) |
| Shadows | all | 0.262 (0.195 to 0.284) | 0.247 (0.191 to 0.302) | 0.193 (0.189 to 0.290) | 3.621 (3.196 to 4.380) | 0.223 (0.197 to 0.258) | 0.222 (0.190 to 0.285) |
| Shadows | first frame | 0.309 (0.241 to 1.924) | 0.225 (0.187 to 0.258) | 0.278 (0.200 to 0.356) | 0.506 (0.351 to 0.572) | 0.220 (0.183 to 0.232) | 0.247 (0.226 to 0.333) |
| Soft icons | nothing | 0.748 (0.740 to 1.071) |  |  |  |  |  |
| Soft icons | the place | 0.772 (0.741 to 1.177) |  |  |  |  |  |
| Soft icons | all | 0.946 (0.905 to 1.386) |  |  |  |  |  |
| Soft icons | first frame | 0.837 (0.804 to 1.273) |  |  |  |  |  |
| Blurred window | nothing | 0.141 (0.115 to 0.202) | 0.139 (0.101 to 0.145) | 0.133 (0.123 to 0.171) | 1.118 (1.106 to 1.152) | 0.552 (0.546 to 0.653) | 12.418 (12.126 to 17.415) |
| Blurred window | the place | 0.132 (0.089 to 0.181) | 0.133 (0.108 to 0.170) | 0.165 (0.079 to 0.219) | 1.077 (0.462 to 1.729) | 0.438 (0.294 to 0.519) | 12.055 (3.357 to 12.332) |
| Blurred window | all | 0.369 (0.327 to 0.433) | 0.415 (0.333 to 0.445) | 0.428 (0.357 to 0.506) | 9.975 (9.391 to 10.273) | 0.559 (0.538 to 0.578) | 12.204 (11.928 to 15.480) |
| Blurred window | first frame | 0.500 (0.453 to 1.312) | 0.428 (0.342 to 0.474) | 0.405 (0.340 to 0.477) | 9.837 (9.640 to 10.054) | 0.658 (0.612 to 0.920) | 12.076 (11.764 to 15.879) |
| Glass cards | nothing | 0.227 (0.152 to 0.267) | 0.174 (0.148 to 0.243) | 0.197 (0.172 to 0.244) | 1.883 (1.317 to 2.037) | 0.765 (0.741 to 1.302) | 12.662 (12.415 to 18.017) |
| Glass cards | the place | 0.225 (0.135 to 0.373) | 0.192 (0.175 to 0.236) | 0.190 (0.162 to 0.250) | 1.027 (0.628 to 1.962) | 0.678 (0.466 to 0.833) | 8.986 (7.865 to 17.837) |
| Glass cards | all | 0.449 (0.385 to 0.606) | 0.562 (0.466 to 0.629) | 0.509 (0.460 to 0.651) | 10.227 (9.746 to 14.718) | 0.799 (0.775 to 0.814) | 12.672 (12.425 to 19.081) |
| Glass cards | first frame | 0.556 (0.461 to 1.193) | 0.485 (0.456 to 0.677) | 0.458 (0.409 to 0.613) | 11.315 (10.320 to 14.083) | 0.819 (0.808 to 1.272) | 12.636 (12.388 to 13.594) |
| Seamless map | nothing | 0.460 (0.416 to 0.914) | 0.421 (0.405 to 0.480) | 0.429 (0.417 to 0.443) | 17.087 (15.680 to 17.876) | 2.004 (1.989 to 3.035) | 26.942 (26.617 to 29.486) |
| Seamless map | the place | 1.932 (1.769 to 2.267) | 1.838 (1.483 to 2.491) | 1.600 (1.413 to 2.098) | 16.466 (5.362 to 33.161) | 2.166 (2.133 to 2.236) | 49.828 (49.293 to 52.353) |
| Seamless map | all | 3.702 (3.497 to 4.199) | 3.633 (3.054 to 3.742) | 3.550 (3.391 to 3.925) | 48.457 (44.610 to 51.360) | 2.233 (2.150 to 2.449) | 55.612 (52.652 to 63.625) |
| Seamless map | first frame | 3.890 (3.566 to 4.337) | 3.559 (3.443 to 3.991) | 3.495 (3.414 to 3.805) | 47.681 (46.448 to 48.576) | 2.378 (2.270 to 2.682) | 53.120 (51.007 to 53.649) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.94, 0.00 % | 13.09, 0.00 % | 13.09, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.71, 0.00 % | 13.95, 0.00 % | 13.95, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.99, 0.00 % | 13.28, 0.00 % | 13.28, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.06, 0.00 % | 0.08, 0.00 % | 0.08, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.06, 0.00 % | 0.33, 0.00 % | 0.33, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.23, 0.00 % | 3.28, 0.01 % | 3.24, 0.04 % | 3.24, 0.01 % |
| List | 0.00, 0.00 % | 0.37, 0.00 % | 0.38, 0.00 % | 0.48, 0.00 % | 0.37, 0.00 % |
| Icons | 0.00, 0.00 % | 0.99, 0.00 % | 1.17, 0.20 % | 1.17, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.13, 0.00 % | 0.22, 0.00 % | 0.41, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.70, 0.00 % | 3.73, 0.13 % | 3.85, 0.14 % | 3.69, 0.02 % |
| Editor | 0.00, 0.00 % | 0.22, 0.00 % | 0.91, 0.22 % | 0.91, 0.22 % | 0.91, 0.22 % |
| Page | 0.00, 0.00 % | 0.49, 0.00 % | 12.55, 7.26 % | 12.55, 7.26 % | 12.55, 7.26 % |
| Cut pictures | 0.00, 0.00 % | 0.16, 0.00 % | 0.23, 0.01 % | 0.24, 0.01 % | 0.17, 0.00 % |
| Fading rows | 0.00, 0.00 % | 8.12, 0.00 % | 8.16, 0.01 % | 8.16, 0.01 % | 8.16, 0.00 % |
| Small groups | 0.00, 0.00 % | 2.64, 0.00 % | 2.65, 0.00 % | 2.64, 0.00 % | 2.64, 0.00 % |
| Nested layers | 0.00, 0.00 % | 11.35, 0.00 % | 11.47, 0.00 % | 11.47, 0.00 % | 11.47, 0.00 % |
| Blended cards | 0.00, 0.00 % | 3.77, 0.26 % | 3.77, 0.68 % | 3.77, 0.68 % | 3.77, 0.67 % |
| Shadows | 0.00, 0.00 % | 1.70, 0.00 % | 1.85, 0.00 % | 1.72, 0.00 % | 1.72, 0.00 % |
| Soft icons |  |  |  |  |  |
| Blurred window | 0.00, 0.00 % | 7.54, 0.00 % | 7.70, 0.00 % | 7.65, 0.00 % | 7.66, 0.00 % |
| Glass cards | 0.00, 0.00 % | 3.45, 0.00 % | 3.47, 0.01 % | 3.44, 0.02 % | 3.44, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 8.594 | 21.801 | 0.523 | 2.510 | 1 | 0 |
| Map | seamless | 98.261 | 101.648 | 0.820 | 4.200 | 2 | 182022 |
| OneCell | none | 2.964 | 2.807 | 0.411 | 0.537 | 1 | 0 |
| OneCell | seamless | 86.481 | 82.932 | 1.681 | 4.238 | 2 | 10000 |
| Front | none | 20.525 | 19.204 | 1.122 | 1.013 | 1 | 0 |
| Front | seamless | 201.759 | 193.694 | 3.425 | 11.566 | 2 | 205870 |
| FrontOpaque | none | 4.987 | 5.112 | 1.054 | 1.018 | 1 | 0 |
| FrontOpaque | seamless | 11.036 | 12.963 | 2.918 | 9.780 | 2 | 3759 |
| Lines | none | 16.002 | 15.035 | 0.150 | 0.151 | 1 | 0 |
| Lines | seamless | 334.402 | 316.612 | 0.313 | 2.779 | 2 | 263662 |
| Images | none | 6.017 | 6.321 | 0.131 | 0.171 | 1 | 0 |
| Images | seamless | 39.169 | 42.480 | 0.267 | 0.410 | 2 | 35310 |
| ManyLarge | none | left out, because a ninth of its pixels took 178 ms | | | | | |
| ManyLarge | seamless | left out, because a ninth of its pixels took 1137 ms | | | | | |

### The creation of the pipelines

AMD Radeon(TM) Graphics, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 2.4 (1.5-2.7) | 1.1 (0.3-1.3) | 1.6 (1.4-2.1) |
| gradient | 2.1 (1.5-2.5) | 1.5 (1.2-1.6) | 1.7 (1.4-2.1) |
| image | 2.2 (1.6-2.5) | 2.5 (2.2-2.8) | 2.5 (2.2-2.8) |
| clip by a path | 2.1 (1.5-3.8) | 1.5 (1.3-2.0) | 2.0 (1.7-2.2) |
| all three | 2.2 (1.4-2.5) | 2.7 (2.2-3.0) | 2.7 (2.2-3.0) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 2.4 (1.9-2.8) | 2.4 (1.9-2.8) |
| only colors, same device | 0.5 (0.5-0.6) | 0.5 (0.5-0.6) |
| gradient, new device | 2.6 (1.9-4.6) | 2.6 (1.9-4.7) |
| gradient, same device | 0.5 (0.4-0.5) | 0.5 (0.4-0.6) |
| image, new device | 2.8 (2.3-3.8) | 2.8 (2.3-3.8) |
| image, same device | 0.5 (0.5-0.8) | 0.5 (0.5-0.8) |
| clip by a path, new device | 2.6 (1.8-2.9) | 2.6 (1.8-3.0) |
| clip by a path, same device | 0.5 (0.5-0.6) | 0.5 (0.5-0.6) |
| all three, new device | 2.6 (2.0-3.2) | 2.7 (2.0-3.2) |
| all three, same device | 0.6 (0.5-0.9) | 0.6 (0.5-0.9) |

## AMD Radeon RX 7600 XT

AMD Radeon RX 7600 XT, a GPU with memory of its own, driver AMD proprietary driver 2026.04.17 (LLPC), Vulkan 1.4.315.0.

### The clock of the GPU

**The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.1 %.**

A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:

| Work before the frame | The first layer | Each further layer |
|---|--:|--:|
| 5 ms | 0.0111 (0.0082 to 0.0116) | 0.0108 (0.0106 to 0.0109) |
| 20 ms | 0.0103 (0.0092 to 0.0117) | 0.0108 (0.0106 to 0.0111) |

### What our large shader costs

One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.

|  | The first layer | times the least | Each further layer | times the least |
|---|--:|--:|--:|--:|
| The least | 0.0108 (0.0100 to 0.0120) | **1.0** | 0.0106 (0.0105 to 0.0114) | **1.0** |
| The least, sRGB numbers | 0.0105 (0.0100 to 0.0117) | **1.0** | 0.0106 (0.0105 to 0.0110) | **1.0** |
| XenoAtom | 0.0126 (0.0119 to 0.0127) | **1.2** | 0.0106 (0.0104 to 0.0112) | **1.0** |
| XenoAtom, no depth | 0.0112 (0.0102 to 0.0119) | **1.0** | 0.0106 (0.0104 to 0.0111) | **1.0** |
| XenoAtom, sRGB numbers | 0.0119 (0.0109 to 0.0127) | **1.1** | 0.0106 (0.0105 to 0.0112) | **1.0** |
| Skia Ganesh | 0.0103 (0.0096 to 0.0118) | **1.0** | 0.0107 (0.0105 to 0.0112) | **1.0** |
| Skia Graphite, 4 samples | 0.0125 (0.0112 to 0.0126) | **1.2** | 0.0109 (0.0105 to 0.0112) | **1.0** |

### The time of a pixel

Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.

| Layer | The least | The least, sRGB numbers | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples |
|---|--:|--:|--:|--:|--:|--:|--:|
| Alpha 0.5: one color | 0.0108 (0.0100 to 0.0120) / 0.0106 (0.0105 to 0.0114) | 0.0105 (0.0100 to 0.0117) / 0.0106 (0.0105 to 0.0110) | 0.0126 (0.0119 to 0.0127) / 0.0106 (0.0104 to 0.0112) | 0.0112 (0.0102 to 0.0119) / 0.0106 (0.0104 to 0.0111) | 0.0119 (0.0109 to 0.0127) / 0.0106 (0.0105 to 0.0112) | 0.0103 (0.0096 to 0.0118) / 0.0107 (0.0105 to 0.0112) | 0.0125 (0.0112 to 0.0126) / 0.0109 (0.0105 to 0.0112) |
| Alpha 0.5: linear, 2 colors, Linear |  |  | 0.0122 (0.0114 to 0.0125) / 0.0107 (0.0106 to 0.0108) | 0.0113 (0.0102 to 0.0117) / 0.0107 (0.0106 to 0.0110) | 0.0138 (0.0127 to 0.0138) / 0.0121 (0.0120 to 0.0123) | 0.0104 (0.0094 to 0.0121) / 0.0105 (0.0105 to 0.0106) | 0.0105 (0.0103 to 0.0113) / 0.0107 (0.0106 to 0.0111) |
| Alpha 0.5: linear, 2 colors, EncodedSrgb |  |  | 0.0149 (0.0137 to 0.0151) / 0.0134 (0.0132 to 0.0134) | 0.0139 (0.0139 to 0.0139) / 0.0133 (0.0133 to 0.0134) | 0.0120 (0.0110 to 0.0122) / 0.0107 (0.0105 to 0.0107) | 0.0103 (0.0101 to 0.0121) / 0.0106 (0.0105 to 0.0106) | 0.0113 (0.0101 to 0.0127) / 0.0107 (0.0106 to 0.0107) |
| Alpha 0.5: linear, 2 colors, Oklab |  |  | 0.0121 (0.0113 to 0.0123) / 0.0107 (0.0106 to 0.0107) | 0.0113 (0.0112 to 0.0114) / 0.0107 (0.0107 to 0.0107) | 0.0137 (0.0137 to 0.0138) / 0.0121 (0.0121 to 0.0121) | 0.0105 (0.0102 to 0.0112) / 0.0105 (0.0105 to 0.0107) | 0.0115 (0.0103 to 0.0121) / 0.0106 (0.0106 to 0.0107) |
| Alpha 0.5: linear, 2 stops |  |  | 0.0127 (0.0110 to 0.0129) / 0.0105 (0.0105 to 0.0106) | 0.0117 (0.0103 to 0.0126) / 0.0106 (0.0106 to 0.0107) | 0.0132 (0.0120 to 0.0133) / 0.0115 (0.0114 to 0.0115) | 0.0104 (0.0093 to 0.0112) / 0.0105 (0.0105 to 0.0106) | 0.0121 (0.0115 to 0.0138) / 0.0105 (0.0105 to 0.0106) |
| Alpha 0.5: linear, 8 stops |  |  | 0.0148 (0.0144 to 0.0150) / 0.0133 (0.0132 to 0.0134) | 0.0140 (0.0130 to 0.0141) / 0.0133 (0.0132 to 0.0134) | 0.0139 (0.0135 to 0.0141) / 0.0123 (0.0122 to 0.0124) | 0.0107 (0.0097 to 0.0117) / 0.0107 (0.0106 to 0.0107) | 0.0175 (0.0161 to 0.0177) / 0.0162 (0.0160 to 0.0163) |
| Alpha 0.5: radial, 8 stops |  |  | 0.0180 (0.0172 to 0.0186) / 0.0166 (0.0164 to 0.0167) | 0.0173 (0.0170 to 0.0173) / 0.0166 (0.0164 to 0.0167) | 0.0168 (0.0166 to 0.0169) / 0.0150 (0.0148 to 0.0150) | 0.0118 (0.0107 to 0.0128) / 0.0109 (0.0108 to 0.0109) | 0.0211 (0.0205 to 0.0225) / 0.0211 (0.0209 to 0.0212) |
| Alpha 0.5: two circles, 8 stops |  |  | 0.0129 (0.0119 to 0.0130) / 0.0114 (0.0114 to 0.0117) | 0.0118 (0.0114 to 0.0124) / 0.0117 (0.0116 to 0.0119) | 0.0128 (0.0121 to 0.0129) / 0.0115 (0.0114 to 0.0117) | 0.0057 (0.0055 to 0.0060) / 0.0063 (0.0062 to 0.0064) | 0.0099 (0.0089 to 0.0107) / 0.0101 (0.0100 to 0.0103) |
| Alpha 0.5: sweep, 8 stops |  |  | 0.0201 (0.0197 to 0.0205) / 0.0190 (0.0183 to 0.0192) | 0.0191 (0.0182 to 0.0195) / 0.0190 (0.0184 to 0.0192) | 0.0186 (0.0172 to 0.0186) / 0.0171 (0.0165 to 0.0173) | 0.0110 (0.0103 to 0.0116) / 0.0111 (0.0107 to 0.0112) | 0.0226 (0.0212 to 0.0228) / 0.0222 (0.0215 to 0.0224) |
| Alpha 0.5: linear, 256 stops |  |  | 0.0160 (0.0160 to 0.0163) / 0.0145 (0.0145 to 0.0145) | 0.0153 (0.0152 to 0.0153) / 0.0145 (0.0145 to 0.0145) | 0.0205 (0.0204 to 0.0206) / 0.0185 (0.0185 to 0.0185) | 0.0226 (0.0218 to 0.0246) / 0.0236 (0.0231 to 0.0243) | 0.0237 (0.0234 to 0.0250) / 0.0239 (0.0239 to 0.0240) |
| Alpha 0.5: image, with its own size |  |  | 0.0316 (0.0310 to 0.0321) / 0.0285 (0.0283 to 0.0294) | 0.0300 (0.0297 to 0.0308) / 0.0287 (0.0284 to 0.0291) | 0.0335 (0.0334 to 0.0347) / 0.0310 (0.0307 to 0.0320) | 0.0250 (0.0244 to 0.0256) / 0.0100 (0.0099 to 0.0106) | 0.0270 (0.0262 to 0.0284) / 0.0100 (0.0099 to 0.0106) |
| Alpha 0.5: image, enlarged 3 times |  |  | 0.0316 (0.0308 to 0.0333) / 0.0266 (0.0262 to 0.0281) | 0.0310 (0.0307 to 0.0324) / 0.0265 (0.0263 to 0.0285) | 0.0351 (0.0350 to 0.0375) / 0.0305 (0.0301 to 0.0323) | 0.0128 (0.0117 to 0.0137) / 0.0107 (0.0105 to 0.0114) | 0.0123 (0.0116 to 0.0137) / 0.0107 (0.0106 to 0.0114) |
| Alpha 0.5: image, reduced to 2/3 |  |  | 0.0691 (0.0685 to 0.0703) / 0.0626 (0.0622 to 0.0648) | 0.0666 (0.0656 to 0.0696) / 0.0623 (0.0616 to 0.0650) | 0.0731 (0.0719 to 0.0750) / 0.0661 (0.0656 to 0.0688) | 0.0566 (0.0552 to 0.0586) / 0.0091 (0.0091 to 0.0098) | 0.0646 (0.0633 to 0.0649) / 0.0084 (0.0082 to 0.0092) |
| Opaque: one color |  |  | 0.0072 (0.0062 to 0.0127) / 0.0051 (0.0051 to 0.0052) | 0.0054 (0.0045 to 0.0095) / 0.0055 (0.0054 to 0.0055) | 0.0072 (0.0059 to 0.0124) / 0.0051 (0.0051 to 0.0052) | 0.0002 (-0.0016 to 0.0012) / -0.0000 (-0.0001 to 0.0001) | -0.0003 (-0.0014 to 0.0020) / -0.0000 (-0.0000 to 0.0000) |
| Opaque: linear, 2 colors, Linear |  |  | 0.0159 (0.0159 to 0.0160) / 0.0046 (0.0046 to 0.0046) | 0.0108 (0.0106 to 0.0109) / 0.0107 (0.0107 to 0.0107) | 0.0176 (0.0166 to 0.0178) / 0.0045 (0.0045 to 0.0045) | 0.0048 (0.0042 to 0.0064) / 0.0053 (0.0053 to 0.0053) | 0.0048 (0.0039 to 0.0062) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 2 colors, EncodedSrgb |  |  | 0.0185 (0.0185 to 0.0186) / 0.0045 (0.0045 to 0.0045) | 0.0138 (0.0134 to 0.0140) / 0.0133 (0.0133 to 0.0133) | 0.0143 (0.0143 to 0.0144) / 0.0047 (0.0046 to 0.0047) | 0.0051 (0.0043 to 0.0052) / 0.0053 (0.0053 to 0.0053) | 0.0049 (0.0044 to 0.0060) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 2 colors, Oklab |  |  | 0.0160 (0.0148 to 0.0160) / 0.0046 (0.0046 to 0.0046) | 0.0108 (0.0108 to 0.0109) / 0.0107 (0.0107 to 0.0107) | 0.0171 (0.0153 to 0.0172) / 0.0045 (0.0045 to 0.0046) | 0.0063 (0.0050 to 0.0064) / 0.0053 (0.0053 to 0.0053) | 0.0050 (0.0039 to 0.0062) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 2 stops |  |  | 0.0147 (0.0147 to 0.0148) / 0.0046 (0.0046 to 0.0046) | 0.0109 (0.0108 to 0.0110) / 0.0107 (0.0107 to 0.0107) | 0.0171 (0.0160 to 0.0171) / 0.0045 (0.0045 to 0.0045) | 0.0046 (0.0045 to 0.0065) / 0.0053 (0.0053 to 0.0054) | 0.0043 (0.0037 to 0.0044) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 8 stops |  |  | 0.0188 (0.0179 to 0.0189) / 0.0044 (0.0044 to 0.0044) | 0.0136 (0.0135 to 0.0137) / 0.0132 (0.0132 to 0.0132) | 0.0170 (0.0160 to 0.0171) / 0.0045 (0.0045 to 0.0045) | 0.0052 (0.0037 to 0.0065) / 0.0055 (0.0054 to 0.0055) | 0.0116 (0.0107 to 0.0128) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: radial, 8 stops |  |  | 0.0222 (0.0221 to 0.0223) / 0.0043 (0.0043 to 0.0043) | 0.0168 (0.0168 to 0.0169) / 0.0163 (0.0162 to 0.0163) | 0.0201 (0.0191 to 0.0201) / 0.0044 (0.0044 to 0.0044) | 0.0054 (0.0048 to 0.0057) / 0.0057 (0.0057 to 0.0057) | 0.0171 (0.0165 to 0.0186) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: two circles, 8 stops |  |  | 0.0130 (0.0119 to 0.0131) / 0.0112 (0.0112 to 0.0113) | 0.0118 (0.0116 to 0.0120) / 0.0114 (0.0114 to 0.0114) | 0.0128 (0.0119 to 0.0130) / 0.0112 (0.0112 to 0.0112) | 0.0052 (0.0048 to 0.0060) / 0.0059 (0.0059 to 0.0059) | 0.0092 (0.0091 to 0.0107) / 0.0101 (0.0100 to 0.0102) |
| Opaque: sweep, 8 stops |  |  | 0.0252 (0.0245 to 0.0253) / 0.0042 (0.0041 to 0.0042) | 0.0189 (0.0184 to 0.0190) / 0.0185 (0.0184 to 0.0185) | 0.0224 (0.0223 to 0.0224) / 0.0043 (0.0042 to 0.0043) | 0.0103 (0.0099 to 0.0121) / 0.0105 (0.0104 to 0.0106) | 0.0181 (0.0179 to 0.0199) / -0.0000 (-0.0000 to -0.0000) |
| Opaque: linear, 256 stops |  |  | 0.0193 (0.0192 to 0.0194) / 0.0044 (0.0044 to 0.0044) | 0.0146 (0.0146 to 0.0148) / 0.0139 (0.0139 to 0.0140) | 0.0231 (0.0231 to 0.0233) / 0.0042 (0.0042 to 0.0042) | 0.0207 (0.0204 to 0.0217) / 0.0216 (0.0216 to 0.0217) | 0.0190 (0.0187 to 0.0203) / 0.0000 (-0.0000 to 0.0000) |
| Opaque: image, with its own size |  |  | 0.0474 (0.0471 to 0.0477) / 0.0030 (0.0030 to 0.0032) | 0.0305 (0.0302 to 0.0311) / 0.0316 (0.0315 to 0.0322) | 0.0495 (0.0486 to 0.0506) / 0.0029 (0.0029 to 0.0031) | 0.0260 (0.0250 to 0.0273) / 0.0044 (0.0044 to 0.0047) | 0.0231 (0.0225 to 0.0245) / 0.0003 (0.0003 to 0.0003) |
| Opaque: image, enlarged 3 times |  |  | 0.0458 (0.0442 to 0.0484) / 0.0031 (0.0030 to 0.0034) | 0.0311 (0.0306 to 0.0333) / 0.0268 (0.0263 to 0.0287) | 0.0497 (0.0488 to 0.0523) / 0.0029 (0.0029 to 0.0032) | 0.0092 (0.0082 to 0.0098) / 0.0052 (0.0051 to 0.0056) | 0.0060 (0.0057 to 0.0072) / -0.0002 (-0.0002 to -0.0002) |
| Opaque: image, reduced to 2/3 |  |  | 0.0953 (0.0945 to 0.0984) / -0.0000 (-0.0001 to -0.0000) | 0.0681 (0.0674 to 0.0705) / 0.0666 (0.0660 to 0.0686) | 0.0959 (0.0948 to 0.0981) / 0.0000 (0.0000 to 0.0001) | 0.0601 (0.0582 to 0.0607) / 0.0039 (0.0038 to 0.0042) | 0.0615 (0.0604 to 0.0618) / 0.0003 (0.0003 to 0.0003) |

### The scenes: the GPU

Milliseconds for a frame, with the copies to its buffers.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.055 (0.049 to 0.056) | 0.049 (0.048 to 0.055) | 0.049 (0.048 to 0.055) | 0.055 (0.053 to 0.058) | 0.054 (0.051 to 0.056) | 0.055 (0.041 to 0.060) |
| Nothing | the place | 0.049 (0.048 to 0.055) | 0.049 (0.049 to 0.057) | 0.049 (0.049 to 0.056) | 0.056 (0.051 to 0.061) | 0.051 (0.050 to 0.054) | 0.055 (0.041 to 0.060) |
| Nothing | all | 0.055 (0.049 to 0.056) | 0.054 (0.049 to 0.055) | 0.049 (0.049 to 0.050) | 0.049 (0.048 to 0.055) | 0.050 (0.049 to 0.055) | 0.055 (0.050 to 0.057) |
| Nothing | first frame | 0.050 (0.049 to 0.055) | 0.052 (0.049 to 0.056) | 0.049 (0.049 to 0.056) | 0.054 (0.042 to 0.061) | 0.053 (0.051 to 0.056) | 0.051 (0.049 to 0.057) |
| Dashboard | nothing | 0.263 (0.263 to 0.264) | 0.266 (0.265 to 0.267) | 0.247 (0.246 to 0.252) | 0.236 (0.234 to 0.250) | 0.779 (0.779 to 0.788) | 1.792 (1.791 to 2.074) |
| Dashboard | the place | 0.229 (0.225 to 0.258) | 0.245 (0.243 to 0.259) | 0.196 (0.191 to 0.222) | 0.097 (0.083 to 0.195) | 0.691 (0.681 to 0.743) | 1.211 (1.207 to 1.306) |
| Dashboard | all | 0.723 (0.713 to 0.734) | 0.700 (0.690 to 0.711) | 0.671 (0.659 to 0.674) | 1.513 (1.495 to 1.692) | 0.820 (0.807 to 0.822) | 1.688 (1.679 to 1.987) |
| Dashboard | first frame | 0.688 (0.674 to 0.692) | 0.686 (0.679 to 0.706) | 0.637 (0.630 to 0.646) | 1.426 (1.425 to 1.427) | 0.781 (0.779 to 0.784) | 1.792 (1.788 to 1.794) |
| List | nothing | 0.250 (0.249 to 0.253) | 0.548 (0.544 to 0.549) | 0.249 (0.248 to 0.250) | 0.136 (0.132 to 0.140) | 0.576 (0.572 to 0.578) | 0.156 (0.153 to 0.163) |
| List | the place | 0.245 (0.244 to 0.250) | 0.549 (0.545 to 0.556) | 0.246 (0.243 to 0.247) | 0.140 (0.135 to 0.143) | 0.626 (0.615 to 0.628) | 0.160 (0.152 to 0.171) |
| List | all | 0.381 (0.373 to 0.424) | 0.709 (0.675 to 0.733) | 0.373 (0.372 to 0.403) | 0.147 (0.139 to 0.154) | 0.820 (0.802 to 0.848) | 0.318 (0.284 to 0.334) |
| List | first frame | 0.604 (0.592 to 0.610) | 0.744 (0.622 to 1.064) | 0.596 (0.564 to 0.610) | 0.306 (0.279 to 0.310) | 0.722 (0.721 to 0.859) | 0.326 (0.324 to 0.399) |
| Icons | nothing | 0.178 (0.174 to 0.188) | 0.171 (0.164 to 0.173) | 0.172 (0.171 to 0.177) | 0.534 (0.533 to 0.534) | 1.097 (1.095 to 1.099) | 0.421 (0.281 to 0.427) |
| Icons | the place | 0.137 (0.100 to 0.169) | 0.144 (0.123 to 0.159) | 0.165 (0.134 to 0.170) | 0.251 (0.135 to 0.333) | 0.511 (0.218 to 1.225) | 0.242 (0.159 to 0.419) |
| Icons | all | 0.989 (0.982 to 1.008) | 0.983 (0.959 to 0.992) | 0.987 (0.966 to 1.035) | 0.596 (0.481 to 0.616) | 1.469 (1.417 to 1.549) | 1.348 (1.188 to 1.370) |
| Icons | first frame | 0.779 (0.776 to 0.787) | 0.743 (0.738 to 0.809) | 0.748 (0.726 to 0.750) | 0.536 (0.528 to 0.568) | 1.099 (1.098 to 1.101) | 0.281 (0.280 to 0.431) |
| Map | nothing | 0.493 (0.491 to 0.496) | 0.542 (0.540 to 0.544) | 0.490 (0.487 to 0.491) | 2.861 (2.853 to 2.864) | 1.224 (1.220 to 1.235) | 7.488 (7.060 to 7.526) |
| Map | the place | 0.526 (0.520 to 0.536) | 0.666 (0.367 to 0.676) | 0.459 (0.424 to 0.600) | 2.917 (1.670 to 2.963) | 1.253 (1.229 to 1.263) | 15.569 (14.268 to 15.887) |
| Map | all | 1.136 (1.123 to 1.172) | 1.353 (1.310 to 1.388) | 1.142 (1.110 to 1.175) | 15.506 (15.442 to 15.794) | 1.597 (1.328 to 1.617) | 16.668 (16.395 to 16.825) |
| Map | first frame | 2.187 (2.182 to 2.190) | 2.574 (2.563 to 2.575) | 2.186 (2.178 to 2.189) | 15.692 (15.674 to 15.717) | 1.565 (1.395 to 1.566) | 16.414 (16.387 to 16.428) |
| Moving shapes | nothing | 0.419 (0.416 to 0.424) | 0.412 (0.409 to 0.426) | 0.407 (0.394 to 0.413) | 1.675 (1.674 to 1.676) | 2.142 (2.141 to 2.147) | 1.248 (1.246 to 2.048) |
| Moving shapes | the place | 0.413 (0.407 to 0.419) | 0.413 (0.385 to 0.426) | 0.405 (0.403 to 0.465) | 1.678 (1.674 to 1.679) | 2.139 (2.137 to 2.148) | 1.247 (1.244 to 1.249) |
| Moving shapes | all | 0.594 (0.575 to 0.614) | 0.610 (0.583 to 0.610) | 0.632 (0.590 to 0.763) | 3.156 (3.054 to 3.268) | 2.283 (2.268 to 2.284) | 2.573 (2.544 to 2.661) |
| Moving shapes | first frame | 0.639 (0.612 to 0.704) | 0.591 (0.559 to 0.691) | 0.943 (0.780 to 1.199) | 1.678 (1.675 to 1.680) | 2.141 (2.139 to 2.150) | 2.059 (1.246 to 2.062) |
| Editor | nothing | 0.113 (0.112 to 0.113) | 0.111 (0.111 to 0.111) | 0.108 (0.108 to 0.109) | 0.062 (0.056 to 0.080) | 0.144 (0.144 to 0.144) | 0.144 (0.134 to 0.144) |
| Editor | the place | 0.113 (0.112 to 0.113) | 0.111 (0.110 to 0.111) | 0.108 (0.108 to 0.108) | 0.058 (0.053 to 0.066) | 0.129 (0.124 to 0.131) | 0.129 (0.127 to 0.131) |
| Editor | all | 0.193 (0.185 to 0.194) | 0.183 (0.180 to 0.186) | 0.181 (0.171 to 0.190) | 0.184 (0.174 to 0.189) | 0.403 (0.377 to 0.446) | 0.393 (0.373 to 0.402) |
| Editor | first frame | 0.220 (0.215 to 0.220) | 0.212 (0.211 to 0.212) | 0.207 (0.207 to 0.213) | 0.277 (0.098 to 0.285) | 0.362 (0.361 to 0.365) | 0.362 (0.361 to 0.364) |
| Page | nothing | 0.157 (0.157 to 0.157) | 0.152 (0.151 to 0.154) | 0.147 (0.146 to 0.148) | 0.077 (0.067 to 0.081) | 0.112 (0.098 to 0.121) | 0.104 (0.098 to 0.114) |
| Page | the place | 0.149 (0.139 to 0.156) | 0.151 (0.144 to 0.152) | 0.146 (0.133 to 0.147) | 0.072 (0.065 to 0.078) | 0.100 (0.084 to 0.114) | 0.106 (0.087 to 0.113) |
| Page | all | 0.219 (0.204 to 0.276) | 0.214 (0.194 to 0.236) | 0.262 (0.221 to 0.359) | 0.195 (0.193 to 0.200) | 0.402 (0.385 to 0.405) | 0.390 (0.377 to 0.403) |
| Page | first frame | 0.303 (0.303 to 0.609) | 0.329 (0.294 to 0.593) | 0.286 (0.286 to 0.395) | 0.121 (0.111 to 0.137) | 0.174 (0.173 to 0.372) | 0.373 (0.173 to 0.377) |
| Cut pictures | nothing | 0.923 (0.919 to 0.930) | 0.921 (0.918 to 0.930) | 0.843 (0.841 to 0.844) | 1.328 (1.324 to 1.332) | 0.980 (0.974 to 0.991) | 2.154 (2.152 to 2.157) |
| Cut pictures | the place | 0.942 (0.922 to 0.953) | 0.934 (0.918 to 0.945) | 0.850 (0.842 to 0.862) | 1.395 (1.308 to 1.398) | 1.009 (0.985 to 1.016) | 2.218 (2.146 to 2.255) |
| Cut pictures | all | 1.058 (1.031 to 1.076) | 1.064 (1.033 to 1.086) | 0.995 (0.967 to 1.023) | 1.416 (1.392 to 1.436) | 1.452 (1.442 to 1.522) | 2.833 (2.796 to 2.902) |
| Cut pictures | first frame | 0.950 (0.944 to 0.959) | 0.953 (0.945 to 0.960) | 0.865 (0.864 to 0.867) | 1.329 (1.323 to 1.331) | 0.982 (0.977 to 0.988) | 2.153 (2.115 to 2.156) |
| Fading rows | nothing | 0.515 (0.513 to 0.519) | 0.439 (0.437 to 0.441) | 0.518 (0.515 to 0.520) | 1.777 (1.761 to 1.782) | 5.790 (5.774 to 5.868) | 3.328 (3.314 to 3.368) |
| Fading rows | the place | 0.532 (0.526 to 0.538) | 0.447 (0.446 to 0.449) | 0.531 (0.524 to 0.531) | 1.764 (1.755 to 1.789) | 5.818 (5.774 to 6.084) | 3.306 (3.272 to 3.340) |
| Fading rows | all | 0.671 (0.648 to 0.691) | 0.572 (0.557 to 0.599) | 0.669 (0.646 to 0.701) | 1.792 (1.762 to 1.806) | 6.069 (6.042 to 6.141) | 3.831 (3.728 to 3.877) |
| Fading rows | first frame | 1.231 (1.159 to 1.237) | 1.065 (1.041 to 1.082) | 1.168 (1.167 to 1.185) | 3.729 (3.645 to 3.771) | 6.136 (6.072 to 6.256) | 3.620 (3.521 to 3.819) |
| Small groups | nothing | 0.565 (0.563 to 0.568) | 0.485 (0.483 to 0.488) | 0.533 (0.527 to 0.534) | 9.532 (9.478 to 9.554) | 33.075 (33.042 to 33.138) | 19.329 (19.306 to 19.376) |
| Small groups | the place | 0.561 (0.541 to 0.565) | 0.470 (0.460 to 0.482) | 0.508 (0.503 to 0.531) | 9.515 (9.447 to 9.516) | 32.971 (31.370 to 33.032) | 19.323 (19.304 to 19.363) |
| Small groups | all | 0.670 (0.666 to 0.676) | 0.607 (0.605 to 0.610) | 0.652 (0.644 to 0.656) | 9.579 (9.484 to 9.586) | 33.288 (33.152 to 33.502) | 20.464 (20.386 to 20.471) |
| Small groups | first frame | 0.670 (0.669 to 0.681) | 0.589 (0.581 to 0.592) | 0.636 (0.628 to 0.641) | 9.528 (9.475 to 9.568) | 33.058 (32.975 to 33.189) | 19.339 (19.331 to 19.579) |
| Nested layers | nothing | 1.143 (1.141 to 1.158) | 1.126 (1.123 to 1.135) | 1.149 (1.148 to 1.151) | 0.461 (0.459 to 0.468) | 0.727 (0.725 to 0.728) | 0.724 (0.721 to 0.727) |
| Nested layers | the place | 1.150 (1.143 to 1.159) | 1.135 (1.133 to 1.145) | 1.154 (1.148 to 1.163) | 0.461 (0.460 to 0.470) | 0.726 (0.724 to 0.730) | 0.723 (0.721 to 0.725) |
| Nested layers | all | 1.091 (1.054 to 1.143) | 1.104 (1.033 to 1.139) | 1.072 (1.054 to 1.149) | 0.486 (0.470 to 0.490) | 0.784 (0.779 to 0.812) | 0.800 (0.765 to 0.810) |
| Nested layers | first frame | 1.144 (1.141 to 1.159) | 1.126 (1.124 to 1.134) | 1.149 (1.147 to 1.152) | 0.460 (0.459 to 0.465) | 0.726 (0.725 to 0.727) | 0.725 (0.722 to 0.727) |
| Blended cards | nothing | 1.095 (1.092 to 1.097) | 1.052 (1.046 to 1.056) | 1.025 (1.024 to 1.026) | 6.463 (6.395 to 6.484) | 12.452 (12.439 to 12.464) | 9.061 (9.051 to 9.111) |
| Blended cards | the place | 1.089 (1.081 to 1.093) | 1.044 (1.040 to 1.052) | 1.030 (1.028 to 1.034) | 6.408 (6.381 to 6.470) | 12.438 (12.421 to 12.446) | 9.063 (9.006 to 9.082) |
| Blended cards | all | 1.133 (1.107 to 1.144) | 1.096 (1.063 to 1.103) | 1.067 (1.046 to 1.086) | 6.412 (6.403 to 6.450) | 12.677 (12.665 to 12.741) | 9.332 (9.301 to 9.362) |
| Blended cards | first frame | 1.119 (1.116 to 1.123) | 1.076 (1.071 to 1.078) | 1.045 (1.044 to 1.048) | 6.467 (6.421 to 6.509) | 12.460 (12.451 to 12.479) | 9.043 (9.037 to 9.050) |
| Shadows | nothing | 0.572 (0.569 to 0.588) | 1.299 (1.272 to 1.306) | 0.559 (0.559 to 0.559) | 0.243 (0.243 to 0.248) | 0.279 (0.279 to 0.286) | 0.273 (0.270 to 0.275) |
| Shadows | the place | 0.569 (0.562 to 0.573) | 1.258 (1.230 to 1.265) | 0.554 (0.551 to 0.559) | 0.244 (0.243 to 0.256) | 0.276 (0.273 to 0.284) | 0.269 (0.264 to 0.280) |
| Shadows | all | 0.544 (0.533 to 0.549) | 1.226 (1.205 to 1.267) | 0.528 (0.523 to 0.539) | 1.422 (1.390 to 1.796) | 0.307 (0.305 to 0.308) | 0.299 (0.295 to 0.300) |
| Shadows | first frame | 0.574 (0.567 to 0.586) | 1.298 (1.272 to 1.310) | 0.559 (0.559 to 0.559) | 0.245 (0.243 to 0.247) | 0.284 (0.281 to 0.285) | 0.275 (0.270 to 0.280) |
| Soft icons | nothing | 0.478 (0.469 to 0.479) | 0.419 (0.412 to 0.435) | 0.477 (0.450 to 0.492) | 73.539 (73.131 to 74.554) | 307.529 (307.190 to 308.508) | 89.226 (89.067 to 89.415) |
| Soft icons | the place | 0.454 (0.452 to 0.478) | 0.417 (0.398 to 0.461) | 0.443 (0.433 to 0.478) | 73.175 (72.608 to 73.209) | 307.636 (307.353 to 308.144) | 89.485 (89.115 to 91.418) |
| Soft icons | all | 0.615 (0.570 to 0.637) | 0.562 (0.535 to 0.573) | 0.607 (0.573 to 0.616) | 77.465 (74.666 to 78.487) | 314.694 (310.844 to 315.717) | 96.171 (92.553 to 98.802) |
| Soft icons | first frame | 0.590 (0.558 to 0.600) | 0.517 (0.507 to 0.544) | 0.562 (0.549 to 0.574) | 75.864 (75.578 to 77.075) | 307.534 (307.349 to 308.395) | 89.226 (88.570 to 89.773) |
| Blurred window | nothing | 0.866 (0.861 to 0.873) | 0.922 (0.917 to 0.924) | 0.803 (0.801 to 0.806) | 0.362 (0.354 to 0.413) | 1.462 (1.459 to 1.468) | 2.166 (2.159 to 2.235) |
| Blurred window | the place | 0.788 (0.738 to 0.866) | 0.906 (0.830 to 0.913) | 0.764 (0.714 to 0.797) | 0.351 (0.306 to 0.449) | 1.326 (1.167 to 1.437) | 1.718 (1.304 to 2.176) |
| Blurred window | all | 1.298 (1.279 to 1.325) | 1.335 (1.296 to 1.344) | 1.205 (1.178 to 1.213) | 1.692 (1.649 to 1.783) | 1.452 (1.435 to 1.481) | 2.018 (1.993 to 2.267) |
| Blurred window | first frame | 1.310 (1.303 to 1.318) | 1.362 (1.341 to 1.367) | 1.220 (1.215 to 1.223) | 1.800 (1.789 to 1.805) | 1.467 (1.455 to 1.468) | 2.169 (2.162 to 2.251) |
| Glass cards | nothing | 0.980 (0.974 to 0.988) | 0.946 (0.944 to 0.953) | 0.907 (0.904 to 0.913) | 0.395 (0.384 to 0.402) | 1.125 (1.120 to 1.129) | 2.434 (2.408 to 2.437) |
| Glass cards | the place | 0.920 (0.863 to 0.973) | 0.878 (0.832 to 0.934) | 0.838 (0.781 to 0.901) | 0.370 (0.300 to 0.399) | 0.903 (0.720 to 1.117) | 1.766 (1.164 to 2.166) |
| Glass cards | all | 1.390 (1.383 to 1.439) | 1.350 (1.324 to 1.408) | 1.301 (1.268 to 1.326) | 1.922 (1.856 to 1.960) | 1.161 (1.145 to 1.207) | 2.338 (2.286 to 2.485) |
| Glass cards | first frame | 1.397 (1.391 to 1.407) | 1.349 (1.348 to 1.365) | 1.302 (1.295 to 1.306) | 1.914 (1.913 to 1.916) | 1.124 (1.120 to 1.134) | 2.436 (2.407 to 2.438) |
| Seamless map | nothing | 4.191 (4.173 to 4.262) | 4.251 (4.172 to 4.277) | 4.264 (4.202 to 4.277) | 2.893 (2.886 to 4.102) | 1.222 (1.218 to 1.232) | 7.533 (7.095 to 8.553) |
| Seamless map | the place | 4.094 (3.408 to 4.109) | 4.089 (2.927 to 4.134) | 4.049 (3.627 to 4.190) | 2.930 (1.813 to 3.924) | 1.236 (1.118 to 1.268) | 15.570 (12.197 to 16.352) |
| Seamless map | all | 4.347 (4.259 to 4.538) | 4.430 (4.260 to 4.456) | 4.461 (4.397 to 4.657) | 15.543 (15.493 to 15.967) | 1.338 (1.334 to 1.621) | 16.642 (16.549 to 16.884) |
| Seamless map | first frame | 8.836 (8.771 to 8.908) | 8.713 (8.464 to 8.784) | 8.719 (8.356 to 8.877) | 15.734 (15.713 to 15.752) | 1.569 (1.567 to 1.573) | 16.551 (16.544 to 16.563) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The scenes: the processor

Milliseconds until a frame is submitted.

| Scene | Changed | XenoAtom | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|---|--:|--:|--:|--:|--:|--:|
| Nothing | nothing | 0.006 (0.006 to 0.021) | 0.006 (0.006 to 0.006) | 0.006 (0.006 to 0.013) | 0.013 (0.007 to 0.038) | 0.022 (0.015 to 0.023) | 0.023 (0.015 to 0.037) |
| Nothing | the place | 0.006 (0.006 to 0.013) | 0.006 (0.006 to 0.006) | 0.006 (0.006 to 0.006) | 0.006 (0.006 to 0.007) | 0.022 (0.015 to 0.022) | 0.022 (0.022 to 0.022) |
| Nothing | all | 0.006 (0.006 to 0.007) | 0.006 (0.006 to 0.012) | 0.006 (0.006 to 0.013) | 0.007 (0.007 to 0.007) | 0.015 (0.015 to 0.036) | 0.023 (0.015 to 0.023) |
| Nothing | first frame | 0.006 (0.006 to 0.006) | 0.006 (0.006 to 0.006) | 0.006 (0.006 to 0.009) | 0.016 (0.016 to 0.033) | 0.022 (0.022 to 0.023) | 0.023 (0.022 to 0.041) |
| Dashboard | nothing | 0.084 (0.083 to 0.110) | 0.110 (0.097 to 0.112) | 0.091 (0.088 to 0.101) | 1.049 (0.983 to 1.063) | 0.474 (0.470 to 0.483) | 11.945 (11.804 to 12.102) |
| Dashboard | the place | 0.069 (0.065 to 0.073) | 0.081 (0.076 to 0.088) | 0.078 (0.077 to 0.079) | 0.610 (0.418 to 0.749) | 0.477 (0.233 to 0.485) | 8.148 (8.087 to 9.456) |
| Dashboard | all | 0.316 (0.301 to 0.351) | 0.338 (0.318 to 0.356) | 0.343 (0.319 to 0.354) | 9.908 (9.509 to 12.521) | 0.505 (0.504 to 0.744) | 11.626 (11.551 to 13.071) |
| Dashboard | first frame | 0.347 (0.307 to 0.355) | 0.330 (0.320 to 0.342) | 0.311 (0.302 to 0.331) | 9.490 (9.399 to 9.771) | 0.502 (0.497 to 0.515) | 11.779 (11.277 to 12.813) |
| List | nothing | 0.075 (0.066 to 0.079) | 0.099 (0.097 to 0.102) | 0.094 (0.088 to 0.097) | 0.342 (0.340 to 0.343) | 0.560 (0.546 to 0.665) | 0.599 (0.564 to 0.604) |
| List | the place | 0.066 (0.065 to 0.082) | 0.100 (0.100 to 0.103) | 0.086 (0.084 to 0.124) | 0.351 (0.350 to 0.352) | 0.564 (0.556 to 0.568) | 0.557 (0.556 to 0.577) |
| List | all | 0.163 (0.154 to 0.204) | 0.226 (0.218 to 0.256) | 0.176 (0.171 to 0.188) | 0.471 (0.470 to 0.483) | 0.567 (0.560 to 0.597) | 1.255 (1.251 to 1.344) |
| List | first frame | 0.275 (0.241 to 0.318) | 0.207 (0.146 to 0.224) | 0.210 (0.183 to 0.321) | 0.585 (0.537 to 0.687) | 0.766 (0.688 to 0.796) | 0.907 (0.847 to 1.167) |
| Icons | nothing | 0.397 (0.290 to 0.435) | 0.290 (0.286 to 0.436) | 0.309 (0.308 to 0.480) | 2.532 (2.486 to 2.550) | 4.451 (4.411 to 5.695) | 3.777 (3.767 to 4.913) |
| Icons | the place | 0.175 (0.142 to 0.190) | 0.166 (0.130 to 0.299) | 0.182 (0.150 to 0.196) | 1.576 (0.833 to 2.098) | 1.937 (0.583 to 2.608) | 2.400 (2.002 to 4.006) |
| Icons | all | 1.432 (1.308 to 1.969) | 1.520 (1.418 to 1.582) | 1.538 (1.386 to 1.791) | 2.555 (2.495 to 3.442) | 4.449 (4.438 to 5.016) | 19.753 (17.802 to 23.399) |
| Icons | first frame | 0.512 (0.469 to 0.612) | 0.453 (0.437 to 0.628) | 0.464 (0.454 to 0.665) | 2.616 (2.561 to 3.446) | 4.581 (4.509 to 5.632) | 3.930 (3.905 to 5.141) |
| Map | nothing | 0.421 (0.407 to 0.435) | 0.410 (0.384 to 0.422) | 0.423 (0.407 to 0.458) | 15.351 (14.653 to 17.380) | 1.997 (1.988 to 2.204) | 25.341 (25.181 to 25.568) |
| Map | the place | 0.479 (0.361 to 0.521) | 0.496 (0.361 to 0.521) | 0.520 (0.436 to 0.640) | 14.031 (6.122 to 15.899) | 2.022 (2.007 to 2.129) | 51.487 (43.373 to 54.016) |
| Map | all | 2.012 (1.827 to 2.127) | 1.839 (1.826 to 2.045) | 1.828 (1.801 to 2.122) | 49.998 (49.426 to 52.876) | 2.159 (2.078 to 2.188) | 56.837 (54.613 to 57.999) |
| Map | first frame | 2.363 (2.274 to 2.427) | 2.207 (2.083 to 2.379) | 2.224 (2.118 to 2.359) | 51.659 (50.169 to 56.081) | 2.361 (2.286 to 2.560) | 52.062 (51.080 to 53.112) |
| Moving shapes | nothing | 0.701 (0.676 to 0.705) | 0.701 (0.676 to 0.984) | 1.168 (1.040 to 1.580) | 6.098 (6.059 to 6.354) | 8.285 (8.256 to 10.365) | 12.459 (12.426 to 12.582) |
| Moving shapes | the place | 0.886 (0.884 to 0.894) | 0.886 (0.874 to 1.354) | 1.300 (1.292 to 1.916) | 6.715 (6.638 to 6.758) | 8.800 (8.790 to 8.895) | 13.059 (13.018 to 13.143) |
| Moving shapes | all | 1.407 (1.353 to 1.428) | 1.420 (1.355 to 1.887) | 1.721 (1.704 to 2.478) | 22.036 (21.940 to 23.076) | 9.230 (9.188 to 9.277) | 14.571 (14.387 to 14.638) |
| Moving shapes | first frame | 1.355 (1.167 to 1.526) | 1.239 (1.197 to 1.413) | 1.596 (1.557 to 2.057) | 6.287 (6.197 to 9.480) | 8.527 (8.380 to 8.618) | 12.998 (12.743 to 13.070) |
| Editor | nothing | 0.059 (0.054 to 0.064) | 0.063 (0.062 to 0.065) | 0.084 (0.083 to 0.084) | 0.340 (0.333 to 0.364) | 0.946 (0.885 to 1.256) | 0.904 (0.900 to 0.943) |
| Editor | the place | 0.064 (0.054 to 0.066) | 0.065 (0.064 to 0.068) | 0.086 (0.085 to 0.088) | 0.354 (0.346 to 0.367) | 0.851 (0.849 to 0.915) | 0.863 (0.839 to 0.870) |
| Editor | all | 0.409 (0.398 to 0.469) | 0.406 (0.400 to 0.416) | 0.421 (0.416 to 0.431) | 1.972 (1.796 to 2.404) | 2.801 (2.545 to 3.140) | 2.846 (2.680 to 2.879) |
| Editor | first frame | 0.244 (0.229 to 0.306) | 0.224 (0.216 to 0.243) | 0.256 (0.251 to 0.257) | 1.030 (0.998 to 1.123) | 1.732 (1.663 to 1.949) | 1.562 (1.527 to 2.289) |
| Page | nothing | 0.131 (0.126 to 0.568) | 0.130 (0.130 to 0.134) | 0.136 (0.134 to 0.156) | 0.461 (0.460 to 0.464) | 0.622 (0.598 to 0.652) | 0.629 (0.627 to 0.901) |
| Page | the place | 0.157 (0.130 to 0.164) | 0.141 (0.129 to 0.154) | 0.135 (0.130 to 0.141) | 0.459 (0.458 to 0.474) | 0.636 (0.617 to 0.637) | 0.633 (0.598 to 0.775) |
| Page | all | 0.803 (0.786 to 1.099) | 0.789 (0.781 to 0.804) | 0.791 (0.783 to 0.813) | 1.797 (1.775 to 1.837) | 2.228 (2.175 to 2.381) | 2.253 (2.175 to 3.095) |
| Page | first frame | 0.658 (0.651 to 0.749) | 0.649 (0.632 to 1.024) | 0.642 (0.639 to 0.644) | 1.647 (1.538 to 1.711) | 1.751 (1.717 to 1.851) | 1.874 (1.864 to 2.440) |
| Cut pictures | nothing | 0.551 (0.530 to 0.575) | 0.553 (0.539 to 0.562) | 0.682 (0.624 to 0.691) | 3.916 (3.822 to 3.926) | 1.517 (1.502 to 1.522) | 4.441 (4.417 to 4.456) |
| Cut pictures | the place | 0.583 (0.570 to 0.603) | 0.582 (0.565 to 0.586) | 0.701 (0.667 to 0.725) | 4.052 (4.049 to 4.413) | 1.727 (1.675 to 1.745) | 4.730 (4.545 to 4.800) |
| Cut pictures | all | 1.204 (1.000 to 1.212) | 1.167 (1.048 to 1.475) | 1.279 (1.174 to 1.302) | 4.072 (3.988 to 4.262) | 1.840 (1.658 to 1.903) | 6.114 (6.063 to 6.863) |
| Cut pictures | first frame | 0.860 (0.804 to 1.001) | 0.845 (0.811 to 0.878) | 1.000 (0.934 to 1.047) | 3.890 (3.811 to 3.956) | 1.544 (1.525 to 1.564) | 4.474 (4.418 to 4.537) |
| Fading rows | nothing | 0.138 (0.099 to 0.147) | 0.142 (0.133 to 0.156) | 0.193 (0.132 to 0.206) | 0.648 (0.642 to 0.978) | 1.107 (1.097 to 1.371) | 1.075 (1.037 to 1.151) |
| Fading rows | the place | 0.143 (0.123 to 0.170) | 0.117 (0.106 to 0.162) | 0.193 (0.150 to 0.213) | 0.649 (0.634 to 0.959) | 1.109 (1.090 to 1.406) | 1.028 (1.005 to 1.060) |
| Fading rows | all | 0.262 (0.253 to 0.286) | 0.245 (0.226 to 0.249) | 0.268 (0.267 to 0.292) | 0.650 (0.638 to 0.658) | 1.111 (1.095 to 1.492) | 2.765 (2.557 to 2.957) |
| Fading rows | first frame | 0.351 (0.300 to 0.436) | 0.302 (0.291 to 0.305) | 0.329 (0.320 to 0.356) | 0.888 (0.875 to 1.011) | 1.952 (1.828 to 2.343) | 1.203 (1.151 to 1.785) |
| Small groups | nothing | 0.211 (0.165 to 0.232) | 0.170 (0.163 to 0.224) | 0.195 (0.175 to 0.212) | 2.168 (2.148 to 2.567) | 3.385 (3.255 to 3.447) | 2.940 (2.873 to 3.276) |
| Small groups | the place | 0.227 (0.203 to 0.236) | 0.215 (0.201 to 0.242) | 0.235 (0.230 to 0.328) | 2.159 (2.099 to 2.225) | 3.354 (3.298 to 3.440) | 3.034 (2.821 to 3.150) |
| Small groups | all | 0.296 (0.291 to 0.410) | 0.310 (0.301 to 0.312) | 0.337 (0.305 to 0.379) | 2.176 (2.138 to 2.213) | 3.492 (3.236 to 4.136) | 4.849 (4.629 to 5.132) |
| Small groups | first frame | 0.222 (0.195 to 0.270) | 0.203 (0.198 to 0.227) | 0.242 (0.223 to 0.251) | 2.195 (2.145 to 2.239) | 3.336 (2.755 to 3.405) | 3.014 (2.859 to 3.570) |
| Nested layers | nothing | 0.051 (0.029 to 0.053) | 0.050 (0.045 to 0.050) | 0.052 (0.051 to 0.052) | 0.063 (0.053 to 0.063) | 0.079 (0.065 to 0.081) | 0.080 (0.065 to 0.082) |
| Nested layers | the place | 0.052 (0.044 to 0.052) | 0.050 (0.049 to 0.051) | 0.052 (0.052 to 0.052) | 0.064 (0.063 to 0.065) | 0.082 (0.081 to 0.084) | 0.081 (0.076 to 0.082) |
| Nested layers | all | 0.053 (0.051 to 0.053) | 0.051 (0.046 to 0.053) | 0.053 (0.045 to 0.054) | 0.066 (0.051 to 0.067) | 0.083 (0.082 to 0.085) | 0.083 (0.083 to 0.083) |
| Nested layers | first frame | 0.052 (0.051 to 0.059) | 0.049 (0.048 to 0.050) | 0.052 (0.051 to 0.053) | 0.063 (0.058 to 0.064) | 0.081 (0.080 to 0.082) | 0.081 (0.070 to 0.082) |
| Blended cards | nothing | 0.364 (0.352 to 0.487) | 0.352 (0.351 to 0.543) | 0.379 (0.363 to 0.392) | 0.914 (0.906 to 1.356) | 1.216 (1.147 to 1.699) | 1.532 (1.395 to 2.339) |
| Blended cards | the place | 0.379 (0.369 to 0.592) | 0.370 (0.362 to 0.604) | 0.399 (0.390 to 0.616) | 0.951 (0.920 to 1.448) | 1.163 (1.150 to 1.915) | 1.430 (1.373 to 2.044) |
| Blended cards | all | 0.415 (0.404 to 0.616) | 0.420 (0.408 to 0.649) | 0.435 (0.423 to 0.600) | 0.925 (0.882 to 0.934) | 1.164 (1.108 to 1.886) | 1.687 (1.616 to 2.324) |
| Blended cards | first frame | 0.427 (0.409 to 0.562) | 0.400 (0.396 to 0.673) | 0.429 (0.409 to 0.666) | 0.953 (0.914 to 1.464) | 1.183 (1.144 to 1.579) | 1.430 (1.381 to 1.985) |
| Shadows | nothing | 0.179 (0.171 to 0.239) | 0.184 (0.168 to 0.229) | 0.185 (0.173 to 0.187) | 0.338 (0.327 to 0.357) | 0.160 (0.160 to 0.173) | 0.160 (0.159 to 0.189) |
| Shadows | the place | 0.186 (0.175 to 0.190) | 0.184 (0.178 to 0.254) | 0.191 (0.184 to 0.217) | 0.336 (0.335 to 0.346) | 0.181 (0.166 to 0.263) | 0.168 (0.165 to 0.182) |
| Shadows | all | 0.196 (0.182 to 0.255) | 0.182 (0.166 to 0.197) | 0.184 (0.171 to 0.251) | 3.392 (3.028 to 3.783) | 0.159 (0.156 to 0.243) | 0.153 (0.152 to 0.200) |
| Shadows | first frame | 0.184 (0.171 to 0.262) | 0.179 (0.170 to 0.245) | 0.188 (0.173 to 0.235) | 0.345 (0.338 to 0.376) | 0.164 (0.163 to 0.229) | 0.164 (0.164 to 0.166) |
| Soft icons | nothing | 0.699 (0.674 to 1.129) | 0.677 (0.662 to 0.987) | 0.725 (0.688 to 1.160) | 6.464 (6.411 to 6.556) | 7.819 (7.675 to 8.048) | 7.754 (7.585 to 9.470) |
| Soft icons | the place | 0.722 (0.710 to 0.907) | 0.703 (0.694 to 1.018) | 0.726 (0.720 to 0.793) | 6.489 (6.384 to 6.621) | 7.795 (7.703 to 8.777) | 7.815 (7.602 to 8.367) |
| Soft icons | all | 0.868 (0.864 to 0.981) | 0.857 (0.852 to 1.206) | 0.891 (0.863 to 1.140) | 6.440 (6.401 to 6.868) | 7.740 (7.657 to 10.795) | 11.982 (11.631 to 12.626) |
| Soft icons | first frame | 0.749 (0.742 to 1.224) | 0.740 (0.728 to 1.015) | 0.750 (0.738 to 1.156) | 6.243 (6.173 to 6.711) | 7.733 (7.637 to 8.019) | 7.801 (7.562 to 8.658) |
| Blurred window | nothing | 0.164 (0.140 to 0.165) | 0.142 (0.139 to 0.174) | 0.169 (0.133 to 0.194) | 1.135 (1.130 to 1.618) | 0.532 (0.528 to 0.887) | 12.249 (11.986 to 17.017) |
| Blurred window | the place | 0.147 (0.122 to 0.166) | 0.144 (0.110 to 0.162) | 0.153 (0.133 to 0.184) | 1.023 (0.465 to 2.079) | 0.434 (0.249 to 0.543) | 10.654 (7.169 to 12.158) |
| Blurred window | all | 0.379 (0.353 to 0.408) | 0.395 (0.382 to 0.429) | 0.394 (0.346 to 0.438) | 10.030 (9.620 to 11.174) | 0.642 (0.539 to 0.869) | 12.142 (11.595 to 12.833) |
| Blurred window | first frame | 0.403 (0.349 to 0.518) | 0.348 (0.345 to 0.393) | 0.374 (0.343 to 0.416) | 10.931 (9.758 to 12.961) | 0.623 (0.575 to 0.799) | 11.949 (11.649 to 12.666) |
| Glass cards | nothing | 0.209 (0.178 to 0.278) | 0.193 (0.183 to 0.264) | 0.205 (0.187 to 0.214) | 1.307 (1.300 to 1.319) | 0.765 (0.759 to 0.796) | 12.321 (12.170 to 12.841) |
| Glass cards | the place | 0.208 (0.178 to 0.266) | 0.213 (0.160 to 0.228) | 0.211 (0.185 to 0.261) | 1.255 (0.959 to 1.312) | 0.637 (0.492 to 0.742) | 8.295 (4.125 to 11.326) |
| Glass cards | all | 0.432 (0.390 to 0.499) | 0.392 (0.378 to 0.435) | 0.404 (0.394 to 0.516) | 9.621 (9.517 to 9.953) | 0.798 (0.784 to 0.803) | 12.670 (12.203 to 13.368) |
| Glass cards | first frame | 0.427 (0.425 to 0.496) | 0.405 (0.387 to 0.449) | 0.385 (0.378 to 0.410) | 10.021 (9.838 to 10.399) | 0.864 (0.828 to 0.873) | 12.007 (11.625 to 15.969) |
| Seamless map | nothing | 0.826 (0.806 to 0.862) | 0.832 (0.770 to 0.876) | 0.861 (0.796 to 0.998) | 15.513 (14.980 to 20.297) | 2.002 (1.993 to 2.264) | 25.376 (25.112 to 27.946) |
| Seamless map | the place | 2.055 (1.407 to 2.512) | 2.047 (1.375 to 2.140) | 2.077 (1.811 to 2.473) | 14.801 (6.784 to 16.271) | 2.004 (1.806 to 2.032) | 51.962 (41.239 to 53.313) |
| Seamless map | all | 3.833 (3.812 to 4.781) | 3.741 (3.683 to 4.040) | 3.790 (3.695 to 3.919) | 55.848 (51.032 to 62.409) | 2.155 (2.088 to 2.575) | 56.090 (55.749 to 75.629) |
| Seamless map | first frame | 4.372 (4.122 to 5.173) | 3.883 (3.816 to 4.238) | 3.929 (3.885 to 4.152) | 52.894 (50.802 to 55.305) | 2.287 (2.146 to 2.338) | 53.278 (50.828 to 54.181) |

**Seamless map:** Skia draws this with seams, so it does less work than ours, and its time is no target.

### The pictures

How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.

| Picture | XenoAtom, no depth | XenoAtom, sRGB numbers | Skia Ganesh | Skia Graphite, 4 samples | Skia Graphite, exact edges |
|---|--:|--:|--:|--:|--:|
| Alpha 0.5: image, with its own size | 0.00, 0.00 % | 12.94, 0.00 % | 13.09, 0.00 % | 13.09, 0.00 % |  |
| Alpha 0.5: image, enlarged 3 times | 0.00, 0.00 % | 13.71, 0.00 % | 13.95, 0.00 % | 13.95, 0.00 % |  |
| Alpha 0.5: image, reduced to 2/3 | 0.00, 0.00 % | 12.99, 0.00 % | 13.28, 0.00 % | 13.28, 0.00 % |  |
| Opaque: image, with its own size | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % | 0.00, 0.00 % |  |
| Opaque: image, enlarged 3 times | 0.00, 0.00 % | 0.06, 0.00 % | 0.08, 0.00 % | 0.08, 0.00 % |  |
| Opaque: image, reduced to 2/3 | 0.00, 0.00 % | 0.06, 0.00 % | 0.33, 0.00 % | 0.33, 0.00 % |  |
| Dashboard | 0.00, 0.00 % | 3.23, 0.00 % | 3.28, 0.01 % | 3.24, 0.04 % | 3.24, 0.01 % |
| List | 0.00, 0.00 % | 0.37, 0.00 % | 0.38, 0.00 % | 0.48, 0.00 % | 0.37, 0.00 % |
| Icons | 0.00, 0.00 % | 0.99, 0.00 % | 1.17, 0.20 % | 1.18, 0.20 % | 1.00, 0.02 % |
| Map | 0.00, 0.00 % | 0.13, 0.00 % | 0.22, 0.00 % | 0.42, 0.00 % | 0.20, 0.00 % |
| Moving shapes | 0.00, 0.00 % | 3.70, 0.00 % | 3.73, 0.13 % | 3.86, 0.14 % | 3.69, 0.02 % |
| Editor | 0.00, 0.00 % | 0.22, 0.00 % | 0.91, 0.22 % | 0.91, 0.22 % | 0.91, 0.22 % |
| Page | 0.00, 0.00 % | 0.49, 0.00 % | 12.55, 7.26 % | 12.55, 7.26 % | 12.55, 7.26 % |
| Cut pictures | 0.00, 0.00 % | 0.16, 0.00 % | 0.23, 0.01 % | 0.24, 0.01 % | 0.17, 0.00 % |
| Fading rows | 0.00, 0.00 % | 8.12, 0.00 % | 8.16, 0.01 % | 8.16, 0.01 % | 8.16, 0.00 % |
| Small groups | 0.00, 0.00 % | 2.64, 0.00 % | 2.65, 0.00 % | 2.64, 0.00 % | 2.64, 0.00 % |
| Nested layers | 0.00, 0.00 % | 11.35, 0.00 % | 11.47, 0.00 % | 11.47, 0.00 % | 11.47, 0.00 % |
| Blended cards | 0.00, 0.00 % | 3.77, 0.26 % | 3.77, 0.68 % | 3.77, 0.68 % | 3.77, 0.67 % |
| Shadows | 0.00, 0.00 % | 1.70, 0.00 % | 1.85, 0.00 % | 1.72, 0.00 % | 1.72, 0.00 % |
| Soft icons | 0.00, 0.00 % | 1.06, 0.00 % | 1.06, 0.00 % | 1.06, 0.00 % | 1.06, 0.00 % |
| Blurred window | 0.00, 0.00 % | 7.54, 0.00 % | 7.70, 0.00 % | 7.65, 0.00 % | 7.66, 0.00 % |
| Glass cards | 0.00, 0.00 % | 3.45, 0.00 % | 3.47, 0.01 % | 3.44, 0.02 % | 3.44, 0.01 % |
| Seamless map | 0.00, 0.00 % | 0.13, 0.00 % | 0.26, 0.00 % | 0.42, 0.00 % | 0.24, 0.00 % |

### Seamless layers: the worst cases

| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |
|---|---|--:|--:|--:|--:|--:|--:|
| Map | none | 0.490 | 0.886 | 0.585 | 1.767 | 1 | 0 |
| Map | seamless | 3.881 | 3.959 | 0.954 | 3.534 | 2 | 183721 |
| OneCell | none | 0.547 | 0.285 | 0.652 | 0.826 | 1 | 0 |
| OneCell | seamless | 63.272 | 60.353 | 1.572 | 4.466 | 2 | 10000 |
| Front | none | 0.857 | 0.782 | 1.385 | 1.464 | 1 | 0 |
| Front | seamless | 7.185 | 13.568 | 3.420 | 11.451 | 2 | 207527 |
| FrontOpaque | none | 0.366 | 0.324 | 1.534 | 1.627 | 1 | 0 |
| FrontOpaque | seamless | 0.570 | 1.714 | 2.669 | 10.125 | 2 | 4435 |
| Lines | none | 0.745 | 0.688 | 0.191 | 0.191 | 1 | 0 |
| Lines | seamless | 13.387 | 11.998 | 0.725 | 2.704 | 2 | 266271 |
| Images | none | 0.599 | 0.582 | 0.122 | 0.131 | 1 | 0 |
| Images | seamless | 1.853 | 2.015 | 0.276 | 0.450 | 2 | 37807 |
| ManyLarge | none | 89.357 | 79.891 | 0.071 | 0.068 | 1 | 0 |
| ManyLarge | seamless | 304.827 | 289.172 | 0.273 | 0.894 | 2 | 28800 |

### The creation of the pipelines

AMD Radeon RX 7600 XT, 12 rounds, each with a new device: median (range) in ms

| 100 ms after the first frame | First frame | That frame | Longest frame after the first one |
|---|--:|--:|--:|
| nothing new | 3.5 (3.1-3.8) | 0.2 (0.1-0.6) | 0.6 (0.6-0.8) |
| gradient | 3.1 (3.0-3.6) | 0.3 (0.2-0.4) | 1.0 (0.6-1.2) |
| image | 3.1 (2.7-3.6) | 3.5 (3.3-4.2) | 3.5 (3.3-4.2) |
| clip by a path | 3.2 (3.0-3.4) | 1.8 (1.3-1.9) | 1.8 (1.3-1.9) |
| all three | 3.1 (3.0-3.3) | 4.8 (4.4-5.3) | 4.8 (4.4-5.3) |

| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |
|---|--:|--:|
| only colors, new device | 3.8 (3.4-4.1) | 3.9 (3.5-4.3) |
| only colors, same device | 0.8 (0.8-1.3) | 0.9 (0.9-1.4) |
| gradient, new device | 3.7 (3.5-5.5) | 3.9 (3.5-5.6) |
| gradient, same device | 0.8 (0.4-1.3) | 0.9 (0.5-1.4) |
| image, new device | 6.3 (6.0-6.9) | 6.5 (6.0-7.0) |
| image, same device | 0.6 (0.5-1.5) | 0.6 (0.6-1.8) |
| clip by a path, new device | 5.1 (4.6-6.0) | 5.1 (4.6-6.1) |
| clip by a path, same device | 0.5 (0.5-1.1) | 0.5 (0.5-1.1) |
| all three, new device | 8.2 (7.2-8.7) | 8.2 (7.2-8.8) |
| all three, same device | 0.6 (0.5-2.3) | 0.6 (0.6-2.3) |

## How long it took

- **The processor:** 31.2 minutes. In seconds: BitmapColor 105, Codec 229, Color 87, Flatten 54, Frame 51, GlyphPainting 38, GradientPieces 108, HitTest 85, LongLine 36, Matrix 47, NewGradients 55, Paint 40, Point 40, PointKernel 176, Recording 38, Rect 45, ShortRun 36, Stroke 179, StrokeView 65, SvgPath 68, TextAnalysis 73, TextLayout 76, TextShaping 51, Tile 85
- **NVIDIA GeForce RTX 4070:** 13.0 minutes. In seconds: Clock 6, "XenoAtom, no depth" 1, "XenoAtom, sRGB numbers" 1, "Skia Ganesh" 2, "Skia Graphite, 4 samples" 1, "Skia Graphite, exact edges" 2, Layers 88, Nothing 24, Dashboard 26, List 25, Icons 26, Map 42, "Moving shapes" 29, Editor 25, Page 26, "Cut pictures" 25, "Fading rows" 29, "Small groups" 66, "Nested layers" 24, "Blended cards" 33, Shadows 24, "Soft icons" 98, "Blurred window" 26, "Glass cards" 26, "Seamless map" 43, "Seamless layers" 33, Pipelines 29
- **AMD Radeon(TM) Graphics:** 24.3 minutes. In seconds: Clock 6, "XenoAtom, no depth" 2, "XenoAtom, sRGB numbers" 2, "Skia Ganesh" 2, "Skia Graphite, 4 samples" 2, "Skia Graphite, exact edges" 2, Layers 100, Nothing 24, Dashboard 30, List 28, Icons 32, Map 61, "Moving shapes" 36, Editor 26, Page 27, "Cut pictures" 38, "Fading rows" 63, "Small groups" 473, "Nested layers" 29, "Blended cards" 193, Shadows 32, "Soft icons" 7, "Blurred window" 36, "Glass cards" 38, "Seamless map" 115, "Seamless layers" 32, Pipelines 23
- **AMD Radeon RX 7600 XT:** 15.9 minutes. In seconds: Clock 5, "XenoAtom, no depth" 2, "XenoAtom, sRGB numbers" 1, "Skia Ganesh" 2, "Skia Graphite, 4 samples" 2, "Skia Graphite, exact edges" 2, Layers 84, Nothing 24, Dashboard 27, List 26, Icons 28, Map 47, "Moving shapes" 32, Editor 27, Page 27, "Cut pictures" 27, "Fading rows" 34, "Small groups" 103, "Nested layers" 24, "Blended cards" 51, Shadows 25, "Soft icons" 187, "Blurred window" 28, "Glass cards" 28, "Seamless map" 49, "Seamless layers" 34, Pipelines 25
