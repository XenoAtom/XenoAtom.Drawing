# Vector primitives on Windows x64

**Yes, the new primitives are faster overall.** In both runs the 16 value loops took 15–18% less time with profile-guided optimization (PGO), 26–27% less without it and about 38% less with NativeAOT, by geometric mean. Across all 115 cases the savings were about 5%, 5–6% and 11% respectively. These numbers compare the two pinned revisions, before any follow-up edits.

The clearest wins across all three modes were counting hits with a moving point (70–74% less time) and converting points to pixels (41–44% less). By contrast, chained matrix products cost about 12% more in every mode. Rotated bounds cost 37–39% more under the JIT, yet took 46–47% less time under NativeAOT.

| Mode | All 1 | All 2 | Values 1 | Values 2 | Faster | Slower |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| JIT with PGO | -4.7 % | -5.2 % | -18.4 % | -14.7 % | 33 | 10 |
| JIT without PGO | -6.2 % | -5.3 % | -26.6 % | -26.1 % | 35 | 9 |
| NativeAOT | -10.7 % | -11.2 % | -37.9 % | -38.1 % | 55 | 9 |

## What the times cover

Windows x64, Ryzen 9 9950X, .NET 11.0.1, SDK 11.0.101, Release. Another session was allowed to use one or two CPU cores during the study. These are elapsed times on a shared system.

[The script](../../../primitives.ps1) built `700ba03a` (old) and `b39c9134` (new) with the same benchmark sources from the new revision. Each run alternated which revision went first. For each case and revision it kept the lowest of four process medians, each over 25 interleaved rounds. The JIT used `DOTNET_TC_CallCountingDelayMs=0`, with `DOTNET_TieredPGO=0` for the second mode. The third mode used a win-x64 NativeAOT publish.

The summary gives geometric means of new time divided by old time, expressed as percentage changes. “All” includes paths, tiles, colors and image codecs. “Values” covers the 16 loops over arrays of 1,000 values. Faster and slower count cases across the full suite with a change of more than 3% in the same direction in both runs of that mode. Classification uses the recorded times before rounding percentages.

## Correctness at `b39c9134`

The default run passed 606 of 610 tests. All four failures were in `MachineCodeTests.Values_StayInRegisters` and its highest-tier, AVX-disabled and AVX-512-disabled variants. In every variant both `UsageCallers.FromNumbers` and `UsageCallers.Animate` had **one stack access against a limit of zero**, and zero calls against a limit of zero.

Both take `ref RectF64 result` as argument five. The Windows x64 calling convention places that pointer on the stack after the return address and four argument slots. The JIT reads it with `mov rax, bword ptr [rsp+0x28]`. In `Animate` without AVX or without AVX-512, `sub rsp, 40` moves the same slot to `[rsp+0x50]`. The checker already excludes the saves and restores of XMM6 and XMM7. The one remaining read fetches the output address. Neither caller spills a rectangle there.

With `DOTNET_EnableAVX=0` and `MachineCodeTests` excluded, all 587 tests passed. Both runs passed `MinAndMax_AreThoseOfMath`. It checks scalar and vector results against `Math` and `MathF`, including opposite signed zeros, infinities and subnormals. It compares NaNs after canonicalizing them, so the test makes no claim about NaN payloads.

The follow-up build gave the same 606 passes and four failures, with identical stack offsets and code sizes for both callers in each variant. All 587 selected tests passed again without AVX, including the minimum and maximum comparisons and the matrix product checks against the exact reference.

## Passing rectangles and matrices

Two Release runs of `dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- layouts` at `b39c9134`. Times below are ns per operation. The study keeps the best of 300 interleaved rounds, each with 20 repetitions of 1,000 operations.

| Layout and operation | Value 1 | in 1 | Change 1 | Value 2 | in 2 | Change 2 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Rectangle, leaf intersection | 5.65 | 2.46 | -56.5% | 5.27 | 2.35 | -55.4% |
| Rectangle, two intersections and an offset | 13.75 | 7.36 | -46.5% | 10.91 | 7.11 | -34.8% |
| Matrix, transform one point | 4.16 | 3.63 | -12.7% | 4.00 | 3.46 | -13.5% |

**Prefer `in` for repeated non-inlined calls on Windows x64**, including a 32-byte rectangle of two vectors. Keeping `in` for larger values is consistent with the 48-byte matrix result. The study has no by-value counterpart to the matrix's `Call`.

Windows passes the rectangle indirectly either way. By value the caller can need a private copy, especially for the second operand reused across iterations. The two leaf bodies each have 14 instructions and zero counted stack accesses. The cost difference therefore extends beyond the leaf body. Even with 9 stack instructions in `CallIn` versus 8 in `Call`, passing the original addresses wins. These callers explicitly disable inlining. The results leave room for by-value parameters in inlined code and for the current portable API, given the opposite result on ARM64 in the [layout study](../../../.alta/plans/2026-12-25-drawing-01-values.md).

## Where both runs took more than 3% longer

The tables below mark each qualifying case in bold. I compared optimized listings from separate full-suite runs of both revisions with `DOTNET_JitDisasm=*`, `DOTNET_JitStdOutFile` and `DOTNET_TC_CallCountingDelayMs=0`, with and without PGO. For NativeAOT I also used the published symbols and disassembled the corresponding executable code. A timing difference alone does not identify a cause.

### Values

- **Values hit test outside** (PGO). The point is always to the left. The old loop takes a predictable branch after the first comparison. The new loop reads both corners and combines two comparison masks with `kandb`, then `kmovb`, inversion and a bit test. That extra work buys the large gain when the point varies.
- **Values bounds of rotated** (both JIT modes). The optimized method shrank from 387 to 179 bytes. The old code used independent scalar `vrangesd` and `vfixupimmsd` chains. Each new running maximum waits for two `vmaxpd` operations, XOR, OR and a final `vsubpd` to preserve signed zero and NaN behavior. This dependency repeats for every point. Neither loop spills.
- **Values matrices** (all modes). The old loop starts with the linear rows. The new loop loads the translation at offset 32 first, then rows at 16 and 0, with two lane shuffles for each. The next iteration needs both linear rows. Starting them last delays the next product even though the profiled method falls from 191 to 158 bytes. NativeAOT shows the same reversal with `shufpd`.
- **Values lerp** (NativeAOT). The JIT and native listings select the nearer endpoint before doing the subtraction. The native loop now copies the selected endpoints and broadcasts the selected amount before multiplying, twice per rectangle. The old loop started each subtraction ahead of the branch. This is a scheduling difference with the same arithmetic. Its individual cost is uncertain.
- **Lerp Linear** (NativeAOT). The colors have varying alpha. The old code obtained alpha with scalar arithmetic. The new code first interpolates four lanes, extracts alpha with `shufps`, divides to obtain the weight and interpolates RGB again when alpha differs. That puts a vector interpolation and shuffle ahead of the dependent division. Equal-alpha inputs can skip the second interpolation.

### Paths and point arrays

- **Transform Polyline** (both JIT modes). `GeometryPath.Transform` checks identity before allocating the destination, then selects the point kernel. The JIT now saves and restores a combined comparison mask across the allocation with `kmovq` at stack offset `0x38` with PGO and `0x28` without it. Stack references rise from 30 to 37 and 6 to 12 respectively. This adds fixed work. It does not by itself explain the full variable 6–23% gap.
- **Scale 4 F32** (all), **Rotate 4 F32** (both JIT modes), **Rotate 4 F64**, **Rotate 12 F64** (PGO), **Scale 12 F32** (PGO and NativeAOT), **Scale 12 F64** (no PGO and NativeAOT). Each case calls the transform 100 times. Previously the first non-identity row could rule out a translation via `vcmpneqpd` and `kortestb`. The new dispatch compares both rows, combines masks and transfers the result to a general register. NativeAOT uses two `cmpeqpd`, `andpd` and `movmskpd`. The extra dependency matters most with only one or three groups of four points.
- **Translate 4 F32**, **Translate 12 F32**, **Scale 1000 F64** (NativeAOT). A translation already tests both rows and the long scale amortizes the dispatch. The F32 loop still narrows with `cvtpd2ps`. The long scale has the same four loads, packed multiplies, adds and stores per group, with different code placement. There is no extra arithmetic in that loop to explain the 14–15% loss. The cause remains open.

### Colors and codecs

- **Colors from sRGB** (no PGO). Both `SrgbKernels.Decode` loops have 131 bytes, 32 instructions, no calls and no stack accesses. They perform the same table loads and `vinsertps` operations. The 5% difference has no identified instruction cost.
- **Decode JPEG** (both JIT modes) and **Decode PNG window** (no PGO). Without PGO, the JPEG decoder entry has 421 bytes and 15 calls on both revisions. PNG has 357 bytes and 11 calls on both. With PGO, JPEG has 151 calls on both and shrinks by 12 bytes. The JPEG block reader and pixel conversion have unchanged instruction counts, as do the PNG row filters. The listings do not isolate a new cost in the decoders. These remain measured regressions with uncertain attribution. The first JPEG increase with PGO is 3.029% before rounding.

## Follow-up measurements

### Two changes for x64

The baseline here is the **new** build at `b39c9134`. The candidate combines `d6d1b802` and `c733bad0`. It keeps the ARM64 paths unchanged. It makes two changes where SSE2 is available.

- The double-vector maximum takes the magnitude bits from the OR of the two operand orders and the sign bit from their AND. Equal numeric results keep their bits, opposite zeros give positive zero and a NaN in either operand keeps a NaN magnitude. In the profiled loop two `vpternlogq` instructions follow the two maxima, removing the floating-point subtraction between successive points.
- The matrix product computes the two linear rows before translation. The profiled loop reads rows at offsets 0, 16 and 32 in that order. The operations within each row stay in the same order. ARM64 still computes translation first to avoid moving a row through memory.

Times are nanoseconds per benchmark invocation in two further runs with four processes per revision and 25 rounds. The case filter included all 16 value loops, Transform Polyline, Scale 4 F32 and Translate 4 F32. Compare times within each run, since a different case mix can change the JIT profile.

| Mode | Case | Baseline 1 | Candidate 1 | Change 1 | Baseline 2 | Candidate 2 | Change 2 |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| PGO | Values bounds of rotated | 1798.1 | 1349.7 | -24.9 % | 1795.4 | 1351.7 | -24.7 % |
| PGO | Values matrices | 1496.8 | 1307.4 | -12.7 % | 1493.2 | 1314.5 | -12.0 % |
| No PGO | Values bounds of rotated | 1832.8 | 1358.7 | -25.9 % | 1823.3 | 1353.0 | -25.8 % |
| No PGO | Values matrices | 1511.8 | 1322.1 | -12.5 % | 1510.0 | 1314.4 | -13.0 % |
| NativeAOT | Values bounds of rotated | 1810.6 | 1778.7 | -1.8 % | 1807.8 | 1759.6 | -2.7 % |
| NativeAOT | Values matrices | 1505.1 | 1332.3 | -11.5 % | 1503.9 | 1324.9 | -11.9 % |

Across these 19 cases, none took more than 3% longer in both runs of any one mode. The time for rotated bounds fell by 24.7–25.9% under the JIT. The NativeAOT change stayed within 3%. Matrix products took 11.5–13.0% less time across the three modes.

I also tried restoring the short-circuit test for translations. In a separate 11-case comparison it cut Scale 4 F32 by 4.4–4.9% with PGO but increased Translate 4 F32 by 10.3% and 15.5%. I kept the original dispatch.

### Rechecking the uncertain cases

Two smaller runs repeated seven cases using the original binaries. These changes compare `700ba03a` with `b39c9134`. They test sensitivity to the case mix. The table shows only modes that crossed the threshold in both full runs.

| Mode | Case | Replay 1 | Replay 2 |
| :--- | :--- | ---: | ---: |
| PGO | Decode JPEG | +1.9 % | -1.2 % |
| PGO | Transform Polyline | +7.0 % | -7.1 % |
| No PGO | Colors from sRGB | +5.0 % | +5.7 % |
| No PGO | Decode JPEG | +14.4 % | +3.4 % |
| No PGO | Decode PNG window | -2.0 % | -0.5 % |
| No PGO | Transform Polyline | -0.2 % | +4.6 % |
| NativeAOT | Scale 1000 F64 | +14.3 % | +14.7 % |
| NativeAOT | Translate 12 F32 | +6.3 % | +6.2 % |
| NativeAOT | Translate 4 F32 | +10.9 % | +12.6 % |

The three NativeAOT slowdowns reproduced, as did sRGB conversion and JPEG decoding without PGO. Their precise cause remains open. The smaller suite did not consistently reproduce the polyline slowdown in either JIT mode, JPEG with PGO or PNG without it. I left these paths unchanged because the listings and timing differences did not establish a safe improvement.

## Both runs

Times are ns per benchmark invocation. Negative changes are faster. Four decreases smaller than 0.05% printed as `-+0.0 %` in the script output are shown as zero.

### JIT with PGO

| Case | Old 1 | New 1 | Change 1 | Old 2 | New 2 | Change 2 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Flatten Rect | 18.4 | 18.2 | -1.1 % | 18.6 | 18.0 | -3.2 % |
| Flatten Circle | 276.0 | 268.2 | -2.8 % | 283.0 | 267.2 | -5.6 % |
| Flatten Text32 | 18540.6 | 18729.7 | +1.0 % | 18042.2 | 17554.7 | -2.7 % |
| Flatten Cubics | 341275.0 | 344250.0 | +0.9 % | 336700.0 | 327050.0 | -2.9 % |
| Flatten Polyline | 2593.9 | 2479.5 | -4.4 % | 2483.0 | 2514.8 | +1.3 % |
| Stroke Line | 83.9 | 82.9 | -1.2 % | 84.1 | 81.8 | -2.7 % |
| Stroke Rect | 154.7 | 153.7 | -0.6 % | 157.2 | 152.9 | -2.7 % |
| Stroke RoundedRect | 1252.4 | 1212.5 | -3.2 % | 1236.4 | 1210.4 | -2.1 % |
| Stroke Circle | 2357.0 | 2387.3 | +1.3 % | 2345.1 | 2357.0 | +0.5 % |
| Stroke Text32 | 121431.3 | 117662.5 | -3.1 % | 119656.3 | 116406.3 | -2.7 % |
| Stroke Cubics | 1258300.0 | 1295400.0 | +2.9 % | 1269700.0 | 1282100.0 | +1.0 % |
| Stroke Polyline | 269000.0 | 256125.0 | -4.8 % | 258550.0 | 254762.5 | -1.5 % |
| Round Rect | 156.2 | 161.7 | +3.5 % | 167.9 | 161.7 | -3.7 % |
| Round Text32 | 144825.0 | 141662.5 | -2.2 % | 144925.0 | 142437.5 | -1.7 % |
| Round Cubics | 1492100.0 | 1530100.0 | +2.5 % | 1500600.0 | 1529000.0 | +1.9 % |
| Round Polyline | 392150.0 | 381625.0 | -2.7 % | 408250.0 | 397925.0 | -2.5 % |
| Dashes Rect | 1299.2 | 1185.4 | -8.8 % | 1304.5 | 1179.0 | -9.6 % |
| Dashes Circle | 4620.7 | 4438.3 | -3.9 % | 4666.4 | 4425.0 | -5.2 % |
| Dashes Text32 | 198875.0 | 183637.5 | -7.7 % | 196387.5 | 184000.0 | -6.3 % |
| Dashes Cubics | 3826900.0 | 3736500.0 | -2.4 % | 3841500.0 | 3736700.0 | -2.7 % |
| Dashes Polyline | 542750.0 | 485550.0 | -10.5 % | 543050.0 | 486650.0 | -10.4 % |
| View Polyline | 104756.3 | 87318.8 | -16.6 % | 103556.3 | 87818.8 | -15.2 % |
| View dashes Polyline | 140050.0 | 113231.3 | -19.1 % | 139725.0 | 113218.8 | -19.0 % |
| Contains Circle | 374.2 | 295.3 | -21.1 % | 374.2 | 269.9 | -27.9 % |
| StrokeContains Circle | 29968.8 | 30421.9 | +1.5 % | 30215.6 | 30334.4 | +0.4 % |
| Contains Text32 | 29496.9 | 24075.0 | -18.4 % | 29393.8 | 23528.1 | -20.0 % |
| StrokeContains Text32 | 156412.5 | 160550.0 | +2.6 % | 158262.5 | 160625.0 | +1.5 % |
| Contains Cubics | 245737.5 | 222650.0 | -9.4 % | 246012.5 | 217737.5 | -11.5 % |
| StrokeContains Cubics | 3209200.0 | 3137100.0 | -2.2 % | 3219900.0 | 3135500.0 | -2.6 % |
| Contains Polyline | 20760.9 | 20521.9 | -1.2 % | 19971.9 | 19818.8 | -0.8 % |
| StrokeContains Polyline | 1490400.0 | 1234900.0 | -17.1 % | 1496300.0 | 1249900.0 | -16.5 % |
| Measure Text32 | 40762.5 | 53034.4 | +30.1 % | 43268.8 | 41750.0 | -3.5 % |
| Points Text32 | 776.1 | 702.3 | -9.5 % | 780.4 | 696.1 | -10.8 % |
| Measure Cubics | 287600.0 | 304100.0 | +5.7 % | 288875.0 | 289800.0 | +0.3 % |
| Points Cubics | 1456.0 | 1403.1 | -3.6 % | 1476.2 | 1341.0 | -9.2 % |
| Measure Polyline | 134450.0 | 130225.0 | -3.1 % | 133900.0 | 117587.5 | -12.2 % |
| Points Polyline | 209.6 | 153.5 | -26.8 % | 214.8 | 142.6 | -33.6 % |
| Transform Circle | 27.8 | 27.8 | +0.0 % | 28.7 | 28.0 | -2.4 % |
| Transform Text32 | 2160.7 | 2121.1 | -1.8 % | 2254.1 | 2142.4 | -5.0 % |
| Transform Cubics | 3324.0 | 3192.6 | -4.0 % | 3680.3 | 3114.8 | -15.4 % |
| **Transform Polyline** | 9790.6 | 10922.3 | +11.6 % | 9262.5 | 11423.4 | +23.3 % |
| Parse Icon | 696.8 | 663.1 | -4.8 % | 720.8 | 681.6 | -5.4 % |
| Parse Text32 | 58459.4 | 58737.5 | +0.5 % | 59450.0 | 60062.5 | +1.0 % |
| Write Text32 | 188912.5 | 190525.0 | +0.9 % | 190687.5 | 188725.0 | -1.0 % |
| Parse Cubics | 75637.5 | 78187.5 | +3.4 % | 77712.5 | 76868.8 | -1.1 % |
| Write Cubics | 282475.0 | 261700.0 | -7.4 % | 269175.0 | 273925.0 | +1.8 % |
| Parse Polyline | 221937.5 | 222600.0 | +0.3 % | 212925.0 | 217062.5 | +1.9 % |
| Write Polyline | 808100.0 | 804700.0 | -0.4 % | 805300.0 | 801100.0 | -0.5 % |
| Translate 4 F64 | 136.0 | 122.2 | -10.1 % | 136.1 | 122.0 | -10.4 % |
| Translate 4 F32 | 141.4 | 131.5 | -7.0 % | 141.7 | 131.0 | -7.6 % |
| Scale 4 F64 | 165.0 | 166.0 | +0.6 % | 157.8 | 166.3 | +5.4 % |
| **Scale 4 F32** | 177.7 | 185.1 | +4.2 % | 174.7 | 184.6 | +5.7 % |
| **Rotate 4 F64** | 156.8 | 167.0 | +6.5 % | 155.7 | 166.8 | +7.1 % |
| **Rotate 4 F32** | 170.3 | 177.0 | +3.9 % | 168.9 | 177.6 | +5.2 % |
| Bounds 4 | 117.3 | 101.8 | -13.2 % | 117.1 | 99.2 | -15.3 % |
| Translate 12 F64 | 179.3 | 169.3 | -5.6 % | 180.2 | 174.4 | -3.2 % |
| Translate 12 F32 | 203.6 | 195.4 | -4.0 % | 203.5 | 195.3 | -4.0 % |
| Scale 12 F64 | 223.9 | 227.7 | +1.7 % | 222.8 | 225.1 | +1.0 % |
| **Scale 12 F32** | 252.1 | 262.9 | +4.3 % | 253.0 | 262.7 | +3.8 % |
| **Rotate 12 F64** | 263.3 | 273.0 | +3.7 % | 263.3 | 272.4 | +3.5 % |
| Rotate 12 F32 | 330.1 | 337.9 | +2.4 % | 331.3 | 338.1 | +2.1 % |
| Bounds 12 | 201.8 | 196.8 | -2.5 % | 201.9 | 195.2 | -3.3 % |
| Translate 1000 F64 | 9243.8 | 9417.2 | +1.9 % | 9380.5 | 8037.5 | -14.3 % |
| Translate 1000 F32 | 12846.1 | 12955.5 | +0.9 % | 12917.2 | 12969.5 | +0.4 % |
| Scale 1000 F64 | 9132.8 | 9138.3 | +0.1 % | 9018.8 | 8874.2 | -1.6 % |
| Scale 1000 F32 | 13223.4 | 13278.1 | +0.4 % | 13239.1 | 13241.4 | +0.0 % |
| Rotate 1000 F64 | 15964.1 | 15984.4 | +0.1 % | 15915.6 | 16053.1 | +0.9 % |
| Rotate 1000 F32 | 24800.0 | 24785.9 | -0.1 % | 24737.5 | 24801.6 | +0.3 % |
| Bounds 1000 | 12334.4 | 12329.7 | 0.0 % | 12327.3 | 12347.7 | +0.2 % |
| Values layout | 2962.7 | 2837.7 | -4.2 % | 2967.0 | 2834.8 | -4.5 % |
| **Values hit test outside** | 319.9 | 388.3 | +21.4 % | 314.6 | 387.7 | +23.2 % |
| Values hit test inside | 1547.4 | 410.8 | -73.5 % | 1551.8 | 421.5 | -72.8 % |
| Values scroll | 920.6 | 915.3 | -0.6 % | 917.6 | 912.2 | -0.6 % |
| Values union | 591.0 | 592.1 | +0.2 % | 590.4 | 591.9 | +0.3 % |
| Values pixels | 935.7 | 929.4 | -0.7 % | 928.0 | 930.9 | +0.3 % |
| Values points to pixels | 788.6 | 453.7 | -42.5 % | 788.7 | 456.1 | -42.2 % |
| Values lerp | 785.6 | 784.1 | -0.2 % | 786.9 | 787.2 | +0.0 % |
| **Values bounds of rotated** | 1381.4 | 1902.8 | +37.7 % | 1382.3 | 1899.8 | +37.4 % |
| **Values matrices** | 1414.9 | 1585.5 | +12.1 % | 1416.3 | 1585.1 | +11.9 % |
| Values polygon area | 396.4 | 394.2 | -0.6 % | 398.6 | 395.5 | -0.8 % |
| Values distance to line | 1529.1 | 1313.8 | -14.1 % | 1530.0 | 1312.8 | -14.2 % |
| Values round corners | 2220.7 | 1212.4 | -45.4 % | 2222.9 | 1209.6 | -45.6 % |
| Values four corners | 6062.5 | 4897.7 | -19.2 % | 7450.0 | 8450.0 | +13.4 % |
| Values borders | 9856.3 | 4353.1 | -55.8 % | 10073.4 | 6350.0 | -37.0 % |
| Values hit test of rounded | 2168.4 | 1848.2 | -14.8 % | 2175.4 | 1828.6 | -15.9 % |
| Tile Star48 | 438.7 | 432.8 | -1.3 % | 438.5 | 442.5 | +0.9 % |
| Tile Star768 | 10773.4 | 10945.3 | +1.6 % | 10946.9 | 11131.3 | +1.7 % |
| Tile Circle | 976.9 | 968.2 | -0.9 % | 985.7 | 968.8 | -1.7 % |
| Tile Text32 | 37265.6 | 35528.1 | -4.7 % | 36946.9 | 35562.5 | -3.7 % |
| Tile Cubics | 5178600.0 | 5205400.0 | +0.5 % | 5168700.0 | 5167700.0 | 0.0 % |
| Tile Polyline | 210525.0 | 210412.5 | -0.1 % | 211212.5 | 208800.0 | -1.1 % |
| Tile PolylineInPart | 149175.0 | 147650.0 | -1.0 % | 150125.0 | 148475.0 | -1.1 % |
| Tile DashesInPart | 189875.0 | 157812.5 | -16.9 % | 189812.5 | 158425.0 | -16.5 % |
| Batch 100 Star48 | 52662.5 | 52412.5 | -0.5 % | 54128.1 | 51746.9 | -4.4 % |
| Batch 100 Circle | 102656.3 | 99893.8 | -2.7 % | 102175.0 | 98437.5 | -3.7 % |
| Colors from sRGB | 538.0 | 531.8 | -1.2 % | 538.4 | 529.6 | -1.6 % |
| Colors to sRGB | 517.6 | 520.6 | +0.6 % | 521.6 | 522.7 | +0.2 % |
| Color from sRGB | 590.2 | 591.3 | +0.2 % | 595.3 | 598.6 | +0.6 % |
| Color to sRGB | 1343.6 | 1338.9 | -0.3 % | 1338.5 | 1339.1 | +0.0 % |
| Color from Oklab | 3516.4 | 3516.6 | +0.0 % | 3519.7 | 3516.8 | -0.1 % |
| Color to Oklab | 26359.4 | 26189.1 | -0.6 % | 26739.1 | 26296.9 | -1.7 % |
| Color from encoded sRGB | 29109.4 | 29100.0 | 0.0 % | 29150.0 | 29015.6 | -0.5 % |
| Lerp Linear | 1227.8 | 1235.3 | +0.6 % | 1217.6 | 1227.6 | +0.8 % |
| Lerp EncodedSrgb | 106806.3 | 106712.5 | -0.1 % | 106887.5 | 107418.8 | +0.5 % |
| Lerp Oklab | 97762.5 | 97581.3 | -0.2 % | 97487.5 | 97525.0 | +0.0 % |
| Bitmap to linear | 47006.3 | 50293.8 | +7.0 % | 50571.9 | 51809.4 | +2.4 % |
| Bitmap to sRGB | 34634.4 | 34734.4 | +0.3 % | 28318.8 | 31625.0 | +11.7 % |
| Bitmap to BGRA | 8288.7 | 7700.4 | -7.1 % | 8994.5 | 7634.8 | -15.1 % |
| Bitmap premultiply | 49675.0 | 50184.4 | +1.0 % | 49700.0 | 47775.0 | -3.9 % |
| Encode JPEG | 38265.6 | 38087.5 | -0.5 % | 38468.8 | 38628.1 | +0.4 % |
| Encode PNG photo | 2296800.0 | 2305800.0 | +0.4 % | 2308500.0 | 2299600.0 | -0.4 % |
| Encode PNG window | 264475.0 | 242487.5 | -8.3 % | 260725.0 | 246775.0 | -5.4 % |
| **Decode JPEG** | 38068.8 | 39221.9 | +3.0 % | 35043.8 | 40203.1 | +14.7 % |
| Decode PNG photo | 105718.8 | 111925.0 | +5.9 % | 108731.3 | 104125.0 | -4.2 % |
| Decode PNG window | 26312.5 | 25050.0 | -4.8 % | 29782.8 | 25365.6 | -14.8 % |
| Geometric mean | | | -4.7 % | | | -5.2 % |

### JIT without PGO

| Case | Old 1 | New 1 | Change 1 | Old 2 | New 2 | Change 2 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Flatten Rect | 21.8 | 21.8 | +0.0 % | 22.0 | 22.0 | +0.0 % |
| Flatten Circle | 277.8 | 273.2 | -1.7 % | 277.4 | 271.0 | -2.3 % |
| Flatten Text32 | 19001.6 | 18457.8 | -2.9 % | 18521.9 | 18573.4 | +0.3 % |
| Flatten Cubics | 346200.0 | 343950.0 | -0.6 % | 327125.0 | 344100.0 | +5.2 % |
| Flatten Polyline | 2573.0 | 2392.4 | -7.0 % | 2483.6 | 2478.9 | -0.2 % |
| Stroke Line | 108.1 | 103.2 | -4.5 % | 109.7 | 104.0 | -5.2 % |
| Stroke Rect | 187.2 | 175.5 | -6.2 % | 185.5 | 174.9 | -5.7 % |
| Stroke RoundedRect | 1304.3 | 1268.1 | -2.8 % | 1297.3 | 1272.4 | -1.9 % |
| Stroke Circle | 2419.9 | 2412.5 | -0.3 % | 2401.0 | 2423.4 | +0.9 % |
| Stroke Text32 | 125800.0 | 123262.5 | -2.0 % | 126587.5 | 123650.0 | -2.3 % |
| Stroke Cubics | 1275300.0 | 1293600.0 | +1.4 % | 1263600.0 | 1291500.0 | +2.2 % |
| Stroke Polyline | 301425.0 | 290275.0 | -3.7 % | 302050.0 | 291450.0 | -3.5 % |
| Round Rect | 201.3 | 187.1 | -7.1 % | 200.8 | 189.2 | -5.8 % |
| Round Text32 | 152000.0 | 148012.5 | -2.6 % | 153662.5 | 148325.0 | -3.5 % |
| Round Cubics | 1505300.0 | 1525800.0 | +1.4 % | 1495200.0 | 1525000.0 | +2.0 % |
| Round Polyline | 444875.0 | 432050.0 | -2.9 % | 443900.0 | 434875.0 | -2.0 % |
| Dashes Rect | 1460.7 | 1387.1 | -5.0 % | 1454.2 | 1382.0 | -5.0 % |
| Dashes Circle | 4750.8 | 4545.3 | -4.3 % | 4777.7 | 4573.8 | -4.3 % |
| Dashes Text32 | 204862.5 | 193025.0 | -5.8 % | 205300.0 | 193362.5 | -5.8 % |
| Dashes Cubics | 3874800.0 | 3811400.0 | -1.6 % | 3883200.0 | 3816700.0 | -1.7 % |
| Dashes Polyline | 535400.0 | 503525.0 | -6.0 % | 535550.0 | 506625.0 | -5.4 % |
| View Polyline | 109875.0 | 93243.8 | -15.1 % | 109487.5 | 96881.3 | -11.5 % |
| View dashes Polyline | 144150.0 | 110518.8 | -23.3 % | 143625.0 | 111200.0 | -22.6 % |
| Contains Circle | 374.2 | 319.4 | -14.6 % | 368.0 | 323.2 | -12.2 % |
| StrokeContains Circle | 31559.4 | 30925.0 | -2.0 % | 31265.6 | 31004.7 | -0.8 % |
| Contains Text32 | 27414.1 | 25662.5 | -6.4 % | 27193.8 | 25675.0 | -5.6 % |
| StrokeContains Text32 | 177200.0 | 171875.0 | -3.0 % | 177375.0 | 171575.0 | -3.3 % |
| Contains Cubics | 254050.0 | 233362.5 | -8.1 % | 251925.0 | 231937.5 | -7.9 % |
| StrokeContains Cubics | 3340700.0 | 3193500.0 | -4.4 % | 3334900.0 | 3197700.0 | -4.1 % |
| Contains Polyline | 19507.8 | 19639.1 | +0.7 % | 19934.4 | 19579.7 | -1.8 % |
| StrokeContains Polyline | 1465600.0 | 1212200.0 | -17.3 % | 1463700.0 | 1202800.0 | -17.8 % |
| Measure Text32 | 51387.5 | 45268.8 | -11.9 % | 44050.0 | 46800.0 | +6.2 % |
| Points Text32 | 843.4 | 817.7 | -3.0 % | 841.3 | 808.8 | -3.9 % |
| Measure Cubics | 336062.5 | 291000.0 | -13.4 % | 351300.0 | 346000.0 | -1.5 % |
| Points Cubics | 1478.9 | 1538.9 | +4.1 % | 1559.0 | 1527.1 | -2.0 % |
| Measure Polyline | 124750.0 | 137250.0 | +10.0 % | 135237.5 | 137650.0 | +1.8 % |
| Points Polyline | 258.2 | 243.2 | -5.8 % | 261.7 | 255.2 | -2.5 % |
| Transform Circle | 45.9 | 47.0 | +2.4 % | 46.6 | 45.7 | -1.9 % |
| Transform Text32 | 2351.8 | 2042.7 | -13.1 % | 2442.0 | 2045.7 | -16.2 % |
| Transform Cubics | 3685.5 | 3459.6 | -6.1 % | 3757.6 | 3607.4 | -4.0 % |
| **Transform Polyline** | 10393.4 | 11071.1 | +6.5 % | 10424.2 | 12609.4 | +21.0 % |
| Parse Icon | 639.9 | 649.5 | +1.5 % | 663.1 | 647.9 | -2.3 % |
| Parse Text32 | 61531.3 | 61803.1 | +0.4 % | 61612.5 | 62706.3 | +1.8 % |
| Write Text32 | 289550.0 | 289875.0 | +0.1 % | 293175.0 | 290475.0 | -0.9 % |
| Parse Cubics | 81437.5 | 80725.0 | -0.9 % | 80156.3 | 79412.5 | -0.9 % |
| Write Cubics | 405575.0 | 411200.0 | +1.4 % | 411700.0 | 404350.0 | -1.8 % |
| Parse Polyline | 262350.0 | 258525.0 | -1.5 % | 250000.0 | 244250.0 | -2.3 % |
| Write Polyline | 1168900.0 | 1165700.0 | -0.3 % | 1158600.0 | 1172200.0 | +1.2 % |
| Translate 4 F64 | 142.1 | 133.1 | -6.3 % | 142.8 | 133.4 | -6.6 % |
| Translate 4 F32 | 155.8 | 141.8 | -9.0 % | 155.5 | 142.5 | -8.4 % |
| Scale 4 F64 | 181.0 | 179.9 | -0.6 % | 180.4 | 183.3 | +1.6 % |
| **Scale 4 F32** | 183.8 | 198.5 | +8.0 % | 181.8 | 202.2 | +11.2 % |
| Rotate 4 F64 | 184.3 | 182.3 | -1.1 % | 175.7 | 182.1 | +3.6 % |
| **Rotate 4 F32** | 182.9 | 190.7 | +4.3 % | 182.4 | 203.2 | +11.4 % |
| Bounds 4 | 286.4 | 282.7 | -1.3 % | 283.2 | 285.9 | +1.0 % |
| Translate 12 F64 | 200.9 | 177.9 | -11.4 % | 191.6 | 176.7 | -7.8 % |
| Translate 12 F32 | 225.0 | 202.7 | -9.9 % | 222.5 | 203.5 | -8.5 % |
| **Scale 12 F64** | 223.1 | 238.5 | +6.9 % | 223.7 | 243.4 | +8.8 % |
| Scale 12 F32 | 262.7 | 262.8 | +0.0 % | 261.5 | 280.5 | +7.3 % |
| Rotate 12 F64 | 302.4 | 293.8 | -2.8 % | 274.0 | 301.5 | +10.0 % |
| Rotate 12 F32 | 332.3 | 335.1 | +0.8 % | 331.3 | 337.4 | +1.8 % |
| Bounds 12 | 387.8 | 390.4 | +0.7 % | 388.5 | 391.1 | +0.7 % |
| Translate 1000 F64 | 8164.1 | 8708.6 | +6.7 % | 9164.1 | 7955.5 | -13.2 % |
| Translate 1000 F32 | 12892.2 | 12810.2 | -0.6 % | 12930.5 | 12847.7 | -0.6 % |
| Scale 1000 F64 | 9141.4 | 9181.3 | +0.4 % | 9180.5 | 9006.3 | -1.9 % |
| Scale 1000 F32 | 13443.0 | 13282.8 | -1.2 % | 13242.2 | 13275.8 | +0.3 % |
| Rotate 1000 F64 | 16107.8 | 16017.2 | -0.6 % | 16104.7 | 16014.1 | -0.6 % |
| Rotate 1000 F32 | 24809.4 | 24773.4 | -0.1 % | 24771.9 | 24759.4 | -0.1 % |
| Bounds 1000 | 12609.4 | 12583.6 | -0.2 % | 12646.9 | 12574.2 | -0.6 % |
| Values layout | 2968.0 | 2839.8 | -4.3 % | 2967.6 | 2842.0 | -4.2 % |
| Values hit test outside | 415.6 | 406.8 | -2.1 % | 415.2 | 410.7 | -1.1 % |
| Values hit test inside | 1574.8 | 469.1 | -70.2 % | 1566.3 | 468.7 | -70.1 % |
| Values scroll | 943.7 | 883.5 | -6.4 % | 941.3 | 884.4 | -6.0 % |
| Values union | 493.3 | 495.2 | +0.4 % | 492.4 | 495.2 | +0.6 % |
| Values pixels | 930.8 | 926.9 | -0.4 % | 929.0 | 929.6 | +0.1 % |
| Values points to pixels | 788.0 | 460.1 | -41.6 % | 786.5 | 458.1 | -41.8 % |
| Values lerp | 1025.8 | 1045.2 | +1.9 % | 1016.7 | 1046.9 | +3.0 % |
| **Values bounds of rotated** | 1385.1 | 1924.7 | +39.0 % | 1385.7 | 1925.6 | +39.0 % |
| **Values matrices** | 1413.1 | 1589.4 | +12.5 % | 1414.4 | 1585.4 | +12.1 % |
| Values polygon area | 394.5 | 396.4 | +0.5 % | 394.7 | 397.7 | +0.8 % |
| Values distance to line | 1536.7 | 1329.9 | -13.5 % | 1536.1 | 1327.6 | -13.6 % |
| Values round corners | 6009.4 | 1611.1 | -73.2 % | 6031.6 | 1622.9 | -73.1 % |
| Values four corners | 10859.4 | 6982.0 | -35.7 % | 10122.7 | 6952.0 | -31.3 % |
| Values borders | 12981.3 | 7366.4 | -43.3 % | 12836.7 | 7193.4 | -44.0 % |
| Values hit test of rounded | 10007.8 | 3468.0 | -65.3 % | 10006.3 | 3509.6 | -64.9 % |
| Tile Star48 | 443.8 | 443.3 | -0.1 % | 461.5 | 444.4 | -3.7 % |
| Tile Star768 | 11470.3 | 11427.3 | -0.4 % | 11646.9 | 11443.0 | -1.8 % |
| Tile Circle | 1047.7 | 1036.5 | -1.1 % | 1058.1 | 1028.3 | -2.8 % |
| Tile Text32 | 37328.1 | 36140.6 | -3.2 % | 37956.3 | 36090.6 | -4.9 % |
| Tile Cubics | 5474000.0 | 5474400.0 | +0.0 % | 5437900.0 | 5489200.0 | +0.9 % |
| Tile Polyline | 211325.0 | 210225.0 | -0.5 % | 209112.5 | 211525.0 | +1.2 % |
| Tile PolylineInPart | 161400.0 | 156537.5 | -3.0 % | 161625.0 | 157100.0 | -2.8 % |
| Tile DashesInPart | 193912.5 | 163650.0 | -15.6 % | 192550.0 | 164850.0 | -14.4 % |
| Batch 100 Star48 | 55090.6 | 55121.9 | +0.1 % | 55125.0 | 54728.1 | -0.7 % |
| Batch 100 Circle | 111287.5 | 108287.5 | -2.7 % | 109275.0 | 108443.8 | -0.8 % |
| **Colors from sRGB** | 515.8 | 542.4 | +5.2 % | 515.2 | 542.7 | +5.3 % |
| Colors to sRGB | 524.5 | 523.7 | -0.2 % | 523.2 | 524.1 | +0.2 % |
| Color from sRGB | 554.1 | 554.5 | +0.1 % | 559.6 | 561.6 | +0.4 % |
| Color to sRGB | 1338.5 | 1338.1 | 0.0 % | 1341.3 | 1337.1 | -0.3 % |
| Color from Oklab | 3616.6 | 3602.7 | -0.4 % | 3601.6 | 3655.5 | +1.5 % |
| Color to Oklab | 26487.5 | 26123.4 | -1.4 % | 26164.1 | 26115.6 | -0.2 % |
| Color from encoded sRGB | 27903.1 | 27982.8 | +0.3 % | 27970.3 | 27928.1 | -0.2 % |
| Lerp Linear | 1368.7 | 1343.2 | -1.9 % | 1370.3 | 1361.4 | -0.6 % |
| Lerp EncodedSrgb | 113537.5 | 113418.8 | -0.1 % | 113256.3 | 114750.0 | +1.3 % |
| Lerp Oklab | 84343.8 | 84562.5 | +0.3 % | 84350.0 | 84562.5 | +0.3 % |
| Bitmap to linear | 46268.8 | 41206.3 | -10.9 % | 45750.0 | 44006.3 | -3.8 % |
| Bitmap to sRGB | 34306.3 | 35206.3 | +2.6 % | 33303.1 | 34531.3 | +3.7 % |
| Bitmap to BGRA | 6984.8 | 6563.1 | -6.0 % | 7051.4 | 8293.0 | +17.6 % |
| Bitmap premultiply | 42825.0 | 48781.3 | +13.9 % | 50165.6 | 45403.1 | -9.5 % |
| Encode JPEG | 40315.6 | 39809.4 | -1.3 % | 40609.4 | 40740.6 | +0.3 % |
| Encode PNG photo | 2305000.0 | 2288800.0 | -0.7 % | 2289300.0 | 2293900.0 | +0.2 % |
| Encode PNG window | 258225.0 | 259775.0 | +0.6 % | 253300.0 | 255412.5 | +0.8 % |
| **Decode JPEG** | 43609.4 | 45625.0 | +4.6 % | 42068.8 | 46484.4 | +10.5 % |
| Decode PNG photo | 109631.3 | 107062.5 | -2.3 % | 109162.5 | 104268.8 | -4.5 % |
| **Decode PNG window** | 28885.9 | 31731.3 | +9.9 % | 29793.8 | 33112.5 | +11.1 % |
| Geometric mean | | | -6.2 % | | | -5.3 % |

### NativeAOT

| Case | Old 1 | New 1 | Change 1 | Old 2 | New 2 | Change 2 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Flatten Rect | 21.1 | 21.4 | +1.4 % | 21.9 | 21.9 | +0.0 % |
| Flatten Circle | 310.8 | 282.0 | -9.3 % | 313.4 | 284.5 | -9.2 % |
| Flatten Text32 | 21871.9 | 20523.4 | -6.2 % | 21568.8 | 20546.9 | -4.7 % |
| Flatten Cubics | 361600.0 | 355625.0 | -1.7 % | 351400.0 | 358600.0 | +2.0 % |
| Flatten Polyline | 4091.4 | 4164.1 | +1.8 % | 4402.0 | 4169.5 | -5.3 % |
| Stroke Line | 121.4 | 120.7 | -0.6 % | 122.1 | 122.6 | +0.4 % |
| Stroke Rect | 221.4 | 194.7 | -12.1 % | 223.6 | 195.3 | -12.7 % |
| Stroke RoundedRect | 1632.8 | 1385.9 | -15.1 % | 1611.2 | 1394.3 | -13.5 % |
| Stroke Circle | 2887.9 | 2611.3 | -9.6 % | 2891.4 | 2638.3 | -8.8 % |
| Stroke Text32 | 157737.5 | 132112.5 | -16.2 % | 158400.0 | 132762.5 | -16.2 % |
| Stroke Cubics | 1497800.0 | 1351300.0 | -9.8 % | 1498400.0 | 1366600.0 | -8.8 % |
| Stroke Polyline | 384875.0 | 307275.0 | -20.2 % | 385025.0 | 309000.0 | -19.7 % |
| Round Rect | 235.1 | 206.1 | -12.3 % | 235.1 | 205.9 | -12.4 % |
| Round Text32 | 190562.5 | 159675.0 | -16.2 % | 193500.0 | 160400.0 | -17.1 % |
| Round Cubics | 1784100.0 | 1603300.0 | -10.1 % | 1785600.0 | 1608200.0 | -9.9 % |
| Round Polyline | 539450.0 | 446550.0 | -17.2 % | 540300.0 | 446625.0 | -17.3 % |
| Dashes Rect | 1531.6 | 1448.0 | -5.5 % | 1543.7 | 1443.6 | -6.5 % |
| Dashes Circle | 5877.3 | 5198.0 | -11.6 % | 5913.7 | 5203.9 | -12.0 % |
| Dashes Text32 | 270325.0 | 229725.0 | -15.0 % | 270500.0 | 229525.0 | -15.1 % |
| Dashes Cubics | 4586000.0 | 4148600.0 | -9.5 % | 4613900.0 | 4191400.0 | -9.2 % |
| Dashes Polyline | 600250.0 | 533200.0 | -11.2 % | 600300.0 | 546100.0 | -9.0 % |
| View Polyline | 124925.0 | 99587.5 | -20.3 % | 124937.5 | 100675.0 | -19.4 % |
| View dashes Polyline | 155950.0 | 121531.3 | -22.1 % | 157012.5 | 122437.5 | -22.0 % |
| Contains Circle | 417.8 | 315.5 | -24.5 % | 423.4 | 318.3 | -24.8 % |
| StrokeContains Circle | 37003.1 | 32818.8 | -11.3 % | 37193.8 | 32931.3 | -11.5 % |
| Contains Text32 | 31507.8 | 33265.6 | +5.6 % | 31803.1 | 32681.3 | +2.8 % |
| StrokeContains Text32 | 209812.5 | 189062.5 | -9.9 % | 210050.0 | 191775.0 | -8.7 % |
| Contains Cubics | 297150.0 | 214537.5 | -27.8 % | 298000.0 | 215325.0 | -27.7 % |
| StrokeContains Cubics | 3828400.0 | 3331200.0 | -13.0 % | 3878300.0 | 3358200.0 | -13.4 % |
| Contains Polyline | 39206.3 | 36515.6 | -6.9 % | 39306.3 | 37200.0 | -5.4 % |
| StrokeContains Polyline | 1563800.0 | 1282700.0 | -18.0 % | 1563200.0 | 1289200.0 | -17.5 % |
| Measure Text32 | 67418.8 | 82171.9 | +21.9 % | 77993.8 | 64668.8 | -17.1 % |
| Points Text32 | 958.2 | 880.9 | -8.1 % | 971.4 | 881.3 | -9.3 % |
| Measure Cubics | 397150.0 | 374025.0 | -5.8 % | 404725.0 | 403650.0 | -0.3 % |
| Points Cubics | 1771.9 | 1647.3 | -7.0 % | 1771.9 | 1656.3 | -6.5 % |
| Measure Polyline | 176625.0 | 158287.5 | -10.4 % | 157375.0 | 135825.0 | -13.7 % |
| Points Polyline | 319.4 | 267.9 | -16.1 % | 326.1 | 268.5 | -17.7 % |
| Transform Circle | 48.2 | 47.6 | -1.2 % | 48.9 | 48.3 | -1.2 % |
| Transform Text32 | 2886.7 | 2972.7 | +3.0 % | 2863.3 | 3281.8 | +14.6 % |
| Transform Cubics | 4248.4 | 4346.9 | +2.3 % | 4343.4 | 4349.2 | +0.1 % |
| Transform Polyline | 14785.9 | 14929.7 | +1.0 % | 12807.0 | 16317.2 | +27.4 % |
| Parse Icon | 671.7 | 652.9 | -2.8 % | 684.2 | 690.4 | +0.9 % |
| Parse Text32 | 52131.3 | 51925.0 | -0.4 % | 53587.5 | 53350.0 | -0.4 % |
| Write Text32 | 322400.0 | 318600.0 | -1.2 % | 319425.0 | 318350.0 | -0.3 % |
| Parse Cubics | 67456.3 | 69475.0 | +3.0 % | 69700.0 | 68793.8 | -1.3 % |
| Write Cubics | 421900.0 | 460250.0 | +9.1 % | 436450.0 | 440925.0 | +1.0 % |
| Parse Polyline | 253025.0 | 241225.0 | -4.7 % | 269925.0 | 217775.0 | -19.3 % |
| Write Polyline | 1312300.0 | 1309900.0 | -0.2 % | 1310500.0 | 1318200.0 | +0.6 % |
| Translate 4 F64 | 196.9 | 143.9 | -26.9 % | 200.4 | 143.8 | -28.2 % |
| **Translate 4 F32** | 158.8 | 180.4 | +13.6 % | 166.0 | 181.3 | +9.2 % |
| Scale 4 F64 | 237.8 | 201.4 | -15.3 % | 241.6 | 201.6 | -16.6 % |
| **Scale 4 F32** | 202.2 | 219.6 | +8.6 % | 205.3 | 219.9 | +7.1 % |
| Rotate 4 F64 | 295.4 | 229.8 | -22.2 % | 298.0 | 232.7 | -21.9 % |
| Rotate 4 F32 | 260.5 | 259.5 | -0.4 % | 261.9 | 260.2 | -0.6 % |
| Bounds 4 | 262.2 | 259.2 | -1.1 % | 263.3 | 260.6 | -1.0 % |
| Translate 12 F64 | 278.7 | 231.1 | -17.1 % | 280.0 | 230.7 | -17.6 % |
| **Translate 12 F32** | 262.8 | 278.5 | +6.0 % | 260.4 | 278.8 | +7.1 % |
| **Scale 12 F64** | 299.9 | 349.6 | +16.6 % | 301.3 | 338.4 | +12.3 % |
| **Scale 12 F32** | 321.0 | 336.8 | +4.9 % | 321.3 | 338.0 | +5.2 % |
| Rotate 12 F64 | 610.2 | 490.2 | -19.7 % | 610.6 | 491.1 | -19.6 % |
| Rotate 12 F32 | 594.7 | 518.3 | -12.8 % | 597.3 | 519.1 | -13.1 % |
| Bounds 12 | 382.6 | 377.9 | -1.2 % | 384.2 | 380.3 | -1.0 % |
| Translate 1000 F64 | 15077.3 | 14999.2 | -0.5 % | 15079.7 | 15068.0 | -0.1 % |
| Translate 1000 F32 | 19321.9 | 19376.6 | +0.3 % | 19373.4 | 19406.3 | +0.2 % |
| **Scale 1000 F64** | 17364.1 | 19964.1 | +15.0 % | 17462.5 | 19971.9 | +14.4 % |
| Scale 1000 F32 | 20076.6 | 19832.8 | -1.2 % | 20085.9 | 20006.3 | -0.4 % |
| Rotate 1000 F64 | 39375.0 | 34281.3 | -12.9 % | 39300.0 | 34300.0 | -12.7 % |
| Rotate 1000 F32 | 47159.4 | 40746.9 | -13.6 % | 47268.8 | 40821.9 | -13.6 % |
| Bounds 1000 | 24360.9 | 24365.6 | +0.0 % | 24453.1 | 24368.8 | -0.3 % |
| Values layout | 3023.8 | 2876.2 | -4.9 % | 3023.6 | 2855.1 | -5.6 % |
| Values hit test outside | 415.9 | 397.0 | -4.5 % | 433.4 | 398.3 | -8.1 % |
| Values hit test inside | 1576.5 | 460.4 | -70.8 % | 1579.6 | 462.0 | -70.8 % |
| Values scroll | 784.4 | 781.6 | -0.4 % | 785.1 | 782.7 | -0.3 % |
| Values union | 589.2 | 589.6 | +0.1 % | 590.3 | 590.9 | +0.1 % |
| Values pixels | 921.4 | 916.6 | -0.5 % | 916.6 | 919.1 | +0.3 % |
| Values points to pixels | 804.7 | 461.8 | -42.6 % | 806.3 | 454.8 | -43.6 % |
| **Values lerp** | 983.5 | 1043.1 | +6.1 % | 985.6 | 1045.9 | +6.1 % |
| Values bounds of rotated | 3599.0 | 1930.1 | -46.4 % | 3601.6 | 1894.3 | -47.4 % |
| **Values matrices** | 1411.9 | 1592.3 | +12.8 % | 1413.6 | 1583.5 | +12.0 % |
| Values polygon area | 398.2 | 396.9 | -0.3 % | 394.1 | 397.5 | +0.9 % |
| Values distance to line | 2590.2 | 2398.4 | -7.4 % | 2591.2 | 2400.2 | -7.4 % |
| Values round corners | 11137.5 | 1607.8 | -85.6 % | 11191.4 | 1622.7 | -85.5 % |
| Values four corners | 32543.8 | 8971.1 | -72.4 % | 32615.6 | 9035.9 | -72.3 % |
| Values borders | 36503.1 | 11767.2 | -67.8 % | 36496.9 | 11771.1 | -67.7 % |
| Values hit test of rounded | 7940.6 | 3410.2 | -57.1 % | 7882.0 | 3418.2 | -56.6 % |
| Tile Star48 | 446.0 | 444.5 | -0.3 % | 451.7 | 443.6 | -1.8 % |
| Tile Star768 | 11638.3 | 11603.9 | -0.3 % | 11660.9 | 11699.2 | +0.3 % |
| Tile Circle | 1078.1 | 1038.5 | -3.7 % | 1075.9 | 1042.2 | -3.1 % |
| Tile Text32 | 39328.1 | 37618.8 | -4.3 % | 39496.9 | 37746.9 | -4.4 % |
| Tile Cubics | 5887900.0 | 5941700.0 | +0.9 % | 5906900.0 | 6050500.0 | +2.4 % |
| Tile Polyline | 207275.0 | 210775.0 | +1.7 % | 209037.5 | 210587.5 | +0.7 % |
| Tile PolylineInPart | 181000.0 | 165762.5 | -8.4 % | 181375.0 | 166062.5 | -8.4 % |
| Tile DashesInPart | 205050.0 | 166925.0 | -18.6 % | 204200.0 | 168462.5 | -17.5 % |
| Batch 100 Star48 | 54368.8 | 55581.3 | +2.2 % | 54850.0 | 54546.9 | -0.6 % |
| Batch 100 Circle | 110662.5 | 108200.0 | -2.2 % | 111050.0 | 107250.0 | -3.4 % |
| Colors from sRGB | 580.0 | 577.1 | -0.5 % | 586.1 | 580.0 | -1.0 % |
| Colors to sRGB | 1263.5 | 1265.4 | +0.2 % | 1263.1 | 1263.3 | +0.0 % |
| Color from sRGB | 549.7 | 550.8 | +0.2 % | 554.5 | 552.7 | -0.3 % |
| Color to sRGB | 1332.0 | 1328.9 | -0.2 % | 1332.6 | 1334.5 | +0.1 % |
| Color from Oklab | 3604.7 | 3602.3 | -0.1 % | 3645.3 | 3647.5 | +0.1 % |
| Color to Oklab | 26785.9 | 26915.6 | +0.5 % | 27040.6 | 26814.1 | -0.8 % |
| Color from encoded sRGB | 30312.5 | 30373.4 | +0.2 % | 30426.6 | 30378.1 | -0.2 % |
| **Lerp Linear** | 1448.3 | 1746.2 | +20.6 % | 1460.4 | 1745.2 | +19.5 % |
| Lerp EncodedSrgb | 107137.5 | 107268.8 | +0.1 % | 107443.8 | 107375.0 | -0.1 % |
| Lerp Oklab | 87393.8 | 87337.5 | -0.1 % | 88162.5 | 87387.5 | -0.9 % |
| Bitmap to linear | 69068.8 | 59762.5 | -13.5 % | 62437.5 | 57662.5 | -7.6 % |
| Bitmap to sRGB | 76906.3 | 74218.8 | -3.5 % | 75187.5 | 69687.5 | -7.3 % |
| Bitmap to BGRA | 7254.1 | 7957.2 | +9.7 % | 6916.0 | 6669.5 | -3.6 % |
| Bitmap premultiply | 70018.8 | 70206.3 | +0.3 % | 78987.5 | 72312.5 | -8.5 % |
| Encode JPEG | 59231.3 | 58596.9 | -1.1 % | 58081.3 | 57550.0 | -0.9 % |
| Encode PNG photo | 2291300.0 | 2341800.0 | +2.2 % | 2334900.0 | 2284000.0 | -2.2 % |
| Encode PNG window | 273437.5 | 251525.0 | -8.0 % | 260300.0 | 253912.5 | -2.5 % |
| Decode JPEG | 56728.1 | 55975.0 | -1.3 % | 53406.3 | 52775.0 | -1.2 % |
| Decode PNG photo | 100762.5 | 108700.0 | +7.9 % | 103200.0 | 104062.5 | +0.8 % |
| Decode PNG window | 27759.4 | 27671.9 | -0.3 % | 29246.9 | 30839.1 | +5.4 % |
| Geometric mean | | | -10.7 % | | | -11.2 % |

## Full layout study

Each cell gives ns per operation, instructions accessing the stack and total instructions. The counts cover the measured method and exclude register saves and restores.

### Layout run 1

| Point, `double` | Leaf | Call | Read | Field | Loop | Bounds | Array |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `TwoDoubles` | 6.11 / 0 / 13 | 14.38 / 11 / 24 | 1.52 / 0 / 7 | 3.24 / 0 / 14 | 0.63 / 1 / 16 | 0.74 / 0 / 29 | 0.76 / 0 / 70 |
| `TwoDoublesAsVector` | 6.12 / 0 / 8 | 13.10 / 10 / 21 | 1.71 / 3 / 8 | 3.23 / 0 / 8 | 0.56 / 1 / 12 | 0.74 / 0 / 20 | 0.58 / 0 / 52 |
| `OneVector128Double` | 4.84 / 0 / 8 | 11.76 / 10 / 21 | 1.52 / 0 / 7 | 3.22 / 0 / 8 | 0.56 / 1 / 12 | 0.73 / 0 / 20 | 0.57 / 0 / 52 |

| Point, `float` | Leaf | Call | Read | Field | Loop | Bounds | Array |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `TwoFloats` | 5.11 / 0 / 18 | 13.20 / 9 / 25 | 1.70 / 0 / 13 | 3.21 / 0 / 14 | 0.61 / 0 / 20 | 0.72 / 0 / 28 | 0.76 / 0 / 69 |
| `TwoFloatsAsVector` | 4.43 / 0 / 7 | 10.94 / 6 / 14 | 1.70 / 3 / 9 | 3.23 / 0 / 7 | 0.56 / 0 / 10 | 2.30 / 2 / 18 | 0.39 / 0 / 49 |
| `OneVector2` | 2.85 / 0 / 7 | 9.43 / 6 / 15 | 1.70 / 0 / 8 | 3.23 / 0 / 7 | 0.56 / 0 / 10 | 0.73 / 0 / 17 | 0.39 / 0 / 49 |
| `OneLong` | 4.94 / 0 / 11 | 11.47 / 2 / 14 | 1.70 / 0 / 10 | 6.16 / 0 / 14 | 1.81 / 0 / 12 | 1.94 / 0 / 19 | 0.81 / 0 / 63 |

| Rectangle, `double` | Leaf | LeafIn | Call | CallIn | Read | Field | Loop | Bounds | Array | Hits |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `FourDoubles` | 5.98 / 0 / 26 | 2.45 / 0 / 26 | 10.85 / 12 / 22 | 7.13 / 13 / 25 | 1.89 / 0 / 16 | 2.44 / 0 / 25 | 0.38 / 1 / 18 | 1.02 / 0 / 43 | 1.05 / 0 / 95 | 0.76 / 0 / 26 |
| `FourDoublesPacked` | 6.43 / 0 / 28 | 3.06 / 0 / 28 | 11.75 / 12 / 22 | 8.49 / 13 / 25 | 1.89 / 0 / 16 | 3.03 / 0 / 27 | 0.38 / 1 / 18 | 1.46 / 0 / 46 | 1.08 / 0 / 98 | 0.76 / 0 / 26 |
| `FourDoublesWithSize` | 7.22 / 0 / 36 | 3.61 / 0 / 36 | 12.86 / 12 / 22 | 8.82 / 13 / 25 | 1.89 / 0 / 16 | 3.49 / 0 / 35 | 0.37 / 1 / 16 | 1.75 / 0 / 51 | 1.33 / 0 / 114 | 0.76 / 0 / 28 |
| `TwoPoints` | 6.04 / 0 / 26 | 2.46 / 0 / 26 | 11.55 / 13 / 28 | 7.16 / 13 / 29 | 1.89 / 0 / 16 | 2.45 / 0 / 27 | 0.38 / 1 / 18 | 1.02 / 0 / 43 | 1.05 / 0 / 95 | 0.75 / 0 / 26 |
| `TwoVectors128` | 5.65 / 0 / 14 | 2.46 / 0 / 14 | 13.75 / 8 / 17 | 7.36 / 9 / 20 | 1.89 / 0 / 19 | 2.45 / 0 / 13 | 0.37 / 1 / 13 | 0.75 / 0 / 29 | 0.66 / 0 / 69 | 0.48 / 0 / 26 |
| `OneVector256` | 7.66 / 0 / 8 | 2.46 / 0 / 8 | 12.93 / 6 / 15 | 7.36 / 7 / 18 | 2.09 / 0 / 23 | 2.45 / 0 / 7 | 0.37 / 1 / 14 | 0.74 / 0 / 20 | 0.51 / 0 / 50 | 0.68 / 0 / 31 |

| Matrix, `double` | Leaf | LeafIn | Call | Read | Field | Loop | Array | Points |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `SixDoubles` | 4.16 / 0 / 13 | 3.59 / 0 / 13 | 3.81 / 0 / 37 | 10.71 / 0 / 43 | 3.76 / 0 / 38 | 1.70 / 0 / 50 | 1.37 / 0 / 114 | 0.53 / 0 / 62 |
| `ThreePoints` | 4.01 / 0 / 19 | 3.82 / 0 / 19 | 3.83 / 0 / 47 | 10.21 / 0 / 45 | 3.82 / 0 / 49 | 1.69 / 0 / 52 | 1.78 / 0 / 134 | 0.53 / 0 / 62 |
| `ThreeVectors128` | 4.16 / 0 / 11 | 3.63 / 0 / 11 | 4.11 / 0 / 31 | 10.09 / 0 / 37 | 4.10 / 0 / 33 | 2.40 / 0 / 36 | 1.10 / 0 / 102 | 0.59 / 0 / 56 |
| `ThreeVectors128Shuffled` | 4.15 / 0 / 11 | 3.59 / 0 / 11 | 3.72 / 0 / 29 | 9.69 / 0 / 31 | 3.78 / 0 / 31 | 2.01 / 0 / 30 | 1.09 / 0 / 98 | 0.59 / 0 / 56 |

| Color, `float` | Leaf | Call | Read | Field | Loop | Array | Premultiply |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `FourFloats` | 7.03 / 0 / 25 | 13.38 / 11 / 22 | 1.71 / 0 / 9 | 3.41 / 0 / 24 | 1.59 / 1 / 30 | 0.95 / 0 / 90 | 0.57 / 0 / 54 |
| `FourFloatsAsVector` | 5.03 / 0 / 8 | 11.52 / 9 / 20 | 1.71 / 0 / 9 | 3.42 / 0 / 7 | 1.48 / 1 / 13 | 0.39 / 0 / 50 | 0.82 / 6 / 44 |
| `OneVector4` | 5.02 / 0 / 8 | 10.82 / 9 / 18 | 1.71 / 0 / 8 | 3.36 / 0 / 7 | 1.48 / 1 / 13 | 0.39 / 0 / 50 | 0.28 / 0 / 40 |
| `OneVector128Float` | 5.01 / 0 / 8 | 11.02 / 8 / 19 | 1.71 / 0 / 8 | 3.24 / 0 / 7 | 1.42 / 1 / 13 | 0.38 / 0 / 50 | 0.24 / 0 / 38 |

### Layout run 2

| Point, `double` | Leaf | Call | Read | Field | Loop | Bounds | Array |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `TwoDoubles` | 6.13 / 0 / 13 | 13.94 / 11 / 24 | 1.46 / 0 / 7 | 3.24 / 0 / 14 | 0.61 / 1 / 16 | 0.73 / 0 / 29 | 0.73 / 0 / 70 |
| `TwoDoublesAsVector` | 5.88 / 0 / 8 | 12.79 / 10 / 21 | 1.64 / 3 / 8 | 3.24 / 0 / 8 | 0.56 / 1 / 12 | 0.71 / 0 / 20 | 0.56 / 0 / 52 |
| `OneVector128Double` | 4.83 / 0 / 8 | 11.92 / 10 / 21 | 1.46 / 0 / 7 | 3.25 / 0 / 8 | 0.56 / 1 / 12 | 0.72 / 0 / 20 | 0.56 / 0 / 52 |

| Point, `float` | Leaf | Call | Read | Field | Loop | Bounds | Array |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `TwoFloats` | 5.06 / 0 / 18 | 12.71 / 9 / 25 | 1.64 / 0 / 13 | 3.26 / 0 / 14 | 0.60 / 0 / 20 | 0.73 / 0 / 28 | 0.74 / 0 / 69 |
| `TwoFloatsAsVector` | 3.73 / 0 / 7 | 9.96 / 6 / 14 | 1.64 / 3 / 9 | 3.26 / 0 / 7 | 0.56 / 0 / 10 | 2.31 / 2 / 18 | 0.38 / 0 / 49 |
| `OneVector2` | 2.90 / 0 / 7 | 9.64 / 6 / 15 | 1.64 / 0 / 8 | 3.26 / 0 / 7 | 0.56 / 0 / 10 | 0.71 / 0 / 17 | 0.37 / 0 / 49 |
| `OneLong` | 5.08 / 0 / 11 | 11.60 / 2 / 14 | 1.64 / 0 / 10 | 6.29 / 0 / 14 | 1.81 / 0 / 12 | 1.96 / 0 / 19 | 0.79 / 0 / 63 |

| Rectangle, `double` | Leaf | LeafIn | Call | CallIn | Read | Field | Loop | Bounds | Array | Hits |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `FourDoubles` | 5.78 / 0 / 26 | 2.35 / 0 / 26 | 10.45 / 12 / 22 | 6.88 / 13 / 25 | 1.82 / 0 / 16 | 2.36 / 0 / 25 | 0.37 / 1 / 18 | 0.99 / 0 / 43 | 1.01 / 0 / 95 | 0.74 / 0 / 26 |
| `FourDoublesPacked` | 6.50 / 0 / 28 | 3.06 / 0 / 28 | 11.68 / 12 / 22 | 8.32 / 13 / 25 | 1.82 / 0 / 16 | 3.03 / 0 / 27 | 0.37 / 1 / 18 | 1.43 / 0 / 46 | 1.04 / 0 / 98 | 0.73 / 0 / 26 |
| `FourDoublesWithSize` | 7.13 / 0 / 36 | 3.48 / 0 / 36 | 12.78 / 12 / 22 | 8.49 / 13 / 25 | 1.82 / 0 / 16 | 3.47 / 0 / 35 | 0.36 / 1 / 16 | 1.72 / 0 / 51 | 1.28 / 0 / 114 | 0.74 / 0 / 28 |
| `TwoPoints` | 5.80 / 0 / 26 | 2.36 / 0 / 26 | 10.99 / 13 / 28 | 6.88 / 13 / 29 | 1.83 / 0 / 16 | 2.36 / 0 / 27 | 0.37 / 1 / 18 | 0.99 / 0 / 43 | 1.02 / 0 / 95 | 0.73 / 0 / 24 |
| `TwoVectors128` | 5.27 / 0 / 14 | 2.35 / 0 / 14 | 10.91 / 8 / 17 | 7.11 / 9 / 20 | 1.83 / 0 / 19 | 2.54 / 0 / 13 | 0.37 / 1 / 13 | 0.73 / 0 / 29 | 0.64 / 0 / 69 | 0.47 / 0 / 26 |
| `OneVector256` | 3.99 / 0 / 8 | 2.34 / 0 / 8 | 8.89 / 6 / 15 | 7.05 / 7 / 18 | 2.00 / 0 / 23 | 2.36 / 0 / 7 | 0.37 / 1 / 14 | 0.71 / 0 / 20 | 0.48 / 0 / 50 | 0.67 / 0 / 31 |

| Matrix, `double` | Leaf | LeafIn | Call | Read | Field | Loop | Array | Points |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `SixDoubles` | 3.99 / 0 / 13 | 3.45 / 0 / 13 | 3.69 / 0 / 37 | 4.55 / 0 / 43 | 3.61 / 0 / 38 | 1.63 / 0 / 50 | 1.32 / 0 / 114 | 0.51 / 0 / 62 |
| `ThreePoints` | 3.82 / 0 / 19 | 3.68 / 0 / 19 | 3.67 / 0 / 47 | 4.56 / 0 / 45 | 3.67 / 0 / 49 | 1.64 / 0 / 52 | 1.71 / 0 / 134 | 0.51 / 0 / 62 |
| `ThreeVectors128` | 4.00 / 0 / 11 | 3.46 / 0 / 11 | 3.92 / 0 / 31 | 4.53 / 0 / 37 | 3.92 / 0 / 33 | 2.31 / 0 / 36 | 1.07 / 0 / 102 | 0.55 / 0 / 56 |
| `ThreeVectors128Shuffled` | 3.99 / 0 / 11 | 3.44 / 0 / 11 | 3.56 / 0 / 29 | 4.21 / 0 / 31 | 3.60 / 0 / 31 | 1.94 / 0 / 30 | 1.06 / 0 / 98 | 0.55 / 0 / 56 |

| Color, `float` | Leaf | Call | Read | Field | Loop | Array | Premultiply |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `FourFloats` | 6.77 / 0 / 25 | 12.97 / 11 / 22 | 1.64 / 0 / 9 | 3.28 / 0 / 24 | 1.56 / 1 / 30 | 0.91 / 0 / 90 | 0.55 / 0 / 54 |
| `FourFloatsAsVector` | 4.83 / 0 / 8 | 11.04 / 9 / 20 | 1.64 / 0 / 9 | 3.26 / 0 / 7 | 1.42 / 1 / 13 | 0.37 / 0 / 50 | 0.62 / 6 / 44 |
| `OneVector4` | 4.82 / 0 / 8 | 10.55 / 9 / 18 | 1.64 / 0 / 8 | 3.25 / 0 / 7 | 1.42 / 1 / 13 | 0.37 / 0 / 50 | 0.26 / 0 / 40 |
| `OneVector128Float` | 4.81 / 0 / 8 | 10.77 / 8 / 19 | 1.64 / 0 / 8 | 3.22 / 0 / 7 | 1.41 / 1 / 13 | 0.37 / 0 / 50 | 0.24 / 0 / 38 |
