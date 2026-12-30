using System.Globalization;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using XenoAtom.Drawing.Benchmarks;
using XenoAtom.Drawing.Benchmarks.Layouts;
using XenoAtom.Drawing.Benchmarks.Rendering;

// dotnet run -c Release -- all [file.md]    everything that decides something: all benchmarks, and all scenes on each GPU, written to a file. See
//                                           doc/benchmarks.md. Names of parts can follow
// dotnet run -c Release -- gpu [file.md]    only its parts for the best GPU, or for the one of --adapter
// dotnet run -c Release -- layouts          the study of the layouts
// dotnet run -c Release -- coverage         the study of the ways to get coverage on the GPU
// dotnet run -c Release -- blend            checks how much of a bright background remains under an almost opaque source
// dotnet run -c Release -- sampler          compares linear filtering with four separate texture reads for sRGB and UNORM
// dotnet run -c Release -- images           the study of the ways to bring images to the GPU
// dotnet run -c Release -- textures [--adapter name]  what the usages of an image cost when reading it
// dotnet run -c Release -- scenes           all scenes, with our renderer and with Skia. Names of scenes can follow, and --images <folder>
// dotnet run -c Release -- scenes --gpu     the time of the GPU for our renderer. Names of scenes can follow
// dotnet run -c Release -- scenes --redraw  a caret or a row that changes, and only this is drawn again. Names of scenes can follow
// dotnet run -c Release -- scenes --scroll  long pages that scroll: all of a page is drawn again, or its pixels are kept and move. Names of scenes can follow
// dotnet run -c Release -- scenes --zoom    pages that grow with each frame, with new images of their glyphs and with tiles. Names of scenes can follow
// dotnet run -c Release -- scenes --glyphs  the first frame of the scenes with text, when the renderer has seen no glyph of their fonts.
//                                           --images <folder> writes the pictures of the docs instead
// dotnet run -c Release -- pictures         draws each scene once with each renderer, and compares the pictures with ours. Names of scenes can follow,
//                                           --debug for the validation layer of Vulkan, and --images <folder>
// dotnet run -c Release -- pixels <scene> ours|encoded|skia   the time to draw the frames of a scene into memory without a GPU: ours in linear light,
//                                           ours with the numbers of sRGB as Skia, and Skia. The number of threads of ours can follow, and a
//                                           folder for the picture
// dotnet run -c Release -- edges            how far the edges of all renderers are from the exact ones, also without a GPU. --no-gpu leaves out the others
// dotnet run -c Release -- paints           the colors of gradients against Skia, then --time. --images <folder> writes the pictures of the docs
// dotnet run -c Release -- paints --time    the time of the GPU for a pixel of a color or a gradient: ours, the least that is possible, and Skia
// dotnet run -c Release -- areas            from which size on a transparent rectangle with a gradient is worth a pipeline of its own
// dotnet run -c Release -- seamless         what seamless layers cost in their worst cases. The path of an SVG with a map, a folder for the pictures and names of
//                                           cases can follow, with - for a path that is not wanted
// dotnet run -c Release -- pipelines        what the creation of the pipelines costs: the longest frame of an animation, and a renderer for one picture.
//                                           --once image does it for one kind of content, once, as in a program that has just started
// dotnet run -c Release -- windows          two windows with one renderer: what the next frame of a quiet one takes after a video in the other one. Names of
//                                           scenes can follow
// dotnet run -c Release -- motion           content that moves, turns or grows, as a picture and as a PictureImage. Names of scenes can follow
// dotnet run -c Release -- planes           cards in perspective, alone and in a space where they cross each other: with a GPU, with one thread and with
//                                           eight. spaces after it measures only the spaces, and steps the scale that the renderer chooses against a fixed one
// dotnet run -c Release -- canvas           a DrawingSurface in each blend space, with 8 and 16 bits: a stroke, a frame that shows it, and pixels that are written
//                                           and read, with a GPU and with one thread
// dotnet run -c Release -- statistics       what it costs to count what a frame does, and to measure the time of the GPU. Names of scenes can follow
// dotnet run -c Release -- pace             small frames 120 times in a second beside busy threads: which ones come late with one thread, and with helpers.
//                                           --load 20 is the number of the busy threads, --curves 1 the size of a frame, and --seconds 50 the time
// dotnet run -c Release -- expensive [gpu] [cpu] [cpu1]   pictures that are made to be slow, each in a process of its own and with the limit that the docs suggest for
//                                           a page of a stranger: how long a frame takes, and what a unit of work costs. It ends after ten minutes at most. cpu1 has
//                                           one thread. Names of pictures can follow, or --part 1/4 for a quarter of them. With --grow before the renderers, a
//                                           picture has no limit and grows until a frame takes too long, and with --full, it has all it can have at once
// dotnet run -c Release -- --filter *Rect*  benchmarks. Add --iterationCount and --warmupCount for longer runs
//
// On a computer with several GPUs, the variable XENOATOM_DRAWING_GPU chooses one for all of them, with its number or a part of its name.
if (args is ["all", .. var allArguments])
{
    return AllStudy.Run(allArguments, onlyBestGpu: false);
}

if (args is ["gpu", .. var gpuArguments])
{
    return AllStudy.Run(gpuArguments, onlyBestGpu: true);
}

if (args is ["part", var requestFile])
{
    return AllStudy.RunPart(requestFile);
}

if (args is ["layouts", .. var rest])
{
    LayoutStudy.Run(rest);
    return 0;
}

if (args is ["coverage"])
{
    CoverageStudy.Run();
    return 0;
}

if (args is ["blend"])
{
    BlendStudy.Run();
    return 0;
}

if (args is ["sampler"])
{
    SamplerStudy.Run();
    return 0;
}

if (args is ["images"])
{
    ImageStudy.Run();
    return 0;
}

if (args is ["textures", .. var textureArguments])
{
    return TextureStudy.Run(textureArguments);
}

if (args is ["scenes", .. var sceneArguments])
{
    SceneStudy.Run(sceneArguments);
    return 0;
}

if (args is ["pictures", .. var pictureArguments])
{
    PictureStudy.Run(pictureArguments);
    return 0;
}

if (args is ["pixels", .. var pixelArguments])
{
    PixelStudy.Run(pixelArguments);
    return 0;
}

if (args is ["edges", .. var edgeArguments])
{
    EdgeStudy.Run(edgeArguments);
    return 0;
}

if (args is ["paints", .. var paintArguments])
{
    PaintStudy.Run(paintArguments);
    return 0;
}

if (args is ["seamless", .. var seamlessArguments])
{
    SeamlessStudy.Run(seamlessArguments);
    return 0;
}

if (args is ["areas"])
{
    AreaStudy.Run();
    return 0;
}

if (args is ["pipelines", .. var pipelineArguments])
{
    PipelineStudy.Run(pipelineArguments);
    return 0;
}

if (args is ["planes", .. var planeArguments])
{
    PlaneStudy.Run(planeArguments);
    return 0;
}

if (args is ["canvas"])
{
    CanvasStudy.Run();
    return 0;
}

if (args is ["windows", .. var windowArguments])
{
    WindowStudy.Run(windowArguments);
    return 0;
}

if (args is ["motion", .. var motionArguments])
{
    MotionStudy.Run(motionArguments);
    return 0;
}

if (args is ["statistics", .. var countedScenes])
{
    StatisticsStudy.Run(countedScenes);
    return 0;
}

if (args is ["pace", .. var paceArguments])
{
    PaceStudy.Run(paceArguments);
    return 0;
}

// Only for the study of the pace, which starts it
if (args is ["busy", var busyThreads])
{
    PaceStudy.KeepBusy(int.Parse(busyThreads, CultureInfo.InvariantCulture));
    return 0;
}

if (args is ["expensive", .. var expensiveArguments])
{
    ExpensiveStudy.Run(expensiveArguments);
    return 0;
}

BenchmarkSwitcher.FromAssembly(typeof(LayoutStudy).Assembly).Run(args, DefaultConfig.Instance.AddJob(BenchmarkStudy.CreateJob().AsDefault()));
return 0;
