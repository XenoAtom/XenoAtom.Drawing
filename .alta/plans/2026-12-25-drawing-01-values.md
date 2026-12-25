---
title: "Drawing 1: values that stay in registers"
status: in-progress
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
| `Color` | Linear light, primaries of sRGB, four `float` in one register, not premultiplied. Made from sRGB, Display P3, Rec. 2020, HSL, Oklab and Oklch. Interpolation in linear light, encoded sRGB, Oklab |
| `ColorRgba8` | sRGB with 8 bits, in one `uint`. Parses and writes `#rrggbbaa`. Named colors of CSS in `Colors` |

Each type: `readonly`, equality, hash code, `ToString` and parsing with the invariant culture (`ISpanFormattable`, `ISpanParsable`), a static `Lerp`, deconstruction, conversions that say when they lose precision (`explicit`). No animation: a later library binds it with a struct as type parameter. No conversion to types of XenoAtom.Graphics.

Batch kernels in `PointTransform` or a better name: transform spans of points with a matrix, `double` to `double`, `double` to `float`, with short ways for translation and scale; bounds of a span of points; color conversions of spans between linear and sRGB 8 bits.

## Steps

- [ ] **Study of the layouts.** For each candidate of `PointF32`, `PointF64`, `RectF64`, `Matrix3x2F64` and `Color`: size, how it travels through calls that are not inlined, as a field, in an array, in a loop, on ARM64, on x64 System V and on x64 Windows. Look at the machine code. This Mac has no Rosetta: cross-compiled code for x64 (NativeAOT or crossgen, `--codegenopt` prints it) gives a first answer, but it is not what the JIT makes at its highest tier. So the CI runs the study with the JIT on `ubuntu-latest`, `windows-latest` and `macos-latest`. Windows x64 passes an ordinary struct of 16 bytes by reference, ARM64 has rules for structs of equal floats. Write the result as a table into this plan, and choose.
- [ ] **A test of the machine code.** A test starts a small program with `DOTNET_JitDisasm` and `DOTNET_JitStdOutFile`, and reads the code of a list of **callers**, each compiled at the highest tier. It fails when the code of a listed caller is missing, when it calls a method that should be inlined, or when a value goes through the stack without need. The prologue and what the calling convention demands at a call that is not inlined are no failure: those methods have a list of their own, with what is expected on each of the three platforms. The CI gets a job for Windows and macOS that runs only the tests of this package. Keep the lists easy to extend.
- [ ] **The benchmark project** `src/XenoAtom.Drawing.Benchmarks/`. BenchmarkDotNet 0.15.8 stopped with `GetRuntimeVersion not implemented` on this .NET 11: find a way (the in-process toolchain, or a newer version).
- [ ] Points, sizes, insets.
- [ ] Rectangles and rounded rectangles.
- [ ] Matrices. `TryInvert` compares relative to the size of the elements.
- [ ] Colors. Conversions are checked against published values (CSS Color 4) and have the exact sRGB curve. The 8-bit round trip is exact for all 256 values.
- [ ] Batch kernels, with equal results for `Vector128`, wider vectors and scalar code.
- [ ] Machine code and benchmarks of the final types, with the numbers in this plan.
- [ ] `doc/primitives.md`, and the review.

## Tests

Operators against a simple version with `decimal` or `BigInteger` fractions where it matters, random values, NaN and infinity for every method that can meet them, every conversion, every format in a culture that writes `4,5`. The same tests with `DOTNET_EnableHWIntrinsic=0` and with `DOTNET_EnableAVX2=0`.

## Not in this plan

Curves and paths (plan 2). Easing, timelines, dirty flags.
