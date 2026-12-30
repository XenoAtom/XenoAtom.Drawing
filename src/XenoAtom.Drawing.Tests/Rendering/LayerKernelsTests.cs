using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>The blend modes and the filters of layers against formulas with <see cref="double"/>.</summary>
[TestClass]
public sealed class LayerKernelsTests
{
    private const int TileSize = 16;

    private readonly float[] _cell = new float[TileBlendKernels.CellLength];
    private readonly float[] _layer = new float[TileBlendKernels.CellLength];
    private readonly float[] _coverage = new float[TileSize * TileSize];

    public static IEnumerable<BlendMode> Modes => Enum.GetValues<BlendMode>().Where(static mode => mode is not (BlendMode.SourceOver or BlendMode.Destination));

    [TestMethod]
    public void AFilter_HasNoRoomForItsConversion()
    {
        // A frame can have thousands of them, and nearly none converts something.
        Assert.AreEqual(112, Unsafe.SizeOf<CellFilter>());
        Assert.AreEqual(GpuFilterColors.Conversion, new CellFilter { Conversion = GpuFilterColors.Conversion }.Conversion);
    }

    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void Modes_AreTheOnesOfTheReference(BlendMode mode)
    {
        var random = new RandomNumbers((int)mode);
        for (var i = 0; i < 40; i++)
        {
            // Many pixels have an alpha or a number at one of the ends, where a mode has another formula.
            Fill(_cell, random);
            Fill(_layer, random);
            foreach (ref var share in _coverage.AsSpan())
            {
                share = CreateNumber(random);
            }
            var box = new TileBox(random.NextInt(8), random.NextInt(8), 8 + random.NextInt(8), 8 + random.NextInt(8));
            var (hasCoverage, isClipped) = (i % 2 == 0, i % 4 < 2);
            if (hasCoverage)
            {
                ClearRowsOutside(box);
            }
            var before = _cell.ToArray();
            LayerKernels.Blend(mode, _cell, hasCoverage ? _coverage : default, _layer, box, isClipped);
            for (var pixel = 0; pixel < TileSize * TileSize; pixel++)
            {
                var (x, y) = (pixel / TileSize, pixel % TileSize);
                var (below, source, actual) = (Get(before, pixel), Get(_layer, pixel), Get(_cell, pixel));
                var expected = GetExpected(mode, source, below, hasCoverage ? _coverage[pixel] : 1, isClipped);
                if (x < box.Left || x > box.LastColumn || ((y < box.Top || y > box.LastRow) && hasCoverage))
                {
                    expected = below;
                }
                else if (y < box.Top || y > box.LastRow)
                {
                    continue; // These may change
                }

                // A color is divided by its alpha, and some modes divide by a small number after that.
                Assert.IsLessThan(2e-5, Vector4D.GetError(expected, actual), $"{mode}, cell {i}, pixel {x}, {y}: {source} over {below}, coverage {_coverage[pixel]}: {actual} instead of {expected}");
                Assert.IsLessThan(2e-5, Vector4D.GetError(GetExpected(mode, source, below, 1, isClipped), LayerKernels.Blend(mode, source, below, isClipped)), $"{mode}, one color: {source} over {below}");
            }
        }
    }

    [TestMethod]
    public void MoreLightThanWhite_IsNotLost()
    {
        // Two lamps, and one below a filter. With a target of 8 bits, nothing is brighter than white.
        Vector4 lamp = new(3, 0.5f, 0, 1), other = new(2, 0.75f, 0.25f, 1);
        Assert.AreEqual(new Vector4(5, 1.25f, 0.25f, 1), LayerKernels.Blend(BlendMode.Plus, lamp, other, isClipped: false));
        Assert.AreEqual(new Vector4(1, 1, 0.25f, 1), LayerKernels.Blend(BlendMode.Plus, lamp, other, isClipped: true));
        Assert.AreEqual(new Vector4(6, 0.375f, 0, 1), LayerKernels.Blend(BlendMode.Multiply, lamp, other, isClipped: false));
        Assert.AreEqual(new Vector4(3, 0.75f, 0.25f, 1), LayerKernels.Blend(BlendMode.Lighten, lamp, other, isClipped: false));
        Assert.AreEqual(new Vector4(1, 0.25f, 0.25f, 1), LayerKernels.Blend(BlendMode.Difference, lamp, other, isClipped: false));
        var filter = new CellFilter(ColorMatrix.CreateBrightness(2), null);
        Assert.AreEqual(new Vector4(6, 1, 0, 1), LayerKernels.ApplyFilter(filter, lamp, isClipped: false));
        Assert.AreEqual(new Vector4(1, 1, 0, 1), LayerKernels.ApplyFilter(filter, lamp, isClipped: true));
    }

    [TestMethod]
    public void Filters_ChangeTheLightWithoutItsAlpha()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < 200; i++)
        {
            Fill(_layer, random);
            foreach (ref var number in _layer.AsSpan(0, 4 * TileSize))
            {
                number *= 0.005f; // Pixels that are nearly transparent
            }
            var before = _layer.ToArray();
            ColorMatrix? matrix = i % 5 == 0 ? null : new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow());
            Vector4? color = i % 3 == 0 ? CreateColor(random) : null;
            var (filter, isClipped, isMask) = (new CellFilter(matrix, color) { IsLuminanceMask = i % 4 == 0 }, i % 2 == 0, i % 4 == 0);
            LayerKernels.ApplyFilter(filter, _layer, TileBox.All, isClipped);
            for (var pixel = 0; pixel < TileSize * TileSize; pixel++)
            {
                var (from, actual) = (Get(before, pixel), Get(_layer, pixel));
                var expected = (Vector4D)from;
                if (matrix is { } rows)
                {
                    var light = from.W > 0 ? new Vector4D(expected.X / expected.W, expected.Y / expected.W, expected.Z / expected.W, expected.W) : default;
                    var share = Math.Min(from.W * 255.0, 1); // Below one step of 8 bits, the color counts in proportion
                    var visible = new Vector4D(light.X * share, light.Y * share, light.Z * share, light.W);
                    var alpha = Math.Clamp(Dot(visible, rows.Alpha) + rows.Constants.W, 0, 1);
                    light = rows.FillsEmpty ? visible : light;
                    expected = new(Limit(Dot(light, rows.Red) + rows.Constants.X) * alpha, Limit(Dot(light, rows.Green) + rows.Constants.Y) * alpha, Limit(Dot(light, rows.Blue) + rows.Constants.Z) * alpha, alpha);
                }
                if (isMask && expected.W > 0)
                {
                    expected *= Math.Clamp((expected.X * 0.2126 + expected.Y * 0.7152 + expected.Z * 0.0722) / expected.W, 0, 1);
                }
                expected = color is { } value ? (Vector4D)value * expected.W : expected;
                Assert.IsLessThan(2e-5, Vector4D.GetError(expected, actual), $"Filter {i}, {from}: {actual} instead of {expected}");
                Assert.IsLessThan(2e-5, Vector4D.GetError(expected, LayerKernels.ApplyFilter(filter, from, isClipped)), $"Filter {i}, one color {from}");
            }

            double Limit(double light) => isClipped ? Math.Clamp(light, 0, 1) : light;
        }

        static double Dot(Vector4D light, Vector4 row) => light.X * row.X + light.Y * row.Y + light.Z * row.Z + light.W * row.W;

        Vector4 CreateRow() => new((float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-0.5, 0.8));
    }

    private static Vector4D GetExpected(BlendMode mode, Vector4 source, Vector4 below, double coverage, bool isClipped)
    {
        if (mode != BlendMode.Plus)
        {
            return (Vector4D)below * (1 - coverage) + ReferenceBlender.Blend((Vector4D)source, below, mode) * coverage;
        }
        var sum = below + (Vector4D)source * coverage;
        var largest = isClipped ? 1 : double.PositiveInfinity;
        return new(Math.Min(sum.X, largest), Math.Min(sum.Y, largest), Math.Min(sum.Z, largest), Math.Min(sum.W, 1));
    }

    // The rows of four pixels that a box touches are changed at once, so there must be no coverage outside of it.
    private void ClearRowsOutside(TileBox box)
    {
        for (var pixel = 0; pixel < _coverage.Length; pixel++)
        {
            if (pixel % TileSize < box.Top || pixel % TileSize > box.LastRow)
            {
                _coverage[pixel] = 0;
            }
        }
    }

    private static void Fill(float[] cell, RandomNumbers random)
    {
        for (var pixel = 0; pixel < TileSize * TileSize; pixel++)
        {
            var color = CreateColor(random);
            for (var i = 0; i < 4; i++)
            {
                cell[(pixel / TileSize * 4 + i) * TileSize + pixel % TileSize] = color[i];
            }
        }
    }

    // An alpha of a few steps of 1/255 is the smallest one that a picture has often.
    private static Vector4 CreateColor(RandomNumbers random)
    {
        var alpha = random.NextInt(8) == 0 ? 0.01f : CreateNumber(random);
        return new Vector4(CreateNumber(random), CreateNumber(random), CreateNumber(random), 1) * alpha;
    }

    private static float CreateNumber(RandomNumbers random) => random.NextInt(6) switch { 0 => 0, 1 => 1, 2 => 0.5f, _ => (float)random.Next(0, 1) };

    private static Vector4 Get(float[] cell, int pixel)
    {
        var i = pixel / TileSize * 4 * TileSize + pixel % TileSize;
        return new(cell[i], cell[i + TileSize], cell[i + 2 * TileSize], cell[i + 3 * TileSize]);
    }
}
