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
| `MatrixPartsF64` | Scale, skew, rotation and translation of a matrix, for animations. `Matrix3x2F64.TryDecompose` finds them. Without a skew, the way between two matrices is the one of CSS. With one, CSS interpolates a rest of four numbers instead of the skew |
| `Color` | Linear light, primaries of sRGB, four `float` in one register, not premultiplied. Made from sRGB, Display P3, Rec. 2020, HSL, Oklab and Oklch. Interpolation in linear light, encoded sRGB, Oklab. No public constructor: `Color.FromLinear` says what the numbers are, `Color.FromSrgb` takes bytes, and `Color.FromSrgbF32` the encoded numbers from 0 to 1. With one name for both, an `int` would become a `float` without a word |
| `ColorRgba8` | sRGB with 8 bits, in one `uint`. Parses and writes `#rrggbbaa`, and `#rrggbb` if it is opaque. It only stores colors, so it has no `Lerp`: it becomes a `Color` by itself. Named colors of CSS in `Colors` |

Each type: `readonly`, equality, hash code, `ToString` and parsing with the invariant culture (`ISpanFormattable`, `ISpanParsable`), a static `Lerp`, deconstruction, conversions that say when they lose precision (`explicit`). No animation: a later library binds it with a struct as type parameter. No conversion to types of XenoAtom.Graphics.

Batch kernels, as overloads beside the methods for one value: `Matrix3x2F64.Transform` of a span of points, `double` to `double` and `double` to `float`, with short ways for translation and scale; `RectF64.FromPoints` of a span; color conversions of spans between linear and sRGB 8 bits.

**The kernels for colors** use tables and are exact in both directions. 256 numbers give the linear light. The way back finds one number by the upper bits of the linear light, which has the value and the threshold in it, so that one addition compares and rounds. With AVX2 and AVX-512, a formula gives two or four colors at once: the root of the power of 2 from a small table, times a polynomial for the mantissa. It can miss by 0.0004 of a step, so where a number is nearer than that to the middle of two values, the tables decide. All $2^{32}$ values of `float` were compared with the exact curve, in a run of 3 seconds that is not part of the tests: no color and no alpha differs. The tests check both sides of all 255 borders, and compare the formula with the tables for all numbers that are not clipped. Rec. 2020 has the power 2.4 of a reference display, as CSS Color 4 now says, and not the curve of a camera.

## The study of the layouts

`dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- layouts` prints all tables. The CI does not run the study, only the tests of the machine code.

Nanoseconds per operation, .NET 11, as ARM64 (Apple M4 Pro) / x64 System V (Linux) / x64 Windows, both on an AMD Ryzen 9 9950X:

- **Call**: a method that is not inlined gets two values and returns one. The table has the time of one such call, `Leaf` in the study.
- **Array**: a loop over arrays reads two values and writes one.

| Value | Layout | Call | Array |
| :--- | :--- | ---: | ---: |
| Point, `double` | two `double` | 1.70 / 1.40 / 5.94 | 0.49 / 0.71 / 0.54 |
| | two `double`, operators through a vector | 6.56 / 6.64 / 5.43 | 0.31 / 0.36 / 0.36 |
| | **one `Vector128<double>`** | 2.30 / 4.67 / 4.66 | 0.31 / 0.36 / 0.36 |
| Point, `float` | two `float` | 1.70 / 8.05 / 4.83 | 0.49 / 0.71 / 0.54 |
| | two `float`, operators through a vector | 6.30 / 3.48 / 4.24 | 0.27 / 0.36 / 0.36 |
| | **one `Vector2`** | 8.13 / 3.10 / 2.79 | 0.27 / 0.36 / 0.36 |
| | one `long`, as the prototype | 10.02 / 4.94 / 4.86 | 0.63 / 0.76 / 0.76 |
| Rectangle | four `double` | 3.10 / 5.39 / 5.61 | 0.51 / 0.98 / 0.98 |
| | four `double`, position and size | 4.16 / 6.44 / 6.89 | 0.78 / 1.24 / 1.24 |
| | **two `Vector128<double>`, the corners** | 0.87 / 3.84 / 5.25 | 0.39 / 0.57 / 0.62 |
| | one `Vector256<double>` | 3.27 / 4.99 / 3.99 | 0.38 / 0.46 / 0.46 |
| Matrix, `double` | six `double` | 1.52 / 1.91 / 3.98 | 1.11 / 1.29 / 1.30 |
| | **three `Vector128<double>`, the rows** | 1.05 / 1.61 / 3.87 | 0.89 / 1.04 / 1.05 |
| Color | four `float` | 4.22 / 7.56 / 6.58 | 0.69 / 0.89 / 0.89 |
| | one `Vector4` | 9.26 / 7.85 / 4.66 | 0.29 / 0.36 / 0.36 |
| | **one `Vector128<float>`** | 3.07 / 4.67 / 4.66 | 0.27 / 0.36 / 0.36 |

What the machine code says:

- **A struct of two fields that becomes a vector and back (`Unsafe.BitCast`) goes through the stack** at each step, also inside of a loop. An operator uses the fields as they are, or the field is the vector.
- **Two `double` stay in two registers** through every call on ARM64 and System V. Two calls in a row cost 4.0 and 3.2 ns, with a vector 10.5 and 13.2 ns. Windows passes both by reference: 14.0 and 11.5 ns. Loops over arrays are faster with a vector. `PointF64` first had two `double` for the calls. Real code decided otherwise: see "A second look at the values".
- **`Vector2` for `PointF32`** instead of the two `float` of the first idea: two `float` share one register in System V, and the JIT takes them apart and puts them together through the stack. Only calls on ARM64 are slower.
- **One `Vector256` for a rectangle** is the best in loops on x64, but reading an edge costs 5.8 ns on Linux instead of 1.3 ns, and ARM64 and x64 without AVX keep it in memory.
- **The matrix is nearly a tie.** In a chain of products, six `double` win on x64 (1.6 to 2.2 ns) and rows win on ARM64 in arrays and in calls. Nothing of it is visible in the API. A product that spreads the numbers with a shuffle takes 30 instead of 36 instructions with AVX, but up to 17 more over arrays without it, which is what NativeAOT gives by default. On ARM64 both take the same time, so the simple one stays. With AVX only, the shuffle was tried on the Ryzen too: 0.96 instead of 1.04 ns for many matrices with one parent, and the same for pairs. But a call that is not inlined takes 1.95 instead of 1.40 ns, because Windows saves six registers for it.
- `Math.Max` and `Vector128.Max` cost up to 13 instructions on x64 because of NaN and the sign of zero, and one on ARM64. `VectorHelper.Min` and `Max` give the same bits with 3 and 5 instructions of SSE2: they ask in both orders and join the answers. `MaxNative` costs one or two, but the platforms disagree about NaN: it is used only where NaN is excluded before.
- **Whether a comparison is true in all lanes** is one question for the signs of the lanes on x64 (`ExtractMostSignificantBits`), instead of up to six instructions with AVX-512. The JIT of .NET 11 has a fault there: where a comparison is negated, `knotb` also sets the bits above those of the lanes. A color was then not equal to itself, in optimized code only. `VectorHelper.IsAllTrue` cuts these bits off, and `EqualityTests` runs optimized code.
- A method that is not inlined and gets `this` by address keeps the value in memory in the whole method that calls it. So `ToString`, `Equals(object)` and similar ones are inlined shells that pass the value on.

Chosen for the types that were not measured: `Point32` and `Size32` have two `int`, `RectF32` and `Rect32` one `Vector128` as the color, `InsetsF64` two `Vector128<double>` as the rectangle, and `Matrix3x2F32` three `Vector2`: the GPU gets it with 24 bytes, and the JIT keeps a struct in registers only up to four fields. Rectangles are passed by value, matrices with `in`.

## A second look at the values

Made on 2026-12-28, after everything above the primitives was written. The first study measured each type alone. This one counts the instructions of real code (a hit test, a layout, a scroll, the area of a polygon) and measures whole paths and strokes. `UsageCallers` has the code, and the cases "Values" of `XenoAtom.Drawing.Benchmarks.Native` run it in loops over 1000 values.

**What was wrong.** On x64, five things made the code of a caller long, although each method alone looked short:

- `PointF64` and `SizeF64` had two `double`. A rectangle and a matrix, which are made of vectors, took them apart and put them together at each step.
- A comparison of a point or a rectangle had one branch for each number.
- `Math.Min` and `Math.Max` took 13 instructions, in all kernels.
- `Matrix3x2F32` had six `float`, and the JIT keeps only four fields in registers.
- `==` of the large option types (`ClipShape`, `ColorMatrix`, `ColorCurve`) copied both values to the stack.

**What changed.** Points and sizes are one vector. The transform of bounds, the hit tests, the curves and the strokes compute with both numbers at once. Several comparisons are joined, and make one branch. The results are the same.

Instructions, and in brackets how many of them use the stack, before and after:

| Code | x64 Windows | x64 Linux | ARM64 |
| :--- | ---: | ---: | ---: |
| The callers of the tests that changed, 77 to 88 of 166 | 2288 (115) → 1600 (64) | 2302 (27) → 1635 (28) | 2131 (193) → 1710 (193) |
| Methods of `XenoAtom.Drawing.Primitives` that changed | 46788 (8045) → 40289 (5663) | 46491 (7276) → 41012 (6021) | |
| Methods of `XenoAtom.Drawing` that changed | 122739 (21689) → 118646 (20392) | 127672 (23927) → 123834 (22870) | |

x64 is here x86-64-v2, what NativeAOT of .NET 11 gives by default. With AVX2 and AVX-512, the callers need 30 and 24 % fewer.

Change of the time on an Apple M4 Pro, and on an AMD Ryzen 9 9950X with Windows (mean of two runs). For each: with the JIT and a profile, with the JIT without one, and with NativeAOT:

| Case | ARM64 | x64 |
| :--- | ---: | ---: |
| Hit test of rectangles, the point is inside | −79 / −72 / −73 % | −73 / −70 / −71 % |
| Hit test of rectangles, the point is outside | −28 / −28 / −27 % | +22 / −2 / −6 % |
| Points to pixels | −6 / +12 / +13 % | −42 / −42 / −43 % |
| Scroll: move rectangles and cut them | −18 / −33 / −33 % | −1 / −6 / 0 % |
| Bounds of rotated rectangles | −22 / −23 / −23 % | −2 / −2 / −51 % |
| Products of matrices | −2 / −2 / −2 % | −7 / −7 / −6 % |
| Distance of a point to a line | −29 / −29 / −30 % | −14 / −14 / −7 % |
| Rounded rectangles with one radius | −32 / −72 / −72 % | −45 / −73 / −86 % |
| Borders of rounded rectangles | −30 / −36 / −59 % | −46 / −44 / −68 % |
| Hit test of a path with curves | −40 / −32 / −20 % | −10 / −8 / −28 % |
| Curves to lines | −13 / −9 / −12 % | −1 / +2 / 0 % |
| Stroke of a text | −6 / −4 / −5 % | −3 / −2 / −16 % |
| Mean of all cases, also colors, codecs and tiles | −6 / −7 / −7 % | −5 / −6 / −11 % |

The bounds and the products on x64 are with two changes that the Ryzen asked for. The machine code looked good, and its times were 38 and 12 % longer than before:

- The exact maximum ended with a subtraction, and each step of a running maximum waits for the one before. Logical operations give the same bits in less time.
- The rows of a matrix product are computed from the first to the last one on x64, because all rows of a next product wait for the first two. On ARM64, that order would send a row through memory.

**What it costs.** A call that is not inlined hands over a point in one register instead of two. On ARM64 and Linux, a vector then goes to the stack if it is needed after the next call (the column "Call" above). The stroke and the rounding of a single rectangle show it on ARM64: 5 to 12 % more without a profile, which is 10 to 20 ns. On Windows, they take 6 to 12 % less. A point cannot go to a native function by value, and in a struct after another field it starts at a multiple of 16 bytes. The remarks of the types say both.

Some cases take longer on x64. A hit test that always fails at the first number, with a profile, was one branch that the processor guessed right. The transform of 4 or 12 points looks at two rows of the matrix before it chooses a loop: 0.1 to 0.5 ns more for each call. A test of one row first helps a scale, and costs a translation more than that.

**What stays.**

- `RectF64` and `InsetsF64` are passed by value. This matters only for a call that is not inlined, and the two processors want the opposite. `RectF64.Intersect` in a method of its own takes 0.9 ns by value and 4.4 ns with `in` on ARM64, but 5.5 ns by value and 2.4 ns with `in` on Windows x64, where the caller copies 32 bytes to pass their address. By value loses 3 ns on one side, `in` 3.5 ns on the other. `in` also keeps the value in memory in the whole method that calls. The members of the types are inlined. A method that is not, and that is called for each of many rectangles, is better inlined or given the whole list. Larger types are passed with `in`: 3.5 instead of 4.1 ns for a matrix on Windows.
- No `Vector256` for the types, no fused multiply-add (it rounds once instead of twice, so machines would disagree), and no `AggressiveOptimization`: such a method is compiled once, without a profile and before the values of `static readonly` fields are known.
- The tables below are from the first study.

**The prototype** (XenoUI) had one vector for its points too. The rest was not better: `long` for `PointF32` is the slowest layout of the study, a matrix product made of dot products needs more instructions, and rounding had a version for SSE4.1 only.

## Numbers of the types

`dotnet run -c Release --project src/XenoAtom.Drawing.Benchmarks -- --filter '*'` takes less than two minutes. Nanoseconds for one value in a loop over arrays of 1000, on an Apple M4 Pro (ARM64) and on an AMD Ryzen 9 9950X (x64, Windows, AVX-512). On the M4, two runs gave the same within 5 %, except where other work of the machine disturbed one of them. On the Ryzen, the same code of a loop this short has one of two speeds, 0.39 or 0.71 ns for example, depending on where it is in memory:

| Operation | ARM64 | x64 | For comparison |
| :--- | ---: | ---: | :--- |
| `PointF64.Lerp` | 0.56 | 0.56 | |
| `PointF32.Lerp` | 0.33 | 0.37 | `Vector2.Lerp`: 0.35 and 0.38, misses by a rounding error for one in twenty pairs of equal values |
| `PointF64.Distance` | 0.73 | 1.52 | |
| `RectF64.Intersect` | 0.73 | 0.58 | |
| `RectF64.IntersectsWith` | 0.62 | 0.72 | 0.39 on x64 without AVX-512 |
| `RectF64.Contains` of a point | 0.48 | 0.60 | |
| `RectF64.Union` | 0.73 | 0.56 | |
| `RectF64.RoundOut` | 0.94 | 0.88 | |
| `RoundedRectF64` with one radius | 1.89 | 2.10 | |
| `Matrix3x2F64` product | 1.06 | 0.98 | `Matrix3x2` with `float`: 0.98 and 0.93 |
| `Matrix3x2F64.TryInvert`, rotation | 4.16 | 5.54 | `Matrix3x2.Invert` with `float`: 2.09 and 1.54, compares the determinant with `float.Epsilon` |
| `Matrix3x2F64.Transform` of a point | 0.49 | 0.45 to 0.72 | |
| `Matrix3x2F64.TransformBounds` | 1.70 | 1.28 | |

Many points at once, nanoseconds for all of them on ARM64 / x64, with a loop over the method for one point as comparison:

| Operation | 12 points | 1000 points | Loop, 12 | Loop, 1000 |
| :--- | ---: | ---: | ---: | ---: |
| `Transform` to `double`, translation | 3.9 / 2.5 | 190 to 270 / 81 | | |
| `Transform` to `double`, scale and translation | 3.8 / 3.6 | 190 to 260 / 89 | | |
| `Transform` to `double`, rotation | 4.1 / 4.0 | 255 to 290 / 161 | 7.5 / 7.1 | 500 / 442 |
| `Transform` to `float`, translation | 3.1 / 2.9 | 171 / 125 | | |
| `Transform` to `float`, scale and translation | 3.5 / 3.7 | 203 / 129 | | |
| `Transform` to `float`, rotation | 4.1 / 4.9 | 323 / 236 | 8.2 / 7.3 | 698 / 562 |
| `RectF64.FromPoints` | 3.7 / 2.4 | 248 / 118 | 5.0 / 10.0 | 465 / 874 |

Colors, nanoseconds for one of 1000 on ARM64 / x64. On ARM64, three runs gave the same within 2 %:

| Operation | Many | Loop over one | For comparison |
| :--- | ---: | ---: | :--- |
| `Color.FromSrgb`, 8 bits to linear light | 0.51 / 0.49 | 0.72 / 0.54 to 0.71 | |
| `Color.ToSrgb`, linear light to 8 bits | 1.28 / 0.57 | 1.39 / 1.73 | `MathF.Pow`: 11.2 / 18.0, and not exact |
| `Color.Lerp` in linear light | | 0.97 / 1.01 | |
| `Color.Lerp` in Oklab | | 18.2 / 61 | |
| `Color.Lerp` in encoded sRGB | | 68.2 / 94 | |

What the work on x64 changed, in nanoseconds before → after. The three columns are the JIT, the JIT without AVX-512, and NativeAOT, which has no AVX2 by default:

| Case | AVX-512 | AVX2 | NativeAOT |
| :--- | ---: | ---: | ---: |
| `Color.ToSrgb` of 1000 colors | 2033 → 546 | 2022 → 1204 | 2194 → 1609 |
| `Color` to `ColorRgba8`, 1000 times | 2096 → 1723 | 2091 → 1707 | 2099 → 1698 |
| `RectF64.FromPoints` of 1000 points | 139 → 116 | 139 → 116 | 274 → 229 |
| `RectF64.FromPoints` of 12 points | 2.1 → 1.9 | 2.1 → 1.8 | 4.1 → 3.6 |
| `RectF64.IntersectsWith` | 1.10 → 0.72 | 0.50 → 0.39 | |
| `Matrix3x2F64.TryInvert` | 6.3 → 5.5 | | |

The values with one vector and the kernels that transform points were as good as they get before. Nothing here is slower on ARM64 as far as its machine code tells: it is the same, or shorter for colors.

**Tried in vain on x64:**

- **512 bits for the kernels of points.** From `double` to `double`, the memory is the limit: 0.92 to 1.13 of the time for 1000 points, and up to 13 % more for 12. The bounds take 0.73 of the time for 1000 points, but 1.16 for 12 and 1.87 for 4. Only 1000 points to `float` gain, 0.63 to 0.79, and nothing here transforms so many at once.
- **Four colors at once to sRGB with AVX2.** There are not enough registers, so two at once are faster.
- **One test instead of two in `RectF64.Contains`:** nothing beyond the noise.

`Color.Lerp` in another space stays a call without a profile, and Oklab needs six cube roots. No hot path uses them.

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
| `Color` to `ColorRgba8` | 44 | 41 | 41 |

The last row was counted later, with `ilc` for all three. The code of before had 48, 58 and 59 in the same count.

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
