# Notes about the run on Windows with an AMD Ryzen 9 9950X

These notes belong to [amd-ryzen-9-9950x.md](../amd-ryzen-9-9950x.md), measured on 2026-12-26 with commit `13dba7c`. That file has the numbers. Here is what it does not say.

## What to read first

- **Wrong pixels on AMD GPUs with the proprietary shader compiler.** 55 of the 58 failed tests on the small Radeon have one cause, and a small change of the shaders fixes them: [Several textures in one draw call](#several-textures-in-one-draw-call).
- **Times of *XenoAtom* that are too long.** On the RTX 4070, `Map`, `Moving shapes` and `Seamless map` have some first times that belong to the clock and not to our renderer: [The clock of the RTX 4070](#the-clock-of-the-rtx-4070).
- **The filter of the texture unit of the RTX 4070** is why the tests of images still fail there: [The tests of the renderer](#the-tests-of-the-renderer).
- **Changes that make the renderers faster on x64.** They are measured but not made, because other sessions change that code. `Seamless map` without a GPU takes 20 to 24 % less time, shadows and glass 6 to 8 % in NativeAOT: [Where the renderers wait on x64](#where-the-renderers-wait-on-x64).

## The computer

| GPU | Driver | Vulkan | Shader compiler | Screens |
| :--- | :--- | :--- | :--- | :--- |
| 0: NVIDIA GeForce RTX 4070 | 610.88 | 1.4.341 | NVIDIA | Both |
| 1: AMD Radeon Graphics, in the processor | 2026.04.17 | 1.4.315 | AMD proprietary | None |
| 2: AMD Radeon RX 7600 XT | 2026.04.17 | 1.4.315 | LLPC | None |

- The two screens have 3840 x 2160 pixels, 60 Hz and a scale of 150 %.
- The RTX 4070 has 8 lanes of PCIe 4.
- Windows was locked, at least at the end of the runs. The window of the application that started the runs was minimized.

## The runs

| Run | Time |
| :--- | --: |
| Everything with `--quick`, 105 parts | 12.8 minutes |
| Everything, 105 parts | 104.4 minutes |
| The disturbed parts of GPU 0 and 2 again, 10 parts | 11.0 minutes |

- **One part has only our numbers:** `Soft icons` on the Radeon in the processor. With Skia it was not done after 20 minutes, because one frame of Skia takes 1.2 to 2.9 s there.
- **No driver was reset,** and no screen stayed black.
- **Skia can crash when a part ends.** The process then ends with `0xC0000005` in the finalizer of `SKSurface`, because `GpuStudy.Measure` frees nothing and the garbage collector frees Skia's objects after their context. The part then runs again without Skia. It happened in the quick runs and not in the full one, so no numbers are lost. It never makes a number wrong.

### What disturbed them

The file names 14 parts in which other programs used too much. **In 13 of them, the benchmark itself is the reason, so their numbers count:**

- The other program is `System`, which is Windows. It used 5 to 47 % of the GPU, also on the two GPUs without a screen, and only in scenes with many textures for layers and in `Pipelines`.
- All ten of them on GPU 0 and 2 were measured twice. The shares were the same to 0.5 points, such as 44.1 and 44.5 % in `Small groups` on the RTX 4070.
- Of 384 numbers, 13 differ by more than 10 % between the two times. Most are times of the processor with Skia Graphite.
- The file has the second measurement of GPU 0 and 2. GPU 1 was not measured again.

The last one is `Soft icons` on GPU 1, which ran right after the process that was stopped after 20 minutes.

Some log files were read during the run, with less than one core for a few seconds. Other programs used 0.4 to 0.7 of the 32 logical cores.

### The clock of the RTX 4070

The file says that the clock was steady. That is true for its check, but not for three scenes:

- In each round, *XenoAtom* comes right after *Skia Graphite, exact edges*. During the turn of Skia, the processor works for long and the GPU has little to do. In `Map` and `Moving shapes`, `nvidia-smi` then shows about once per round how the clock of the memory falls from 10501 to 5001 MHz, and the one of the GPU from 2790 to about 1600 MHz.
- The next renderer pays until the clocks are up again, and this is always ours.

A second run gave each renderer 0.4 s before its first time counts. GPU times of *XenoAtom* in ms:

| Scene | Changed | In the file | Again | With 0.4 s before | *sRGB numbers*, in the file |
| :--- | :--- | --: | --: | --: | --: |
| Moving shapes | first frame | 0.371 | 0.380 | **0.285** | 0.285 |
| Moving shapes | nothing | 0.260 | 0.269 | **0.196** | 0.196 |
| Seamless map | first frame | 3.876 | 3.935 | **2.426** | 2.310 |
| Seamless map | nothing | 3.512 | 2.379 | **2.295** | 2.202 |
| Map | first frame | 0.881 | 0.902 | 1.247 | 0.573 |
| Map | nothing | 0.391 | 0.367 | 0.811 | 0.242 |
| Map | the place | 0.411 | 0.392 | **0.258** | 0.262 |

- In `Map`, 0.4 s are not enough: the clock was still low for the first two. The column *sRGB numbers* is the better guide there.
- `Dashboard`, `List`, `Icons`, `Editor`, `Page`, `Blurred window` and `Glass cards` gave the same times in all three runs. Only *the place* varies more, for all renderers.
- The other scenes and the RX 7600 XT were not checked in this way.

## The pictures

All 306 pictures of the quick run are complete: 17 scenes, 6 renderers, 3 GPUs. None is black, empty or without shapes, so the times of all renderers count.

- **Mixed colors** differ from Skia at a glance, because ours mix linear light: `Blended cards`, `Nested layers`, `Fading rows`, `Small groups`, the fills of `Dashboard`, and shadows. *XenoAtom, sRGB numbers* looks like Skia.
- **Small text:** 7.3 % of the pixels of `Page` are more than 64 steps away. Skia draws small text thinner and slightly lower. In `Editor` it is 0.2 %.
- **Everything else** differs only along edges.
- **Ours on the three GPUs:** GPU 1 and 2 differ by at most 2 steps of 255, and GPU 0 by up to 10 in `Cut pictures`, which has images.
- **An error of Skia:** on GPU 1, both variants of Skia Graphite draw one to three small triangles of `Blended cards` in a wrong color, 209 pixels at most. This does not change the times.

## The tests of the renderer

With the validation layer 1.4.304, which was there on all three GPUs and reported nothing. All failed tests failed again when each method ran alone, with the same cases and the same messages. The messages are [below](#the-messages-of-the-failed-tests).

| GPU | Passed | Failed |
| :--- | --: | --: |
| 0: RTX 4070 | 885 of 894 | 9 |
| 2: RX 7600 XT | 891 of 894 | 3 |
| 1: Radeon in the processor | 836 of 894 | 58 |

The other tests have no failures: `Primitives` 518, `Drawing` 660, `Text` 462 and 4 skipped, `Docs` 54.

### RTX 4070

- **Six failures come from the linear filter of the texture unit:** `Images_HaveTheirColors`, `NineParts_HaveTheirColors` and `RandomImages_LookTheSame`. In an experiment, `ReadLinear` in `Image.glsl` never used `textureLod` and always mixed the four pixels by itself. Then all six pass.
- **The other three have no image:** `Render_DrawsThePixelsOfABitmap` and `RenderToBitmap_IsTheBitmapOfTheCpu` are 2 steps off where 1 is allowed, all in opaque targets with sRGB. The alpha of a blend is probably the reason: this GPU is up to 0.0022 off there, more than half a step of 8 bits, and `Pictures_AreTheSameAsInAFloatTarget` allows for exactly this. These two tests do not. This is not proven.

### RX 7600 XT

- `Area_IsAsInACompleteFrame (Text, Pictures, 16, True, R8_G8_B8_A8_UNorm)`: one pixel, by one step.
- `ManyLayersThatAreAlmostTransparent`: 254 and not 255.
- `TargetsWithFewBits_HaveAPatternAgainstBands (R10_G10_B10_A2_UNorm)`: in the cases that fail, the mean of a block is up to 0.76 steps of 1023 off, already for plain colors.

GPU 1 fails the same three.

### Several textures in one draw call

**What happens:** on GPU 1, pixels show another texture than theirs. Many of the wrong pixels are in blocks of 8 x 8, and most of the failed tests have several textures in one draw call.

**The cause:** `TEXTURE(index)` in `Image.glsl` is `nonuniformEXT(sampler2D(Textures[nonuniformEXT(index)], ImageSampler))`. The compiler writes the outer mark to a *copy* of the sampled image:

```text
%6100 = OpSampledImage ...           not marked
%6101 = OpCopyObject %6100           NonUniform
%6111 = OpImage %6101                NonUniform
%6112 = OpImageFetch %6111 ...
```

This looks valid, and the validation layer says nothing. The proprietary compiler of AMD probably loses the mark together with the copy.

**What fixes it:** `texelFetch` and `textureSize` need no sampler. The experiment read the texture directly, for which the mark is on the `OpLoad` itself:

```text
#extension GL_EXT_samplerless_texture_functions : require
#define PLAIN_TEXTURE(index) Textures[nonuniformEXT(index)]

texelFetch(PLAIN_TEXTURE(image.Texture), ...)
textureSize(PLAIN_TEXTURE(image.Texture), ...)
```

This changed `Image.glsl`, `Paint.glsl` and `Filter.glsl`, and the shaders that include them need the extension. With it, 78 of 79 cases of the failed methods passed, and the last one also fails on the RX 7600 XT. `textureLod` still has the old form and gave no error, but it has the same weakness. The times of the other GPUs with this change were not measured.

Other computers can have this compiler too, so this is worth a fix although this GPU is small.

## The table of plan 10

| What | Answer |
| :--- | :--- |
| `SharedEdge_StaysTheSame` and `TilesOfTheAtlas_HaveTheCoverageOfTheirEdges` | **Confirmed.** They pass on all three GPUs, with the limits they had |
| `Pictures_AreTheSameAsInAFloatTarget` | **Confirmed.** It passes on all three. The largest error of an alpha is 0.0022 on the RTX 4070 and 0.0007 on both Radeons with 8 bits, and 0.0005 everywhere with 16 |
| `Images_HaveTheirColors` and `NineParts_HaveTheirColors` | **Not confirmed.** They still fail on the RTX 4070, and pass on both Radeons. The test measures the shares there as 0.5/256 off, the same as on the Radeons, so this does not explain it. The error is in the filter of the texture unit: without it, they pass |
| Light scenes | **Mostly confirmed.** The file says *steady* for all three GPUs, and most ranges are narrow. Three scenes on the RTX 4070 have [times that are too long](#the-clock-of-the-rtx-4070) |
| The column *XenoAtom, sRGB numbers* | **Confirmed.** On the RTX 4070, the least for such a target takes 0.0062 ns for the first layer and 0.0059 for each further one, and Skia Ganesh 0.0059 for both. Ours takes 1.2 and 1.0 times the least. A target in linear light costs twice as much there, also for the least. On both Radeons it costs the same as one with sRGB numbers |
| The small GPU in the processor | One color takes 1.0 to 1.1 times the least, and 10 times as long as on the RX 7600 XT. Our shaders cost more there than on the two cards: ours are slower than the fastest Skia in 47 of 60 cases of the GPU, such as 4.2 times in `Cut pictures`, 5.5 in `Page` and 9.4 in the first frame of `Icons` |
| `Small groups` and `Blurred window` | **Confirmed for `Small groups`:** 0.316 ms on the RTX 4070, as with commit `8060aa2`, and 0.565 ms on the RX 7600 XT after 0.551. `Blurred window` has no older numbers from this computer. It takes 0.44 and 0.87 ms |
| What other programs used of the GPU | The counters work. They only name `System`, and [the benchmark itself is the reason](#what-disturbed-them) |

## From which size on a rectangle deserves its own pipeline

The three files are [areas-gpu-0.txt](areas-gpu-0.txt), [areas-gpu-1.txt](areas-gpu-1.txt) and [areas-gpu-2.txt](areas-gpu-2.txt).

- **They come from a build with one changed line.** `AreaStudy` calls `GetBestAdapter()` and ignores `XENOATOM_DRAWING_GPU`, so all three files would have had the numbers of one GPU. The build took `GpuChoice.GetAdapter(manager)` as the other studies do.
- **For one color, it saves almost nothing on these GPUs.** For one rectangle with 512 x 512 pixels, where our limit is, the GPU saves 0.01 µs on the RTX 4070 and 0.06 µs on the RX 7600 XT, and the processor pays 0.20 and 0.36 µs.
- **Larger ones:** the RTX 4070 saves less than the processor pays at all sizes. The RX 7600 XT saves more only at 2048 x 2048: 0.60 against 0.40 µs.
- **Why:** one color already takes 1.0 to 1.1 times the least on these GPUs, so there is nothing to save. The study does not measure gradients and images, for which the pipeline gives much more on the Mac.

## The window

**The user has not seen the window yet.** They were not at this computer and asked for the test to go on without them. So I looked at it, through pictures of the window that a program took. Windows was locked meanwhile. It ran on the RTX 4070 with a scale of 150 %.

| What | Result |
| :--- | :--- |
| All pages with the arrow keys | All 17 are complete, and the left arrow goes back |
| Changing the size | Six sizes on each of two pages, between 275 x 28 and 2578 x 1444, also a high and narrow one, then 400 quick changes on each: the page always fits, no edge shows an old frame |
| The loop in which Windows changes the size | Started with the keyboard on two pages. The new size is right at its end, and the page goes on |
| Minimize and restore | Five times on a page that stands still and on the animation. Minimized, it uses 0 % of the processor. The still page comes back with the same pixels |
| Maximize | 3840 x 2054, right on both pages, also after the way back |
| Moving it to the other screen, and between both | Right |
| Escape | Closes it, with the exit code 0 |

Not tested:

- **Another scale.** Both screens have 150 %, and the settings of the user stayed as they are.
- **Dragging with the mouse,** and how it feels: whether something flickers, or lags behind the mouse. This needs an unlocked screen and somebody who looks.

## Where the renderers wait on x64

A profile of the code that other sessions change right now, so the branch `windows-x64` leaves it alone: the renderer without a GPU, the tiles, and the work of the processor for the GPU. All places belong to commit `2d747e3` of `windows-x64`, which contains `main` at `9cbb1c5`.

- **How:** a program outside of the repository draws the scenes of the benchmark with 3072 x 2048 pixels on one thread, as NativeAOT for x64, which has no AVX2. A sampler read the place of the thread 5000 times per second. The shares below were taken before the faster `SrgbKernels.Encode` of commit `19659dd`.
- **Proven** means: the change was made in a copy and measured against the unchanged build, in turns, several processes of each. With the four changes of code together, all 18 pictures of the renderer without a GPU have the same bits, and the tests of `XenoAtom.Drawing` pass. The tests on a GPU did not run with `CreateTile`. None of these changes is on a branch.
- **ARM64** was not measured. The waits below are those of x64.

### Proven changes

| Change | NativeAOT | JIT |
| :--- | :--- | :--- |
| [Four samples at once](#four-samples-at-once) in `CellSamples.GetMasks`, and the sums are cleared while they are read | `Seamless map` 104 → 83 ms (0.80) | 97 → 74 ms (0.76) |
| `AggressiveInlining` for `GradientPieces.GetStep` (`GradientPieces.cs:202`), and `MinNative` in place of the three `Min` of `GradientKernels.AddPattern` (`GradientKernels.cs:432`) | `Shadows` 0.92, `Glass cards` 0.94, `Blurred window` 0.93, `Soft icons` 0.94 | `Shadows` 0.99, nothing proven |
| `SkipLocalsInit` for `CellShape.Compute` (`CellShape.cs:191`) | `Moving shapes` 0.97, `Small groups` 0.99 | 1.00 |
| `AggressiveInlining` for `GpuInstance.CreateTile` (`GpuStructures.cs:256`) | Processor, all shapes new: `Map` 0.93 to 0.95, `Dashboard` 0.96, `Cut pictures` 0.98 | `Map` 1.00 |
| Rows of the target that are 64 bytes longer | `Editor` 1.85 → 1.65 ms (0.89), `Page` 0.96, `List` and `Icons` 0.99 to 1.00 | Not measured |

Why they help:

- **`GetStep`** is called four times for every four pixels. Its argument and its result go over the stack. `Vector128.Min` takes 11 instructions without AVX-512 because of NaN and -0, and `MinNative` takes one.
- **`CellShape.Compute`** clears 2736 bytes of its stack in each call.
- **`CreateTile`** writes its 16 bytes in pieces into a buffer of the caller, which then reads them as a whole. The processor waits there: 15.6 % of the time of the changed `Map` is at this one instruction in `TileCache.Complete` (`TileCache.cs:575`).
- **Longer rows:** a row of 3072 pixels has 12288 bytes, a multiple of 4096. All rows of a glyph then share one set of the first cache, which holds 12 lines, and push each other out. `CellTarget.TryDrawGlyph` writes column by column, which makes it worse. Writing row by row could help without a longer row, and also where the memory belongs to the caller. This is not tried.

### Four samples at once

`CellSamples.AddEdge` handles one sample after the other. `Math.Clamp` has branches that the processor cannot predict there, and the conversion to `int` takes 7 more instructions because it saturates. Both happen twice for a sample. This loop replaces it:

<!-- does not compile: a part of an internal method -->
```csharp
        const int units = 128;
        ref var sampleColumns = ref MemoryMarshal.GetReference(TileCoverage.SampleColumns);
        var margins = Vector128.Create(margin);
        for (var i = first & ~3; i < end; i += 4)
        {
            var samples = Vector128.Create(i) + Vector128<int>.Indices;
            var four = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref sampleColumns, i & (SampleCount - 1)))).AsSByte();
            var columns = Vector128.WidenLower(Vector128.WidenLower(four));
            var x = Vector128.Create((float)line.X)
                + Vector128.ConvertToSingle((samples << 7) + Vector128.Create(units / 2 - line.Y)) * Vector128.Create(line.Slope);
            var distance = (x - Vector128.ConvertToSingle((columns << 7) + Vector128.Create(units / 2))) * (1f / 2048);
            var ofLeft = GetIndices(distance - margins, samples);
            var ofRight = GetIndices(distance + margins, samples);
            if (i >= first && i + 4 <= end)
            {
                AddFour(ref left, ofLeft, sign);
                AddFour(ref right, ofRight, sign);
                continue;
            }
            for (var j = Math.Max(first - i, 0); j < Math.Min(end - i, 4); j++)
            {
                Unsafe.Add(ref left, ofLeft[j]) += (short)sign;
                Unsafe.Add(ref right, ofRight[j]) += (short)sign;
            }
        }

        // Two moves to registers of 64 bits. An index that is not constant goes over the stack.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void AddFour(ref short sums, Vector128<int> indices, int sign)
        {
            ulong low = indices.AsUInt64().ToScalar(), high = indices.AsUInt64().GetElement(1);
            Unsafe.Add(ref sums, (nint)(uint)low) += (short)sign;
            Unsafe.Add(ref sums, (nint)(low >> 32)) += (short)sign;
            Unsafe.Add(ref sums, (nint)(uint)high) += (short)sign;
            Unsafe.Add(ref sums, (nint)(high >> 32)) += (short)sign;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<int> GetIndices(Vector128<float> distance, Vector128<int> samples)
        {
            var inside = Vector128.MinNative(Vector128.MaxNative(distance, Vector128<float>.Zero), Vector128.Create((float)TileSize));
            return (Vector128.ConvertToInt32Native(Vector128.Ceiling(inside)) << 4) + (samples & Vector128.Create(SampleCount - 1));
        }
```

- **In `GetMasks`,** `left` and `right` are cleared once before the rows. The loop over the columns then stores zeros right after it has read the sums. This works because all rows read the same columns.
- **The details count in NativeAOT:** with `* 128` and `* 16` in place of the shifts, and without the two `AggressiveInlining`, the scene takes 0.88 and not 0.80.
- **After it,** `GetMasks` still takes 44 % of the scene and `SampledCell.Blend` 26 %. `Blend` loads, mixes and stores each of the 16 samples of a pixel on its own.
- **The same loop is in `TileCoverage.AddSamples`** (`TileCoverage.cs:200-220`), which takes 38.5 % of the tiles of a path with many crossing curves (`Tile Cubics`, 7.0 ms). It is not tried there.

### The renderer without a GPU

| Method | Share of the time | What is bad | What to try |
| :--- | :--- | :--- | :--- |
| `CellShape.Compute` | `Moving shapes` 37 %, `Small groups` 32, `Cut pictures` 29, `List` 23, `Blended cards` 16 | 2040 instructions and a stack of 3 KB. Round corners take 13 % of `Moving shapes`: they load the same matrix from memory for each four pixels, then a root and two divisions | Compute the matrix divided by the radii, and the square of the scale, once per cell |
| `CellCoverage.Compute` | `Map` 22 %, `Icons` 16, `Dashboard` 16 | Nothing stands out | It clears each column to its end, and only needs those up to `box.LastColumn + 2` |
| `SrgbKernels.Encode` | Up to 20 %, in `Icons` | Fixed in `19659dd`: 28 % less time | |
| `CellTarget.TryDrawGlyph` | `Editor` 27 %, `Page` 24 | One store takes 17 % of `Editor`: the cache, as above | Rows in place of columns |
| `SpanHelpers.Fill<int>` | `Editor` 22 % | The speed of the memory: cells with one color | Nothing |
| `ShadowKernels.ComputeShares`, `Sum.GetShare`, `Sum.AddCorners` | `Shadows` 22, 22 and 9 % | A division per row, and each sum waits for the one before | Two sums side by side |
| `GradientKernels.AddPattern` | `Shadows` 10 %, `Blurred window` 9, `Soft icons` 7, `Glass cards` 6, without `GetStep` | A division by 255 or 1023, and the check of the static field `s_pattern` in the loop | Two tables that are already divided |
| `CellShape.GetPart` | `Nested layers` 16 %, `List` 10, `Dashboard` 8 | Spread evenly, much of it saves registers | |
| `BlurKernels.ReadCell` | `Soft icons` 12 %, `Blurred window` and `Glass cards` 9 | Not looked at in detail | |

Smaller things:

- **NaN is removed with a comparison and an `and`** in `GradientKernels.cs:175`, `271`, `442` and `ShadowKernels.cs:197`. The new `Vector128Helper.ClipNegative` does it with one instruction on x64.
- **`Vector128.Narrow`** in `CellCoverage.cs:504-506` and `TextColors.cs:126` first cuts off the upper halves. Where the numbers fit, one pack instruction is enough.

### The work of the processor for the GPU

`FrameBuilder` and `TileCache` with another scale for each frame, so all shapes are made again.

| Method | Share of the time | What is bad | What to try |
| :--- | :--- | :--- | :--- |
| `FrameBuilder.AddGlyph` (`FrameBuilder.Glyphs.cs:303`) | `Page` 36 % | The constructor of `GlyphStrike` is a call for each glyph, and its result is read as a whole right after it was written in pieces: 6.8 % at one instruction, two more such copies 3.2 % each. Clearing the stack takes about 8 %, the hash 5.4 % | The strike is the same for a whole run. Make it, its hash and its identity once per run |
| `TileCache.Complete` | `Map` 17.5 % | `CreateTile`, as above | Proven above |
| `TileBuilder.Walk` and `End` | `Map` 11 and 13 %, `Cut pictures` 12 and 13 | Waits at the copies of `TileRun` and `PathTile`, and at `pminuw` over the edges in `GetBox` | [Not the copies](#what-brings-nothing) |
| The lookup in `UnsafeDictionary<PathKey, int>` | `Icons` 12 %, `Map` 8 | Entries of 120 bytes: it misses the cache at the bucket and at the entry, and a `div` finds the bucket | The hashes in an array of their own |
| `FrameBuilder.AddPath` | 7 to 11 % | Copies of values that were written in pieces, about 6 %, and 576 bytes of stack to clear | `SkipLocalsInit`, and write into the list in place |
| `FrameBuilder.Divide` | `Cut pictures` 15 % | Not looked at in detail | |
| `ShapeFormula.TryInitialize`, `AddFormula` | `Moving shapes` 13 % each | Not looked at in detail | |
| `Memmove` | `Moving shapes` 10 %, `Map` and `Icons` 6 to 10 | Large values that are copied into lists | Write them in place |

**Methods that clear much of their stack in each call.** `SkipLocalsInit` is only proven for the first one. Before it goes to another one, check that the method writes each byte before it reads it.

| Method | Bytes |
| :--- | --: |
| `CellShape.Compute` | 2736 |
| `CellFrame.AddShadow` | 1200 |
| `TileCache.KeepIndices` | 1200 |
| `FrameBuilder.AddTileClip` | 960 |
| `CellFrame.TryAddBlur` | 912 |
| `CellFrame.AddPainting`, `TileCache.GetClipTiles` | 768 |
| `PictureRecorder.EndLayer`, `TileCache.GetTiles` | 720 |
| `FrameBuilder.AddShadow`, `FrameBuilder.AddClip` | 672 |
| `FrameBuilder.AddPath` | 576 |
| `ImageSampler.Read` | 480 |
| `FrameBuilder.AddGlyph` | 432 |
| `CellPainter.DrawLayer` | 336 |

### What brings nothing

In the code of the renderers, tried in the same way:

- **Copies of `TileRun` and `PathTile` in `TileBuilder` in the sizes in which they were written.** Two thirds of the samples of `Tile Polyline` are at these copies. They disappear, and the time stays the same: 1.03 for the polyline, 0.99 to 1.00 for text, curves, circles and stars.
- **Rows without edges left out in `CellSamples.GetMasks`:** nearly every row has edges. `Seamless map` takes 1.03.
- **`SkipLocalsInit` for `CellPainter.DrawLayer`:** `Nested layers` 0.99 to 1.00.

In the code that `windows-x64` changes, beside what its commits name:

- **`JpegKernels.DoubleWidth` with AVX2:** 141 → 81 ns for the kernel, but a photo in 4:2:2 only gets 2.5 % faster.
- **The kernels for points:** the loops with AVX2 and AVX-512 pay off, and the ones with 128 bits are near their limit.
- **Flattening and strokes:** no waits, and about 1 % of a scene.
- **Oklab:** nearly all of its 65 ns are six cube roots of the C library. Our own would change the last bits of the results.
- **Shaping of text:** HarfBuzz takes 56 % of the time to load `Page`.

## The messages of the failed tests

### NVIDIA GeForce RTX 4070: 9 failed

`BitmapRendererTests.RandomImages_LookTheSame (EncodedSrgb)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      235

Assert.IsLessThanOrEqualTo(20, largeCount)

Output:
TestContext Messages:
Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 4033 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
Image 3, Bitmap 330 × 235, Bgra8Srgb, Straight, Linear, image: 1147 pixels differ by more than 1, 3 of them by more than 5, and 7 at most: pixel 208, 34 is #1d8edd instead of #168ddd
Image 7, Bitmap 440 × 365, Bgra8Srgb, Straight, Cubic, image: 109 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 218, 72 is #4dc9aa instead of #50c9aa
Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
Image 11, Bitmap 29 × 25, Bgra8Srgb, Straight, Linear, image: 891 pixels differ by more than 1, 4 of them by more than 5, and 7 at most: pixel 259, 235 is #c12981 instead of #c12281
Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 5325 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8b
Image 19, Bitmap 261 × 358, Rgba8Srgb, PremultipliedLinear, Linear, image: 1496 pixels differ by more than 1, 11 of them by more than 5, and 9 at most: pixel 161, 210 is #80385b instead of #802f5a
Image 25, Bitmap 208 × 470, Bgra8Srgb, Straight, LinearMipmap, image: 1073 pixels differ by more than 1, 5 of them by more than 5, and 8 at most: pixel 31, 0 is #17b890 instead of #0fb990
Image 27, Bitmap 90 × 93, Rgb10Srgb, Opaque, Linear, image: 101 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 215, 108 is #c00ec5 instead of #c00ac5
Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 8 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
Image 33, Bitmap 275 × 410, Gray8Srgb, Opaque, LinearMipmap, image: 1543 pixels differ by more than 1, 8 of them by more than 5, and 10 at most: pixel 115, 180 is #171717 instead of #0d0d0d
Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4569 pixels differ by more than 1, 39 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 137 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 198, 150 is #804911 instead of #804a15
Image 41, Bitmap 415 × 459, Rgb10Srgb, Opaque, LinearMipmap, image: 94 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 32, 167 is #b11565 instead of #b11165
Image 43, Bitmap 380 × 474, Bgra8Srgb, Straight, Linear, image: 1051 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 163, 145 is #1a4f78 instead of #144e78
Image 44, Bitmap 1 × 5, Gray8Srgb, Opaque, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 214 at most: pixel 233, 180 is #0b0b0b instead of #e1e1e1
Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3592 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
Image 50, Bitmap 284 × 290, Gray8Srgb, Opaque, Linear, pattern Clamp Clamp: 1150 pixels differ by more than 1, 10 of them by more than 5, and 10 at most: pixel 197, 15 is #161616 instead of #0c0c0c
Image 56, Bitmap 416 × 207, Gray8Srgb, Opaque, LinearMipmap, pattern Clamp None: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 99, 120 is #585858 instead of #565656
Image 57, Bitmap 46 × 107, RgbaF16Linear, Straight, LinearMipmap, image: 19 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 119, 199 is #64605e instead of #645d5e
Image 58, Bitmap 4 × 4, Rgb10Srgb, Opaque, Linear, pattern Clamp Repeat: 30 pixels differ by more than 1, 2 of them by more than 5, and 9 at most: pixel 298, 14 is #08036f instead of #090c70
Image 59, Bitmap 4 × 84, Bgra8Srgb, Straight, Linear, image: 864 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 283, 103 is #833323 instead of #832e22
Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 1065 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 240, 15 is #6e3cb7 instead of #6e36b7
Image 67, Bitmap 90 × 70, Rgb10Srgb, Opaque, Linear, image: 97 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 78, 78 is #0adab4 instead of #05dab4
Image 72, Bitmap 245 × 286, Rgba8Srgb, Opaque, LinearMipmap, pattern None Repeat: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 41, 166 is #745d57 instead of #745e59
Image 73, Bitmap 33 × 12, Bgra8Srgb, Straight, LinearMipmap, image: 825 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 175, 70 is #aa6814 instead of #aa6710
Image 74, Bitmap 333 × 297, Gray8Srgb, Opaque, Linear, pattern Clamp Mirror: 7 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 312, 47 is #3e3e3e instead of #3b3b3b
Image 83, Bitmap 107 × 86, Rgb10Srgb, Opaque, Linear, image: 89 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 126, 131 is #507808 instead of #507703
Image 87, Bitmap 79 × 24, Rgba8Srgb, Opaque, Cubic, image: 12 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 60, 46 is #3c0684 instead of #3c0884
Image 88, Bitmap 5 × 3, Gray8Srgb, Opaque, LinearMipmap, pattern Repeat Clamp: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 191, 190 is #474747 instead of #494949
Image 89, Bitmap 480 × 401, Bgra8Srgb, Straight, LinearMipmap, image: 964 pixels differ by more than 1, 3 of them by more than 5, and 6 at most: pixel 150, 12 is #27c1c4 instead of #21c1c4
Image 90, Bitmap 29 × 80, Gray8Srgb, Opaque, Linear, pattern Repeat Repeat: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 230, 118 is #377a39 instead of #357837
Image 91, Bitmap 32 × 106, Bgra8Srgb, Straight, Linear, image: 1078 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 292, 2 is #2e69a4 instead of #2968a4
31140 of 7372800 pixels differ by 2 to 5, and 235 by more
```

`BitmapRendererTests.RandomImages_LookTheSame (Linear)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      234

Assert.IsLessThanOrEqualTo(20, largeCount)

Output:
TestContext Messages:
Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 3785 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
Image 3, Bitmap 330 × 235, Bgra8Srgb, Straight, Linear, image: 993 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 39, 160 is #33c1c3 instead of #2dc1c3
Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
Image 11, Bitmap 29 × 25, Bgra8Srgb, Straight, Linear, image: 312 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 71, 76 is #b54b8a instead of #b5488a
Image 14, Bitmap 95 × 60, Bgra8Srgb, Straight, Cubic, pattern Repeat Mirror: 4 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 98, 8 is #94906c instead of #948e6c
Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 4994 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8c
Image 19, Bitmap 261 × 358, Rgba8Srgb, PremultipliedLinear, Linear, image: 3124 pixels differ by more than 1, 25 of them by more than 5, and 10 at most: pixel 247, 212 is #13be92 instead of #09bf91
Image 25, Bitmap 208 × 470, Bgra8Srgb, Straight, LinearMipmap, image: 2449 pixels differ by more than 1, 2 of them by more than 5, and 7 at most: pixel 31, 0 is #17c294 instead of #10c394
Image 27, Bitmap 90 × 93, Rgb10Srgb, Opaque, Linear, image: 102 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 215, 108 is #c00ec5 instead of #c00ac5
Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 6 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
Image 33, Bitmap 275 × 410, Gray8Srgb, Opaque, LinearMipmap, image: 1429 pixels differ by more than 1, 8 of them by more than 5, and 10 at most: pixel 115, 180 is #171717 instead of #0d0d0d
Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4268 pixels differ by more than 1, 38 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 282, 44 is #90630a instead of #906308
Image 41, Bitmap 415 × 459, Rgb10Srgb, Opaque, LinearMipmap, image: 98 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 32, 167 is #b11565 instead of #b11165
Image 43, Bitmap 380 × 474, Bgra8Srgb, Straight, Linear, image: 1100 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 135, 20 is #8d3a94 instead of #8c3594
Image 44, Bitmap 1 × 5, Gray8Srgb, Opaque, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 214 at most: pixel 233, 180 is #0b0b0b instead of #e1e1e1
Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3341 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
Image 50, Bitmap 284 × 290, Gray8Srgb, Opaque, Linear, pattern Clamp Clamp: 1083 pixels differ by more than 1, 10 of them by more than 5, and 10 at most: pixel 197, 15 is #161616 instead of #0c0c0c
Image 56, Bitmap 416 × 207, Gray8Srgb, Opaque, LinearMipmap, pattern Clamp None: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 99, 120 is #585858 instead of #565656
Image 58, Bitmap 4 × 4, Rgb10Srgb, Opaque, Linear, pattern Clamp Repeat: 29 pixels differ by more than 1, 2 of them by more than 5, and 9 at most: pixel 298, 14 is #08036f instead of #090c70
Image 59, Bitmap 4 × 84, Bgra8Srgb, Straight, Linear, image: 1659 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 304, 87 is #923d32 instead of #923931
Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 75 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 134, 110 is #1fe326 instead of #1ce425
Image 67, Bitmap 90 × 70, Rgb10Srgb, Opaque, Linear, image: 98 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 78, 78 is #0adab4 instead of #05dab4
Image 73, Bitmap 33 × 12, Bgra8Srgb, Straight, LinearMipmap, image: 2334 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 214, 42 is #8e6314 instead of #8e630e
Image 74, Bitmap 333 × 297, Gray8Srgb, Opaque, Linear, pattern Clamp Mirror: 7 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 79, 110 is #272727 instead of #2a2a2a
Image 83, Bitmap 107 × 86, Rgb10Srgb, Opaque, Linear, image: 86 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 126, 131 is #507808 instead of #507703
Image 87, Bitmap 79 × 24, Rgba8Srgb, Opaque, Cubic, image: 11 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 67, 48 is #4607a3 instead of #4609a3
Image 88, Bitmap 5 × 3, Gray8Srgb, Opaque, LinearMipmap, pattern Repeat Clamp: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 191, 190 is #474747 instead of #494949
Image 89, Bitmap 480 × 401, Bgra8Srgb, Straight, LinearMipmap, image: 628 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 258, 163 is #40aabe instead of #3ba9bf
Image 91, Bitmap 32 × 106, Bgra8Srgb, Straight, Linear, image: 41 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 283, 1 is #d44b2d instead of #d44b2b
31831 of 7372800 pixels differ by 2 to 5, and 234 by more
```

`ImageRenderingTests.Images_HaveTheirColors (Gpu)`

```text
Assertion failed.
Image 152, Bitmap 92 × 14, Rgba8Srgb, PremultipliedLinear, LinearMipmap, 27.75795889308581, 5.476522568835188, 73.6222839134849, 16.512720731791443, pixel 83, 32: <0.13635254, 0.6010742, 0.54248047, 0.378851> and not Vector4D { X = 0.146406140658546, Y = 0.5997768999794684, Z = 0.5430602039187854, W = 0.38007564480396866 }, coverage 1

Output:
The largest error of a share: 0.500 of 1/256
```

`ImageRenderingTests.Images_HaveTheirColors (GpuWithDepth)`

```text
Assertion failed.
Image 152, Bitmap 92 × 14, Rgba8Srgb, PremultipliedLinear, LinearMipmap, 27.75795889308581, 5.476522568835188, 73.6222839134849, 16.512720731791443, pixel 83, 32: <0.13635254, 0.6010742, 0.54248047, 0.378851> and not Vector4D { X = 0.146406140658546, Y = 0.5997768999794684, Z = 0.5430602039187854, W = 0.38007564480396866 }, coverage 1
```

`ImageRenderingTests.NineParts_HaveTheirColors (Gpu)`

```text
Assertion failed.
Image 32, Bitmap 21 × 15, Rgba8Srgb, PremultipliedLinear, LinearMipmap, 5.271589799444932, 10.615472328670077, 18.66667502913444, 15 into 18, 3, 145.82124861507737, 75.44823915066581, pixel 38, 87: <0.7402344, 0.020202637, 0.11364746, 0.45423058> and not Vector4D { X = 0.7393357266106014, Y = 0.020426488216761966, Z = 0.1228591147446816, W = 0.4527857296603121 }, coverage 1
```

`ImageRenderingTests.NineParts_HaveTheirColors (GpuWithDepth)`

```text
Assertion failed.
Image 32, Bitmap 21 × 15, Rgba8Srgb, PremultipliedLinear, LinearMipmap, 5.271589799444932, 10.615472328670077, 18.66667502913444, 15 into 18, 3, 145.82124861507737, 75.44823915066581, pixel 38, 87: <0.7402344, 0.020202637, 0.11364746, 0.45423058> and not Vector4D { X = 0.7393357266106014, Y = 0.020426488216761966, Z = 0.1228591147446816, W = 0.4527857296603121 }, coverage 1
```

`VulkanRendererTests.RenderToBitmap_IsTheBitmapOfTheCpu (True,Linear)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Byte 2872: 148 and 150

upper bound: 1
actual:      2

Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - actual.Pixels[i]))
```

`VulkanRendererTests.Render_DrawsThePixelsOfABitmap (B8_G8_R8_A8_UNorm_SRgb,Bgra8Srgb,Opaque)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Byte 170: 63 and 65

upper bound: 1
actual:      2

Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - actual.Pixels[i]))
```

`VulkanRendererTests.Render_DrawsThePixelsOfABitmap (R8_G8_B8_A8_UNorm_SRgb,Rgba8Srgb,Opaque)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Byte 170: 63 and 65

upper bound: 1
actual:      2

Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - actual.Pixels[i]))
```

### AMD Radeon RX 7600 XT: 3 failed

`AreaRenderingTests.Area_IsAsInACompleteFrame (Text, Pictures,16,True,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 8, frame 2, area 66, 64, 265, 187, pixel 151, 150, in the area: True: FFE3C386 and not FFE4C386. 1 pixels are wrong.
```

`BlendingTests.ManyLayersThatAreAlmostTransparent`

```text
Assertion failed. Expected values to be equal.

expected: 255
actual:   254

Assert.AreEqual(255, Draw(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, default))
```

`GradientRenderingTests.TargetsWithFewBits_HaveAPatternAgainstBands (R10_G10_B10_A2_UNorm)`

```text
Assertion failed. Expected values to be equal.
Limits: pixel 1.5, block 0.4, and the error of the target itself. Steps of 1023:
WRONG dark, Linear: pixel 1.230, block 0.306; plain colors: pixel 0.759, block 0.483
WRONG dark, EncodedSrgb: pixel 1.230, block 0.296; plain colors: pixel 0.746, block 0.408
WRONG bright, Linear: pixel 1.485, block 0.558; plain colors: pixel 1.038, block 0.756
      bright, EncodedSrgb: pixel 1.237, block 0.287; plain colors: pixel 0.752, block 0.561
      fast, Linear: pixel 1.635, block 0.705; plain colors: pixel 1.183, block 0.813
      fast, EncodedSrgb: pixel 1.463, block 0.563; plain colors: pixel 0.997, block 0.597
      clipped, Linear: pixel 1.602, block 0.618; plain colors: pixel 1.167, block 0.813
      clipped, EncodedSrgb: pixel 1.469, block 0.513; plain colors: pixel 0.977, block 0.595
      shadow on white, Linear: pixel 1.182, block 0.234; plain colors: pixel 0.710, block 0.404
      shadow on white, EncodedSrgb: pixel 0.992, block 0.078; plain colors: pixel 0.721, block 0.203
      shadow on gray, Linear: pixel 1.420, block 0.635; plain colors: pixel 1.109, block 0.775
      shadow on gray, EncodedSrgb: pixel 1.071, block 0.173; plain colors: pixel 0.594, block 0.109
      light on black, Linear: pixel 1.129, block 0.207; plain colors: pixel 0.669, block 0.215
      light on black, EncodedSrgb: pixel 0.987, block 0.182; plain colors: pixel 0.747, block 0.339
      light on gray, Linear: pixel 1.469, block 0.682; plain colors: pixel 1.082, block 0.775
      light on gray, EncodedSrgb: pixel 1.067, block 0.125; plain colors: pixel 0.581, block 0.342
      red on white, Linear: pixel 1.179, block 0.232; plain colors: pixel 0.710, block 0.404
      red on white, EncodedSrgb: pixel 1.000, block 0.250; plain colors: pixel 0.721, block 0.203
      half blue on gray, Linear: pixel 1.656, block 0.647; plain colors: pixel 1.170, block 0.624
      half blue on gray, EncodedSrgb: pixel 1.485, block 0.261; plain colors: pixel 0.676, block 0.372
      bright with an opacity, Linear: pixel 1.629, block 0.686; plain colors: pixel 1.149, block 1.018
      bright with an opacity, EncodedSrgb: pixel 1.189, block 0.236; plain colors: pixel 0.699, block 0.585
      opaque with an opacity on gray, Linear: pixel 1.422, block 0.667; plain colors: pixel 1.052, block 0.940
      opaque with an opacity on gray, EncodedSrgb: pixel 1.106, block 0.173; plain colors: pixel 0.625, block 0.479
      opaque with an opacity on white, Linear: pixel 1.238, block 0.283; plain colors: pixel 0.753, block 0.732
      opaque with an opacity on white, EncodedSrgb: pixel 1.013, block 0.078; plain colors: pixel 0.524, block 0.352

expected: 0
actual:   3

Assert.AreEqual(0, wrong)
```

### AMD Radeon Graphics, in the processor: 58 failed

`AreaRenderingTests.Area_IsAsInACompleteFrame (All,12,False,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 0, frame 7, area 43, 6, 154, 63, pixel 98, 6, in the area: True: FFAD93A7 and not FFAD93A8. 407 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (All,12,True,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 0, frame 7, area 43, 6, 154, 63, pixel 102, 6, in the area: True: FFAD94A9 and not FFAD95A9. 414 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Clips, Modes, Filters, Backdrops,12,True,B8_G8_R8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 6, frame 5, area 108, 0, 241, 147, pixel 108, 145, in the area: True: FFD0C3C3 and not FFCFC2C1. 5 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Gradients, Clips, Filters,10,True,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 0, frame 3, area 62, 24, 206, 202, pixel 92, 24, in the area: True: FF9CEDF5 and not FF9DEDF5. 1116 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Gradients, Layers, LongPaths,12,False,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 1, frame 0, area 22, 30, 200, 187, pixel 198, 30, in the area: True: FF869CBB and not FF829CBD. 36 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Gradients, Layers, Seamless,12,False,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 0, frame 2, area 202, 24, 226, 33, pixel 216, 24, in the area: True: FFEEF7F6 and not FFF4FAF9. 7 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Gradients, Modes,10,True,B8_G8_R8_A8_UNorm)`

```text
Assertion failed.
Scene 1, frame 1, area 67, 139, 91, 151, 176, 53, 262, 209, pixel 88, 139, in the area: True: FFE3D0F1 and not FFE1CEF1. 13 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Images, Pictures,16,False,R10_G10_B10_A2_UNorm)`

```text
Assertion failed.
Scene 0, frame 3, area 62, 24, 206, 202, pixel 65, 35, in the area: True: FCCAE97C and not FCDAF180. 16 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Images, Text, Filters,10,False,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 0, frame 0, area 114, 145, 193, 197, 241, 10, 260, 11, pixel 255, 10, in the area: True: FFFDFCFC and not FFFDFDFC. 1 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Layers, Filters, Backdrops,12,False,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 1, frame 0, area 22, 30, 200, 187, pixel 99, 31, in the area: True: FFFBF9FB and not FFFBF9FC. 608 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Modes, Seamless, Backdrops,12,False,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 4, frame 5, area 117, 116, 254, 192, pixel 240, 116, in the area: True: 80006B7F and not 85276D84. 44 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Text, Pictures, Backdrops,12,True,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 6, frame 7, area 101, 146, 135, 172, pixel 124, 147, in the area: True: FFB1DACA and not FFB2DACB. 53 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame (Text, Pictures,16,True,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 8, frame 2, area 66, 64, 265, 187, pixel 151, 150, in the area: True: FFE3C386 and not FFE4C386. 1 pixels are wrong.
```

`AreaRenderingTests.Area_IsAsInACompleteFrame_WithNumbersOfAnyKind (R16_G16_B16_A16_Float)`

```text
Assertion failed. Expected values to be equal.
Scene 3, pixel 208, 21, in the area: True, area 147, 177, 314, 202, 201, 5, 304, 97

expected: <0.8930664, 0.9838867, 0.88916016, 1>
actual:   <0.8930664, 0.98339844, 0.88916016, 1>

Assert.AreEqual(isInArea ? expected[i] : ground.ToVector4(), actual[i])
```

`AreaRenderingTests.Area_IsAsInACompleteFrame_WithNumbersOfAnyKind (R32_G32_B32_A32_Float)`

```text
Assertion failed. Expected values to be equal.
Scene 3, pixel 201, 14, in the area: True, area 147, 177, 314, 202, 201, 5, 304, 97

expected: <0.9999991, 0.9999983, 0.99999785, 1>
actual:   <0.99999887, 0.99999815, 0.99999756, 1>

Assert.AreEqual(isInArea ? expected[i] : ground.ToVector4(), actual[i])
```

`AreaRenderingTests.LargeAreas_AreAsInACompleteFrame (Gradients, Images, Clips, Layers,16,False,R8_G8_B8_A8_UNorm)`

```text
Assertion failed.
Scene 1, frame 2, area 1, 66, 271, 173, pixel 224, 168, in the area: True: FFFAFAFA and not FFDDDCDD. 19 pixels are wrong.
```

`AreaRenderingTests.LargeAreas_AreAsInACompleteFrame (Gradients, Images, Layers,16,True,R8_G8_B8_A8_UNorm_SRgb)`

```text
Assertion failed.
Scene 0, frame 3, area 62, 24, 206, 202, pixel 98, 72, in the area: True: FFBEABBA and not FFBFABBA. 1 pixels are wrong.
```

`BlendModeRenderingTests.RandomTrees_AreTheSameAsTheReference (R16_G16_B16_A16_UNorm,Linear,False,4,False)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Tree 69, pixel 16, 17: Vector4D { X = 0.37402915954589844, Y = 0.48561838269233704, Z = 0.38622111082077026, W = 0.615716814994812 } instead of Vector4D { X = 0.3960483275990341, Y = 0.5501249637818936, Z = 0.4553711083064111, W = 0.6650090718648228 }

upper bound: 1.30361198189425
actual:      17.63324935883841

Assert.IsLessThanOrEqualTo(0.6 + allowed * 255 * 3, Vector4D.GetError(expected, actual) * 255)
```

`BlendingTests.ManyLayersThatAreAlmostTransparent`

```text
Assertion failed. Expected values to be equal.

expected: 255
actual:   254

Assert.AreEqual(255, Draw(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, default))
```

`GradientRenderingTests.TargetsWithFewBits_HaveAPatternAgainstBands (R10_G10_B10_A2_UNorm)`

```text
Assertion failed. Expected values to be equal.
Limits: pixel 1.5, block 0.4, and the error of the target itself. Steps of 1023:
WRONG dark, Linear: pixel 1.230, block 0.306; plain colors: pixel 0.759, block 0.483
WRONG dark, EncodedSrgb: pixel 1.230, block 0.296; plain colors: pixel 0.746, block 0.408
WRONG bright, Linear: pixel 1.485, block 0.558; plain colors: pixel 1.038, block 0.756
      bright, EncodedSrgb: pixel 1.237, block 0.287; plain colors: pixel 0.752, block 0.561
      fast, Linear: pixel 1.635, block 0.705; plain colors: pixel 1.183, block 0.813
      fast, EncodedSrgb: pixel 1.463, block 0.563; plain colors: pixel 0.997, block 0.597
      clipped, Linear: pixel 1.602, block 0.618; plain colors: pixel 1.167, block 0.813
      clipped, EncodedSrgb: pixel 1.469, block 0.513; plain colors: pixel 0.977, block 0.595
      shadow on white, Linear: pixel 1.182, block 0.234; plain colors: pixel 0.710, block 0.404
      shadow on white, EncodedSrgb: pixel 0.992, block 0.078; plain colors: pixel 0.721, block 0.203
      shadow on gray, Linear: pixel 1.420, block 0.635; plain colors: pixel 1.109, block 0.775
      shadow on gray, EncodedSrgb: pixel 1.071, block 0.173; plain colors: pixel 0.594, block 0.109
      light on black, Linear: pixel 1.129, block 0.207; plain colors: pixel 0.669, block 0.215
      light on black, EncodedSrgb: pixel 0.987, block 0.182; plain colors: pixel 0.747, block 0.339
      light on gray, Linear: pixel 1.469, block 0.682; plain colors: pixel 1.082, block 0.775
      light on gray, EncodedSrgb: pixel 1.067, block 0.125; plain colors: pixel 0.581, block 0.342
      red on white, Linear: pixel 1.179, block 0.232; plain colors: pixel 0.710, block 0.404
      red on white, EncodedSrgb: pixel 1.000, block 0.250; plain colors: pixel 0.721, block 0.203
      half blue on gray, Linear: pixel 1.656, block 0.647; plain colors: pixel 1.170, block 0.624
      half blue on gray, EncodedSrgb: pixel 1.485, block 0.261; plain colors: pixel 0.676, block 0.372
      bright with an opacity, Linear: pixel 1.629, block 0.686; plain colors: pixel 1.149, block 1.018
      bright with an opacity, EncodedSrgb: pixel 1.189, block 0.236; plain colors: pixel 0.699, block 0.585
      opaque with an opacity on gray, Linear: pixel 1.422, block 0.667; plain colors: pixel 1.052, block 0.940
      opaque with an opacity on gray, EncodedSrgb: pixel 1.106, block 0.173; plain colors: pixel 0.625, block 0.479
      opaque with an opacity on white, Linear: pixel 1.238, block 0.283; plain colors: pixel 0.753, block 0.732
      opaque with an opacity on white, EncodedSrgb: pixel 1.013, block 0.078; plain colors: pixel 0.524, block 0.352

expected: 0
actual:   3

Assert.AreEqual(0, wrong)
```

`ImageRenderingTests.AnImageWithItsSize_KeepsItsBytes (R8_G8_B8_A8_UNorm,EncodedSrgb)`

```text
Assertion failed. Expected values to be equal.
300, 10, LinearMipmap, 1 quarter turns, pixel 0, 0

expected: #00254a
actual:   #46d086

Assert.AreEqual(expected[i], pixels[(int)place.Y * all + (int)place.X])
```

`ImageRenderingTests.AnImageWithItsSize_KeepsItsBytes (R8_G8_B8_A8_UNorm_SRgb,Linear)`

```text
Assertion failed. Expected values to be equal.
300, 10, LinearMipmap, 1 quarter turns, pixel 0, 0

expected: #00254a
actual:   #46d086

Assert.AreEqual(expected[i], pixels[(int)place.Y * all + (int)place.X])
```

`ImageRenderingTests.FewTextures_GiveTheSamePicture (True)`

```text
Assertion failed. Expected value to be less than the upper bound.
Pixel 56, 8: <0.6796875, 0.0056152344, 0.015991211, 1> and not <0.06298828, 0.0021209717, 0.390625, 1>

upper bound: 1E-05
actual:      0.6166992

Assert.IsLessThan(1e-5f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)))
```

`LargeAreaTests.RandomPictures_LookTheSameWithAndWithoutAreas (False,None)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Picture 23, pixel 104, 0: <0.93310547, 0.24157715, 0.24157715, 1> instead of <0.99902344, 0.24157715, 0.24157715, 1>

upper bound: 0.001
actual:      0.06591797

Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)))
```

`LargeAreaTests.RandomPictures_LookTheSameWithAndWithoutAreas (True,None)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Picture 19, pixel 112, 0: <0.927967, 0.9353076, 0.94655615, 1> instead of <0.9426306, 0.9343922, 0.95845604, 1>

upper bound: 0.001
actual:      0.014663577

Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)))
```

`LargeAreaTests.RandomPictures_LookTheSameWithAndWithoutAreas (True,Rgb)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Picture 19, pixel 112, 0: <0.927967, 0.9353076, 0.94655615, 1> instead of <0.9426306, 0.9343922, 0.95845604, 1>

upper bound: 0.001
actual:      0.014663577

Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)))
```

`LayerFilterRenderingTests.ManyFilters_ShareTheirPassesAndPages`

```text
Assertion failed. Expected values to be equal.
Pixel 65, 3: <0.8309843, 0.8309843, 1, 1> instead of <0.59251416, 0.59251416, 1, 1>, with pages of 160 x 32, 160 x 8, 160 x 96, 160 x 128 instead of 160 x 96, 160 x 64, 160 x 128, 32 x 16, 160 x 16

expected: 0
actual:   0.2384701371192932

Assert.AreEqual(0, errors[worst])
```

`LayerRenderingTests.ManyImagesAndLayers_NeedSeveralBatches`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Pixel 6, 0: <0.45022428, 0.45022428, 0.45022428, 1> instead of <0.3515625, 0.3515625, 0.3515625, 1>

upper bound: 1E-06
actual:      0.09866178035736084

Assert.IsLessThanOrEqualTo(error, largest)
```

`LayerRenderingTests.RandomTrees_AreTheSameAsTheReference (R32_G32_B32_A32_Float,EncodedSrgb,True,4)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Tree 1, pixel 136, 0: Vector4D { X = 0.5239257959544206, Y = 0.826171913701808, Z = 0.6914062216259926, W = 1 } instead of Vector4D { X = 0.5291016288452111, Y = 0.793725058056716, Z = 0.6674953051004279, W = 1 }

upper bound: 0.6
actual:      8.273948189498453

Assert.IsLessThanOrEqualTo(isFloat ? 0.6 : isEncoded ? 3 : 1.1, error)
```

`LayerRenderingTests.RandomTrees_AreTheSameAsTheReference (R32_G32_B32_A32_Float,Linear,False,4)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Tree 1, pixel 136, 0: Vector4D { X = 0.5475143177006225, Y = 0.8331966690875946, Z = 0.6994118712487474, W = 1 } instead of Vector4D { X = 0.5517391992890777, Y = 0.819983366972802, Z = 0.6717880884119817, W = 1 }

upper bound: 0.6
actual:      7.044064623375253

Assert.IsLessThanOrEqualTo(isFloat ? 0.6 : isEncoded ? 3 : 1.1, error)
```

`LayerRenderingTests.RandomTrees_AreTheSameAsTheReference (R32_G32_B32_A32_Float,Linear,True,4)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Tree 1, pixel 136, 0: Vector4D { X = 0.5475143177006225, Y = 0.8331966690875946, Z = 0.6994118712487474, W = 1 } instead of Vector4D { X = 0.5517391992890777, Y = 0.819983366972802, Z = 0.6717880884119817, W = 1 }

upper bound: 0.6
actual:      7.044064623375253

Assert.IsLessThanOrEqualTo(isFloat ? 0.6 : isEncoded ? 3 : 1.1, error)
```

`LayerRenderingTests.RandomTrees_AreTheSameAsTheReference (R8_G8_B8_A8_UNorm,Linear,True,4)`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Tree 1, pixel 136, 0: Vector4D { X = 0.545098066329956, Y = 0.8313725590705872, Z = 0.6980392336845398, W = 1 } instead of Vector4D { X = 0.5517391992890777, Y = 0.819983366972802, Z = 0.6717880884119817, W = 1 }

upper bound: 1.1
actual:      6.6940420445023205

Assert.IsLessThanOrEqualTo(isFloat ? 0.6 : isEncoded ? 3 : 1.1, error)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R32_G32_B32_A32_Float,"Gradients",True)`

```text
Assertion failed. Expected values to be equal.
263 pixels differ, by up to 0.001220703125: picture 15, part 207, 25, 216, 34, pixel 207, 25: <0.010269165, 0.16479492, 0.77197266, 1> instead of <0.009246826, 0.16357422, 0.7709961, 1>, with pages of 320 x 320, 160 x 160, 96 x 80, 48 x 48, 32 x 32, 8 x 32, 16 x 16, 32 x 16 instead of 384 x 320, 192 x 160, 96 x 80, 256 x 192, 64 x 96, 256 x 256, 160 x 128, 256 x 96, 256 x 80

expected: 0
actual:   263

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R32_G32_B32_A32_Float,"Images",False)`

```text
Assertion failed. Expected values to be equal.
4174 pixels differ, by up to 0.1181640625: picture 23, part 67, 42, 157, 180, pixel 129, 137: <0.34155273, 0.75390625, 0.2783203, 1> instead of <0.34570312, 0.6616211, 0.16015625, 1>, with pages of 192 x 160, 64 x 96, 80 x 96, 256 x 192, 192 x 192, 256 x 160, 256 x 256, 32 x 32 instead of 256 x 192, 64 x 96, 128 x 256, 80 x 128, 384 x 320, 256 x 256

expected: 0
actual:   4174

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R32_G32_B32_A32_Float,"Paths",False)`

```text
Assertion failed. Expected values to be equal.
12252 pixels differ, by up to 0.22265625: picture 0, part 0, 40, 74, 146, pixel 17, 122: <0.8378906, 0.8232422, 0.83251953, 1> instead of <0.6875, 0.6254883, 0.6098633, 1>, with pages of 256 x 256, 320 x 320, 48 x 128, 192 x 160, 256 x 80, 128 x 48, 320 x 256 instead of 320 x 320, 192 x 160, 256 x 80, 128 x 48, 256 x 256, 64 x 32, 320 x 256, 160 x 160, 48 x 32, 48 x 128

expected: 0
actual:   12252

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R32_G32_B32_A32_Float,"Rects",True)`

```text
Assertion failed. Expected values to be equal.
567 pixels differ, by up to 0.00732421875: picture 16, part 32, 5, 41, 14, pixel 36, 5: <0.41845703, 0.6196289, 0.4296875, 1> instead of <0.4248047, 0.6269531, 0.43188477, 1>, with pages of 320 x 256, 160 x 160, 80 x 80, 128 x 160, 48 x 48, 48 x 32, 16 x 48, 16 x 32 instead of 384 x 320, 320 x 256, 96 x 80, 320 x 320, 160 x 160, 128 x 160, 48 x 48, 48 x 32, 384 x 256

expected: 0
actual:   567

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R32_G32_B32_A32_Float,"WholePixels",False)`

```text
Assertion failed. Expected values to be equal.
9335 pixels differ, by up to 0.1376953125: picture 21, part 74, 108, 160, 171, pixel 90, 157: <0.61083984, 0.8276367, 0.71533203, 1> instead of <0.47314453, 0.703125, 0.60595703, 1>, with pages of 256 x 192, 128 x 128, 320 x 320, 96 x 64, 160 x 192, 48 x 48, 192 x 160, 48 x 80, 256 x 128 instead of 384 x 320, 192 x 160, 320 x 320, 96 x 64, 256 x 192, 160 x 192, 48 x 48, 80 x 128, 80 x 160

expected: 0
actual:   9335

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R8_G8_B8_A8_UNorm,"Gradients",False)`

```text
Assertion failed. Expected values to be equal.
2932 pixels differ, by up to 0.1098039448261261: picture 29, part 20, 4, 118, 123, pixel 52, 94: <0.5529412, 0.7764706, 0.9254902, 1> instead of <0.44313726, 0.6901961, 0.9411765, 1>, with pages of 256 x 256, 128 x 192, 64 x 96, 96 x 80, 192 x 160, 48 x 64, 256 x 192, 320 x 320, 96 x 128 instead of 384 x 320, 192 x 160, 96 x 80, 96 x 128, 128 x 192, 160 x 128, 160 x 160, 256 x 96

expected: 0
actual:   2932

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R8_G8_B8_A8_UNorm,"Images",True)`

```text
Assertion failed. Expected values to be equal.
171 pixels differ, by up to 0.0156862735748291: picture 14, part 186, 55, 195, 64, pixel 193, 55: <0.37254903, 0.38039216, 0.23137255, 0.41568628> instead of <0.38431373, 0.39607844, 0.23921569, 0.42745098>, with pages of 192 x 192, 256 x 192, 96 x 80, 128 x 192, 48 x 160, 256 x 96, 80 x 32, 32 x 64, 32 x 16 instead of 384 x 320, 256 x 192, 192 x 160, 128 x 192, 256 x 256, 256 x 160, 80 x 96, 48 x 160, 64 x 48, 32 x 32, 16 x 32, 16 x 16, 48 x 48

expected: 0
actual:   171

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R8_G8_B8_A8_UNorm,"Paths",True)`

```text
Assertion failed. Expected values to be equal.
84 pixels differ, by up to 0.003921568393707275: picture 0, part 0, 40, 9, 49, pixel 6, 41: <0.91764706, 0.89411765, 0.9019608, 1> instead of <0.9137255, 0.89411765, 0.9019608, 1>, with pages of 256 x 256, 320 x 320, 48 x 128, 192 x 160, 256 x 80, 128 x 48, 320 x 256, 128 x 192 instead of 320 x 320, 192 x 160, 256 x 80, 128 x 48, 256 x 256, 64 x 32, 320 x 256, 160 x 160, 48 x 32, 48 x 128

expected: 0
actual:   84

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R8_G8_B8_A8_UNorm,"Rects",False)`

```text
Assertion failed. Expected values to be equal.
3753 pixels differ, by up to 0.027450978755950928: picture 15, part 28, 127, 153, 132, pixel 39, 131: <0.8117647, 0.7764706, 0.8235294, 1> instead of <0.8117647, 0.7921569, 0.8509804, 1>, with pages of 320 x 320, 384 x 320, 160 x 160, 320 x 256, 80 x 80, 128 x 160, 48 x 48, 32 x 64, 128 x 192 instead of 384 x 320, 320 x 256, 192 x 80, 128 x 160, 48 x 48, 64 x 32

expected: 0
actual:   3753

Assert.AreEqual(0, count)
```

`PartOfAFilterTests.APartOfAFrame_HasTheSamePixels (R8_G8_B8_A8_UNorm,"WholePixels",True)`

```text
Assertion failed. Expected values to be equal.
49 pixels differ, by up to 0.003921568393707275: picture 21, part 74, 108, 83, 117, pixel 75, 108: <0.6509804, 0.7529412, 0.7058824, 1> instead of <0.6509804, 0.7529412, 0.7019608, 1>, with pages of 192 x 192, 128 x 128, 320 x 320, 48 x 48, 160 x 192, 80 x 128, 96 x 80, 32 x 48, 32 x 64, 32 x 16 instead of 384 x 320, 192 x 160, 320 x 320, 96 x 64, 256 x 192, 160 x 192, 48 x 48, 80 x 128, 80 x 160

expected: 0
actual:   49

Assert.AreEqual(0, count)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (All,6,False)`

```text
Assertion failed. Expected condition to be true.
Scene 4, frame 9, swapped 5 and 3 in Root: pixel 230, 100 is FFC4A4BF after FFB199B0, but not in 187, 35, 256, 56, 6, 70, 90, 172

actual: false

Assert.IsTrue(isInArea)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (All,6,True)`

```text
Assertion failed. Expected condition to be true.
Scene 4, frame 9, swapped 5 and 3 in Root: pixel 230, 100 is FFC4A4BF after FFB199B0, but not in 187, 35, 256, 56, 6, 70, 90, 172

actual: false

Assert.IsTrue(isInArea)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Clips, Filters,8,False)`

```text
Assertion failed. Expected values to be equal.
Scene 0, frame 3, added 0 to Root, area 36, 10, 101, 55, 185, 118, 242, 168: 329 pixels of the image are wrong, by up to 20 steps: pixel 63, 34 is FFA7B3B2 and not FF93C0A9, or FF93C0A9 from the edges

expected: 0
actual:   329

Assert.AreEqual(0, count)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Images, Pictures,12,True)`

```text
Assertion failed. Expected condition to be true.
Scene 0, frame 4, added 8 to Root: pixel 24, 3 is FFF1F0EF after FFECEAEA, but not in 89, 151, 256, 192

actual: false

Assert.IsTrue(isInArea)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Layers, Filters, Backdrops,8,False)`

```text
Assertion failed. Expected condition to be true.
Scene 1, frame 2, removed 0 from Layer: pixel 193, 0 is FFFEFEFF after FFFFFEFF, but not in 0, 0, 180, 89

actual: false

Assert.IsTrue(isInArea)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Layers, Seamless,10,True)`

```text
Assertion failed. Expected condition to be true.
Scene 0, frame 3, removed 2 from Root: pixel 168, 8 is FF9CB7D0 after FFBBCED5, but not in 219, 140, 235, 146

actual: false

Assert.IsTrue(isInArea)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Modes,8,False)`

```text
Assertion failed. Expected values to be equal.
Scene 2, frame 8, added 0 to Layer, area 68, 0, 256, 192: 26 pixels of the image are wrong, by up to 254 steps: pixel 240, 41 is FFA3C5FE and not FF808000, or FF808000 from the edges

expected: 0
actual:   26

Assert.AreEqual(0, count)
```

`RedrawRenderingTests.OnlyPixelsInTheArea_Change (Pictures, Backdrops,10,True)`

```text
Assertion failed. Expected values to be equal.
Scene 0, frame 0, , area Everything: 22 pixels of the image are wrong, by up to 44 steps: pixel 251, 131 is FFD3DDE4 and not FFFFFFFF, or FFD3DDE4 from the edges

expected: 0
actual:   22

Assert.AreEqual(0, count)
```

`SeamlessLayerTests.ImagesOfSeveralDraws_AreInTheirOrder`

```text
Assertion failed. Expected value to be less than or equal to the upper bound.
Two textures, pixel 24, 32: <0.031982422, 0.031982422, 0.031982422, 1> instead of <0, 0, 0, 1>

upper bound: 0.002
actual:      0.031982421875

Assert.IsLessThanOrEqualTo(error, largest)
```

`SeamlessLayerTests.WhatHasNoPlaceInTheLists_IsDrawnWithSeams`

```text
Assertion failed. Expected condition to be true.
805 entries

actual: false

Assert.IsTrue(isKnown)
```

`TextureImageTests.Texture_IsDrawnAsABitmapWithTheSamePixels (0)`

```text
Assertion failed. Expected value to be less than the upper bound.
R8_G8_B8_A8_UNorm_SRgb, pixel 40, 0: <0.06339108, 0.088177666, 0.07767954, 1> and not <0.23872375, 0.44104055, 0.38532364, 1>

upper bound: 0.007851562
actual:      0.3528629

Assert.IsLessThan(2.01f / 256, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)))
```

`TextureImageTests.Texture_IsDrawnAsABitmapWithTheSamePixels (2)`

```text
Assertion failed. Expected value to be less than the upper bound.
R8_G8_B8_A8_UNorm_SRgb, pixel 40, 0: <0.06339108, 0.088177666, 0.07767954, 1> and not <0.23872375, 0.44104055, 0.38532364, 1>

upper bound: 0.007851562
actual:      0.3528629

Assert.IsLessThan(2.01f / 256, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)))
```

`TrimTests.TheNextFrame_HasTheSamePixels (0,B8_G8_R8_A8_UNorm_SRgb)`

```text
CollectionAssert.AreEqual failed. Frame 1. Element at index 20257 do not match.
Expected: 4288970938
Actual: 4288971194
```

`TrimTests.TheNextFrame_HasTheSamePixels (1,B8_G8_R8_A8_UNorm_SRgb)`

```text
CollectionAssert.AreEqual failed. Area of frame 1. Element at index 19703 do not match.
Expected: 4292335054
Actual: 4292400590
```

`TrimTests.TheNextFrame_HasTheSamePixels (2,B8_G8_R8_A8_UNorm)`

```text
CollectionAssert.AreEqual failed. Frame 1. Element at index 24636 do not match.
Expected: 4292994009
Actual: 4292994010
```

`TrimTests.TheNextFrame_HasTheSamePixels (3,B8_G8_R8_A8_UNorm)`

```text
CollectionAssert.AreEqual failed. Frame 1. Element at index 196 do not match.
Expected: 4290349518
Actual: 4290349517
```
