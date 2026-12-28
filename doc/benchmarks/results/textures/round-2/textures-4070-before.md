# Textures on NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0

The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.5 %.
GPU ns per pixel of each further layer, 3072 x 2048, opacity 0.5. Median and range of 7 blocks.
All Drawing rows use texelFetch at 1:1 and textureLod for one level at 3x and two at 2/3, with manual filtering at the borders.
All application textures use the same staged RGBA8 bytes. UNorm reads the numbers directly. The sRGB views decode them as Bitmap does.
Storage also changes the layout from SHADER_READ_ONLY_OPTIMAL to GENERAL. Ganesh filters and blends encoded colors.

| Input | Image or texture usage | View | 1:1 | 3x | 2/3 |
|---|---|---|--:|--:|--:|
| Photo | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0163 (0.0163 to 0.0163) |
| Photo | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0177 (0.0177 to 0.0178) |
| Photo | Sampled, Storage | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0186 (0.0186 to 0.0187) |
| Photo | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0191 (0.0191 to 0.0191) |
| Photo | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0164 (0.0164 to 0.0165) |
| Photo | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0165 (0.0164 to 0.0165) |
| Photo | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0170 (0.0170 to 0.0171) |
| Photo | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0178 (0.0178 to 0.0178) |
| Photo | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0179 (0.0179 to 0.0180) |
| Photo | Skia Ganesh | encoded | 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0059 to 0.0059) | 0.0214 (0.0214 to 0.0215) |
| Noise | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0186 (0.0186 to 0.0186) |
| Noise | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0231 (0.0231 to 0.0231) |
| Noise | Sampled, Storage | UNorm | 0.0118 (0.0118 to 0.0119) | 0.0119 (0.0119 to 0.0119) | 0.0169 (0.0169 to 0.0173) |
| Noise | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0189 (0.0189 to 0.0194) |
| Noise | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0200 (0.0200 to 0.0200) |
| Noise | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0201 (0.0201 to 0.0202) |
| Noise | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0207 (0.0207 to 0.0207) |
| Noise | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0176 (0.0176 to 0.0180) |
| Noise | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0119 (0.0119 to 0.0119) | 0.0176 (0.0176 to 0.0176) |
| Noise | Skia Ganesh | encoded | 0.0066 (0.0066 to 0.0066) | 0.0062 (0.0062 to 0.0062) | 0.0273 (0.0273 to 0.0273) |

At 2/3, Drawing gives level 1 a share of 8.5 %. Ganesh on noise fits a share of 11.4 % (RMS error 0.41 of 255 against separate draws of levels 0 and 1).
