# Part 2.1 — XenoAtom.Graphics Windows checks

Tested on Windows x64 (Ryzen 9 9950X, NVIDIA GeForce RTX 4070 and AMD Radeon RX 7600 XT) in an isolated worktree of `XenoAtom.Graphics` starting from `origin/windows-round-2` (`b181bc6`). All runs used `dotnet test src -c Release --no-build --blame-hang-timeout 60s --logger "console;verbosity=detailed"`.

## Initial run (before fixes, with added real held-key contention test)

- **Focused (`D3D11InteropTests`, `PlanarTextureTests`, `PresentTimingTests`):** 19 / 22 passed, 3 failed.
  - All `PlanarTextureTests` (`NV12_CreatePlaneView_SamplesLumaAndHalfSizeChroma`, `P010_CreatePlaneView_KeepsHigh10BitsIntact`) passed without skips.
  - All `PresentTimingTests` (`SurfaceSwapchain_PresentTiming_TracksPresentIdAndDoesNotAllocateInSteadyState`) passed without skips (hidden window; remote session caused no failures).
  - Three `D3D11InteropTests` failed:
    1. `D3D11_SharedNV12AndFence_SamplesExpectedPixels`: `frame=0 (0,0) U: expected 32, actual 0` (delta 1).
    2. `D3D11_KeyedMutex_SharedNV12_SamplesExpectedPixels`: `keyed (0,0) U: expected 61, actual 53` (delta 1).
    3. `D3D11_KeyedMutex_HeldKey_TimesOutAndCanBeRetried`: `Assert.Throws<TimeoutException>` and the retry both succeeded, but Vulkan Validation Layers 1.4.304 failed test cleanup with `VUID-vkResetCommandPool-commandPool-00040`, `VUID-vkBeginCommandBuffer-commandBuffer-00049`, `VUID-vkQueueSubmit2-commandBuffer-03875`, and `VUID-VkSubmitInfo2-semaphore-03882` (timeline signal value `1` already pending).
- **Full suite:**
  - `XenoAtom.Graphics.Swapchain.Tests`: 29 / 47 passed, 2 failed, 16 skipped (Linux `OpaqueFd`/`DmaBuf`).
    - `SoftwareSwapchain_IsRenderedInItsColorFormat`: alpha expected `128`, actual `127`.
    - `SharedSwapchain_IsRenderedInItsColorFormat (OpaqueWin32)`: alpha expected `128`, actual `127`.
  - `XenoAtom.Graphics.Tests`: 978 / 993 passed, 4 failed, 11 skipped (Linux `DmaBuf`/`SyncFile` and macOS `MetalLayer`).
    - The 3 `D3D11InteropTests` above plus `Frames_AreRenderedInAnotherFormatThanTheSurface (False,128)`: `R` and `B` expected `128`, actual `127`.
  - No GPU 1 (integrated Radeon) failures occurred in multi-adapter tests.

## Root causes and fixes (pushed to `XenoAtom.Graphics` branch `windows-fixes`)

1. **Keyed-mutex timeout validation errors (`GraphicsDevice.Submission.cs`, `D3D11InteropTests.cs`):**
   - Native probing confirmed that when `vkQueueSubmit2` returned `VK_TIMEOUT`, the driver did not execute the submission (the GPU timeline remained `0`), while Vulkan Validation Layers 1.4.304 recorded the submitted command buffers and timeline signal `1` as pending without rolling them back.
   - Fix: Acquire each keyed mutex in its own empty `vkQueueSubmit2` batch before submitting command buffers and semaphore operations, and release any previously acquired mutexes back to their original acquire keys on timeout or submission failure (`UndoKeyedAcquires`).
   - Added regression tests `D3D11_KeyedMutex_HeldKey_TimesOutAndCanBeRetried` (with one-time command buffer and timeline semaphore) and `D3D11_KeyedMutex_FailedSubmission_ReturnsPreviouslyAcquiredKeys` (partial acquire rollback and `QueueSubmit` failure rollback).
2. **D3D11 shared NV12 chroma mismatch at 64×64 (`D3D11InteropTests.cs`):**
   - Native probing confirmed D3D11 read back exact Y, U, and V bytes at 64×64, while NVIDIA 610.88 Vulkan read exact Y and mismatched plane-1 UV bytes at 64×64. At 64×1024, every luma and chroma pixel matched across D3D11 and Vulkan.
   - Fix: Updated both shared NV12 sampling tests to 64×1024, preserving all pixel assertions (documented as an NVIDIA 610.88 small-extent driver workaround).
3. **UNORM 127 vs 128 rounding tie (`SwapchainTests.cs`, `SurfaceSwapchainTests.cs`):**
   - The tests cleared with `0.5f` (`127.5` steps in 8-bit UNorm), where Vulkan fixed-point conversion permits either `127` or `128` and RTX 4070 rounds to `127`.
   - Fix: Changed the clear value to `128 / 255f`, keeping the exact sRGB (`188`) and UNorm (`128`) assertions intact.

## Final verification (after fixes on `windows-fixes`)

| Test project / run | Total | Passed | Failed | Skipped |
| :--- | --: | --: | --: | --: |
| Focused (`D3D11Interop`, `PlanarTexture`, `PresentTiming`, swapchain colors) · `XenoAtom.Graphics.Tests` | 25 | 25 | 0 | 0 |
| Focused · `XenoAtom.Graphics.Swapchain.Tests` | 4 | 2 | 0 | 2 |
| Full suite · `XenoAtom.Graphics.Tests` | 994 | 983 | 0 | 11 |
| Full suite · `XenoAtom.Graphics.Swapchain.Tests` | 47 | 31 | 0 | 16 |

All four required tests passed without being skipped:
- `D3D11_SharedNV12AndFence_SamplesExpectedPixels`
- `D3D11_KeyedMutex_SharedNV12_SamplesExpectedPixels`
- `NV12_CreatePlaneView_SamplesLumaAndHalfSizeChroma`
- `P010_CreatePlaneView_KeepsHigh10BitsIntact`

And both new held-key contention / rollback tests passed with zero validation errors and no hangs:
- `D3D11_KeyedMutex_HeldKey_TimesOutAndCanBeRetried`
- `D3D11_KeyedMutex_FailedSubmission_ReturnsPreviouslyAcquiredKeys`
