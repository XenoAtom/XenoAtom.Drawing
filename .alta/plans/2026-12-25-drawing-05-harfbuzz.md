---
title: "Drawing 5: HarfBuzz in XenoAtom.Interop"
status: draft
created: 2026-12-25
summary: A generated binding for HarfBuzz 15 in the same form as the other libraries of XenoAtom.Interop, tested on Alpine, macOS, Windows and Linux.
---

# Drawing 5: HarfBuzz in XenoAtom.Interop

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan changes the repository `XenoAtom.Interop`. It adds the library `harfbuzz` beside `vulkan`, `libdrm` and the others.

**Work in a git worktree of that repository**, on a branch `feature/harfbuzz`, never in the checkout of the owner.

## How a library is added there

`src/codegen/XenoAtom.Interop.CodeGen/` downloads the headers from Alpine 3.25 and writes the C# code. A library is an entry in `Program.LibDescriptors.cs` and a generator class in a folder of its name. The manager writes the project, the readme and the workflows from `Templates/`. Look at `zlib` for a small library and at `libdrm` or `vulkan` for renamed functions and documentation.

Alpine 3.25 has HarfBuzz 15.1.0 (`harfbuzz-dev`).

## What to bind

- `hb.h` with all that it includes, `hb-ot.h`, and the functions for outlines and color glyphs: `hb-draw.h`, `hb-paint.h`, `hb-ot-color.h`, `hb-ot-var.h`, `hb-ot-metrics.h`, `hb-ot-layout.h`.
- Not `hb-glib`, `hb-gobject`, `hb-icu`, `hb-ft`, `hb-cairo`, `hb-graphite2`, nor the subset library.
- Handles are typed (`hb_font_t` and so on). Callbacks are function pointers. Functions that take text have overloads for `ReadOnlySpan<char>` and `ReadOnlySpan<byte>`.
- Leave out deprecated functions.

## Native library

XenoAtom.Interop ships no binaries. The resolver looks for `libharfbuzz.so.0` on Linux, `libharfbuzz.0.dylib` on macOS and `harfbuzz.dll` on Windows. The packages `HarfBuzzSharp.NativeAssets.*` (15.0.0.100) contain the same functions under the name `libHarfBuzzSharp`. **Check with `nm` or `dumpbin` which functions they export**, above all the draw and paint functions: plan 6 depends on it. The binding must be usable with them, through the resolver.

## Steps

- [ ] The generator, and the generated code without warnings.
- [ ] Tests: version, shape a Latin and an Arabic text with a font of the tests (a free one, small, with its license), read an outline with the draw functions, variations, a color glyph with the paint functions. The size of the structures against a small C program, as the other libraries do.
- [ ] The tests run on this Mac (Homebrew has HarfBuzz 15.0.0) and in the Alpine harness for x64 and ARM64.
- [ ] A table in this plan: which functions the binaries of HarfBuzzSharp export on each platform.
- [ ] Readme and workflows, made by the generator. The review.
- [ ] The orchestrator merges, pushes, and publishes `harfbuzz/1.0.0` with a tag. NuGet trusts one workflow file for each package: when it refuses the new `ci_publish_harfbuzz.yml`, the owner has to add a policy on nuget.org. Until then, plan 6 uses the package from a folder of XenoAtom.Drawing.

## Not in this plan

A friendly API. `XenoAtom.Drawing.Text` has one, and shows nothing of HarfBuzz.
