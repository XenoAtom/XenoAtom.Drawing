# Measuring the GPU

One command measures what the GPU does for our renderer and for Skia, and writes one file. So the numbers of two computers can be compared. On a Mac, our renderer goes through a driver that translates Vulkan to Metal, and Skia uses Metal itself. On Windows and Linux, both draw on the same Vulkan device.

## How to run it on Windows

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) with the version in `src/global.json`, git, and the current driver of the GPU from its maker. It needs Vulkan 1.3. The Vulkan SDK is not needed.
2. Plug in a laptop, close other programs, minimize the windows that stay, and leave the computer alone during the run. A window that moves, such as a video, takes time of the GPU.
3. Run this in the folder of the repository:

```sh
cd src/XenoAtom.Drawing.Benchmarks
dotnet run -c Release -- gpu
```

4. Look at the first line that the command writes. It names the GPU that is measured, and its driver:

```text
Measures NVIDIA GeForce RTX 5080, a GPU with memory of its own, driver NVIDIA 591.44, Vulkan 1.4.325
Not measured, choose it with --adapter: 1: AMD Radeon(TM) Graphics, a GPU that shares the memory of the processor, driver ...
```

If this is the wrong GPU, stop with Ctrl+C and choose the other one with `--adapter`. If it says *a driver in software and not a GPU*, the driver of the GPU is missing or too old. The file has the same line at its top, and a warning if no GPU was used.

It takes a few minutes, shows its progress, and at the end the place of the file, such as `gpu-nvidia-geforce-rtx-5080.md`. Put this file into `doc/benchmarks/`. The command also says what other programs used meanwhile. If that was too much, it gives a warning with the parts that must be measured again.

| After `gpu` | Meaning |
| :--- | :--- |
| `../../doc/benchmarks/my-gpu.md` | Where to write the file. It must end with `.md` |
| `Dashboard "Moving shapes"` | Only these parts. A wrong name shows all of them |
| `--adapter nvidia` | Which GPU, if there are several: its number, or a part of its name. Without it, a GPU with memory of its own comes first |
| `--images pictures` | Also writes the pictures of all scenes to this folder |
| `--quick` | Draws everything only a few times, to see that it runs. The numbers mean nothing |
| `--debug` | Turns on the validation layer of Vulkan, if the Vulkan SDK is installed |

If something cannot run, the file says what and why, and the rest is measured.

## How to read the file

- **Other programs:** the line below the GPU says how many cores and how much of this GPU all other programs used, and which ones. More than 2 cores or 5 % of the GPU in a part give a warning, because its numbers cannot be trusted. On Linux, the file does not know what they used of the GPU.
- **The clock of the GPU** says whether the numbers can be trusted. A GPU lowers its clock when it has little to do. So it works for 5 ms right before each measured frame, or for 20 ms if 5 are not enough. If four times as much work still changes the result by more than 3 %, there is a warning, and only the numbers of heavy frames can be compared.
- **What our large shader costs** decides whether the shader has to be arranged anew. One shader draws all shapes, and it is compared with one that only writes a color to the same kind of target. If this factor is about as high as on the Mac, the shader itself is slow. If it is much lower, it is the translation to Metal.
- **The time of a pixel** compares paints and images. The first layer also pays for what a GPU does once in a frame, and the further ones show the shader.
- **The scenes: the GPU** begins when the whole frame is submitted, so no time of the processor is in it. In a program that only shows a light scene, the clock of the GPU can be lower, and a frame takes longer than here. `Nothing` is an empty frame: every number contains about this much. *XenoAtom, no depth* has no depth target, so nothing hidden is left out.
- **XenoAtom, sRGB numbers** mixes the numbers of sRGB, in a target without a conversion, as Skia does. Our other columns mix linear light, and the GPU converts each pixel for it, which can take twice as long. So compare this column with Skia to see what our shader costs, and with *XenoAtom* to see what linear light costs.
- **The scenes: the processor** is the time until a frame is submitted. The slower one of the two processors decides how many frames a program can show.
- **Different work:** Skia has no layer that joins the edges of shapes, so it draws `Seamless map` like `Map`. The file says so below the tables. In all other scenes, both draw the same shapes.
- **The pictures** must be about as far from ours as on the Mac. Skia mixes the numbers of sRGB, as *XenoAtom, sRGB numbers* does, and does not fit small text to the pixels, so they are never the same. If one is much further away, its times are worth nothing.
- *Skia Graphite, exact edges* has edges like ours. The other two have 4 samples for each pixel.
