# Reports of the benchmarks

These are the full reports behind [the benchmark page](https://xenoatom.github.io/drawing/docs/benchmarks/) of XenoAtom.Drawing. This branch has only reports. The code is in `main`.

| Report | Measured on | Commit |
| :--- | :--- | :--- |
| [Apple M4 with Metal](apple-m4.md), [fast blurs](apple-m4-fast-blur.txt), and [edges](apple-m4-edges.txt) | 1 January 2027 | `5dd828b4` / `aeb4305d` |
| [Apple M4 without a GPU](apple-m4-pixels.txt) | 30 December 2026 | `f91e3ebc` |
| [GeForce RTX 4070 and Ryzen 9 9950X](geforce-rtx-4070.md), [fast blurs](geforce-rtx-4070-fast-blur.txt), and [without a GPU](ryzen-9-9950x-pixels.txt) | 30 December 2026 | `f91e3ebc` |
| [Radeon RX 7600 XT](radeon-rx-7600-xt.md), and [fast blurs](radeon-rx-7600-xt-fast-blur.txt) | 30 December 2026 | `f91e3ebc` |
| Before there was a renderer for Metal: [Apple M4 Pro with Vulkan](apple-m4-pro.md), and [edges](apple-m4-pro-edges.txt) | 29 December 2026 | `010a7ced` |

The first lines of a report name what other programs used. The files without a GPU include both `BlurQuality.Exact` (`encoded`) and `BlurQuality.Fast` (`fast-encoded`) runs.

[How to run the benchmarks and read a report](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md)