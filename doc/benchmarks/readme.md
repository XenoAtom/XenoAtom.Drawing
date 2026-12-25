# Measuring the GPU

One command measures what the GPU does for our renderer and for Skia, and writes one file. So the numbers of two computers can be compared. On a Mac, our renderer goes through a driver that translates Vulkan to Metal, and Skia uses Metal itself. On Windows and Linux, both draw on the same Vulkan device.

## How to run it on Windows

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) with the version in `src/global.json`, git, and the current driver of the GPU from its maker. It needs Vulkan 1.3. The Vulkan SDK is not needed.
2. Plug in a laptop, close other programs, and leave the computer alone during the run.
3. Run this in the folder of the repository:

```sh
cd src/XenoAtom.Drawing.Benchmarks
dotnet run -c Release -- gpu
```

It takes a few minutes, shows its progress, and at the end the place of the file, such as `gpu-nvidia-geforce-rtx-5080.md`. Put this file into `doc/benchmarks/`, and add a row to the table above.

| After `gpu` | Meaning |
| :--- | :--- |
| `../../doc/benchmarks/my-gpu.md` | Where to write the file. It must end with `.md` |
| `Dashboard "Moving shapes"` | Only these parts. A wrong name shows all of them |
| `--adapter nvidia` | Which GPU, if there are several: a part of its name, or its number in the file. Without it, a GPU with memory of its own comes first |
| `--images pictures` | Also writes the pictures of all scenes to this folder |
| `--quick` | Draws everything only a few times, to see that it runs. The numbers mean nothing |
| `--debug` | Turns on the validation layer of Vulkan, if the Vulkan SDK is installed |

If something cannot run, the file says what and why, and the rest is measured.

## How to read the file

- **What our large shader costs** decides whether the shader has to be arranged anew. One shader draws all shapes, and it is compared with one that only writes a color. If this factor is about as high as on the Mac, the shader itself is slow. If it is much lower, it is the translation to Metal.
- **The time of a pixel** compares paints and images. The first layer also pays for what a GPU does once in a frame, and the further ones show the shader.
- **The scenes: the GPU** begins when the whole frame is submitted, so no time of the processor is in it. `Nothing` is an empty frame: every number contains about this much. *XenoAtom, no depth* has no depth target, so nothing hidden is left out.
- **The scenes: the processor** is the time until a frame is submitted. The slower one of the two processors decides how many frames a program can show.
- **The pictures** must be about as far from ours as on the Mac. Skia mixes colors in another way and does not fit small text to the pixels, so they are never the same. If one is much further away, its times are worth nothing.
- *Skia Graphite, exact edges* has edges like ours. The other two have 4 samples for each pixel.
