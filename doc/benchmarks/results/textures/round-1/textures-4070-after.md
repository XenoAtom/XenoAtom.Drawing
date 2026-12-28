# Textures on NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0

The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.
GPU ns per pixel of each further layer, 3072 x 2048, opacity 0.5. Median and range of 7 blocks.
All Drawing rows use texelFetch at 1:1 and textureLod for one level at 3x and two at 2/3, with manual filtering at the borders.
All application textures use the same staged RGBA8 bytes. UNorm reads the numbers directly. The sRGB views decode them as Bitmap does.
Storage also changes the layout from SHADER_READ_ONLY_OPTIMAL to GENERAL. Ganesh filters and blends encoded colors.

| Input | Image or texture usage | View | 1:1 | 3x | 2/3 |
|---|---|---|--:|--:|--:|
| Photo | Bitmap (Sampled, Storage, MutableSrgb) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0163 (0.0163 to 0.0164) |
| Photo | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0174 (0.0174 to 0.0174) |
| Photo | Sampled, Storage | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0171 (0.0171 to 0.0171) |
| Photo | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0163 (0.0163 to 0.0163) |
| Photo | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0202 (0.0202 to 0.0202) |
| Photo | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0205 (0.0204 to 0.0205) |
| Photo | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0184 (0.0184 to 0.0184) |
| Photo | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0181 (0.0181 to 0.0182) |
| Photo | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0183 (0.0182 to 0.0183) |
| Photo | Skia Ganesh | encoded | 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0059 to 0.0060) | 0.0210 (0.0209 to 0.0211) |
| Noise | Bitmap (Sampled, Storage, MutableSrgb) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0200 (0.0200 to 0.0200) |
| Noise | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0212 (0.0212 to 0.0213) |
| Noise | Sampled, Storage | UNorm | 0.0118 (0.0118 to 0.0119) | 0.0119 (0.0119 to 0.0119) | 0.0230 (0.0230 to 0.0230) |
| Noise | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0168 (0.0168 to 0.0174) |
| Noise | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0180 (0.0180 to 0.0181) |
| Noise | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0181 (0.0181 to 0.0181) |
| Noise | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0195 (0.0194 to 0.0198) |
| Noise | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0211 (0.0211 to 0.0214) |
| Noise | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0213 (0.0212 to 0.0213) |
| Noise | Skia Ganesh | encoded | 0.0063 (0.0063 to 0.0063) | 0.0062 (0.0062 to 0.0062) | 0.0288 (0.0288 to 0.0288) |

At 2/3, Drawing gives level 1 a share of 8.5 %. Ganesh on noise fits a share of 11.4 % (RMS error 0.41 of 255 against separate draws of levels 0 and 1).
