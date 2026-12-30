// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Compares the colors of cells with the formulas of the pieces, computed for one pixel after the other as the shaders do.</summary>
[TestClass]
public sealed class GradientKernelsTests
{
    private const int TileSize = TileBuilder.TileSize;

    [TestMethod]
    public void ClippedLinearTarget_ClipsStraightChannelsAndKeepsTheOriginalAlpha()
    {
        // Dividing 0.22 by 0.8 and multiplying back rounds up one step.
        float[] alphas = [-1, 0, Paint.MinAlpha / 2, Paint.MinAlpha, 0.8f, 1, 2, float.NaN];
        float[] channels = [float.NaN, -1, 0, 0.22f, 0.25f, 0.7f, 1.5f, float.PositiveInfinity];
        var cell = new float[TileBlendKernels.CellLength];
        foreach (var alpha in alphas)
        {
            foreach (var channel in channels)
            {
                new PixelColors(new Vector4(channel, channel, channel, alpha)).Store(ref cell[0], 0);
                GradientKernels.ToTarget(cell, new(0, 0, 0, 3), GpuPaintTarget.Clipped);
                var straight = channel / alpha;
                var expected = alpha >= Paint.MinAlpha && straight > 0 ? Math.Min(straight, 1) * alpha : 0;
                Assert.AreEqual(expected, cell[0], $"Channel {channel}, alpha {alpha}");
                Assert.AreEqual(alpha >= Paint.MinAlpha ? alpha : 0, cell[3 * TileSize]);
            }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OpaqueEncoding_MatchesEncodingBesideATranslucentPixel(bool clipped)
    {
        var target = GpuPaintTarget.Encoded | (clipped ? GpuPaintTarget.Clipped : 0);
        var cell = new float[TileBlendKernels.CellLength];
        var colors = PixelColors.FromPixels(new(-0.2f, 2, 0.5f, 1), new(float.NaN, 0, 1, 1), new(1, 0.7f, 0, 1), Vector4.One);
        colors.Store(ref cell[0], 0);
        colors.Alpha = colors.Alpha.WithElement(3, 0.5f);
        colors.Store(ref cell[0], 4);
        GradientKernels.ToTarget(cell, new(0, 0, 0, 7), target);
        for (var channel = 0; channel < 4; channel++)
        {
            var start = channel * TileSize;
            Assert.IsTrue(cell.AsSpan(start, 3).SequenceEqual(cell.AsSpan(start + 4, 3)));
        }
        Assert.AreEqual(0f, cell[1]);
        if (clipped)
        {
            Assert.AreEqual(0f, cell[0]);
            Assert.AreEqual(1f, cell[TileSize]);
        }
        else
        {
            Assert.IsLessThan(0f, cell[0]);
            Assert.IsGreaterThan(1f, cell[TileSize]);
        }
    }

    [TestMethod]
    [DataRow(false, false, 0)]
    [DataRow(false, false, 8)]
    [DataRow(false, false, 10)]
    [DataRow(false, true, 8)]
    [DataRow(false, true, 10)]
    [DataRow(true, false, 0)]
    [DataRow(true, false, 8)]
    [DataRow(true, false, 10)]
    [DataRow(true, true, 8)]
    [DataRow(true, true, 10)]
    public void Cells_HaveTheColorsOfThePieces(bool isEncoded, bool isClipped, int bits)
    {
        var random = new RandomNumbers(5);
        var cell = new float[TileBlendKernels.CellLength];
        var (cellsOfOnePiece, cellsOfSeveral) = (0, 0);
        for (var i = 0; i < 600; i++)
        {
            var paints = new PaintTable(1 << 20, new());
            paints.Begin(isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear, isClipped, bits);

            // Short and long ways, so that a cell has one piece, some, or all of them. Most cells are not far behind the end.
            var gradient = CreateGradient(random, i);
            var length = Math.Pow(2, random.Next(1, 12));
            var index = paints.Add(gradient, Matrix3x2F64.CreateScale(length));
            Assert.AreEqual(0, index);
            ref readonly var paint = ref paints.Paints[index];
            var pieces = GradientPieces.ReadRecords(paints.Stops.AsSpan()[(int)paint.FirstStop..], (int)paint.End.X); // One with the mean if they are too fine
            var opacity = i % 3 == 0 ? (float)random.Next(0, 1) : 1;
            int left = (int)(random.Next(-0.3, 0.3) * length) * 4, top = (int)(random.Next(-0.3, 0.3) * length) * 4;
            int firstColumn = random.NextInt(TileSize), firstRow = random.NextInt(TileSize);
            var box = new TileBox(firstColumn, firstRow, firstColumn + random.NextInt(TileSize - firstColumn), firstRow + random.NextInt(TileSize - firstRow));

            GradientKernels.Compute(paint, paints.Stops.AsSpan(), opacity, left, top, box, cell);
            var (lowest, highest) = (int.MaxValue, 0);
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                for (var row = box.Top; row <= box.LastRow; row++)
                {
                    var expected = GetColor(paint, pieces, opacity, left + column, top + row, out var piece);
                    var first = column * 4 * TileSize + row;
                    var actual = new Vector4(cell[first], cell[first + TileSize], cell[first + 2 * TileSize], cell[first + 3 * TileSize]);
                    Assert.AreEqual(expected, actual, $"Gradient {i}, {gradient.GetType().Name}, pixel {column}, {row}, piece {piece} of {pieces.Pieces.Length}");
                    (lowest, highest) = (Math.Min(lowest, piece), Math.Max(highest, piece));
                }
            }
            _ = lowest == highest ? cellsOfOnePiece++ : cellsOfSeveral++;
        }
        Assert.IsGreaterThan(100, cellsOfOnePiece, $"{cellsOfSeveral} others");
        Assert.IsGreaterThan(100, cellsOfSeveral, $"{cellsOfOnePiece} others");
    }

    [TestMethod]
    [DataRow(false, 8)]
    [DataRow(false, 10)]
    [DataRow(true, 8)]
    [DataRow(true, 10)]
    public void ThePattern_GivesColorsBetween0And1(bool isEncoded, int bits)
    {
        // Later, the colors choose places in tables. What NaN gives is different on each processor, but it must be a color.
        float[] numbers = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, float.MinValue, -1, -1e-8f, -0f, 0, 1e-40f, 0.5f, 1, 2];
        var random = new RandomNumbers(6);
        float[] cell = new float[TileBlendKernels.CellLength], masks = new float[TileSize * TileSize];
        masks.AsSpan().Fill(BitConverter.UInt32BitsToSingle(~0u));
        var target = GpuPaintTarget.Clipped | (bits == 8 ? GpuPaintTarget.Dithered8 : GpuPaintTarget.Dithered10) | (isEncoded ? GpuPaintTarget.Encoded : 0);
        for (var i = 0; i < 100; i++)
        {
            foreach (ref var number in cell.AsSpan())
            {
                number = numbers[random.NextInt(numbers.Length)];
            }
            GradientKernels.AddPattern(cell, TileBox.All, 0, 0, target, masks);
            foreach (var number in cell)
            {
                Assert.IsTrue(number is >= 0 and <= 1, $"{number}");
            }
        }
    }

    [TestMethod]
    [DataRow(false, 8)]
    [DataRow(false, 10)]
    [DataRow(true, 8)]
    [DataRow(true, 10)]
    public void UnclippedPattern_KeepsWideColorsAndAvoidsNegativeSqrt(bool isEncoded, int bits)
    {
        float[] cell = new float[TileBlendKernels.CellLength], masks = new float[TileSize * TileSize];
        masks.AsSpan().Fill(BitConverter.UInt32BitsToSingle(~0u));
        var target = (bits == 8 ? GpuPaintTarget.Dithered8 : GpuPaintTarget.Dithered10) | (isEncoded ? GpuPaintTarget.Encoded : 0);
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var color = isEncoded ? new Vector4(p3Red.ToEncodedSrgb().Red, p3Red.ToEncodedSrgb().Green, p3Red.ToEncodedSrgb().Blue, 1) : p3Red.ToLinear();
        for (var col = 0; col < TileSize; col++)
        {
            for (var row = 0; row < TileSize; row++)
            {
                var i = col * 4 * TileSize + row;
                cell[i] = color.X;
                cell[i + TileSize] = color.Y;
                cell[i + 2 * TileSize] = color.Z;
                cell[i + 3 * TileSize] = 1;
            }
        }
        GradientKernels.AddPattern(cell, TileBox.All, 0, 0, target, masks);
        for (var col = 0; col < TileSize; col++)
        {
            for (var row = 0; row < TileSize; row++)
            {
                var i = col * 4 * TileSize + row;
                Assert.IsGreaterThan(1.05f, cell[i]);
                Assert.IsLessThan(0f, cell[i + TileSize]);
                Assert.IsTrue(float.IsFinite(cell[i + 2 * TileSize]));
                Assert.AreEqual(1f, cell[i + 3 * TileSize]);
            }
        }
    }

    // The formulas of the shader for one pixel. The place between two circles is not here: other tests compare it with an exact one.
    private static Vector4 GetColor(in GpuPaint paint, GradientRecords pieces, float opacity, int x, int y, out int index)
    {
        var (middleX, middleY) = (x + 0.5f, y + 0.5f);
        var place = paint.Matrix.X * middleX + middleY * paint.Matrix.Z + paint.Offset.X;
        var other = paint.Matrix.Y * middleX + middleY * paint.Matrix.W + paint.Offset.Y;
        place = (GpuPaintKind)(paint.Flags & 0xFF) switch
        {
            GpuPaintKind.CircleStops => MathF.Sqrt(place * place + other * other) * paint.Start.X + paint.Start.Y,
            GpuPaintKind.SweepStops => VectorMath.GetTurns(Vector128.Create(place), Vector128.Create(other))[0] * paint.Start.X + paint.Start.Y,
            _ => place,
        };
        place = (GradientSpread)((paint.Flags >> 8) & 0xF) switch
        {
            GradientSpread.Repeat => Math.Clamp(place > 0 ? place - MathF.Ceiling(place) + 1 : place - MathF.Floor(place), 0, 1),
            GradientSpread.Reflect => Math.Clamp(MathF.Abs(place - MathF.Round(place * 0.5f) * 2), 0, 1),
            _ => place,
        };

        index = pieces.Find(place);
        ref readonly var piece = ref pieces.Pieces[index];
        var target = (GpuPaintTarget)(paint.Flags >> 16);
        var color = piece.GetColor(place, (target & GpuPaintTarget.Clipped) != 0) * opacity;
        var share = (place - piece.Start) * piece.Scale;
        if ((target & GpuPaintTarget.Dithered) == 0 || !(share > 0 && share < 1))
        {
            return color;
        }

        var steps = GetSteps(color, (target & GpuPaintTarget.Encoded) != 0);
        var pattern = GradientKernels.GetPattern(x & 7, y & 7) / ((target & GpuPaintTarget.Dithered8) != 0 ? 255 : 1023);
        var light = color.AsVector3() + pattern * steps.AsVector3();
        if ((target & GpuPaintTarget.Clipped) != 0)
        {
            var below = 1 - color.W + pattern * steps.W + Math.Min(Math.Min(Math.Min(light.X, light.Y), light.Z), 0);
            return new(Vector3.Clamp(light, Vector3.Zero, Vector3.One), Math.Clamp(1 - below, 0, 1));
        }
        return new(light, Math.Clamp(color.W - pattern * steps.W, 0, 1));
    }

    private static Vector4 GetSteps(Vector4 color, bool isEncoded)
    {
        if (isEncoded)
        {
            return new(1, 1, 1, 0);
        }
        var light = Vector4.Max(color with { W = Math.Max(Math.Max(color.X, color.Y), color.Z) + (1 - color.W) }, Vector4.Zero);
        var steps = GradientPieces.GetStep(light.AsVector128()).AsVector4();
        return steps with { W = steps.W - Math.Max(Math.Max(steps.X, steps.Y), steps.Z) };
    }

    // Also outside of sRGB
    private static Color CreateColor(RandomNumbers random)
        => Color.FromLinear(random.Next(-0.1, 1.2), random.Next(0, 1), random.Next(0, 1)).WithAlpha(random.NextInt(2) == 0 ? 1 : random.Next(0, 1));

    private static Gradient CreateGradient(RandomNumbers random, int i)
    {
        var stops = new GradientStop[2 + random.NextInt(i % 5 == 0 ? 20 : 3)];
        for (var j = 0; j < stops.Length; j++)
        {
            var offset = j == 0 ? 0 : j == stops.Length - 1 ? 1 : random.Next(0, 1);
            stops[j] = new(offset, CreateColor(random));
        }
        Array.Sort(stops, static (x, y) => x.Offset.CompareTo(y.Offset));
        var (spread, interpolation) = ((GradientSpread)(i % 3), (ColorSpace)(i / 3 % 3));
        return (i % 4) switch
        {
            0 => new LinearGradient(new(0, 0), new(random.Next(0.2, 1), random.Next(-1, 1)), stops) { Spread = spread, Interpolation = interpolation },
            1 => new RadialGradient(new(0, 0), 1, stops) { Spread = spread, Interpolation = interpolation },
            2 => new RadialGradient(new(0, 0), random.Next(0.6, 1), new(0, 0), random.Next(0, 0.5), stops) { Spread = spread, Interpolation = interpolation },
            _ => new SweepGradient(new(0, 0), stops) { Spread = spread, Interpolation = interpolation },
        };
    }
}
