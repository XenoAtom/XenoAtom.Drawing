// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>How much stack a level of layers needs in the renderer for Vulkan. LayerStackTests has the same for the renderer without a GPU.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class GpuLayerStackTests
{
    // The levels need up to 2.4 KB. Before the methods that call themselves were made small, they needed 3.9 to 13 KB.
    private const int MaxBytesOfLevel = 3 * 1024;

    [TestMethod]
    public void LayersWithPages_NeedLittleStack() => Check(60, new() { BlendMode = BlendMode.Lighten });

    [TestMethod]
    public void LayersThatChangeNothing_NeedLittleStack() => Check(180, new() { BlendSpace = BlendSpace.Linear });

    private static void Check(int count, LayerOptions options)
    {
        using var painter = new TestPainter(PainterKind.Gpu, 64, 8);
        var bytes = (Measure(count / 2) - Measure(count)) / (double)(count - count / 2);
        Console.WriteLine($"{bytes:F0} bytes for each level");
        Assert.IsLessThanOrEqualTo(MaxBytesOfLevel, bytes);

        int Measure(int levels)
        {
            var recorder = new PictureRecorder();
            Nest(recorder, levels, options);
            return FreeStack.Measure(() =>
            {
                painter.Draw(recorder);
                return painter.Result.IsComplete;
            });
        }
    }

    private static void Nest(PictureRecorder recorder, int count, LayerOptions options)
    {
        recorder.FillRect(new(count % 32 * 2, 0, count % 32 * 2 + 1, 4), Colors.White);
        if (count > 0)
        {
            using var layer = recorder.Layer(options);
            Nest(recorder, count - 1, options);
        }
    }
}
