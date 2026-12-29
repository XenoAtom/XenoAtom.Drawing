# Reports of the benchmarks

These are the full reports behind [the benchmark page](https://xenoatom.github.io/drawing/docs/benchmarks/) of XenoAtom.Drawing. This branch has only reports. The code is in `main`.

| Report | Measured on | Commit |
| :--- | :--- | :--- |
| [Apple M4 Pro](apple-m4-pro.md), and [without a GPU](apple-m4-pro-pixels.txt) | 29 December 2026 | `010a7ced` |
| [GeForce RTX 4070 and Ryzen 9 9950X](geforce-rtx-4070.md) | 27 December 2026 | `c1ede483` |
| [Radeon RX 7600 XT](radeon-rx-7600-xt.md) | 27 December 2026 | `c1ede483` |
| [Edges on the Apple M4 Pro](apple-m4-pro-edges.txt) | 29 December 2026 | `010a7ced` |

The reports of the GeForce and the Radeon leave out the times of five scenes: `Fading rows`, `Small groups`, `Blended cards`, `Soft icons` and `Web animations`. The benchmark did not tell Skia how large the layers of these scenes are, so Skia was much too slow.

[How to run the benchmarks and read a report](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md)
