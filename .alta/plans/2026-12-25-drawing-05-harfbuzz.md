---
title: "Drawing 5: HarfBuzz in XenoAtom.Interop"
status: in-progress
created: 2026-12-25
summary: A generated binding for HarfBuzz 15 in the same form as the other libraries of XenoAtom.Interop, tested on Alpine, macOS, Windows and Linux.
---

# Drawing 5: HarfBuzz in XenoAtom.Interop

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan changes the repository `XenoAtom.Interop`. It adds the library `harfbuzz` beside `vulkan`, `libdrm` and the others.

**Work in the git worktree of that repository that your session has**, on its branch, never in the checkout of the owner.

## How a library is added there

`src/codegen/XenoAtom.Interop.CodeGen/` downloads the headers from Alpine 3.25 and writes the C# code. A library is an entry in `Program.LibDescriptors.cs` and a generator class in a folder of its name. The manager writes the project, the readme and the workflows from `Templates/`. Look at `zlib` for a small library and at `libdrm` or `vulkan` for renamed functions and documentation.

Alpine 3.25 has HarfBuzz 15.1.0 (`harfbuzz-dev`).

## What to bind

- `hb.h` with all that it includes, `hb-ot.h`, and the functions for outlines and color glyphs: `hb-draw.h`, `hb-paint.h`, `hb-ot-color.h`, `hb-ot-var.h`, `hb-ot-metrics.h`, `hb-ot-layout.h`.
- Not `hb-glib`, `hb-gobject`, `hb-icu`, `hb-ft`, `hb-cairo`, `hb-graphite2`, nor the subset library.
- Handles are typed (`hb_font_t` and so on). Callbacks are function pointers. Functions that take text have overloads for `ReadOnlySpan<char>` and `ReadOnlySpan<byte>`.
- Leave out deprecated functions.

## Native library

XenoAtom.Interop ships no binaries. The resolver looks for `libharfbuzz.so.0` on Linux, `libharfbuzz.0.dylib` on macOS and `harfbuzz.dll` on Windows. The packages `HarfBuzzSharp.NativeAssets.*` (15.0.0.100) contain HarfBuzz 15.0 under the name `libHarfBuzzSharp`. It is older than the headers: `hb_buffer_deserialize_glyphs2` and `hb_buffer_deserialize_unicode2` came with 15.1 and are not there. **Check with `nm` or `dumpbin` which functions they export on each platform**, above all the draw and paint functions: plan 6 depends on it. The binding must be usable with them, through the resolver. The readme names the oldest version it works with, and marks the functions that came later.

## Steps

- [x] The generator, and the generated code without warnings.
- [x] Tests: version, shape a Latin and an Arabic text with a font of the tests (a free one, small, with its license), read an outline with the draw functions, variations, a color glyph with the paint functions. The size of the structures against a small C program, as the other libraries do.
- [x] The tests run on this Mac (Homebrew has HarfBuzz 15.0.0) and in the Alpine harness for x64 and ARM64.
- [x] A table in this plan: which functions of the binding the binaries of HarfBuzzSharp lack, for each platform. The tests also run once with these binaries, on this Mac and in the CI for Windows and Linux.
- [x] Readme and workflows, made by the generator. The review.
- [ ] The orchestrator merges, pushes, and publishes `harfbuzz/1.0.0` with a tag. NuGet trusts the workflow by its file name, and the owner has added the policy for `ci_publish_harfbuzz.yml`: keep the name that the generator gives.

## Results

524 functions, net8.0 like the other libraries. 71 tests pass on macOS ARM64 with HarfBuzzSharp 15.0.0.100 and with Homebrew 15.0.0, and on Alpine 3.25 for ARM64 and x64 with 15.1.0.

**Missing in HarfBuzzSharp 15.0.0.100.** All 17 binaries (Windows, macOS, Linux, musl, Android) lack the same two functions, which came with 15.1. The draw and paint functions are complete everywhere.

| Function | Instead |
| :--- | :--- |
| `hb_buffer_deserialize_glyphs2` | the span overload of `hb_buffer_deserialize_glyphs` |
| `hb_buffer_deserialize_unicode2` | the span overload of `hb_buffer_deserialize_unicode` |

**Speed** (Apple M4 Pro, .NET 10, both sides with the same library, no allocation):

| Operation | C | .NET |
| :--- | ---: | ---: |
| Shape 21 characters | 702–707 ns | 710–718 ns |
| Draw one glyph with callbacks | 152–160 ns | 219–227 ns |
| `hb_buffer_get_length` | 0.89 ns | 2.1–2.4 ns |

**Deviations.** `hb-aat.h` and the experimental `hb_shape_justify` are left out. The library of HarfBuzzSharp is tried before the one of the system, so an application that references that package gets it.

**The review** found that three allocators took a size of 32 bits on Windows, and that a span of positions could lie over null in a callback. Both are fixed, with tests.

**For plan 6**

- Spans over glyph infos and positions are valid until the buffer changes.
- On macOS, Homebrew is not in the search path: reference `HarfBuzzSharp.NativeAssets.*`, or set `harfbuzz.HarfbuzzDllImporterResolver` before the first call.
- No .NET exception may leave a callback.
- `hb_ot_var_normalize_coords` gets exactly as many coordinates as the font has axes.

## Not in this plan

A friendly API. `XenoAtom.Drawing.Text` has one, and shows nothing of HarfBuzz.
