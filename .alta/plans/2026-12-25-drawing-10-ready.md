---
title: "Drawing 10: ready to use"
status: in-progress
created: 2026-12-25
summary: Partial redraws, a last comparison with Skia, a sample gallery, NativeAOT, complete documentation, and a public API that has been read once as a whole.
---

# Drawing 10: ready to use

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs all other plans.

## Steps

- [ ] **Partial redraws.** `Render` takes the area that changed. An image that was shown three frames ago lacks the changes of three frames. So the renderer keeps the changed areas of the last frames, unites those that the age of the image (plan 3) asks for, clears that area and draws all that meets it, in order. When the history is too short or the age is 0, it draws everything. A helper compares two pictures and gives the area that differs; a live bitmap adds its own. The test compares with full redraws, with images in another order, a new size, and frames that were dropped.
- [ ] **The last comparison with Skia** over all scenes: CPU time, GPU time, memory, first frame. The numbers go into the readme and the page of the design, with the machine and the versions. What is slower than Skia gets a reason or a fix.
- [ ] **The GPU on Windows.** All times of the GPU in these plans come from a Mac. There our renderer goes through the driver KosmicKrisp, which translates Vulkan to Metal, and Skia uses Metal itself. So a part of what looks slower than Skia can be the translation. A layer whose shader only writes a color costs the same as with Skia (0.008 ns for each pixel, plan 8), so passes and blending lose little. What the driver makes of the large shader is not known. On Windows, Skia can draw on the same Vulkan device as our renderer, with Ganesh and with Graphite. One command, `gpu`, measures all scenes, layers, images, text and the time per pixel there, and writes one file. What decides is how many times the least that is possible the large shader costs, on both computers. Until this is known, no shader is rearranged only because of a number of the Mac.
- [ ] **Speed without a profile.** NativeAOT has no profile of the JIT, so small methods stay calls in hot loops. With `DOTNET_TieredPGO=0`, text takes 1.8 times as long to flatten and dashes 1.6 times (plan 4, task `6tr7`). Run all benchmarks both ways, with a mix of inputs, find the calls in the machine code, and inline what helps. Then compare with a program that NativeAOT compiled. The flattener, the stroker and the other primitives come first, in a session of their own. Done on ARM64 and x64: the kernels for points, the flattener, the stroker, the hit tests, `PathMeasure` and reading SVG, with the numbers and the way to measure in [plan 2](2026-12-25-drawing-02-paths.md). The colors are done on x64. Still open: a test of the machine code, then the tiles, the colors on ARM64 and the codecs.
- [ ] **The shader as a whole.** When all features are in it, measure once, on the Mac and on Windows, what each of them costs a frame that does not use it: the weight of text (1 to 5 %, plan 6), clips, images and layers. Then arrange the shader anew as a whole, and not for one of them.
- [ ] **Many small paths.** `Icons` draws 5,000 small paths that can all be seen. An unchanged frame takes 10 to 16 % longer than before the clips with a profile, and 11 to 12 % without one, with only 3 % more instructions (plan 7). But one program with the same code took 229 µs in one process and 271 µs in the next. So one run says little: compare at least ten processes for each build, and look first at what differs between two processes, such as where the buffers lie in memory. When plan 8 no longer changes the loop, find where the cycles go, on ARM64 and x64. Fix it if the cause is in the source.
- [ ] **Memory and start.** Time and memory of a small program until its first frame. Budgets of all caches are documented in one place.
- [ ] **Long run.** Ten minutes of a changing scene: no growth of memory, no validation message, and no allocation in any thread for frames that are drawn without a snapshot. A lost device is reported as one error and can be recovered from.
- [ ] **Samples.** `samples/Gallery` shows each feature, draws PNG files without a window, and is published with NativeAOT in the CI. `samples/HelloDrawing` is the quick start in one file. A window on Windows and Linux, if a small library for windows fits, as `VkCube` of XenoAtom.Graphics does.
- [ ] **The SVG test.** A small SVG reader in the test helpers (paths, shapes, gradients, clips, masks, groups, text) runs the files of resvg that it understands, and compares them. It is not a product.
- [ ] **The API as a whole.** Read every public name once, across all four packages: same words for same things, no type that only one internal caller needs, no optional parameter that will hurt later. List of changes, then make them before the first release.
- [ ] **Documentation.** The readme with a picture and a quick start, one page for each topic, all code in the docs compiles in a test.
- [ ] **No task is left open.** The tasks that sessions proposed while they built these plans are done, in this repository and in XenoAtom.Interop.
- [ ] **Ready for x64.** The primitives are measured and optimized on an AMD Ryzen 9 9950X ([plan 1](2026-12-25-drawing-01-values.md), [plan 2](2026-12-25-drawing-02-paths.md)). All other numbers in the plans are from an Apple M4 Pro, and the CI only shows that the tests pass on x64. After this plan, the user runs everything on an x64 machine and optimizes there if needed. For that, one command runs all benchmarks and scenes and writes one file, with the machine, the driver and the versions. A page says how to run it, has the numbers of this Mac beside it, and lists what to look at first: the loops of pixels with 256 and 512 bits, the codecs (`JpegInverseTransform` stores halves of vectors, which go over the stack there), a GPU with memory of its own (uploads, the atlas, the budget of the images), and the cost of depth on a GPU that does not draw in tiles.
- [ ] **First packages.** Version 0.1.0 of all four on nuget.org, published by the tag `0.1.0` through `ci.yml`, which NuGet trusts. Installed and used by a project outside of the repository.

## Not in this plan

The GUI, animation, input, layout.
