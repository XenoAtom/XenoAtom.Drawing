---
title: "Drawing 21: a renderer for Metal"
status: in-progress
created: 2026-12-31
summary: XenoAtom.Drawing.Metal draws with Metal directly, through Pomme, without a Vulkan driver. It shares the code and the shaders of the Vulkan renderer, and draws into the textures, layers and surfaces of a macOS application.
---

# Drawing 21: a renderer for Metal

Asked by the owner of the project on 2026-12-31, also for [issue 1](https://github.com/XenoAtom/XenoAtom.Drawing/issues/1). It replaces two decisions of the [overview](2026-12-25-drawing-00-overview.md): "No other GPU interface" and "there is no window support for macOS".

The project references the packages of Pomme from NuGet. Changes to Pomme are made by its own session. Two other models review the work at each milestone.

## Decisions

| Question | Decision |
| :--- | :--- |
| Shared code | Of the 77 C# files of the renderer, 41 do not name `XenoAtom.Graphics`. Both backends compile the same source files, with internal types in a neutral namespace. No common assembly, no interface between them: the machine code for Vulkan stays as it is |
| Below the shared code | `XenoAtom.Drawing.Metal` has a small internal device layer with the names that the shared code uses (`GraphicsDevice`, `Texture`, `CommandBuffer`, `Pipeline`, `RecordingToken` and so on), written for Metal |
| Shaders | GLSL stays the only source: SPIR-V, then MSL with SPIRV-Cross. The MSL is in the repository, and a test fails when it is older than the GLSL |
| Public API | `MetalRenderer`, with the handles of Pomme (`MTLDevice`, `MTLCommandBuffer`, `MTLTexture`), as `VulkanRenderer` has those of XenoAtom.Graphics. They are pointers, so a handle of Avalonia or another library fits |
| Surfaces of macOS | Draw into and read from an `MTLTexture`, a `CAMetalLayer` drawable, an `IOSurface` and a `CVPixelBuffer` |
| Where it runs | What Pomme supports: Apple silicon and macOS 26. `XenoAtom.Drawing.Vulkan` stays for all other systems |

## What is known (Apple M4, macOS 27.3)

- All 48 shaders become MSL 3.2 and compile without an error, when each resource gets a number of its own. The generator gives them with the C API of SPIRV-Cross, so the GLSL keeps the bindings of Vulkan.
- The images are an array of textures in the argument table, not an argument buffer: Metal then tracks their use by itself, and one call binds those of a draw. It has 128 places for each stage, so the GLSL array needs a size for Metal.
- To compile all of them takes 9 seconds the first time, and 4 ms when macOS has them in its cache. So a library is compiled when a pipeline first needs it, never all in the constructor.
- There is no offline compiler for Metal here: the license of Xcode is not accepted. A `metallib` in the package would make the first start faster. This needs a computer with that compiler.
- A command buffer of Metal is submitted once. The promise of `VulkanRenderer.Render`, that commands can be submitted again, does not exist here.
- `MTLCommandBuffer`s run in the order of their commit on one queue. What the renderer submits by itself has to go to the queue of the caller, before the commands of the caller.

- A texture of an `IOSurface` does not stop the pool of a decoder from writing the next frame into it. Only the `CVPixelBuffer` does, so a video keeps that until the GPU is done.
- The compressed video formats with 10 bits (`&xv0` and others) have no public pixel format of Metal. Read as 16 bits, they give wrong colors, so they are refused. Those with 8 bits work.
- Avalonia 12 imports an `IOSurfaceRef` as BGRA or RGBA without sRGB, and an `MTLSharedEvent`.

## Steps

- [x] 1. Move the shared files into a folder of their own, with a neutral namespace. The tests, the benchmarks and the public API of Vulkan do not change.
- [x] 2. Shaders: a script in `eng/` that makes the MSL, and the test that it is current. The math must be as exact as with Vulkan, also where GLSL says `precise`.
- [x] 3. The device layer: buffers, textures, views, pipelines with function constants, transient memory, tokens, lost devices, timestamps.
- [x] 4. `MetalRenderer`: frames, bitmaps, surfaces, statistics, preparation, `Trim`.
- [x] 5. The tests of the Vulkan renderer also run with Metal. The pictures are compared with the same references.
- [x] 6. Surfaces of macOS, with tests that go through each kind, and a window in the Gallery.
- [x] 7. Full speed: measure against Vulkan and Skia. The shaders use safe math with a fast division, which halves the time of shapes and keeps the pixels equal. The depth has no memory, except for frames with more than 250,000 shapes. Not used: reading the target in the shader instead of a copy.
- [x] 8. A frame allocates nothing, the validation of Metal finds nothing, NativeAOT without a warning, a long run.
- [x] 9. CI on macOS, docs, website, gallery.
- [x] 10. All benchmarks again. The published numbers of the Mac are from an M4 Pro, and this one is an M4: both backends and Skia are measured here, and never mixed with the old numbers.
- [x] 11. The Pomme release with all changes: 0.3.0, and only its package without AppKit.
- [ ] 12. Release: version tag, NuGet, website.
