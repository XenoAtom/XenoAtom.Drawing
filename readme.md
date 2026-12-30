# Reports of the benchmarks

These are the full reports behind [the benchmark page](https://xenoatom.github.io/drawing/docs/benchmarks/) of XenoAtom.Drawing. This branch has only reports. The code is in `main`.

| Report | Measured on | Commit |
| :--- | :--- | :--- |
| [Apple M4 Pro](apple-m4-pro.md), and [without a GPU](apple-m4-pro-pixels.txt) | 29 December 2026 | `010a7ced` |
| [GeForce RTX 4070 and Ryzen 9 9950X](geforce-rtx-4070.md), and [without a GPU](ryzen-9-9950x-pixels.txt) | 30 December 2026 | `5f237478` |
| [Radeon RX 7600 XT](radeon-rx-7600-xt.md) | 30 December 2026 | `5f237478` |
| [Edges on the Apple M4 Pro](apple-m4-pro-edges.txt) | 29 December 2026 | `010a7ced` |

The first lines of a report name what other programs used. The files without a GPU have two rounds of the Apple M4 Pro and three of the Ryzen, one after the other. The warning in the report of the Radeon is about a short check that a renderer starts, and no number comes from it.

[How to run the benchmarks and read a report](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks.md)
