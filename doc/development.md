# Development

Start at the root of the repository with Git and the .NET 11 SDK specified in [global.json](../src/global.json). Fetch the tags if you have a shallow checkout. The packages get their version from them.

```sh
cd src
dotnet build -c Release
dotnet test -c Release
```

The [solution](../src/XenoAtom.Drawing.slnx) includes the libraries, tests, samples and benchmarks. [Directory.Build.props](../src/Directory.Build.props) makes warnings errors. [Library.props](../src/Library.props) turns on the checks for trimming and NativeAOT.

## Run one test project

From `src` you can run a project or filter by part of a test name.

```sh
dotnet test XenoAtom.Drawing.Tests -c Release --filter "FullyQualifiedName~RedrawHistoryTests"
dotnet test XenoAtom.Drawing.Docs.Tests -c Release
```

For a fix, make a test fail first. Start with the project beside the code you changed. Run the whole solution before submitting. See the [guidelines](guidelines.md) for the tests that compare renderers, check machine code and count allocations.

## Test with Vulkan

You need a Vulkan 1.3 driver and, for validation, the Khronos validation layer. On macOS, the tests run with the bundled MoltenVK by default. For validation or KosmicKrisp, [set up the Vulkan SDK](../site/docs/vulkan.md#vulkan-on-macos) in the same shell.

```sh
cd src
XENOATOM_DRAWING_REQUIRE_GPU=1 dotnet test XenoAtom.Drawing.Vulkan.Tests -c Release
```

The Vulkan test suite is partitioned into six balanced parts (`Part1` through `Part6`) via `[TestCategory]`, verified by [TestPartitionTests](../src/XenoAtom.Drawing.Gpu.Tests/TestPartitionTests.cs) to cover every test exactly once. Run any part on its own or several in parallel:

```sh
XENOATOM_DRAWING_REQUIRE_GPU=1 dotnet test XenoAtom.Drawing.Vulkan.Tests -c Release --filter TestCategory=Part1
```

Without a device, tests that need one normally skip. Without the layer, they can run without validation. Set `XENOATOM_DRAWING_REQUIRE_GPU` to make either a failure. Unset the variable to go back to the default.

To test a particular adapter, set `XENOATOM_DRAWING_GPU` to its number or part of its name. The [quick benchmark run](benchmarks.md) lists the adapters. For example, in PowerShell from `src` you can run:

```powershell
$env:XENOATOM_DRAWING_GPU = "0"
$env:XENOATOM_DRAWING_REQUIRE_GPU = "1"
dotnet test XenoAtom.Drawing.Vulkan.Tests -c Release --logger "console;verbosity=detailed"
```

On Linux you can use Mesa's software driver, Lavapipe, as CI does. It exercises Vulkan even on a machine without a GPU. For timings and differences between drivers, use the hardware in question.

## Test with Metal

You need a Mac with Apple silicon and macOS 26. The tests of `XenoAtom.Drawing.Gpu.Tests` run again with Metal, in the same six parts. The validation of Metal is on, and ends the process at the first wrong call. `MTL_DEBUG_LAYER=0` turns it off.

```sh
XENOATOM_DRAWING_REQUIRE_GPU=1 dotnet test XenoAtom.Drawing.Metal.Tests -c Release
```

After a change of a shader in GLSL, [translate the shaders](../eng/metal/readme.md) again. A test fails if you forget it.

## Gallery

Each feature has a place in [samples/Gallery](../samples/Gallery). Run these commands from the root.

```sh
dotnet run --project samples/Gallery -c Release -- list
dotnet run --project samples/Gallery -c Release -- window
dotnet run --project samples/Gallery -c Release -- png shapes --cpu --output /tmp/drawing
```

Edit a page in [Pages](../samples/Gallery/Pages) or register a new one in [PageList.cs](../samples/Gallery/PageList.cs). Give it a picture and a caption in [site/gallery.md](../site/gallery.md).

```sh
dotnet run --project samples/Gallery -c Release -- docs
dotnet run --project samples/Gallery -c Release -- check
```

`docs` draws without a GPU and updates changed PNGs in [site/img/gallery](../site/img/gallery), and the [banner](../site/img/banner.png), which shows parts of the pages. Add a page name to force that picture. Inspect every changed image. An unexpected change can reveal a rendering bug.

`window` uses Metal on a Mac that has it. Add `--vulkan` for the other renderer.

`check` compares the sample with the pictures. Add `--gpu` to run the comparison with Vulkan and validation. `frames` checks allocations with a headless surface. Use `frames --texture` if the driver lacks `VK_EXT_headless_surface`.

## Documentation and website

The root [readme](../readme.md) also goes into the packages. Keep its first example in sync with [HelloDrawing](../samples/HelloDrawing). Put instructions for users in [site/docs](../site/docs). Follow [site/AGENTS.md](../site/AGENTS.md) for the menus, pictures and writing style.

## Skills

The folder [skills/](../skills) has instructions for the coding agents of our users, in the format of [agentskills.io](https://agentskills.io/specification). A project names the skills of its package in `PackageSkills`. A skill is in one package only, because an installer skips a name that it finds twice.

- **Write for a model that knows .NET and has never seen this library.** Leave out what it can guess. Tables and code before prose.
- **Three levels:** the description decides whether a skill is loaded, so it has at most 420 characters and says where the skill ends. `SKILL.md` has what every task needs. Each file in `references/` is one topic, complete in itself.
- **Small files:** below 7,000 characters. Split a file instead of making it longer.
- **Only this version:** no history, and no names that are not public.
- **Links stay in the skill.** Name another skill, and link to the website for more.

[SkillTests](../src/XenoAtom.Drawing.Docs.Tests/SkillTests.cs) checks these rules, and looks for the names in tables and sentences. The code is compiled as the one of the guide. `CheckSkills` in [Library.props](../src/Library.props) stops a pack whose package does not have them.

When you change the API or a behavior that a skill describes, change the skill too.

## The docs in the packages

The compiler writes the comment of each member into the XML docs, also of an internal one. An IDE does not show it, but an agent that searches in the file finds it and writes code that does not compile. So a pack takes out what others cannot use, for all libraries in [Library.props](../src/Library.props). The file in `bin/` stays as the compiler writes it.

[PackageDocs](../src/XenoAtom.Drawing.PackageDocs) does it. It stops the pack, and [PackageDocsTests](../src/XenoAtom.Drawing.Docs.Tests/PackageDocsTests.cs) fails before that, when a comment of a public member needs a hidden one:

- **`<see cref="…"/>`** of something internal: write what it does in words.
- **`<inheritdoc/>`** of a member that implements an internal interface: give it a text of its own.

After the pack it looks at the file in the package again.

## The public API

Each package has a text file in [api/](../api) listing every public type and member. [PublicApiTests](../src/XenoAtom.Drawing.Docs.Tests/PublicApiTests.cs) compares the compiled assemblies with those files so no public API change goes unnoticed. When an intentional API change is made, regenerate the files from `src` and commit them with the code:

```sh
XAD_API=write dotnet test XenoAtom.Drawing.Docs.Tests -c Release --filter PublicApi
```

A pack also compares each package with the version in `PackageValidationBaselineVersion` of [Library.props](../src/Library.props) on nuget.org, and fails when code that was compiled with it would break. Write each new version there after it is published.

[Docs.Tests](../src/XenoAtom.Drawing.Docs.Tests) compiles the C# examples, checks links, titles and headings, and compares the Gallery pictures. Each C# block with its own `using` directives is a program. Other blocks can use the names in [Surroundings.cs](../src/XenoAtom.Drawing.Docs.Tests/Surroundings.cs). Use `<!-- does not compile: reason -->` directly above a block only when it needs to show invalid code.

Install or update lunet first. From the root, start a preview without building the API reference.

```sh
dotnet tool update -g lunet
cd site
lunet --define skip_api=true serve
```

Open [the local site](http://localhost:4000/drawing/). For the full site, run `lunet build` in `site`. It writes `.lunet/build/www`. [config.scriban](../site/config.scriban) selects the projects for the API reference.

After pushing to `main`, start the **site** workflow by hand in [XenoAtom/drawing](https://github.com/XenoAtom/drawing/actions). That repository deploys the [public site](https://xenoatom.github.io/drawing/).

## Continuous integration

[ci.yml](../.github/workflows/ci.yml) runs on pull requests and on pushes that change code. It tests Windows x64, Linux x64 and Linux ARM64. It repeats tests without hardware intrinsics and, on x64, without AVX2. Machine code checks run with vectors enabled.

Linux also runs Vulkan tests with Lavapipe and validation. One job publishes the Gallery with NativeAOT, compares the GPU pictures and checks allocations.

A push confined to the readme, `doc`, `img` or `site` skips the full build. [docs.yml](../.github/workflows/docs.yml) runs the documentation tests on pushes that touch any of those paths.

## Versions and releases

MinVer reads the version from Git tags. All packages in a release have the same version. Some share internal types, so [Library.props](../src/Library.props) pins dependencies between them to that exact version. To check packages locally, run `dotnet pack -c Release` in `src`.

For a release, tag the tested commit with the version and push the tag. The commit must be in `main`, and `main` can move on while the jobs run. The build job waits for all test jobs. It runs dotnet-releaser with [dotnet-releaser.toml](../src/dotnet-releaser.toml) to pack the solution and publish the packages to NuGet through trusted publishing. It skips a second test run. The GitHub release gets a changelog with the commits since the previous tag. Deploy the site separately.

When the build job of a tag fails, nothing or only a part of the packages is on NuGet. Start the failed job again. It skips the packages that are already there. If the workflow itself needs a repair, the tag keeps the old one, so repair it in `main` and publish a new version.
