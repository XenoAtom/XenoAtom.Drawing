# Benchmarks

Run the same scenes before and after a change to find out which frames get faster and what the change costs elsewhere.

## Measure a computer

Install the .NET SDK from [global.json](../src/global.json), Git and a Vulkan 1.3 driver for each GPU. On macOS, use the bundled MoltenVK or [set up the Vulkan SDK](../site/docs/vulkan.md#vulkan-on-macos) for KosmicKrisp. Use the same driver for both runs. Plug in a laptop. Stop other builds, close busy programs and leave the display still during the run.

From the root, try a short run first.

```sh
cd src/XenoAtom.Drawing.Benchmarks
dotnet run -c Release -- all --quick
```

Check the processor, adapters and drivers at the top. A software driver measures work on the CPU. The quick run has its own file and only checks that the parts run.

For a full report, choose a new file for each build. From the benchmark folder, run this before your change.

```sh
dotnet run -c Release -- all ~/before.md
```

Then run the same parts after the change.

```sh
dotnet run -c Release -- all ~/after.md
```

The command prints the full path of the Markdown report. If you omit the file name, `all` uses the processor name. It runs the processor benchmarks and the scenes on each supported hardware GPU it finds.

**Attach the report to the issue or pull request.** Keep the raw reports and the `.parts.json` files out of the repository. Include the command, the two commits and the result that matters to users.

## Resume or repeat a run

The program saves each part as it finishes. If you stop the run, use the same command with the same build. The `.parts.json` file beside the report lets it pick up missing or failed parts. A failed part leaves the rest of the report usable.

When the program warns that other processes disturbed a measurement, close them and add the names it prints to the command. Named parts run again even if they already have results.

```sh
dotnet run -c Release -- all ~/after.md Dashboard "Moving shapes"
```

| To measure | What to use after `--` |
| :--- | :--- |
| Processor benchmarks alone | `all Processor` |
| The scenes on all GPUs | `all GPU` |
| The best GPU | `gpu` |
| One adapter by number or part of its name | `gpu --adapter 0` |
| Scenes and their pictures | `gpu --images pictures` |
| Vulkan calls with validation | `gpu --debug` |

Keep validation runs separate from timings. Run the [renderer tests](development.md#test-with-vulkan) for each GPU you compare.

## Read the report

Start with **The computer**, the warnings and **What did not run**. Check the commit, runtime, driver and adapter. On Windows and Linux, Drawing and Skia use the same Vulkan device. On macOS, Skia uses Metal. **XenoAtom, Metal** does too, and the other rows of Drawing go through the driver for Vulkan.

**Check the pictures before comparing times.** The table reports the mean difference (out of 255) and the share of pixels differing by over 64. Some differences come from blending or fitting small text. Look at the images if the gap grows. A renderer that left out a layer can look fast.

**Check the clock of the GPU.** The driver can slow down between light frames. The program gives the GPU work before measuring each frame. If more work changes the time enough to trigger a warning, compare only heavy frames.

A number with a range in brackets gives the median of several blocks and the range of those blocks. If a gain is smaller than the variation, repeat the comparison. When scrolling, check the 95th percentile too. It shows delays a median can hide.

## Find the cost of a frame

Read the same row in both scene tables. The processor time ends at submission. GPU time includes copies to the buffers. The two can overlap across frames, so the slower one usually limits how often you can draw.

| Changed | What the row tests |
| :--- | :--- |
| nothing | Draw the same picture again |
| the place | Scroll by whole pixels |
| the place, by parts of a pixel | Scroll so the edges land elsewhere within a pixel |
| what moves | Advance an animation |
| all | Change the scale |
| first frame | Draw the scene for the first time |

The **Nothing** scene gives the cost of an empty frame. Compare **XenoAtom** with **XenoAtom, no depth** to see how much work opaque shapes hide. Use **XenoAtom, sRGB numbers** when comparing with Skia's blending. Check the notes under each table for scenes where the renderers do different work.

**The time of a pixel** gives nanoseconds per pixel. The first layer includes work done once per frame. Each further layer tells you more about the paint or image itself. In the processor benchmarks, compare **All vectors**, **No AVX-512** and **No AVX2** where available to see whether wider loops help.

## Investigate a difference

[Program.cs](../src/XenoAtom.Drawing.Benchmarks/Program.cs) lists smaller studies. Run these in place of `all`.

| Command | What it isolates |
| :--- | :--- |
| `textures --adapter 0` | How texture usage affects the cost of reading the same pixels |
| `sampler` | Hardware filtering against four separate reads on the same GPU |
| `blend` | How much background survives under an almost opaque source |
| `scenes --redraw` | The cost of drawing only a caret or a row |
| `pace` | Which small frames come late on a busy computer, with one thread and with helpers |
| `statistics` | What it costs to [count what a frame does](../site/docs/statistics.md), and to measure the time of the GPU |

For `sampler` and `blend`, choose the device with `XENOATOM_DRAWING_GPU`. These studies run their own shaders. They help separate a difference in the hardware from one in the renderer.

`pace` needs no quiet computer. It starts busy threads of its own, and `--load` says how many. Compare the rows with one thread and with helpers from the same run, because the system also stops a frame that needs no helper.
