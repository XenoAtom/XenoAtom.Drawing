// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>
/// How much stack a level of layers and pictures needs. A renderer leaves out what is too deep for the stack of its thread, and a thread of Windows has 1.5 MB for 64
/// levels. The most is needed without SIMD, by methods that are optimized, but a method that does too much is also found with it.
/// </summary>
[TestClass]
public sealed class LayerStackTests
{
    // As on Windows
    private const int StackSize = 1536 * 1024;

    // The levels need up to 2.2 KB. Before the methods that call themselves were made small, they needed 3.5 to 16 KB.
    private const int MaxBytesOfLevel = 3 * 1024;

    [TestMethod]
    public void LayersWithPictures_NeedLittleStack() => Check(64, static (recorder, count) =>
    {
        // Pictures can only be 64 levels deep, so each of them has two layers
        var picture = Picture.Empty;
        for (var i = count - 2; i >= 0; i -= 2)
        {
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Lighten }))
            {
                AddColumn(recorder, i);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Lighten });
                AddColumn(recorder, i + 1);
                recorder.Draw(picture);
            }
            picture = recorder.Finish();
        }
        recorder.Draw(picture);
    });

    [TestMethod]
    public void OpenLayers_NeedLittleStack() => Check(64, static (recorder, count) => Nest(recorder, count, new() { IsOpenToBackdrops = true, IsCutOnce = true },
        static recorder => recorder.DrawBackdrop(new RectF64(1, 1, 30, 7), new Backdrop { Blur = 1 })));

    [TestMethod]
    public void LayersThatChangeNothing_NeedLittleStack() => Check(200, static (recorder, count) => Nest(recorder, count, new() { BlendSpace = BlendSpace.Linear }, static recorder =>
    {
        var dot = new PictureRecorder();
        dot.FillRect(new(0, 0, 8, 8), Colors.Red);
        recorder.DrawImage(new PictureImage(dot.Finish(), new(0, 0, 8, 8), new(8, 8)), new RectF64(3, 1, 9, 7));
    }));

    private static void Check(int count, Action<PictureRecorder, int> record)
    {
        var recorder = new PictureRecorder();
        record(recorder, count);
        var all = recorder.Finish();
        record(recorder, count / 2);
        var half = recorder.Finish();
        var bytes = (GetFreeStack(half) - GetFreeStack(all)) / (double)(count - count / 2);
        Console.WriteLine($"{bytes:F0} bytes for each level");
        Assert.IsLessThanOrEqualTo(MaxBytesOfLevel, bytes);
    }

    private static void Nest(PictureRecorder recorder, int count, LayerOptions options, Action<PictureRecorder> record)
    {
        AddColumn(recorder, count);
        if (count == 0)
        {
            record(recorder);
            return;
        }
        using var layer = recorder.Layer(options);
        Nest(recorder, count - 1, options, record);
    }

    private static void AddColumn(PictureRecorder recorder, int index) => recorder.FillRect(new(index * 2, 0, index * 2 + 1, 4), Colors.White);

    // How much of the stack can be used before the picture is drawn, so that it is still complete. The size of a stack itself is not exact: Windows rounds it to 64 KB.
    private static int GetFreeStack(Picture picture) => NewThread.Run(StackSize, () =>
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(160, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
        Assert.IsTrue(IsComplete(0), "The whole stack is too small");
        var (free, used) = (0, StackSize - 64 * 1024);
        while (used - free > 512)
        {
            var middle = (free + used) / 2;
            (free, used) = IsComplete(middle) ? (middle, used) : (free, middle);
        }
        return free;

        [MethodImpl(MethodImplOptions.NoInlining)]
        bool IsComplete(int usedBytes)
        {
            Span<byte> bytes = stackalloc byte[usedBytes + 1];
            bytes[usedBytes] = 1;
            return renderer.Render(target, picture).IsComplete && bytes[usedBytes] == 1;
        }
    });
}
