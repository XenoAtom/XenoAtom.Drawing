# Part 2.3 — Sampler, blend, image tests, and repair costs

Measured from clean base `340aabe4` (`after`), `dbe3c32f` (`before`), and `340aabe4` + `image-texels.patch` (`texels`) on Ryzen 9 9950X with RTX 4070 (GPU 0) and RX 7600 XT (GPU 2). All 24 timing files reported steady clocks.

## 1. Texture unit filtering (`sampler-0.txt`, `sampler-2.txt`)

- **RTX 4070 (GPU 0):**
  - `R8_G8_B8_A8_UNorm_SRgb`: max absolute error **`0.007993`** (`0.913%` of brightest — ~66× larger than Apple M4 Pro's `0.00012`). Drops dark pixels beside bright ones heavily: `[19,248,17,242]` at `x=1, y=94` gives `0.003662` vs reference `0.009760`; `[0,255,0,0]` at `x=2, y=195` gives **`0`** vs reference `0.001862`.
  - `R8_G8_B8_A8_UNorm`: max absolute error **`0.000988`** (`0.109%` of brightest); `[0,255,0,0]` at `x=2, y=195` still gives **`0`**.
  - `R16_G16_B16_A16_Float`: max absolute error **`0.001217`** (`0.136%` of brightest); `[0,255,0,0]` at `x=2, y=195` still gives **`0`**.
- **RX 7600 XT (GPU 2):**
  - `R8_G8_B8_A8_UNorm_SRgb`: max absolute error **`0.000471`** (17× smaller than RTX 4070); `[0,255,0,0]` at `x=2, y=195` is exact (`0.00186157`).
  - `R8_G8_B8_A8_UNorm`: max absolute error **`3.58e-7`** (near exact).
  - `R16_G16_B16_A16_Float`: max absolute error **`0.000426`**.

This confirms NVIDIA's texture unit loses small linear-light shares across all three formats (and loses up to ~0.8% in `UNorm_SRgb`).

## 2. Almost-opaque blending (`blend-0.txt`, `blend-2.txt`)

- On **both** GPUs, all three triangle shapes (full, half of a 2×2 group, split on a diagonal) produced identical results for every format and residual.
- **RTX 4070:** In `R8_G8_B8_A8_UNorm_SRgb`, residuals `0.25`, `0.45`, and `0.55` all stayed at `5..5` (`0/4` kept white); only `0.90` jumped to `18..18` (`4/4`). In `UNorm` / `R10G10B10A2_UNorm`, `0.25` and `0.45` stayed `0`, while `0.55` and `0.90` became `1`.
- **RX 7600 XT:** In `R8_G8_B8_A8_UNorm_SRgb`, all four residuals kept white (`10, 11, 13, 17`, `4/4`). In `R8_G8_B8_A8_UNorm`, `0.25` dropped to `0` (`0/4`), while `0.45`, `0.55`, and `0.90` all kept `1` (`4/4`).

## 3. Open filtered-image tests (`images-*-*.txt`)

| GPU | `after` (`340aabe4`) | `texels` (`+ image-texels.patch`) |
| :--- | :--- | :--- |
| 0 · RTX 4070 | 4 / 12 passed (8 failed) | **12 / 13 passed (1 failed)** |
| 2 · RX 7600 XT | 12 / 12 passed | **13 / 13 passed** |

On RTX 4070, `image-texels.patch` fixed `RandomImages_LookTheSame` (×2), `NineParts_HaveTheirColors` (×2), `OpenLayersInAnyClip` (×2), `AtExactHalves_OneLevelIsAsGoodAsTwo` (×2), and `LinearFilter_KeepsSmallShares`. Only **`Image_IsTheSameWithoutAGpu`** still failed (`Scene 2: pixel 10, 38 is 25 instead of 28`, diff `3` vs limit `2`), proving the texture unit is not its sole cause.

## 4. Repair costs (`before` → `after`, median of 2 alternating rounds)

### RTX 4070 (GPU 0)

No scenes were > 3% slower (142 items were > 3% faster, including `Web tables` no-depth −27.8% and `Cut pictures` −15.8%). Paints > 3% slower (excluding 1-digit `0.0005`→`0.0006` / `0.0014`→`0.0015` quantization):

- `Alpha 0.5: two circles, 8 stops` (sRGB numbers): +8.82% further, +3.89% first
- `Opaque: two circles, 8 stops` (sRGB numbers): +8.82% further, +3.35% first
- `Alpha 0.5: radial, 8 stops` (sRGB numbers): +4.82% further, +3.95% first
- `Alpha 0.5: sweep, 8 stops` (sRGB numbers): +4.32% further, +3.85% first

### RX 7600 XT (GPU 2)

87 items were > 3% faster (`Shadows` −9.9%, `Mixed, often a rare thing` −10.1%, `Editor` −18.4%, `Web tables/shop/article` no-depth −13% to −14%). Note that round 2 of `after` on RX 7600 XT showed a clock-step jump on several short scenes (`Icons` `0.075`/`0.192`, `Dashboard` `0.144`/`0.235`, `List` `0.183`/`0.265`, `Map` `0.291`/`0.418`). Consistent > 3% slowdowns across both rounds:

- **Paints:** `Alpha 0.5: radial, 8 stops` sRGB (+13.52% further, +11.15% first), `Alpha 0.5: sweep, 8 stops` sRGB (+10.74% further, +6.58% first), `Alpha 0.5: linear, 2 colors` sRGB across spaces (+4.23% to +8.76%), `Alpha 0.5: linear, 8 stops` sRGB (+4.24% to +4.74%), `Alpha 0.5: linear, 256 stops` sRGB (+3.12% to +4.86%), `Alpha 0.5: linear, 2 colors, Linear` (+4.42% to +5.42%), `Opaque: image, enlarged 3 times` sRGB further (+3.95%), `Opaque: image, reduced to 2/3` first (+3.26%).
- **Scenes (consistent across both rounds):** `Mixed shapes` (+14.01% default, +19.16% no depth, +7.31% all changed), `Small groups` (+12.45% default, +12.10% no depth, +6.17% all changed), `Mixed, repeated ground` (+8.83% default, +11.42% no depth, +4.79% all changed), `Fading rows` (+9.98% default, +6.99% no depth, +7.17% all changed), `Moving shapes` no depth (+14.66%), `Page` all changed (+6.91%), `Mixed, clip by a path` no depth (+5.80%). (Short scenes with bimodal round-2 jumps: `Icons` +52.7%, `Dashboard` +32.9%, `List` +15.1%, `Map` +11.9%, `Web tables` +5.6%, `Soft icons` all changed +5.9%.)

## 5. Cost of `image-texels.patch` (`after` → `texels`, median of 2 alternating rounds)

### RTX 4070 (GPU 0) — > 3% slower

- **Filtered images (consistent across both rounds):**
  - `Alpha 0.5: image, reduced to 2/3`: +30.46% further, +26.68% sRGB further, +8.52% sRGB first, +5.17% no-depth further
  - `Opaque: image, reduced to 2/3`: +7.90% sRGB first
  - `Alpha 0.5: image, enlarged 3 times`: +18.32% sRGB further, +14.00% sRGB first
  - `Opaque: image, enlarged 3 times`: +15.48% sRGB first, +14.35% first, +14.14% no-depth further, +11.54% no-depth first
- **Other paints / scenes (round-1 only or quantization):** `Web shop` +4.10% (`0.183, 0.183` → `0.198, 0.183`), `Alpha 0.5: image, with its own size` (+7.38% no-depth first, +4.42% sRGB first), several `linear, 2 colors` first-pass entries (+3.38% to +6.56% in one round).

### RX 7600 XT (GPU 2) — > 3% slower

- **Enlarged images (consistent across both rounds):**
  - `Alpha 0.5: image, enlarged 3 times`: +32.11% sRGB further, +21.34% sRGB first, +8.15% further, +6.25% no-depth further, +5.09% no-depth first, +5.04% first
  - `Opaque: image, enlarged 3 times`: +9.91% no-depth first, +7.66% no-depth further
- **Other paints:** `Opaque: two circles, 8 stops` first (+3.85%), `Alpha 0.5: sweep, 8 stops` sRGB first (+3.49%).
- **Scenes:** `Web article` (+5.78% no depth, +4.32% default), `Web shop` (+11.99%, `0.341, 0.363` → `0.419, 0.367`), `Moving shapes` all changed (+6.34%), `Mixed, often a rare thing` no depth (+3.24%), `Nested layers` (+4.36%, round 2 only), plus bimodal short-scene steps (`Page` +33.5% to +50.7%, `Icons` +7.3%).
