# Measuring a computer

One command measures all that decides something, and writes one file: the benchmarks of the processor, and all scenes on each GPU, with our renderer and with Skia. So the numbers of two computers can be compared.

On a Mac, our renderer goes through a driver that translates Vulkan to Metal, and Skia uses Metal itself. On Windows and Linux, both draw on the same Vulkan device.

## How to run it

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) with the version in `src/global.json`, git, and the current driver of each GPU from its maker. It needs Vulkan 1.3. The Vulkan SDK is not needed.
2. Plug in a laptop. Close other programs, minimize the windows that stay, and let no other build, test or benchmark run. Leave the computer alone during the run: a window that moves, such as a video, takes time of the GPU.
3. Go to the folder of the benchmarks, and see that everything runs. This takes a few minutes, and its numbers mean nothing:

```sh
cd src/XenoAtom.Drawing.Benchmarks
dotnet run -c Release -- all --quick
```

4. Look at the first lines that the command writes. They name the processor, and each GPU with its number and its driver:

```text
Processor: AMD Ryzen 9 9950X
GPU 0: NVIDIA GeForce RTX 5080, a GPU with memory of its own, driver NVIDIA 591.44, Vulkan 1.4.325
GPU 1: AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver AMD proprietary driver ..., Vulkan 1.4.315
```

If a GPU is missing or *too old*, its driver is. If one is *a driver in software and not a GPU*, the processor does its work.

5. Measure:

```sh
dotnet run -c Release -- all
```

6. Run the tests of the renderer once for each GPU, with its number. In PowerShell, from the same folder:

```powershell
$env:XENOATOM_DRAWING_GPU = "0"
dotnet test -c Release ../XenoAtom.Drawing.Vulkan.Tests --logger "console;verbosity=detailed" > tests-gpu-0.txt
```

The command shows its progress, and at the end the place of the file, such as `amd-ryzen-9-9950x.md`. Put this file into `doc/benchmarks/`. It names the processor, the GPUs, the drivers and the versions, but not the user or the computer, and it has no paths.

- **A stopped run goes on:** the same command only runs the parts that are missing or have failed. The numbers are in a second file, which ends with `.parts.json` and is not committed.
- **A part that fails** does not end the run. The file says what did not run and why.
- **Other programs:** the command says at its end if they used too much, and names the parts to measure again. Add these names to the same command.

| After `all` | Meaning |
| :--- | :--- |
| `../../doc/benchmarks/my-computer.md` | Where to write the file. It must end with `.md` |
| `Processor` or `GPU` | Only this half |
| `Dashboard "Moving shapes" Codec` | Measures only these parts, also if the file has them. A wrong name shows all of them |
| `--adapter nvidia` | Only this GPU: its number, or a part of its name |
| `--images pictures` | Also writes the pictures of all scenes to this folder |
| `--quick` | Runs everything only a few times, into a file of its own |
| `--debug` | Turns on the validation layer of Vulkan, if the Vulkan SDK is installed |

`gpu` in place of `all` measures only the best GPU, or the one of `--adapter`, and writes a file with its name.

## Reading the same texture with different usages

From the benchmark folder, run `dotnet run -c Release -- textures --adapter 0`. Use a number or part of the name, or leave out `--adapter 0` for the best GPU. The two usages with `MutableSrgb` require a build of XenoAtom.Graphics with that flag. The command says when it leaves them out.

The table gives GPU time in ns per pixel of each further layer. Each round draws one layer and twenty layers, all at half opacity. It averages both orders and shuffles the rows between passes to vary what is in cache. The difference divided by nineteen leaves out the cost of starting and finishing a frame. Each cell gives the median of seven block medians and their range.

The photo is the one in *The time of a pixel*. Noise replaces its colors with random bytes. All application textures get identical copies from one staging texture, including the smaller levels for the reduction. Compare usages within the UNorm rows. The sRGB views of the writable textures should give the same pixels as `Bitmap`, which the command checks before measuring. A gain on the photo that disappears on noise is consistent with compression. Timing alone cannot show whether the driver enabled it. Adding `Storage` also changes the Vulkan layout.

At its own size Drawing fetches one texel. At three times the size it samples one level. At two thirds it samples two and mixes them in the shader. The borders use individual texel reads. Ganesh requests linear filtering between mip levels and blends encoded colors. The line after the table estimates the mix by comparing the noise with two reference draws without mip filtering, one at full resolution and one with each block of four pixels averaged. A large error means the mix alone does not explain the pixels.

## Texture filtering and blending

From `src/XenoAtom.Drawing.Benchmarks`, run `dotnet run -c Release -- sampler` for the GPU selected by `XENOATOM_DRAWING_GPU`. The command compares linear filtering of sRGB and UNORM textures with the weighted sum of four separate reads on the same GPU. Each share is in steps of 1/256. With a vertical share of zero, only two texels count.

For each brightest byte and range of horizontal shares, the table gives the signed error with the largest magnitude in linear light. The last columns give the largest absolute error, its fraction of the brightest texel's light, the dark byte and the two shares. The last three lines of each format show individual samples. A black-to-white ramp checks how many distinct shares the device returns. The command also checks the 16-bit floats used for picture images.

Run `dotnet run -c Release -- blend` to see whether hardware blending keeps a small share of the background under a nearly opaque source. The shader draws over black and white. Each table cell gives the red over black, the range over white and how many covered pixels changed. The 8-bit and 10-bit results are stored codes. The float results are in steps of 1/255 of linear light. Both commands use their own shaders, independently of the renderer.

## How to read the file

- **Other programs:** the lines at the top say how many cores and how much of each GPU all other programs used, and which ones. More than 2 cores or 5 % of the GPU in a part give a warning, because its numbers cannot be trusted. On Linux, the file does not know what they used of the GPU. The process `System` of Windows has numbers of its own and gives no warning: it works for the scene that is measured, such as on the textures of many layers.
- **The clock of the GPU** says whether the numbers can be trusted. A GPU lowers its clock when it has little to do. So it works for 5 ms right before each measured frame, or for 20 ms if 5 are not enough. If four times as much work still changes the result by more than 3 %, there is a warning, and only the numbers of heavy frames can be compared.
- **Between two renderers,** the clock can fall too, because Skia often keeps the processor busy while the GPU waits. So before the turn of each renderer, the GPU repeats a fixed piece of work until it is as fast as before. If it is not after 3 seconds, a sentence under *What did not run* says so.
- **Very slow frames:** if a renderer needs more than a second for a frame, each of its numbers is the time of one frame. There is a sentence about this too.
- **What our large shader costs:** one shader draws all shapes, and it is compared with one that only writes a color to the same kind of target.
- **The time of a pixel** compares paints and images. The first layer also pays for what a GPU does once in a frame, and the further ones show the shader.
- **The scenes** have these kinds of frames:
  - *Nothing* changed: the same picture again.
  - *The place*: the scene scrolls by 7 pixels in each frame.
  - *The place, by parts of a pixel*: it scrolls by about 7.3 pixels, so every edge and every glyph has another place in its pixels.
  - *What moves*: the next frame of a scene that moves by itself.
  - *All*: the same picture with another scale.
  - *First frame*: the renderer sees the picture for the first time.
- **95 %:** when a scene scrolls, 95 % of the frames take at most this time. One slow frame of many is seen, and a median does not show it.
- **The pages of the web,** from `Web article` to `Web game`, are drawn as an engine for web pages does it. Each part that changes together is a picture, and each frame records a small tree of clips, layers and matrices around these pictures. Skia has all images on its GPU before the first frame, and ours brings them there in this frame.
- **What a rare thing costs the others:** `Mixed shapes` has 10,000 common shapes, images and gradients that move. The scenes from `Mixed, repeated ground` to `Mixed, often a rare thing` are the same with something that pages rarely have: an image that repeats below everything, a clip by a path around a fifth of the shapes, or a small rare thing after every ten shapes. The closer their times are to the ones of `Mixed shapes`, the better.
- **The scenes: the GPU** begins when the whole frame is submitted, so no time of the processor is in it. In a program that only shows a light scene, the clock of the GPU can be lower, and a frame takes longer than here. `Nothing` is an empty frame: every number contains about this much. *XenoAtom, no depth* has no depth target, so nothing hidden is left out.
- **XenoAtom, sRGB numbers** mixes the numbers of sRGB, in a target without a conversion, as Skia does. Our other columns mix linear light, and the GPU converts each pixel for it, which can take twice as long. So compare this column with Skia to see what our shader costs, and with *XenoAtom* to see what linear light costs.
- **The scenes: the processor** is the time until a frame is submitted. The slower one of the two processors decides how many frames a program can show.
- **Different work:** Skia has no layer that joins the edges of shapes, so it draws `Seamless map` like `Map`. The file says so below the tables. In all other scenes, both draw the same shapes.
- **Seamless layers: the worst cases** compares pictures without a layer and in a [seamless one](../layers.md#shapes-that-share-an-edge). `OneCell` has 10,000 small circles in one place, `Front` and `FrontOpaque` a large rectangle over 20,000 small shapes, and `ManyLarge` 300 rectangles as large as the target. A picture that would take more than a second is left out, because Windows ends a frame that takes two.
- **The pictures** must be about as far from ours as on the Mac. Skia mixes the numbers of sRGB, as *XenoAtom, sRGB numbers* does, and does not fit small text to the pixels, so they are never the same. If one is much further away, its times are worth nothing.
- **The benchmarks of the processor** use one thread. On x64, the loops with wide vectors run up to three times: with *All vectors* of the processor, with *No AVX-512*, and with *No AVX2*. The last one is what NativeAOT uses by default.
- *Skia Graphite, exact edges* has edges like ours. The other two have 4 samples for each pixel.

## What to look at first on x64

- **Loops over pixels, points and colors:** does AVX-512 or AVX2 bring anything over the 128 bits that NativeAOT uses? A wider loop that brings nothing can go.
- **The codecs:** `JpegInverseTransform` stores halves of vectors, which go over the stack there.
- **A GPU with memory of its own:** the frames where all changed have to copy to it, and the first frame also has to bring the atlas and the images there.
- **The depth target:** a GPU of a Mac or a phone draws in tiles, and a large one does not. Compare *XenoAtom* with *XenoAtom, no depth*.
