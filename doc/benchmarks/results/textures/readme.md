# Part 2.2 — Texture usage and view format comparison (`textures.ps1`)

Measured twice from clean base `340aabe4` against `XenoAtom.Graphics` `origin/windows-round-2` (`b181bc6`, adding `TextureUsage.MutableSrgb`) on AMD Radeon RX 7600 XT and NVIDIA GeForce RTX 4070.

## Conclusion

**Neither `MutableFormat` nor `Storage` is the reason RX 7600 XT reads images slowly:** `MutableSrgb` did not speed up `Bitmap` (`0.0230` vs `0.0230` ns/px at 1:1; `0.0533` vs `0.0534` ns/px at 2/3 on Photo), and even read-only `Sampled` UNorm (`0.0212` at 1:1, `0.0518` at 2/3 on Photo; `0.0399` at 1:1, `0.0658` at 2/3 on Noise) remains 2.1×–7.6× slower than Skia Ganesh (`0.0100`/`0.0090` on Photo, `0.0099`/`0.0087` on Noise), while 3× matches Ganesh (`0.0109` vs `0.0108`). The difference comes from what both renderers do per pixel rather than the texture usage flags.

## Summary medians (ns/px of each further layer, 3072×2048, opacity 0.5, rounds 1 / 2)

| GPU | Input | Variant | 1:1 | 3× | 2/3 |
| :--- | :--- | :--- | --: | --: | --: |
| RX 7600 XT | Photo | `Bitmap (Sampled, Storage, MutableFormat)` sRGB (`before`) | 0.0230 / 0.0230 | 0.0109 / 0.0109 | 0.0533 / 0.0533 |
| RX 7600 XT | Photo | `Bitmap (Sampled, Storage, MutableSrgb)` sRGB (`after`) | 0.0230 / 0.0230 | 0.0109 / 0.0110 | 0.0533 / 0.0534 |
| RX 7600 XT | Photo | `Sampled` UNorm (read-only) | 0.0212 / 0.0212 | 0.0109 / 0.0109 | 0.0518 / 0.0520 |
| RX 7600 XT | Photo | Skia Ganesh (encoded) | 0.0100 / 0.0101 | 0.0108 / 0.0109 | 0.0090 / 0.0091 |
| RX 7600 XT | Noise | `Bitmap` sRGB (`before` / `after`) | 0.0404 / 0.0404 | 0.0113 / 0.0112 | 0.0675 / 0.0675 |
| RX 7600 XT | Noise | `Sampled` UNorm (read-only) | 0.0399 / 0.0399 | 0.0112 / 0.0111 | 0.0658 / 0.0658 |
| RX 7600 XT | Noise | Skia Ganesh (encoded) | 0.0099 / 0.0099 | 0.0111 / 0.0110 | 0.0086 / 0.0087 |
| RTX 4070 | Photo | `Bitmap (MutableFormat)` / `Bitmap (MutableSrgb)` | 0.0118 / 0.0118 | 0.0118 / 0.0118 | 0.0163 / 0.0162 |
| RTX 4070 | Photo | Skia Ganesh (encoded) | 0.0059 / 0.0059 | 0.0059 / 0.0059 | 0.0214 / 0.0218 |
