using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using Perfolizer.Horology;
using XenoAtom.Drawing.Benchmarks.Layouts;
using XenoAtom.Drawing.Benchmarks.Rendering;

// dotnet run -c Release -- layouts          the study of the layouts
// dotnet run -c Release -- coverage         the study of the ways to get coverage on the GPU
// dotnet run -c Release -- images           the study of the ways to bring images to the GPU
// dotnet run -c Release -- scenes           all scenes, with our renderer and with Skia. Names of scenes can follow, and --images <folder>
// dotnet run -c Release -- scenes --gpu     the time of the GPU for our renderer. Names of scenes can follow
// dotnet run -c Release -- scenes --glyphs  the first frame of the scenes with text, when the renderer has seen no glyph of their fonts.
//                                           --images <folder> writes the pictures of the docs instead
// dotnet run -c Release -- gpu [file.md]    all that the GPU does, with our renderer and with Skia, written to a file: see doc/benchmarks/readme.md.
//                                           Names of parts can follow
// dotnet run -c Release -- pictures         draws each scene once with each renderer, and compares the pictures with ours. Names of scenes can follow,
//                                           --debug for the validation layer of Vulkan, and --images <folder>
// dotnet run -c Release -- pixels <scene> ours|encoded|skia   the time to draw a scene into memory without a GPU, on one thread: ours in linear
//                                           light, ours with the numbers of sRGB as Skia, and Skia. A folder for the picture can follow
// dotnet run -c Release -- paints           the colors of gradients against Skia, then --time. --images <folder> writes the pictures of the docs
// dotnet run -c Release -- paints --time    the time of the GPU for a pixel of a color or a gradient: ours, the least that is possible, and Skia
// dotnet run -c Release -- pipelines        what the creation of the pipelines costs: the longest frame of an animation, and a renderer for one picture.
//                                           --once image does it for one kind of content, once, as in a program that has just started
// dotnet run -c Release -- --filter *Rect*  benchmarks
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

if (args is ["images"])
{
    ImageStudy.Run();
    return 0;
}

if (args is ["scenes", .. var sceneArguments])
{
    SceneStudy.Run(sceneArguments);
    return 0;
}

if (args is ["gpu", .. var gpuArguments])
{
    return GpuStudy.Run(gpuArguments);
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

if (args is ["paints", .. var paintArguments])
{
    PaintStudy.Run(paintArguments);
    return 0;
}

if (args is ["pipelines", .. var pipelineArguments])
{
    PipelineStudy.Run(pipelineArguments);
    return 0;
}

// Short runs, for a machine that has other work. Add --iterationCount and --warmupCount for more. Without the delay, the methods reach their
// highest tier during the warm-up. With it, some are still in a lower one when the measurement starts.
var job = Job.Default.WithLaunchCount(1).WithWarmupCount(3).WithIterationCount(10).WithIterationTime(TimeInterval.FromMilliseconds(100))
    .WithEnvironmentVariable("DOTNET_TC_CallCountingDelayMs", "0");
BenchmarkSwitcher.FromAssembly(typeof(LayoutStudy).Assembly).Run(args, DefaultConfig.Instance.AddJob(job.AsDefault()));
return 0;
