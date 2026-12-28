# Textures on AMD Radeon RX 7600 XT, a GPU with memory of its own, driver AMD proprietary driver 2026.04.17 (LLPC), Vulkan 1.4.315.0

The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.3 %.
GPU ns per pixel of each further layer, 3072 x 2048, opacity 0.5. Median and range of 7 blocks.
All Drawing rows use texelFetch at 1:1 and textureLod for one level at 3x and two at 2/3, with manual filtering at the borders.
All application textures use the same staged RGBA8 bytes. UNorm reads the numbers directly. The sRGB views decode them as Bitmap does.
Storage also changes the layout from SHADER_READ_ONLY_OPTIMAL to GENERAL. Ganesh filters and blends encoded colors.

| Input | Image or texture usage | View | 1:1 | 3x | 2/3 |
|---|---|---|--:|--:|--:|
| Photo | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0230 (0.0230 to 0.0231) | 0.0109 (0.0109 to 0.0114) | 0.0533 (0.0529 to 0.0539) |
| Photo | Sampled | UNorm | 0.0212 (0.0212 to 0.0212) | 0.0109 (0.0109 to 0.0114) | 0.0518 (0.0516 to 0.0524) |
| Photo | Sampled, Storage | UNorm | 0.0214 (0.0213 to 0.0217) | 0.0109 (0.0109 to 0.0115) | 0.0518 (0.0513 to 0.0520) |
| Photo | Sampled, MutableFormat | UNorm | 0.0211 (0.0211 to 0.0212) | 0.0109 (0.0109 to 0.0116) | 0.0519 (0.0514 to 0.0521) |
| Photo | Sampled, Storage, MutableFormat | UNorm | 0.0215 (0.0215 to 0.0216) | 0.0109 (0.0109 to 0.0116) | 0.0518 (0.0512 to 0.0522) |
| Photo | Sampled, Storage, MutableFormat | sRGB | 0.0229 (0.0229 to 0.0229) | 0.0109 (0.0109 to 0.0115) | 0.0533 (0.0528 to 0.0539) |
| Photo | Sampled, MutableSrgb | UNorm | 0.0212 (0.0212 to 0.0212) | 0.0109 (0.0109 to 0.0115) | 0.0514 (0.0513 to 0.0520) |
| Photo | Sampled, Storage, MutableSrgb | UNorm | 0.0217 (0.0216 to 0.0217) | 0.0109 (0.0109 to 0.0115) | 0.0517 (0.0514 to 0.0520) |
| Photo | Sampled, Storage, MutableSrgb | sRGB | 0.0231 (0.0230 to 0.0231) | 0.0109 (0.0109 to 0.0116) | 0.0535 (0.0528 to 0.0538) |
| Photo | Skia Ganesh | encoded | 0.0100 (0.0100 to 0.0111) | 0.0108 (0.0108 to 0.0113) | 0.0090 (0.0090 to 0.0099) |
| Noise | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0404 (0.0404 to 0.0404) | 0.0113 (0.0112 to 0.0116) | 0.0675 (0.0674 to 0.0676) |
| Noise | Sampled | UNorm | 0.0399 (0.0399 to 0.0400) | 0.0112 (0.0112 to 0.0117) | 0.0658 (0.0656 to 0.0664) |
| Noise | Sampled, Storage | UNorm | 0.0399 (0.0399 to 0.0400) | 0.0112 (0.0112 to 0.0118) | 0.0657 (0.0656 to 0.0659) |
| Noise | Sampled, MutableFormat | UNorm | 0.0399 (0.0399 to 0.0400) | 0.0112 (0.0112 to 0.0117) | 0.0657 (0.0656 to 0.0658) |
| Noise | Sampled, Storage, MutableFormat | UNorm | 0.0399 (0.0399 to 0.0399) | 0.0112 (0.0112 to 0.0117) | 0.0657 (0.0656 to 0.0658) |
| Noise | Sampled, Storage, MutableFormat | sRGB | 0.0404 (0.0404 to 0.0405) | 0.0113 (0.0113 to 0.0117) | 0.0674 (0.0674 to 0.0675) |
| Noise | Sampled, MutableSrgb | UNorm | 0.0399 (0.0399 to 0.0400) | 0.0113 (0.0112 to 0.0118) | 0.0657 (0.0656 to 0.0658) |
| Noise | Sampled, Storage, MutableSrgb | UNorm | 0.0399 (0.0399 to 0.0399) | 0.0112 (0.0112 to 0.0119) | 0.0657 (0.0657 to 0.0665) |
| Noise | Sampled, Storage, MutableSrgb | sRGB | 0.0404 (0.0404 to 0.0405) | 0.0113 (0.0112 to 0.0118) | 0.0675 (0.0674 to 0.0675) |
| Noise | Skia Ganesh | encoded | 0.0099 (0.0099 to 0.0108) | 0.0111 (0.0110 to 0.0114) | 0.0086 (0.0086 to 0.0099) |

At 2/3, Drawing gives level 1 a share of 8.5 %. Ganesh on noise fits a share of 11.0 % (RMS error 0.39 of 255 against separate draws of levels 0 and 1).
