using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Benchmarks.Rendering;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What the CPU does for a frame before the GPU gets it, for a scene in which nothing changed: its tiles are there already.</summary>
/// <remarks>
/// The place of the stack in a cache line of 64 bytes changes the time of <c>Icons</c> by up to 27 %, and a folder with a longer name is enough
/// to move it. So one operation draws four frames, one for each place, and gives their mean. Two builds can only be compared that way.
/// </remarks>
public class FrameBenchmarks
{
    private const int Places = 4;

    private readonly RecorderCanvas _canvas = new();
    private readonly TileCache _cache = new(new());
    private FrameBuilder _builder = null!;

    // Most of Map and Board is outside of the window.
    [Params("Dashboard", "List", "Icons", "Map", "Moving shapes", "Editor", "Page", nameof(Board))]
    public string Scene { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        if (Scene == nameof(Board))
        {
            Board.Draw(_canvas.Recorder);
        }
        else
        {
            var scene = Scenes.Scene.CreateAll().First(scene => scene.Name == Scene);
            scene.Load(_canvas);
            scene.Draw(_canvas, default);
        }
        _cache.ResetAtlas(1 << 14);
        _builder = new(_cache);
    }

    [Benchmark(OperationsPerInvoke = Places)]
    public int Build()
    {
        var count = 0;
        for (var place = 0; place < Places; place++)
        {
            count += BuildAt(place * 16);
        }
        return count;
    }

    // The stack of the frame starts lower by some bytes.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int BuildAt(int bytes)
    {
        Span<byte> room = stackalloc byte[bytes + 16];
        return BuildFrame() + room[0];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int BuildFrame()
    {
        if (_cache.BeginFrame())
        {
            _cache.Compact(int.MaxValue);
        }

        // As for a window, whose colors have 8 or 10 bits.
        _builder.Build(_canvas.Recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scenes.Scene.Width, Scenes.Scene.Height), hasDepth: true, isClipped: true);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();
        return _builder.Instances.Count;
    }
}
