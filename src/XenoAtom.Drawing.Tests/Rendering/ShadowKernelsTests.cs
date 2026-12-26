// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>
/// Tests the shadows of cells against themselves. <c>ShadowRenderingTests</c> of the renderer with a GPU compares them with an integral.
/// </summary>
[TestClass]
public class ShadowKernelsTests
{
    // Both ways to compute a cell give the same bits: the one for a rectangle with horizontal and vertical sides, which finds the rows once for a cell, and
    // the one for any rectangle, which finds them for each pixel.
    [TestMethod]
    public void SidesOfAnyDirection_HaveTheSamePixels()
    {
        var random = new Random(5);
        float[] expected = new float[TileBlendKernels.CellLength], actual = new float[TileBlendKernels.CellLength];
        var hasMiddle = false;
        var box = new TileBox(0, 0, 15, 15);
        for (var i = 0; i < Vector128Count(3000); i++)
        {
            var paint = CreateShadow(random, out var stops);
            var (left, top) = GetCell(random, paint);
            ShadowKernels.Compute(paint, stops, 1, left, top, box, actual);

            // This matrix moves no pixel, but it is not the one of a rectangle with horizontal and vertical sides.
            paint.Matrix.Y = paint.Matrix.Z = 1e-30f;
            ShadowKernels.Compute(paint, stops, 1, left, top, box, expected);
            AssertAreSame(expected, actual, box, $"Shadow {i}");
            hasMiddle |= actual[3 * 16] == actual[7 * 16] && actual[3 * 16] is > 0.1f and < 0.6f; // The alpha of two columns
        }
        Assert.IsTrue(hasMiddle, "No cell is beside a side and far away from the corners");
    }

    // A part of a cell has the same pixels as the whole one, wherever it begins.
    [TestMethod]
    public void PartOfACell_HasTheSamePixels()
    {
        var random = new Random(6);
        float[] expected = new float[TileBlendKernels.CellLength], actual = new float[TileBlendKernels.CellLength];
        for (var i = 0; i < Vector128Count(3000); i++)
        {
            var paint = CreateShadow(random, out var stops);
            var (left, top) = GetCell(random, paint);
            if (i % 4 == 0)
            {
                paint.Matrix = new(paint.Matrix.X * 0.8f, paint.Matrix.X * 0.6f, paint.Matrix.W * -0.6f, paint.Matrix.W * 0.8f);
            }
            ShadowKernels.Compute(paint, stops, 1, left, top, new(0, 0, 15, 15), expected);
            int firstColumn = random.Next(16), firstRow = random.Next(16);
            var box = new TileBox(firstColumn, firstRow, random.Next(firstColumn, 16), random.Next(firstRow, 16));
            actual.AsSpan().Fill(float.NaN);
            ShadowKernels.Compute(paint, stops, 1, left, top, box, actual);
            AssertAreSame(expected, actual, box, $"Shadow {i}");
        }
    }

    private static int Vector128Count(int count) => System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated ? count : count / 10;

    private static GpuPaint CreateShadow(Random random, out GpuGradientStop[] stops)
    {
        // All lengths are in standard deviations. A corner can have no size, or the one of the whole side.
        var size = new Vector2(GetLength(random), GetLength(random));
        var (radiusX, radiusY) = (GetRadii(random, size.X), GetRadii(random, size.Y));
        if (random.Next(4) == 0)
        {
            radiusY = radiusX = Vector4.Min(radiusX, new(MathF.Min(size.X, size.Y)));
        }
        stops = [new(radiusX, 0), new(radiusY, 0)];
        var target = random.Next(2) == 0 ? GpuPaintTarget.None : GpuPaintTarget.Dithered8;
        return new()
        {
            Matrix = new(GetScale(random), 0, 0, GetScale(random)),
            Offset = new(random.NextSingle() * 40 - 20, random.NextSingle() * 40 - 20),
            Flags = GpuPaint.CreateFlags(random.Next(2) == 0 ? GpuPaintKind.Shadow : GpuPaintKind.InnerShadow, GradientSpread.Pad, GpuPaintSpace.Linear, target),
            Start = new(0.1f, 0.3f, 0.5f, 0.7f),
            End = new(size.X, size.Y, 0, 0),
        };
    }

    private static float GetLength(Random random) => MathF.Pow(2, random.NextSingle() * 8 - 3);

    private static float GetScale(Random random) => MathF.Pow(2, random.NextSingle() * 7 - 7) * (random.Next(4) == 0 ? -1 : 1);

    private static Vector4 GetRadii(Random random, float size)
        => new Vector4(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle()) * (random.Next(3) == 0 ? 0 : size)
            * new Vector4(random.Next(2), random.Next(3) > 0 ? 1 : 0, 1, random.Next(4) > 0 ? 1 : 0);

    // A cell that has a part of an edge of the rectangle, or is near one
    private static (int Left, int Top) GetCell(Random random, in GpuPaint paint)
    {
        var place = random.Next(3);
        var x = (place == 0 ? random.NextSingle() * 2 - 1 : random.Next(2) * 2 - 1) * paint.End.X + random.NextSingle() * 4 - 2;
        var y = (place == 1 ? random.NextSingle() * 2 - 1 : random.Next(2) * 2 - 1) * paint.End.Y + random.NextSingle() * 4 - 2;
        return ((int)((x - paint.Offset.X) / paint.Matrix.X) & ~15, (int)((y - paint.Offset.Y) / paint.Matrix.W) & ~15);
    }

    private static void AssertAreSame(float[] expected, float[] actual, TileBox box, string name)
    {
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var part = 0; part < 4; part++)
            {
                var first = (column * 4 + part) * 16 + box.Top;
                var length = box.LastRow + 1 - box.Top;
                ReadOnlySpan<float> before = expected.AsSpan(first, length), after = actual.AsSpan(first, length);
                if (!MemoryMarshal.AsBytes(before).SequenceEqual(MemoryMarshal.AsBytes(after)))
                {
                    Assert.Fail($"{name}, column {column}, part {part}: {string.Join(' ', after.ToArray())} and not {string.Join(' ', before.ToArray())}");
                }
            }
        }
    }
}
