# Windows Release renderer tests — round 2

Tests of `XenoAtom.Drawing.Vulkan.Tests` on both discrete GPUs (Ryzen 9 9950X, Windows x64). The integrated Radeon (GPU 1) was excluded throughout via `XENOATOM_DRAWING_GPU`.

Both discrete adapters were verified beforehand with `dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- sampler`:
- GPU 0: **NVIDIA GeForce RTX 4070**, driver NVIDIA 610.88
- GPU 2: **AMD Radeon RX 7600 XT**, driver AMD proprietary driver 2026.04.17 (LLPC)

## Summary totals

| Build / commit | Runtime mode | GPU | Total | Passed | Failed | Skipped | Wall time |
| :--- | :--- | :--- | --: | --: | --: | --: | --: |
| Base `340aabe4` (Mac repairs) | `default` | 0 · RTX 4070 | 2,549 | 2,534 | 15 | 0 | 17.32 min |
| Base `340aabe4` (Mac repairs) | `default` | 2 · RX 7600 XT | 2,549 | 2,547 | 2 | 0 | 16.56 min |
| `2dbbe052` + Part 1 fixes | `default` | 0 · RTX 4070 | 2,552 | 2,546 | 6 | 0 | 21.63 min |
| `2dbbe052` + Part 1 fixes | `default` | 2 · RX 7600 XT | 2,552 | 2,550 | 2 | 0 | 19.92 min |
| `2dbbe052` + Part 1 fixes | `DOTNET_EnableAVX2=0` | 0 · RTX 4070 | 2,552 | 2,546 | 6 | 0 | 20.87 min |

## Results on base `340aabe4`

### Repaired groups that passed on both GPUs

- **Almost opaque colors on AMD (`SourceOver.glsl`)**: All six partial-frame and pair tests (`LargeAreas_AreAsInACompleteFrame`, `RareShapes_AreAsInACompleteFrame`, `Pairs1`, `Pairs3`, `Pairs4`, `Pairs5`) passed on RX 7600 XT (and RTX 4070).
- **Same `fma` across pipelines**: `SpecializedAreas_KeepTheBytesOfTheShapePipeline`, `PartialShadows_KeepTheSameLightWithSubpixelText`, and all `*AsInACompleteFrame` tests passed on both GPUs.
- **Ties between two pixels of an image**: `TheFirstImageLevel_KeepsAHalfStepAtAnOddWidth`, `TheFiltersPhoto_KeepsTheNearerShare`, and `AnExactHalfScale_SeparatesTheTwoSidesOfATie` passed on both GPUs.

### Failures on base `340aabe4`

#### GPU 2 · AMD Radeon RX 7600 XT (2 failed, 2,547 passed)

Only the exact quotient sweep test failed (both depth modes):

- `ASweep_HasOneColorAlongAStop (Gpu)`
- `ASweep_HasOneColorAlongAStop (GpuWithDepth)`

Exact assertion on both GPUs (left unchanged in shader and test as instructed, since Vulkan allows 2.5 ULP division error):

```text
Assert.AreEqual(pixels[43], pixels[^1])
expected: <-1.4710455E-15, 1, 1.110223E-16, 1>
actual:   <1, 2.6714742E-16, 2.7755576E-17, 1>
```

At the stop boundary, pixel 43 evaluates to green (`~<0, 1, 0, 1>`) while the final pixel evaluates to red (`~<1, 0, 0, 1>`), a full stop jump caused by floating-point quotient rounding across the discontinuity.

#### GPU 0 · NVIDIA GeForce RTX 4070 (15 failed, 2,534 passed)

1. **Exact sweep quotient (2):** `ASweep_HasOneColorAlongAStop (Gpu)`, `(GpuWithDepth)` — identical stop jump as RX 7600 XT above.
2. **Expected open texture-unit tests (8 — the 7 expected plus the second depth mode of `OpenLayersInAnyClip`):**
   - `RandomImages_LookTheSame (Linear)`, `(EncodedSrgb)`
   - `NineParts_HaveTheirColors (Gpu)`, `(GpuWithDepth)`
   - `OpenLayersInAnyClip_AreTheSameInEachRenderer (Gpu,EncodedSrgb,0)`, `(GpuWithDepth,EncodedSrgb,0)`
   - `Image_IsTheSameWithoutAGpu`
   - `AtExactHalves_OneLevelIsAsGoodAsTwo (Gpu)`
3. **Additional RTX 4070 failures diagnosed and fixed in Part 1 (5):**
   - `ASampleOnACircle_CountsInTheIntersection (Gpu)`, `(GpuWithDepth)` — hardware reciprocal in circle division dropped sample `(5, 12)` on radius 13.
   - `DisplayP3_BecomesSrgb (R8_G8_B8_A8_UNorm,EncodedSrgb)` — RTX 4070 rounded `4.529` UNORM steps down to `4` (transition near `4.545`, versus `4.502` on RX 7600 XT), permitted by Vulkan fixed-point conversion rules (`fundamentals-fixedconv`).
   - `Images_HaveTheirColors (Gpu)`, `(GpuWithDepth)` — Display P3 matrix amplified sRGB texel rounding, and hardware linear filtering on RTX 4070 dropped small texel shares (e.g., expected `0.001861572265625`, got `0`) when one weight exceeded 3/4 under enlargement or pixelated edges.

## Part 1 fixes and revalidation on `2dbbe052`

Applied in five files (`ShapeColor.glsl`, `Image.glsl`, `ClipRenderingTests.cs`, `ExactImage.cs`, `ImageRenderingTests.cs`):

1. **Rounded-rect circle clip (`ShapeColor.glsl`, `ClipRenderingTests.cs`)**: Near the circle boundary, refine the 4-wide quotient with an FMA remainder step (`fma(-corner, divisor, d)`, `fma(r, scale, corner)`). A scalar loop cost 7–9% on RTX 4070 and was rejected; the 4-wide branch keeps performance flat and adds a boundary outside-shift regression test.
2. **Display P3 UNORM rounding & measured source texels (`ImageRenderingTests.cs`, `ExactImage.cs`)**: When `IsUnorm8` misses by `< 1` step in `EncodedSrgb`, verify the device produces the exact same UNORM byte for an independent solid gray without textures or P3 matrices. For filtered `Rgba8DisplayP3`, evaluate the reference filter from independently verified device texels.
3. **Enlarged / pixelated / Display P3 linear filtering (`Image.glsl`, `ImageRenderingTests.cs`)**: Use explicit 4-texel reads for `DisplayP3`, pixelated filtering, and images whose inverse transform footprint has `min(footprint.x, footprint.y) < 0.25` (a quarter texel spanning a full output pixel). A per-pixel weight fallback regressed enlarged images by 31–67% and was rejected; the per-image footprint condition eliminated the enlarged-image penalty and also resolved `NineParts_HaveTheirColors` (×2) and `OpenLayersInAnyClip_AreTheSameInEachRenderer` (×2) on RTX 4070, leaving only 4 open texture-unit failures plus the 2 sweep tests. Added regression test `EnlargingAnImage_KeepsTheShareOfOneBrightPixel` (Cpu, Gpu, GpuWithDepth).

### Remaining failures after Part 1 fixes

- **GPU 2 · RX 7600 XT (2 / 2,552 failed):**
  - `ASweep_HasOneColorAlongAStop (Gpu)`, `(GpuWithDepth)` (leave as-is)
- **GPU 0 · RTX 4070 (6 / 2,552 failed, identical in `default` and `DOTNET_EnableAVX2=0`):**
  - `ASweep_HasOneColorAlongAStop (Gpu)`, `(GpuWithDepth)` (leave as-is)
  - `RandomImages_LookTheSame (Linear)`, `(EncodedSrgb)` (open NVIDIA texture unit — Part 2.3)
  - `Image_IsTheSameWithoutAGpu` (open NVIDIA texture unit — Part 2.3)
  - `AtExactHalves_OneLevelIsAsGoodAsTwo (Gpu)` (open NVIDIA texture unit — Part 2.3)

### 4-round paired GPU timing check for Part 1 shader fixes

Compared `340aabe4` against the 5-file Part 1 fix across 4 alternating rounds (`paints --time` and `scenes --gpu`) on both discrete GPUs:
- Protected scenes (`Dashboard`, `Moving shapes`, `Map`, `Icons`, `Board`) showed no regression on either card (0.00% median on RTX 4070; −1.05% to −6.50% or 0.00% on RX 7600 XT).
- Enlarged-3× image penalty dropped from +31–61% (per-pixel fallback) to 0% (RTX linear) / +3.8–5.1% (RTX sRGB / no-depth) / +1.8% (RX).
- Notable scene costs: `Mixed, often a rare thing` +4.83% on RX 7600 XT; `Web tables` (no depth) +6.33% on RTX 4070.
