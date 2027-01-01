# XenoAtom.Drawing

A 2D vector drawing stack for .NET: primitives, paths, text and images, drawn with Vulkan or Metal.

Paths/commands below are relative to this directory.

## Orientation

- `src/XenoAtom.Drawing.Primitives/`: values, colors, paths, strokes. Knows nothing of pixels.
- `src/XenoAtom.Drawing/Processes/`: pictures between processes of the same build. It only uses public APIs. A new property of a paint, an image draw, a layer or a filter must travel too.
- `src/XenoAtom.Drawing.Gpu/`: the renderer for GPUs and its shaders, as source files that each backend compiles for itself. `XenoAtom.Drawing.Vulkan` only has the public API around them. `XenoAtom.Drawing.Metal` also has `Graphics/`: the types of XenoAtom.Graphics that these files use, written for Metal.
- `eng/metal/`: writes the shaders for Metal from the GLSL. Run it after each change of a shader: a test fails until then. Their tests are in `src/XenoAtom.Drawing.Gpu.Tests/`.
- Tests: one `*.Tests` project beside each library (MSTest)
- `src/XenoAtom.Drawing.Docs.Tests/`: compiles all code in the docs and the skills, and checks their links. A block that cannot compile has `<!-- does not compile: reason -->` on the line above it.
- `src/XenoAtom.Drawing.PackageDocs/`: takes the internal members out of the XML docs in each package (`doc/development.md`, "The docs in the packages").
- `samples/HelloDrawing/`: the quick start of the readme, which shows the same code.
- `samples/Gallery/`: a page for each feature, as PNG files or in a window. A new feature gets a place on a page, and `site/gallery.md` shows its picture. `dotnet run --project samples/Gallery -c Release -- docs` draws the ones that have changed, and `eng/images/web.sh` their small copies for the website. Look at them before you commit.
- Plans: `.alta/plans/`. The overview, `2026-12-25-drawing-00-overview.md`, has the design decisions and the rules for all of them. Read it before you change a design.
- `site/`: the website, with the user guide in `site/docs/`. Read `site/AGENTS.md` before you write there.
- `skills/`: instructions for the coding agents of users, which the packages bring. `doc/development.md` has their rules.
- `doc/`: for those who work on the library: its architecture, guidelines, how to develop and how to measure.
- Docs to keep in sync with behavior: `readme.md`, `site/`, `skills/` and `doc/`

## Build & Test

```sh
# from the project root (this folder)
cd src
dotnet build -c Release
dotnet test -c Release
```

All tests must pass and docs must be updated before submitting.

## Contribution Rules (Do/Don't)

- Keep diffs focused; avoid drive-by refactors/formatting and unnecessary dependencies.
- Follow existing patterns and naming; prefer clarity over cleverness.
- New/changed behavior requires tests; bug fix = regression test first, then fix.
- All public APIs require XML docs (avoid CS1591) and should document thrown exceptions.

## C# Conventions (Project Defaults)

- Naming: `PascalCase` public/types/namespaces, `camelCase` locals/params, `_camelCase` private fields, `s_camelCase` private static fields, `I*` interfaces.
- Style: file-scoped namespaces; `using` outside namespace (`System` first); `var` when the type is obvious.
- Nullability: enabled — respect annotations; use `ArgumentNullException.ThrowIfNull()`; prefer `is null`/`is not null`; don't suppress warnings without a justification comment.
- Exceptions: validate inputs early; throw specific exceptions (e.g., `ArgumentException`/`ArgumentNullException`) with meaningful messages.
- Culture: the code and the tests run on computers with different cultures, such as one that writes `4,5`. Format and parse text that a test compares or a program reads with `CultureInfo.InvariantCulture`.
- Async: `Async` suffix; no `async void` (except event handlers); use `ConfigureAwait(false)` in library code.

## Performance / AOT / Trimming

Everything above is built on these libraries, so speed is part of their behavior.

- **Values stay in registers.** A small value type is `readonly`, has public constructors that inline, and no method that takes its address in a hot path. Pass values up to 32 bytes by value and larger ones with `in`: the address of a local keeps it in memory in the whole method that calls. A claim about a type is proven with the machine code of the JIT for x64 and ARM64, not with an opinion.
- **Measure.** A change for speed comes with a benchmark before and after, on a hot path that somebody uses. Leave out what does not help.
- **SIMD.** Write the `Vector128` version first: NativeAOT for x64 has no AVX2 by default. A wider or scalar version must give the same result, and a test compares them all. Join several comparisons with `&` and ask once whether all are true. `VectorHelper` has this question, and a minimum and a maximum that are exact and short on x64.
- **Lists, dictionaries and sets inside a library** come from `XenoAtom.Collections` (`UnsafeList<T>`, `UnsafeList<T>.N16`, `UnsafeDictionary<TKey, TValue>`, `SortByRef`), not from code of our own, unless a benchmark of a hot path speaks for it. They are mutable structs: keep them in a field that is not `readonly`, create them with `new()`, pass them by `ref`, and never show them in a public API. An array of the shared pool stays right for a buffer that lives for one call. If its type has no references, it comes from the pool of bytes through `PooledBuffer<T>`, because an array of another pool is never used for a second type.
- **No managed allocation in the steady state** of recording and rendering. Tests check it with `GC.GetAllocatedBytesForCurrentThread()`.
- No reflection, and no warning about trimming or NativeAOT.
- Use `sealed` for non-inheritable classes; prefer `ReadOnlySpan<T>` for inputs.

## Geometry and pixels

- Callers see `double`. `float` begins where the coordinates are device pixels.
- Curve, stroke and coverage code is tested with random and degenerate inputs against a slow and exact reference, before it gets SIMD.
- NaN, infinity, empty and huge inputs never hang, crash or read outside of a buffer. The docs say what they give.

## API Design

- Follow .NET guidelines; keep APIs small and hard to misuse.
- Prefer overloads over optional parameters (binary compatibility), except for a `CancellationToken`: it is the last parameter, with `= default`, as in .NET. Consider `Try*` methods alongside throwing versions.
- Types of a native library or of Vulkan are never visible in a public API, except `XenoAtom.Graphics` in `XenoAtom.Drawing.Vulkan`, and the handles of `Pomme` in `XenoAtom.Drawing.Metal`.
- The public API only grows in 1.x: nothing is removed or renamed, and no value of an enum changes. Mark what should not be used any more with `[Obsolete("message", error: false)]`.

## Git / Pre-Submit

- Commits: commit after each self-contained logical step; imperative subject, < 72 chars; one logical change per commit; reference issues when relevant; don't delete unrelated local files.
- Commit subjects must start with a dotnet-releaser autolabel prefix: `Breaking Change`, `Add`, `Fix`/`Bugfix`, `Enhance`/`Refactor`, `Improve Perf`, `Add`/`Improve`/`Fix`/`Update` followed by `ci`/`doc`/`test`/`example`/`translation`/`accessibility`, or `Update Depend...`/`Bump <dependency>` for dependencies. Put any GitHub issue reference at the end in parentheses, e.g. `Fix parser error (#18)`.
- A push to `main` builds and tests, except when it changes only `readme.md`, `doc/`, `site/`, `skills/`, `src/*/apidocs/`, `img/`, `artifacts/` or `.alta/`. One that changes the docs runs the test of the docs, in a small workflow of its own. The website is deployed by hand, from the repository `XenoAtom/drawing`.
- Checklist: each self-contained step is committed; build+tests pass; docs updated if behavior changed; public APIs have XML docs; changes covered by unit tests.

## Local References

- `XenoAtom` libraries (`XenoAtom.Graphics`, `XenoAtom.Interop`...etc.) at `..` (e.g. `../XenoAtom.Graphics/`).
- The research behind the design: `artifacts/drawing-stack/` (a page).
