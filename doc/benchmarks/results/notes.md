# Windows measurements before 1.0.0

The Ryzen 9 9950X ran the Release build of `c1ede48323192b1fc64a2c4597346eb057267ef8` on 27–28 December 2026, Central European Time. The build used .NET SDK 11.0.101 and .NET 11.0.1. All measurements used those binaries. No code, driver, test limit or power setting changed.

## Hardware and reports

| GPU | Adapter | Windows driver | Vulkan driver | Vulkan API | Active displays |
| --- | --- | --- | --- | --- | --- |
| 0 | NVIDIA GeForce RTX 4070 | 32.0.16.1088 | NVIDIA 610.88 | 1.4.341.0 | Both U28E590 monitors, including the primary |
| 1 | AMD Radeon(TM) Graphics, integrated | 32.0.21042.62 | AMD 2026.04.17, proprietary shader compiler | 1.4.315.0 | None |
| 2 | AMD Radeon RX 7600 XT | 32.0.21042.62 | AMD 2026.04.17, LLPC | 1.4.315.0 | None |

GPU 1 was enumerated only. The runner selects one adapter at a time when filtering, so the two generated reports each describe only their own run. The [CPU and RTX 4070 report](../amd-ryzen-9-9950x.md) contains the processor benchmarks and GPU 0. The [RX 7600 XT report](../amd-ryzen-9-9950x-rx-7600-xt.md) contains GPU 2. Both reports are unchanged.

## Elapsed time

Commands ran sequentially. Durations below include command startup unless specified.

| Step | Duration | Coverage |
| --- | ---: | --- |
| Preparation through build | About 5 min 18 s | Includes a pause for background activity. The Release build took 44.19 s with no warnings or errors. |
| Quick comparison | 15 min 47 s | CPU and RTX 12 min 34 s, RX 3 min 13 s. Visual review followed. Quick timings are excluded. |
| Full comparison | 1 h 35 min 57 s | CPU 47.8 min, RTX 19.0 min, RX 29.1 min, rounded by the runner |
| CPU rendering | 43 min 59 s | Round 1 about 23 min 23 s, round 2 about 20 min 36 s |
| Other measurements | 18 min 3 s | 13 commands, all completed |
| Test suites | 34 min 59 s | Two Vulkan runs and six other projects |
| Isolated reruns | 1 min 32 s | One additional process per failed case |

| Supplementary command | CPU or default adapter | RTX 4070 | RX 7600 XT |
| --- | ---: | ---: | ---: |
| `edges` | 73.2 s | — | — |
| `expensive cpu` | 118.0 s | — | — |
| `expensive cpu1` | 207.6 s | — | — |
| `expensive gpu` | — | 110.9 s | 112.2 s |
| `planes spaces` | — | 15.6 s | 16.1 s |
| `canvas` | — | 123.6 s | 144.2 s |
| `motion` | — | 61.4 s | 58.3 s |
| `areas` | — | 22.7 s | 19.1 s |

## What could have affected the numbers

- Automatic sleep and hibernation were disabled. Before the build, one CodeAlta process averaged 1.48 CPU cores over a short sample. With the window minimized, it averaged 0.10 core in the next sample. Both monitors stayed on GPU 0.
- During the full CPU run, other programs averaged 0.4 core, including 0.1 each for CodeAlta and Windows Defender. During the RTX and RX runs they used 0.3 and 0.4 core respectively, and the runner reported 0.0% other GPU use on each. Brief progress checks and a read of the completed RTX report occurred during the comparison.
- Windows `System` was counted separately. It used 6.4% of GPU 0 and 0.0% of GPU 2 during their respective runs. Neither report flagged a part for remeasurement. The clock checks changed by 0.0% on the RTX and 0.3% on the RX when warm-up increased from 5 to 20 ms.
- The other commands do not provide the same per-part interference measurements. Compare the two CPU rendering rounds in [pixels-1.txt](pixels-1.txt) and [pixels-2.txt](pixels-2.txt). They cover 23 scenes and 183 runs, with the second Skia run of Soft icons intentionally omitted.

## Comparison with Skia

The quick pictures for Cut pictures, Nested layers, Glass cards, Web shop, Web article and Blended cards showed consistent content, clipping and texture placement on both cards against all three Skia renderers. Small text and blending differed. The later [Vulkan tests](tests.md) found reproducible pixel differences on both cards.

For each of 102 combinations of scene and frame type, the comparison uses default XenoAtom and the fastest of Ganesh, Graphite with four samples and Graphite with exact edges. The empty frame is a baseline. Seamless map is excluded because Skia draws it with seams. Each throughput estimate uses the larger of that renderer's median CPU submission time and median GPU time. This assumes overlap and does not measure end-to-end latency.

| Cases where XenoAtom took longer | RTX 4070 | RX 7600 XT |
| --- | ---: | ---: |
| CPU submission | 8 | 8 |
| GPU execution | 62 | 52 |
| Estimated frame time with overlap | 23 | 30 |

- Slanted blur, Nested layers and Shadows fell behind across all four frame types on both cards. With everything changed, Slanted blur took 2.09 ms against 1.28 ms on the RTX and 3.71 ms against 2.06 ms on the RX.
- Web shop had the largest estimated first-frame gap on each card. The RTX took 1.51 ms against 0.56 ms and the RX took 2.44 ms against 0.59 ms. Skia starts the web scenes with images already uploaded. XenoAtom uploads them in the first frame.
- The RTX led in all 11 animated cases by estimated frame time. On the RX, Web feed, Web game and Web article fell behind when animated.
- In the CPU-only Changed frames, the single-threaded encoded renderer took longer than Skia for Shadows and Blurred window in both rounds. On Soft icons the first round measured 25.25 ms for encoded rendering on one thread, 13.48 ms on 16 threads and 8,253.40 ms for Skia.
- In [edges.txt](edges.txt), both XenoAtom paths had the same reported mean error in all six categories, below each Skia path.

## Pictures over the time limits

All 72 pictures ran in each configuration. The comparison uses the slower of the first and second frame times. Only first frames exceeded 750 ms on the discrete cards.

| Card | Picture | First frame (ms) | Second frame (ms) |
| --- | --- | ---: | ---: |
| RTX 4070 | tiny writable images | 907.2 | 52.0 |
| RTX 4070 | headrooms of a tiny photo | 836.9 | 54.1 |
| RTX 4070 | clips by 64 shapes | 792.1 | 152.8 |
| RTX 4070 | tiny gain maps | 769.5 | 41.0 |
| RX 7600 XT | tiny picture images | 982.7 | 49.2 |
| RX 7600 XT | tiny writable images | 831.0 | 24.9 |
| RX 7600 XT | headrooms of a tiny photo | 773.8 | 69.4 |

Neither CPU limit was crossed. With all threads, tiny blurs peaked at 1,739.2 ms against a limit of 2,550 ms. With one thread, thin columns in 32 clips peaked at 3,986.3 ms against 4,050 ms.
