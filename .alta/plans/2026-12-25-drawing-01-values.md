---
title: "Drawing 1: values that stay in registers"
status: done
created: 2026-12-25
summary: Points, sizes, rectangles, rounded rectangles, insets, matrices and colors, with batch kernels. The machine code of the JIT is checked by tests, for x64 and ARM64.
---

# Drawing 1: values that stay in registers

Everything else calls these types millions of times per frame. They must cost nothing: no copy to the stack, no call that is not inlined, no slow path in the common case.

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan fills `src/XenoAtom.Drawing.Primitives/`.

## What to start from

The prototype has these types in `~/code/Stackrift/XenoUI/src/XenoUI.Core.Primitives/`. Copy what is good: the vocabulary, the operators, the constants, the idea to hold a value in one register. Its files have the license header of the same owner.

Its layouts were measured again with .NET 11 on an M4 Pro (nanoseconds per point, loops over arrays):

| Operation | Prototype | Alternatives |
| :--- | :--- | :--- |
| `float`, interpolate | one `long`: 0.79–0.83 | two `float` fields: 0.53–0.58. **Two fields, operators through `Vector2`: 0.30–0.33** |
| `float`, transform | one `long`: 0.72–0.75 | **Two fields through `Vector2`: 0.45–0.50**. Batch over a span: 0.09–0.12 |
| `double`, interpolate | `Vector128<double>`: 0.56–0.62 | two `double` fields: 0.53–0.58 |
| `double`, transform | `Vector128<double>`: 0.47–0.52 | two `double` fields: 0.54–0.60. Batch to `float`: 0.23–0.26 |

These numbers say little about what happens **between methods**, which is why the prototype chose single registers. The calling convention decides it: Windows x64 passes a struct above 8 bytes through memory, System V and ARM64 have rules of their own. So the first step is a study, and its result chooses the layout of each type.

Known faults of the prototype, which must not come back: `VectorHelpers.FusedMultiplySubtract` has another sign on ARM64; the conversion of `PointF64` from `Vector2` reads 16 bytes of 8; the two `Contains` of `RectF64` disagree about the right and bottom edges; the inverse of `Matrix3x2F64` compares the determinant with `float.Epsilon`.

## The types

| Type | Notes |
| :--- | :--- |
| `PointF64`, `PointF32`, `Point32` | Position. Point − point = size, point + size = point |
| `SizeF64`, `SizeF32`, `Size32` | Also the vector between two points. No separate vector type |
| `RectF64`, `RectF32`, `Rect32` | Stored as two corners or as position and size: the study decides. Empty, union, intersection, contains, inflate, round out to pixels |
| `RoundedRectF64` | A rectangle and four elliptic corners, as CSS has them, with the CSS rule for radii that are too large. Uniform radius is the fast case |
| `InsetsF64` | Left, top, right, bottom |
| `Matrix3x2F64`, `Matrix3x2F32` | With a cheap way to ask: only a translation, only a scale and a translation, a rotation by quarters. Most of an interface uses the first two |
| `Color` | Linear light, primaries of sRGB, four `float` in one register, not premultiplied. Made from sRGB, Display P3, Rec. 2020, HSL, Oklab and Oklch. Interpolation in linear light, encoded sRGB, Oklab. No public constructor: `Color.FromLinear` says what the numbers are, `Color.FromSrgb` takes bytes, and `Color.FromSrgbF32` the encoded numbers from 0 to 1. With one name for both, an `int` would become a `float` without a word |
| `ColorRgba8` | sRGB with 8 bits, in one `uint`. Parses and writes `#rrggbbaa`, and `#rrggbb` if it is opaque. It only stores colors, so it has no `Lerp`: it becomes a `Color` by itself. Named colors of CSS in `Colors` |

Each type: `readonly`, equality, hash code, `ToString` and parsing with the invariant culture (`ISpanFormattable`, `ISpanParsable`), a static `Lerp`, deconstruction, conversions that say when they lose precision (`explicit`). No animation: a later library binds it with a struct as type parameter. No conversion to types of XenoAtom.Graphics.

Batch kernels, as overloads beside the methods for one value: `Matrix3x2F64.Transform` of a span of points, `double` to `double` and `double` to `float`, with short ways for translation and scale; `RectF64.FromPoints` of a span; color conversions of spans between linear and sRGB 8 bits.

**The kernels for colors** use tables and are exact in both directions. 256 numbers give the linear light. The way back finds a value and a threshold by the upper bits of the number, and compares once. All $2^{32}$ values of `float` were compared with the exact curve, in a run of 3 seconds that is not part of the tests: no color and no alpha differs. The tests check both sides of all 255 borders. Rec. 2020 has the power 2.4 of a reference display, as CSS Color 4 now says, and not the curve of a camera.

## The study of the layouts

`dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- layouts` prints all tables. The numbers for x64 are from one run of the CI, on shared and noisy machines: there, the machine code is the proof. The CI no longer runs the study, only the tests of the machine code.

Nanoseconds per operation, .NET 11, as ARM64 (M4 Pro) / x64 System V / x64 Windows (both on machines of GitHub):

- **Call**: a method that is not inlined gets two values and returns one. The table has the time of one such call, `Leaf` in the study.
- **Array**: a loop over arrays reads two values and writes one.

| Value | Layout | Call | Array |
| :--- | :--- | ---: | ---: |
| Point, `double` | **two `double`** | 1.70 / 2.76 / 11.96 | 0.49 / 1.25 / 1.26 |
| | two `double`, operators through a vector | 6.56 / 12.76 / 10.86 | 0.31 / 0.81 / 0.79 |
| | one `Vector128<double>` | 2.30 / 8.29 / 8.33 | 0.31 / 0.82 / 0.80 |
| Point, `float` | two `float` | 1.70 / 16.41 / 8.42 | 0.49 / 1.25 / 1.25 |
| | two `float`, operators through a vector | 6.30 / 9.26 / 7.37 | 0.27 / 0.64 / 0.63 |
| | **one `Vector2`** | 8.13 / 5.50 / 4.90 | 0.27 / 0.78 / 0.63 |
| | one `long`, as the prototype | 10.02 / 9.20 / 9.21 | 0.63 / 1.56 / 1.56 |
| Rectangle | four `double` | 3.10 / 13.10 / 13.89 | 0.51 / 3.11 / 3.12 |
| | four `double`, position and size | 4.16 / 14.55 / 15.95 | 0.78 / 3.99 / 3.92 |
| | **two `Vector128<double>`, the corners** | 0.87 / 7.45 / 11.70 | 0.39 / 1.91 / 1.92 |
| | one `Vector256<double>` | 3.27 / 11.43 / 8.07 | 0.38 / 1.08 / 1.12 |
| Matrix, `double` | six `double` | 1.52 / 3.80 / 8.29 | 1.11 / 2.57 / 2.54 |
| | **three `Vector128<double>`, the rows** | 1.05 / 3.76 / 7.75 | 0.89 / 2.49 / 2.43 |
| Color | four `float` | 4.22 / 14.50 / 12.69 | 0.69 / 1.87 / 1.88 |
| | one `Vector4` | 9.26 / 15.48 / 8.33 | 0.29 / 0.73 / 0.67 |
| | **one `Vector128<float>`** | 3.07 / 8.29 / 8.33 | 0.27 / 0.70 / 0.73 |

What the machine code says:

- **A struct of two fields that becomes a vector and back (`Unsafe.BitCast`) goes through the stack** at each step, also inside of a loop. An operator uses the fields as they are, or the field is the vector.
- **Two `double` stay in two registers** through every call on ARM64 and System V: `PointF64` has them. Two calls in a row cost 4.0 and 6.5 ns, with a vector 10.5 and 23.3 ns. Windows passes both by reference: 25.3 and 20.3 ns. Loops over arrays are faster with a vector, and the batch kernels are for them.
- **`Vector2` for `PointF32`** instead of the two `float` of the first idea: two `float` share one register in System V, and the JIT takes them apart and puts them together through the stack. Only calls on ARM64 are slower.
- **One `Vector256` for a rectangle** is the best in loops on x64, but reading an edge costs 12 ns on Linux instead of 3 ns, and ARM64 and x64 without AVX keep it in memory.
- **The matrix is nearly a tie.** In a chain of products, six `double` win on x64 (3.0 to 4.2 ns) and rows win on ARM64 in arrays and in calls. Nothing of it is visible in the API. A product that spreads the numbers with a shuffle takes 30 instead of 36 instructions with AVX, but up to 17 more over arrays without it, which is what NativeAOT gives by default. On ARM64 both take the same time, so the simple one stays.
- `Math.Max` and `Vector128.Max` cost about nine instructions on x64 because of NaN. `MaxNative` costs one or two, but the platforms disagree about NaN: it is used only where NaN is excluded before.
- A method that is not inlined and gets `this` by address keeps the value in memory in the whole method that calls it. So `ToString`, `Equals(object)` and similar ones are inlined shells that pass the value on.

Chosen for the types that were not measured: `Point32` and `Size32` have two `int`, `RectF32` and `Rect32` one `Vector128` as the color, `InsetsF64` two `Vector128<double>` as the rectangle, and `Matrix3x2F32` six `float`, because the GPU gets it with 24 bytes. Rectangles are passed by value, matrices with `in`.

## Numbers of the types

`dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- --filter '*'` takes less than two minutes. Nanoseconds for one value in a loop over arrays of 1000, on an M4 Pro. Two runs of the final types gave the same within 5 %, except where other work of the machine disturbed one of them:

| Operation | Time | For comparison |
| :--- | ---: | :--- |
| `PointF64.Lerp` | 0.56 | |
| `PointF32.Lerp` | 0.33 | `Vector2.Lerp`: 0.35, misses by a rounding error for one in twenty pairs of equal values |
| `PointF64.Distance` | 0.73 | |
| `RectF64.Intersect` | 0.73 | |
| `RectF64.IntersectsWith` | 0.62 | |
| `RectF64.Contains` of a point | 0.48 | |
| `RectF64.Union` | 0.73 | |
| `RectF64.RoundOut` | 0.94 | |
| `RoundedRectF64` with one radius | 1.89 | |
| `Matrix3x2F64` product | 1.06 | `Matrix3x2` with `float`: 0.98 |
| `Matrix3x2F64.TryInvert`, rotation | 4.16 | `Matrix3x2.Invert` with `float`: 2.09, compares the determinant with `float.Epsilon` |
| `Matrix3x2F64.Transform` of a point | 0.49 | |
| `Matrix3x2F64.TransformBounds` | 1.70 | |

Many points at once, nanoseconds for all of them, with a loop over the method for one point as comparison:

| Operation | 12 points | 1000 points | Loop, 12 | Loop, 1000 |
| :--- | ---: | ---: | ---: | ---: |
| `Transform` to `double`, translation | 3.9 | 190 to 270 | | |
| `Transform` to `double`, scale and translation | 3.8 | 190 to 260 | | |
| `Transform` to `double`, rotation | 4.1 | 255 to 290 | 7.5 | 500 |
| `Transform` to `float`, translation | 3.1 | 171 | | |
| `Transform` to `float`, scale and translation | 3.5 | 203 | | |
| `Transform` to `float`, rotation | 4.1 | 323 | 8.2 | 698 |
| `RectF64.FromPoints` | 3.7 | 248 | 5.0 | 465 |

Colors, nanoseconds for one of 1000, the same within 2 % in three runs:

| Operation | Many | Loop over one | For comparison |
| :--- | ---: | ---: | :--- |
| `Color.FromSrgb`, 8 bits to linear light | 0.51 | 0.72 | |
| `Color.ToSrgb`, linear light to 8 bits | 1.28 | 1.39 | `MathF.Pow`: 11.2, and not exact |
| `Color.Lerp` in linear light | | 0.97 | |
| `Color.Lerp` in Oklab | | 18.2 | |
| `Color.Lerp` in encoded sRGB | | 68.2 | |

The kernels to `double` with 1000 points have one speed in a process and another one in the next, without a change of the code. The place of the arrays in memory is the likely reason.

The short way for a translation saves one multiplication: 15 to 17 % of the time to `float` in three runs with 1000 points, and nothing that repeats to `double`. The renderer needs `float`, so it stays.

With a profile, the JIT copies the loops into the method that chooses between them. Loops marked with `NoInlining` took about 0.3 ns more for each call with 12 points, and the rotation to `float` 14 instead of 4 ns, so they are not marked. Without a profile, which NativeAOT does not have by default, a call with 12 points took 4.2 to 6.2 instead of 3.3 to 4.4 ns, measured with the JIT and `DOTNET_TieredPGO=0`. So the loops are always inlined now: see "Speed without a profile" in [plan 2](2026-12-25-drawing-02-paths.md).

The benchmarks start without the delay before the JIT counts calls. With it, one in three processes measured a method that was not yet in its highest tier, and gave 14 ns instead of 4.

Instructions of a method that does only this operation, with loads, stores and return. ARM64 is the code of the JIT, x64 is cross-compiled by crossgen, and x64 without AVX is what the compiler of NativeAOT gives by default for Linux and Windows. None uses the stack, which the tests check with the JIT on all platforms:

| Operation | ARM64 | x64 | x64, NativeAOT without AVX |
| :--- | ---: | ---: | ---: |
| `PointF64.Lerp` | 22 | 21 | 25 |
| `RectF64.Contains` of a point | 20 | 14 | 16 |
| `RectF64.Intersect` | 14 | 19 | 21 |
| `RectF64.RoundOut` | 24 | 27 | 25 |
| `Matrix3x2F64` product | 23 | 30 | 31 |
| `Matrix3x2F64.Transform` of a point | 10 | 12 | 15 |
| `Color.Lerp` in linear light | 36 | 38 | 46 |
| `Color.ToPremultiplied` | 5 | 6 | 8 |
| `ColorRgba8` to `Color` | 21 | 18 | 18 |
| `Color` to `ColorRgba8` | 46 | 59 | 56 |

ARM64 is tested on Linux in the CI, and on macOS on the computer of the developer. The cross compiler gives the same stack accesses, calls and numbers of instructions for both, for all 144 methods.

**NativeAOT.** `ilc` of the package `runtime.osx-arm64.microsoft.dotnet.ilcompiler` compiles for x64 on this Mac (`--targetos`, `--targetarch:x64`, `--codegenopt:JitDisasm=...`) and takes two seconds. It is better evidence than crossgen, which replaces `MinNative` and `MaxNative` by several instructions and does not inline the tables of colors. In its code, no loop of a kernel uses the stack or calls a method: for Linux and Windows, without AVX, with AVX2 and with AVX-512. Of the 144 methods, only those do that get a struct with vectors by value on Linux, and the two with a limit for a branch that is rarely taken.

## The review

`gpt-6.3-astra` reviewed the package in one round. Fixed, each with a test that fails without the fix:

- `Matrix3x2F64.Transform` to `PointF32` did not refuse a result that overlaps with the points, and read points that it had already written over.
- The methods for many colors failed for spans above 2 GB, which linear colors reach at 134 million pixels.
- `TryInvert` returned `true` for an infinite scale.
- `Color.FromHsl` and `Color.FromOklch` lost a hue of many turns, such as 1e30.
- The test of long texts could not fail for a color.

Documented instead, because the code would cost time where it is used most, for numbers that no drawing has:

- `Lerp` is exact only if the difference of both ends is finite, so not from the smallest to the largest `double`. The other formula made `Color.Lerp` take 1.35 instead of 0.96 ns in the measurement of the reviewer, together with an exact weight for an alpha below 10⁻³⁸.
- The sign of a zero can differ between one point and many. Bounds that begin at exactly 0 would need a second pass over all points.
- Radii above 10³⁰⁰ count as equal.

Not taken: an inverse for a matrix whose two scales differ by a factor of 10⁴⁰⁰, a text with the sign of zero for a color, and a rounded corner that decides about the last bit of a point on its arc.

## Steps

- [x] **Study of the layouts.** For each candidate of `PointF32`, `PointF64`, `RectF64`, `Matrix3x2F64` and `Color`: size, how it travels through calls that are not inlined, as a field, in an array, in a loop, on ARM64, on x64 System V and on x64 Windows. Look at the machine code. This Mac has no Rosetta: cross-compiled code for x64 (NativeAOT or crossgen, `--codegenopt` prints it) gives a first answer, but it is not what the JIT makes at its highest tier. So the CI runs the study with the JIT on `ubuntu-latest`, `windows-latest` and `macos-latest`. Windows x64 passes an ordinary struct of 16 bytes by reference, ARM64 has rules for structs of equal floats. Write the result as a table into this plan, and choose.
- [x] **A test of the machine code.** A test starts a small program with `DOTNET_JitDisasm` and `DOTNET_JitStdOutFile`, and reads the code of a list of **callers**, each compiled at the highest tier. It fails when the code of a listed caller is missing, when it calls a method that should be inlined, or when a value goes through the stack without need. The prologue and what the calling convention demands at a call that is not inlined are no failure: those methods have a list of their own, with what is expected on each of the three platforms. The CI has a job for Windows x64, Linux x64 and Linux ARM64 that runs it with the tests of all libraries. Keep the lists easy to extend. The kernels have a test of their own: all methods of the classes `*Kernels` are compiled, and no loop may use the stack or call a method. What is between a jump backwards and its target counts as a loop. This test runs without tiers, because with a profile the JIT also puts code there that is not part of the loop.
- [x] **The benchmark project** `src/XenoAtom.Drawing.Benchmarks/`. BenchmarkDotNet 0.15.8 stopped with `GetRuntimeVersion not implemented` on this .NET 11, except with `--inProcess`. `0.16.0-preview.2` works, also with a process for each benchmark, and is used. Its version changes to the stable one when there is one.
- [x] Points, sizes, insets.
- [x] Rectangles and rounded rectangles.
- [x] Matrices. `TryInvert` compares relative to the size of the elements.
- [x] Colors. Conversions are checked against published values (CSS Color 4) and have the exact sRGB curve. The 8-bit round trip is exact for all 256 values.
- [x] Batch kernels for points, with equal results for `Vector128`, wider vectors and scalar code.
- [x] Batch kernels for colors, with equal results too.
- [x] Machine code and benchmarks of the final types, with the numbers in this plan.
- [x] `doc/primitives.md`.
- [x] The review.

## Tests

Operators against a simple version with `decimal` or `BigInteger` fractions where it matters, random values, NaN and infinity for every method that can meet them, every conversion, every format in a culture that writes `4,5`. The same tests with `DOTNET_EnableHWIntrinsic=0` and with `DOTNET_EnableAVX2=0`.

## Not in this plan

Curves and paths (plan 2). Easing, timelines, dirty flags.
