# Textures on NVIDIA GeForce RTX 4070, a GPU with memory of its own, driver NVIDIA 610.88, Vulkan 1.4.341.0

The clock of the GPU was steady with 5 ms of work before each frame: 4 times as much changes a further layer by 0.0 %.
GPU ns per pixel of each further layer, 3072 x 2048, opacity 0.5. Median and range of 7 blocks.
All Drawing rows use texelFetch at 1:1 and textureLod for one level at 3x and two at 2/3, with manual filtering at the borders.
All application textures use the same staged RGBA8 bytes. UNorm reads the numbers directly. The sRGB views decode them as Bitmap does.
Storage also changes the layout from SHADER_READ_ONLY_OPTIMAL to GENERAL. Ganesh filters and blends encoded colors.

| Input | Image or texture usage | View | 1:1 | 3x | 2/3 |
|---|---|---|--:|--:|--:|
| Photo | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0162 (0.0162 to 0.0163) |
| Photo | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0164 (0.0164 to 0.0165) |
| Photo | Sampled, Storage | UNorm | 0.0118 (0.0117 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0179 (0.0179 to 0.0179) |
| Photo | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0177 (0.0177 to 0.0177) |
| Photo | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0189 (0.0189 to 0.0189) |
| Photo | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0191 (0.0191 to 0.0191) |
| Photo | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0191 (0.0191 to 0.0192) |
| Photo | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0164 (0.0164 to 0.0164) |
| Photo | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0164 (0.0164 to 0.0164) |
| Photo | Skia Ganesh | encoded | 0.0059 (0.0059 to 0.0059) | 0.0059 (0.0059 to 0.0059) | 0.0219 (0.0219 to 0.0220) |
| Noise | Bitmap (Sampled, Storage, MutableFormat) | sRGB | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0217 (0.0217 to 0.0218) |
| Noise | Sampled | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0197 (0.0197 to 0.0197) |
| Noise | Sampled, Storage | UNorm | 0.0118 (0.0118 to 0.0119) | 0.0118 (0.0118 to 0.0119) | 0.0184 (0.0184 to 0.0184) |
| Noise | Sampled, MutableFormat | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0118) | 0.0182 (0.0182 to 0.0188) |
| Noise | Sampled, Storage, MutableFormat | UNorm | 0.0118 (0.0117 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0200 (0.0199 to 0.0200) |
| Noise | Sampled, Storage, MutableFormat | sRGB | 0.0118 (0.0117 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0201 (0.0201 to 0.0201) |
| Noise | Sampled, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0196 (0.0196 to 0.0197) |
| Noise | Sampled, Storage, MutableSrgb | UNorm | 0.0118 (0.0118 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0217 (0.0217 to 0.0220) |
| Noise | Sampled, Storage, MutableSrgb | sRGB | 0.0118 (0.0117 to 0.0118) | 0.0118 (0.0118 to 0.0119) | 0.0218 (0.0218 to 0.0219) |
| Noise | Skia Ganesh | encoded | 0.0066 (0.0066 to 0.0066) | 0.0062 (0.0062 to 0.0062) | 0.0271 (0.0271 to 0.0271) |

At 2/3, Drawing gives level 1 a share of 8.5 %. Ganesh on noise fits a share of 11.4 % (RMS error 0.41 of 255 against separate draws of levels 0 and 1).
