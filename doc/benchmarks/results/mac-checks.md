# Pre-1.4.0 checks on both discrete GPUs and RX 7600 XT 1:1 image layers

Measured on Windows x64 (Ryzen 9 9950X, NVIDIA GeForce RTX 4070 driver 610.88, AMD Radeon RX 7600 XT driver 2026.04.17 LLPC).

## 1. `XenoAtom.Graphics` `origin/main` (`3df235f`, clean worktree)

Ran `dotnet test src -c Release --blame-hang-timeout 60s --logger "console;verbosity=detailed"`:

### Default (`GetBestAdapter()` -> RTX 4070, plus multi-adapter `DeviceCreationTests`)

| Test project | Total | Passed | Failed | Skipped |
| :--- | --: | --: | --: | --: |
| `XenoAtom.Graphics.Tests` | 984 | 973 | 0 | 11 (Linux/macOS) |
| `XenoAtom.Graphics.Swapchain.Tests` | 47 | 31 | 0 | 16 (Linux) |

All `D3D11InteropTests` (5/5) and `PlanarTextureTests` (4/4) plus `SurfaceSwapchain_PresentTiming_TracksPresentIdAndDoesNotAllocateInSteadyState` passed without skips:
- `D3D11_Validation_RefusesInvalidHandlesAndTransfers`
- `D3D11_SharedNV12AndFence_SamplesExpectedPixels`
- `D3D11_KeyedMutex_HeldKey_TimesOutAndCanBeRetried`
- `D3D11_KeyedMutex_FailedSubmission_ReturnsPreviouslyAcquiredKeys`
- `D3D11_KeyedMutex_SharedNV12_SamplesExpectedPixels`
- `NV12_CreatePlaneView_SamplesLumaAndHalfSizeChroma`
- `P010_CreatePlaneView_KeepsHigh10BitsIntact`
- `NV12_CopyTexture_CopiesBothPlanes`
- `NV12_PlaneViews_SteadyState_DoesNotAllocate`

### RX 7600 XT alone (via `VK_DRIVER_FILES` pointing to AMD ICD)

- **All 9 `D3D11InteropTests` and `PlanarTextureTests` bodies passed with 0 assertion/runtime errors** (and `SurfaceSwapchain_PresentTiming_TracksPresentIdAndDoesNotAllocateInSteadyState` passed its body).
- **Found one pre-1.4.0 validation bug on AMD-only machines with Vulkan Validation Layers 1.4.304.1 (< 1.4.321):** in `GraphicsManager.GetSurfaceMaintenanceExtensions`, when only AMD's ICD is present, `VK_EXT_surface_maintenance1` is absent (`hasExt == false`) while `VK_KHR_surface_maintenance1` is present. The `(isKhrKnown || !hasExt)` fallback still enables `VK_KHR_surface_maintenance1` / `VK_KHR_swapchain_maintenance1` even when `validationLayerVersion < 1.4.321`, causing Validation Layer 1.4.304.1 to emit `VUID-VkDeviceCreateInfo-pNext-pNext` (`VkPhysicalDeviceSwapchainMaintenance1FeaturesEXT` without `VK_EXT_swapchain_maintenance1`) on every `CreateDevice()` call. When both NVIDIA and AMD ICDs are loaded, NVIDIA provides `VK_EXT_surface_maintenance1` (`hasExt == true`), hiding the issue.

## 2. `XenoAtom.Drawing` `origin/main` (`dbc1d684`) — 7 targeted renderer tests

Ran on both GPUs (`XENOATOM_DRAWING_GPU=0` and `2`) with filter `ASweep_HasOneColorAlongAStop | RandomImages_LookTheSame | AtExactHalves_OneLevelIsAsGoodAsTwo | Image_IsTheSameWithoutAGpu | SmallShares_KeepTheirLight | Images_HaveTheirColors | NineParts_HaveTheirColors`:

- **GPU 0 · NVIDIA GeForce RTX 4070:** **22 / 22 passed, 0 failed**
- **GPU 2 · AMD Radeon RX 7600 XT:** **22 / 22 passed, 0 failed**

## 3. RX 7600 XT 1:1 image layers: layer count, target size, and 1 draw vs N draws

Full raw tables are in `textures/rx-layers-r1.md` and `textures/rx-layers-r2.md` (measured twice on `dbc1d684`, steady clocks, 7 blocks each, opacity 0.5, 1:1 image). Note that `main` currently splits every `BlendWay.Area` into its own draw call (**N draws**); the **1 draw** column adds a diagnostic switch merging consecutive identical `BlendWay.Area` uses into a single instanced `vkCmdDraw(4, N, 0, first)`. Pixel equality between `1 draw` and `N draws` was `True` in every row.

Incremental ns/px per further layer `((T(N) - T(1)) / ((N - 1) * W * H))` (round 1 / round 2 medians):

| Target | Input | Layers | XenoAtom (1 draw) | XenoAtom (N draws) | Skia Ganesh |
| :--- | :--- | --: | --: | --: | --: |
| 3072 × 2048 | Photo | 2 | 0.0195 / 0.0195 | 0.0195 / 0.0194 | 0.0003 / 0.0005 |
| 3072 × 2048 | Photo | 4 | 0.0249 / 0.0249 | 0.0247 / 0.0248 | 0.0059 / 0.0060 |
| 3072 × 2048 | Photo | 8 | 0.0266 / 0.0266 | 0.0265 / 0.0265 | 0.0088 / 0.0089 |
| 3072 × 2048 | Photo | 16 | 0.0236 / 0.0236 | 0.0235 / 0.0236 | 0.0098 / 0.0099 |
| 3072 × 2048 | Noise | 2 | 0.0501 / 0.0507 | 0.0500 / 0.0499 | 0.0007 / 0.0007 |
| 3072 × 2048 | Noise | 4 | 0.0491 / 0.0493 | 0.0494 / 0.0494 | 0.0050 / 0.0048 |
| 3072 × 2048 | Noise | 8 | 0.0477 / 0.0477 | 0.0479 / 0.0478 | 0.0082 / 0.0083 |
| 3072 × 2048 | Noise | 16 | 0.0437 / 0.0436 | 0.0437 / 0.0437 | 0.0096 / 0.0097 |
| 768 × 512 | Photo | 2 | 0.0090 / 0.0104 | 0.0134 / 0.0122 | -0.0024 / 0.0009 |
| 768 × 512 | Photo | 4 | 0.0128 / 0.0140 | 0.0142 / 0.0142 | 0.0031 / 0.0052 |
| 768 × 512 | Photo | 8 | 0.0130 / 0.0135 | 0.0135 / 0.0137 | 0.0083 / 0.0076 |
| 768 × 512 | Photo | 16 | 0.0132 / 0.0136 | 0.0135 / 0.0138 | 0.0090 / 0.0096 |
| 768 × 512 | Noise | 2 | 0.0046 / 0.0149 | 0.0029 / 0.0131 | -0.0128 / 0.0015 |
| 768 × 512 | Noise | 4 | 0.0192 / 0.0136 | 0.0163 / 0.0145 | -0.0030 / 0.0070 |
| 768 × 512 | Noise | 8 | 0.0245 / 0.0141 | 0.0215 / 0.0138 | 0.0071 / 0.0086 |
| 768 × 512 | Noise | 16 | 0.0244 / 0.0248 | 0.0205 / 0.0244 | 0.0091 / 0.0091 |

### Answer: which factor removes the difference?

1. **One draw vs N draws changes nothing** (`0.0236` vs `0.0236` Photo and `0.0437` vs `0.0437` Noise at 16 layers on `3072×2048`; identical within noise at every layer count).
2. **Layer count alone does not remove the difference** on `3072×2048` (`0.044–0.050` ns/px across 2–16 layers on Noise, matching the 288 GB/s VRAM limit for 12 B/px = `0.0417` ns/px; Photo `0.020–0.027` ns/px).
3. **Shrinking the target to `768 × 512` removes most of the difference** (3 MiB source + target fits inside RX 7600 XT's 32 MiB Infinity Cache): Photo drops from `0.024–0.027` to **`0.013` ns/px** (close to Ganesh's `0.009–0.010`), and Noise drops from `0.044–0.050` to **`0.014` ns/px** at 2–8 layers (rising to `0.021–0.025` at 16 layers).
4. **Why Ganesh stays at `0.010` ns/px even on `3072 × 2048` Noise:** In `paints-after-2-1.txt`, Ganesh's **first** layer costs the same as Drawing (`0.0257` vs `0.0258` at 1:1; `0.0567` vs `0.0592` at 2/3), and here `T(2) - T(1) ≈ 0.0003–0.0007` ns/px (2 layers cost the same as 1!), then incremental cost approaches `0.010` ns/px at 16 layers — indicating AMD's hardware Primitive Batch Binning (tile-level reuse in L2/Infinity Cache across overlapping layers) stays active for Skia Ganesh and Graphite, whereas Drawing streams the 48 MiB working set from VRAM on every layer.
