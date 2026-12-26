---
title: "Drawing 3: XenoAtom.Graphics 1.1"
status: done
created: 2026-12-25
summary: What the renderer needs from XenoAtom.Graphics - blending with two sources, arrays of textures, the age of a swapchain image, sRGB views of swapchain images - and macOS as a place to develop. Then a release.
---

# Drawing 3: XenoAtom.Graphics 1.1

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan changes the repository `XenoAtom.Graphics`, whose `AGENTS.md` has its own rules. The owner allowed changes there and new packages.

**Work in the git worktree of that repository that your session has**, on its branch, never in the checkout of the owner. The orchestrator merges, pushes and publishes.

## What is missing

| Addition | Why | Notes |
| :--- | :--- | :--- |
| **Blending with two sources** | LCD text: each color channel has its own coverage | `dualSrcBlend` as a new flag of `GraphicsFeatures`, the four `BlendFactor` values for the second source, validation when the feature is off or when there is more than one color target |
| **Arrays of textures** | Many images in one draw | A `ResourceLayoutElementDescription` with a count, non-uniform indexing in fragment shaders, partially bound. Vulkan 1.3 guarantees neither the features nor the number: today `VkFeatureSet.cs` turns on `descriptorIndexing`, but not the single features. Query each one, add flags for them, and show the limits (per stage, per set) to the caller. The automatic barriers must stay right: a design that says how, in the docs |
| **sRGB views of swapchain images** | A linear renderer writes into an sRGB format. `MelodySwapchain` and many window systems give `B8G8R8A8_UNorm` images | A framebuffer with an sRGB view of a `UNorm` image. Today `Framebuffer.cs` and `OutputDescription.cs` take the format of the texture, so an attachment needs a format of its own, down to the pipelines and their validation. For swapchains of the window system: `VK_KHR_swapchain_mutable_format`, or an sRGB format when it exists. Find out which part works today with `TextureUsage.MutableFormat` |
| **The age of a swapchain image** | Redraw only what changed | How many frames ago the content of the acquired image was presented, 0 when it is undefined. In `SwapchainAcquisition`, so that an own swapchain can say it too. For window systems, the content is only kept when the layout transition does not start from `UNDEFINED`, and when the swapchain is not `clipped` (today it is, without transfer source). Say 0 whenever one condition is not certain: after a new swapchain, an image that was acquired and not presented, a failed present |
| **The end of a recording** | The renderer reuses places in an atlas and in buffers. A command buffer may be submitted later, several times, or never, so "recorded" says nothing | A cheap way to learn that the GPU is done with a recording, or that it was dropped. Look at what the library has inside to release resources, and show it |
| **The loader on macOS** | `libvulkan.dylib` is not found without `DYLD_LIBRARY_PATH` | Search `VULKAN_SDK/lib`, `/usr/local/lib` and `/opt/homebrew/lib`. If the right place is `XenoAtom.Interop.vulkan`, say so in the report, and do it here through its resolver until then |
| **Tests on KosmicKrisp** | Development of the renderer on this Mac | Tests that need a headless surface are skipped where `VK_EXT_headless_surface` does not exist |

Look for more while you know the code: does anything in the presets, formats or limits stand in the way of a 2D renderer with premultiplied alpha? The preset `BlendAttachmentDescription.AlphaBlend` is for straight alpha: a preset for premultiplied alpha is a small addition.

## Steps

- [x] Tests run on KosmicKrisp: 0 failures, with a reason for every skip.
- [x] The loader is found on macOS.
- [x] Preset for premultiplied alpha. Blending with two sources, with a test that reads the pixels back.
- [x] sRGB views: a test that blends 50 % white on black into a `UNorm` image through an sRGB view and reads 188.
- [x] The same view as the target of a framebuffer, of a pipeline, and of a swapchain.
- [x] Arrays of textures, with a test that draws from 1,000 textures in one draw where the limits allow it, and in several draws where not.
- [x] Age of a swapchain image, also with the headless surface on Lavapipe, with images that come back in another order.
- [x] The end of a recording, with a recording that is never submitted.
- [x] Guide (`doc/readme.md`) and readme. Review.
- [x] Merged, and published as 1.1.0. The package works in a new project on macOS, and finds the loader without `DYLD_LIBRARY_PATH`.

## Results

908 tests with the validation layers, none fails: 838 pass and 70 are skipped on KosmicKrisp, 884 and 24 on Lavapipe. The public API only has additions.

| What | Measured on the M4 Pro |
| :--- | :--- |
| Draws, dispatches, updates, submissions | as in 1.0.0 |
| `CreateResourceSet` | 110 ns, before 100 ns |
| Take a token of a recording, ask it | 1.3 ns, 0.36 ns |
| 1,000 textures in an array | 1 draw. With a limit of 300 it takes 4 draws, with 16 it takes 63 |

**Deviations.** An own swapchain says with `SwapchainAcquisition.IsContentKept` that its images keep their content, and the base class counts the frames for `Swapchain.ImageAge`. The limits of `GraphicsAdapter.Limits` are per pipeline, not per set.

**Not verified.** Real windows of Win32, Xlib and Wayland, dma-buf and handles of Windows: only this Mac and Lavapipe were there.

**For the next plans**

- A `RecordingToken` stays unreleased until its command buffer begins again, is reset or is disposed. It does not say whether a recording ran or was dropped.
- LCD text needs `GraphicsFeatures.DualSourceBlend`, and a single color target.
- In a shader with an array of textures, `nonuniformEXT` belongs around the index, right where the texture is taken: `Textures[nonuniformEXT(index)]`. Around the `sampler2D`, it marks a copy, and a compiler of AMD for Windows then reads the texture of another pixel. `Image.glsl` says what is still missing without it.
- Each texture of an array costs the CPU about 7 ns per pass. A texture cannot be in the array while it is the target.
- For linear colors, `MelodySwapchain` needs `TextureUsage.MutableFormat` and the new overload of `SetImages`; for partial frames, `AcquireState` and `IsContentKept`.
- The search of the loader on macOS belongs in `XenoAtom.Interop.vulkan`: task `vscg` there.

## Compatibility

Melody uses 1.0.0. Nothing public may break: additions only.

## Not in this plan

A Metal surface, HDR swapchains, input attachments, video formats. Plan 8 may ask for `VK_KHR_dynamic_rendering_local_read` later, when copies for blend modes turn out to be slow.
