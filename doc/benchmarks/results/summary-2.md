# Windows Round 2 Summary

Tested and measured on Windows x64 (AMD Ryzen 9 9950X) across both discrete GPUs, excluding the integrated Radeon (GPU 1) throughout via `XENOATOM_DRAWING_GPU`:
- **GPU 0:** NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
- **GPU 2:** AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)

All detailed logs and tables are pushed to `origin/windows-results-2`:
- `doc/benchmarks/results/tests-2.md`
- `doc/benchmarks/results/graphics.md`
- `doc/benchmarks/results/textures/readme.md` (8 texture study files + `rx-layers-r1.md`, `rx-layers-r2.md`)
- `doc/benchmarks/results/repairs/readme.md` (32 probe, test, and timing files)
- `doc/benchmarks/results/mac-checks.md`

---

## 1. Test totals and CI

### `XenoAtom.Drawing` renderer and full-suite totals

| Stage / commit | Scope / mode | GPU | Total | Passed | Failed | Skipped |
| :--- | :--- | :--- | --: | --: | --: | --: |
| Base `340aabe4` | `Vulkan.Tests` (`default`) | 0 · RTX 4070 | 2,549 | 2,534 | 15 | 0 |
| Base `340aabe4` | `Vulkan.Tests` (`default`) | 2 · RX 7600 XT | 2,549 | 2,547 | 2 | 0 |
| `2dbbe052` + Part 1 fixes (`69f321ca`) | `Vulkan.Tests` (`default`) | 0 · RTX 4070 | 2,552 | 2,546 | 6 | 0 |
| `2dbbe052` + Part 1 fixes (`69f321ca`) | `Vulkan.Tests` (`DOTNET_EnableAVX2=0`) | 0 · RTX 4070 | 2,552 | 2,546 | 6 | 0 |
| `2dbbe052` + Part 1 fixes (`69f321ca`) | `Vulkan.Tests` (`default`) | 2 · RX 7600 XT | 2,552 | 2,550 | 2 | 0 |
| `dbc1d684` (post-Mac sweep & image fixes) | 7 targeted sweep & image tests | 0 · RTX 4070 | 22 | 22 | 0 | 0 |
| `dbc1d684` (post-Mac sweep & image fixes) | 7 targeted sweep & image tests | 2 · RX 7600 XT | 22 | 22 | 0 | 0 |
| Final `cab9e5d9` (`main` & `windows-x64-2`) | 6 non-Vulkan test projects | CPU | 3,514 | 3,509 | 0 | 5 |
| Final `cab9e5d9` (`main` & `windows-x64-2`) | `Vulkan.Tests` (`default`) | 0 · RTX 4070 | 2,565 | 2,564 | 1\* | 0 |
| Final `cab9e5d9` (`main` & `windows-x64-2`) | `Vulkan.Tests` (`default`) | 2 · RX 7600 XT | 2,565 | 2,564 | 1\* | 0 |

\* On `cab9e5d9`, zero GPU or rendering tests failed on either discrete card. The lone local failure on both GPUs (`TwelveChangingPictureImages_150Frames_AllocatesNothingAndKeepsLayerTargets`) reported `The second one: 0` (zero steady-state managed allocations) and exited `GC.TryStartNoGCRegion(32 MB)` due to host physical-memory pressure (`0.03 GB` free RAM).

Non-Vulkan breakdown at `cab9e5d9` (Release build: 0 warnings, 0 errors):
- `XenoAtom.Drawing.Primitives.Tests`: 617 / 617 passed
- `XenoAtom.Drawing.Text.Tests`: 825 / 830 passed (5 skipped)
- `XenoAtom.Drawing.Text.Words.Tests`: 31 / 31 passed
- `XenoAtom.Drawing.Tests`: 1,788 / 1,788 passed (plus targeted Oklch and WebP tests passed across `default`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableHWIntrinsic=0`, and `DOTNET_TieredCompilation=0`)
- `XenoAtom.Drawing.Processes.Tests`: 44 / 44 passed
- `XenoAtom.Drawing.Docs.Tests`: 204 / 204 passed

### GitHub Actions CI at `cab9e5d9`

- `ci` (`main`, run `52390701086`): **success** (Linux x64, Linux ARM64, Windows x64, macOS ARM64, SIMD and no-SIMD matrices, Lavapipe Vulkan, NativeAOT gallery, and pack).
- `ci` (`windows-x64-2`, run `52390700995`): **success**.
- `docs` (`windows-x64-2`, run `52390701091`): **success**.

---

## 2. Part 2 checks and Mac pre-1.4.0 questions

### 2.1 `XenoAtom.Graphics` (`graphics.md`, `mac-checks.md`)

- Added real held-key contention and rollback tests (`D3D11_KeyedMutex_HeldKey_TimesOutAndCanBeRetried`, `D3D11_KeyedMutex_FailedSubmission_ReturnsPreviouslyAcquiredKeys`) and fixed 3 Windows issues on `XenoAtom.Graphics` branch `windows-fixes` (`1e3b4de`):
  1. Isolated keyed-mutex acquires into per-key empty `vkQueueSubmit2` batches with `UndoKeyedAcquires` rollback so `VK_TIMEOUT` does not leave Vulkan Validation Layers 1.4.304 tracking unexecuted commands or timeline signals.
  2. Updated both D3D11 shared NV12 sampling tests from `64×64` to `64×1024` as an NVIDIA 610.88 driver workaround (D3D11 readback matched at `64×64`, while NVIDIA Vulkan plane-1 chroma mismatched until `64×1024`).
  3. Changed `0.5f` (`127.5` UNORM tie) swapchain clear tests to `128 / 255f`.
- Verified clean `XenoAtom.Graphics` `origin/main` (`3df235f`, after removing `TextureUsage.MutableSrgb`): **973 / 973** passed (`11` Linux/macOS skipped) in `XenoAtom.Graphics.Tests` and **31 / 31** passed (`16` Linux skipped) in `XenoAtom.Graphics.Swapchain.Tests`. All 5 `D3D11InteropTests`, all 4 `PlanarTextureTests`, and `SurfaceSwapchain_PresentTiming_TracksPresentIdAndDoesNotAllocateInSteadyState` passed without skips.

### 2.2 Texture usage flags and RX 7600 XT 1:1 image layers (`textures/readme.md`, `mac-checks.md`)

- **Texture flags do not explain RX 7600 XT's slow image reads:** `TextureUsage.MutableSrgb` gave zero gain (`0.0230` vs `0.0230` ns/px at 1:1; `0.0533` vs `0.0534` ns/px at 2/3 on Photo), and read-only `Sampled` UNorm (`0.0212`/`0.0518` Photo; `0.0399`/`0.0658` Noise) remained 2.1×–7.6× slower than Skia Ganesh (`0.0100`/`0.0090` Photo; `0.0099`/`0.0087` Noise), while 3× enlargement matched Ganesh (`0.0109` vs `0.0108`).
- **RX 7600 XT 1:1 layer probe (`2/4/8/16` layers, `3072×2048` vs `768×512`, 1 draw vs N draws):**
  - **1 draw vs N draws changes nothing:** `0.0236` vs `0.0236` ns/px (Photo) and `0.0437` vs `0.0437` ns/px (Noise) at 16 layers on `3072×2048`.
  - **Shrinking the target to `768×512` removes most of the gap:** 3 MiB source + target fits inside RX 7600 XT's 32 MiB Infinity Cache, dropping Photo from `0.024–0.027` to `0.013` ns/px and Noise from `0.044–0.050` to `0.014` ns/px (at 2–8 layers).
  - **Why Ganesh stays near `0.010` ns/px on `3072×2048`:** Ganesh's first layer costs the same as Drawing (`0.0257` vs `0.0258` at 1:1; `0.0567` vs `0.0592` at 2/3), while `T(2) - T(1) ≈ 0.0003–0.0007` ns/px — indicating AMD hardware Primitive Batch Binning keeps tile-level cache reuse across overlapping layers for Ganesh/Graphite, whereas Drawing streams the 48 MiB working set from 288 GB/s VRAM (`12 B/px / 288 GB/s = 0.0417` ns/px).

### 2.3 Sampler, blend, image tests, and repair costs (`repairs/readme.md`)

- **Sampler precision:** RTX 4070 `R8_G8_B8_A8_UNorm_SRgb` max error is `0.007993` (`0.913%` of brightest) and drops `[0,255,0,0]` at `(2, 195)` to `0` across sRGB, UNorm, and FP16; RX 7600 XT max error is `0.000471` (UNorm `3.58e-7`).
- **Blend:** All three triangle shapes produced identical results on both GPUs for every format and residual.
- **`image-texels.patch`:** Fixed 12 / 13 filtered-image tests on RTX 4070 (leaving `Image_IsTheSameWithoutAGpu` off by 3 vs 2, later resolved on `main` by `01655b8e`), at a cost of +26–30% on 2/3 reduced images (RTX) and +11–32% on 3× enlarged images (RTX/RX).

---

## 3. Part 3 optimizations kept and pushed to `main` & `windows-x64-2`

All three kept improvements are bit-exact, zero-allocation in steady state, and verified on both discrete GPUs and CI:

| Commit | Topic | Measured speedup (alternating A/B) | Control / regression check & JIT note |
| :--- | :--- | :--- | :--- |
| `d2665174` | **Gamut-fitted Oklch gradient subdivision sample reuse** (`GradientPieces.cs`, `GradientWay.cs`, `GradientPiecesTests.cs`) | `WithGamut \| Oklch \| Linear`: `738.7 → 566.8 µs` (**−23.3%**); `EncodedSrgb`: `793.2 → 660.3 µs` (**−16.8%**) | `WithoutGamut \| Oklch \| Linear` unchanged (`6.49 → 6.50 µs`); x64 JIT (`TieredCompilation=0`): `GradientWay:GetColors` `621 → 711 B`, `GetColor` `766 B`; stack `ReadOnlySpan<Sample>`, 0 extra allocations |
| `cd77fab9` | **Lossless WebP constant-alpha literal fast path** (`Vp8LCodes.cs`, `Vp8LPixels.cs`, `Vp8LBuilder.cs`, `WebPTests.cs`) | `DecodePhotoWebP`: `37.03 → 33.50 ms` (**−9.5% median / −6.5% mean**, winning all 3 pairs) | Ratio vs Skia/`libwebp`: `1.07 → 0.87` (faster than `libwebp` in all 3 rounds); identical `19,138.86 KB` allocation; x64 JIT `Vp8LPixels:Read` `3,036 → 3,044 B` (+8 B, single zero-mask check) |
| `cab9e5d9` | **`Shadow.glsl` full-row reuse at `end == 0`** (`Shadow.glsl`, `ShadowRenderingTests.cs`) | RTX 4070 `Shadows` GPU: `0.259 → 0.243 ms` (**−6.0%**, no-depth **−5.6%**); RX 7600 XT: `0.463 → 0.421 ms` (**−9.1%** steady r2; **−6.7%** across 3-round paired run, no-depth **−4.8% to −6.5%**) | 2-round alternating `paints --time` (all 44 rows) and all 28 `scenes --gpu` on both GPUs: zero regressions; `ShadowRenderingTests` 37/37 on both GPUs |

*(Shadows CPU pipeline batching was also independently prototyped and measured at −41.7% on RTX 4070 and −42.5% on RX 7600 XT, and was superseded by `52107306` already landed on `main`.)*

---

## 4. Part 3 candidates tested and rejected (or diagnostic only)

- **`Filter.glsl` 4× slanted-blur unroll:** Bit-exact (`152/152` tests pass on both GPUs), but RTX 4070 was flat (`1.731 → 1.734 ms`, +0.2%) and RX 7600 XT regressed (**+4.4% slower**, `3.154 → 3.293 ms`) due to register pressure. Rejected.
- **GIF `DrawRow` `Vector128.EqualsAll` transparent-run skip:** Byte-exact (`21/21` across all 4 `.NET` modes), but `PlayWindowGif` was noisy without a reliable gain and `PlayPhotoGif` regressed **+3–6%** (`3,854–4,249 → 4,379–4,424 µs`). Rejected.
- **`Nested layers` RGBA8 intermediate pages (diagnostic only):** Cuts RTX 4070 `0.748 → 0.412 ms` (`0.383 ms` sRGB, matching Graphite `0.380 ms`) and RX 7600 XT `0.796 → 0.630 ms` (`0.625 ms` sRGB, beating Graphite `0.721 ms`), confirming intermediate page format explains the gap, but is lossy (`0.41`/`0.11` steps vs FP16 linear). Not shipped.
- **AMD web first-frame & `RenderOptions.Background` probe (diagnostic only):** `ImageStore.Upload` accounts for 55–68% of first-frame CPU (`Web article` `1.39 → 0.65 ms` RTX, `2.12 → 0.71 ms` RX once resident). `RenderOptions.Background` slowed `Web feed` (+3.4%) and `Web game` (+2.5%) while saving only 1.5–1.9% on `Web animations`. Rejected.
- **Repeated identical image-area instancing:** Disproved by the RX 7600 XT `rx-layers` probe (`1 draw` identical to `N draws` at `0.0236` Photo / `0.0437` Noise). Rejected.

---

## 5. Open questions and follow-ups

1. **`XenoAtom.Graphics` `3df235f` AMD-only validation bug:** In `GraphicsManager.GetSurfaceMaintenanceExtensions`, `(isKhrKnown || !hasExt)` enables `VK_KHR_surface_maintenance1` / `VK_KHR_swapchain_maintenance1` when only the AMD ICD is present (`VK_EXT_surface_maintenance1` absent) even when Vulkan Validation Layers are older than `1.4.321` (`1.4.304.1`), triggering `VUID-VkDeviceCreateInfo-pNext-pNext` on every `CreateDevice()`.
2. **RX 7600 XT multi-layer image streaming vs Primitive Batch Binning:** Understanding what prevents AMD's hardware tile binning from keeping overlapping `3072×2048` Drawing image layers cache-resident like Skia Ganesh/Graphite remains open.
3. **NVIDIA 610.88 D3D11 shared NV12 `64×64` chroma mismatch:** Currently bypassed in `XenoAtom.Graphics` tests via `64×1024`; worth retesting on future NVIDIA driver releases.
4. **ARM64 hardware timing & codegen for `d2665174`, `cd77fab9`, `cab9e5d9`:** Correctness is verified on CI (`ubuntu-26.04-arm`, `macos-latest`), while ARM64 CPU/GPU performance measurements remain for Apple Silicon / ARM64 hardware.
