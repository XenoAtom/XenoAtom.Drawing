---
title: "Drawing 10: ready to use"
status: draft
created: 2026-12-25
summary: Partial redraws, a last comparison with Skia, a sample gallery, NativeAOT, complete documentation, and a public API that has been read once as a whole.
---

# Drawing 10: ready to use

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs all other plans.

## Steps

- [ ] **Partial redraws.** `Render` takes the area that changed. The renderer uses the age of the swapchain image (plan 3), and keeps a complete image only where the age is not known. A helper compares two pictures and gives the area that differs.
- [ ] **The last comparison with Skia** over all scenes: CPU time, GPU time, memory, first frame. The numbers go into the readme and the page of the design, with the machine and the versions. What is slower than Skia gets a reason or a fix.
- [ ] **Memory and start.** Time and memory of a small program until its first frame. Budgets of all caches are documented in one place.
- [ ] **Long run.** Ten minutes of a changing scene: no growth of memory, no allocation, no validation message. A lost device is reported as one error and can be recovered from.
- [ ] **Samples.** `samples/Gallery` shows each feature, draws PNG files without a window, and is published with NativeAOT in the CI. `samples/HelloDrawing` is the quick start in one file. A window on Windows and Linux, if a small library for windows fits, as `VkCube` of XenoAtom.Graphics does.
- [ ] **The SVG test.** A small SVG reader in the test helpers (paths, shapes, gradients, clips, masks, groups, text) runs the files of resvg that it understands, and compares them. It is not a product.
- [ ] **The API as a whole.** Read every public name once, across all four packages: same words for same things, no type that only one internal caller needs, no optional parameter that will hurt later. List of changes, then make them before the first release.
- [ ] **Documentation.** The readme with a picture and a quick start, one page for each topic, all code in the docs compiles in a test.
- [ ] **First packages.** Version 0.1.0 of all four on nuget.org, installed and used by a project outside of the repository.

## Not in this plan

The GUI, animation, input, layout.
