using System.IO.Compression;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Checks the reference of the filters with the examples of the specification, and with pictures of resvg.</summary>
[TestClass]
public sealed class FilterReferenceTests
{
    [TestMethod]
    [DataRow(ImageTile.Clamp, "aaaaaaabcccccc")]
    [DataRow(ImageTile.Repeat, "abcabcabcabcab")]
    [DataRow(ImageTile.Mirror, "abccbaabccbaab")]
    [DataRow(ImageTile.None, "......abc.....")]
    public void Edges_AreTheOnesOfTheSpecification(ImageTile edges, string expected)
    {
        var actual = string.Concat(Enumerable.Range(4, expected.Length).Select(place => BlurReference.TryGetPlace(place, 10, 13, edges, out var inside) ? "abc"[inside - 10] : '.'));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void AConvolution_HasTheResultOfTheExample()
    {
        // The example of section 9.9
        double[,] pixels = { { 0, 20, 40, 235, 235 }, { 100, 120, 140, 235, 235 }, { 200, 220, 240, 235, 235 }, { 225, 225, 255, 255, 255 }, { 225, 225, 255, 255, 255 } };
        double[,] kernel = { { 1, 2, 3 }, { 4, 5, 6 }, { 7, 8, 9 } };
        var source = new FilterPixels(5, 5, (x, y) => new(pixels[y, x], 0, 0, 1000));
        var result = FilterReference.ApplyConvolution(source, 1, 1, kernel, new(1, 1), 45, 0, source.Area, ImageTile.Clamp, false);
        Assert.AreEqual((9 * 0 + 8 * 20 + 7 * 40 + 6 * 100 + 5 * 120 + 4 * 140 + 3 * 200 + 2 * 220 + 1 * 240) / 45.0, result.X, 1e-9);
        Assert.AreEqual(1000, result.W, 1e-9);
    }

    [TestMethod]
    public void CurvesWithValues_HaveTheirsAtTheEnds()
    {
        double[] table = [0.2, 1, 0.4];
        CollectionAssert.AreEqual((double[])[0.2, 0.6, 1, 0.7, 0.4], Array.ConvertAll((double[])[0, 0.25, 0.5, 0.75, 1], value => Math.Round(FilterReference.GetFromTable(value, table), 12)));
        CollectionAssert.AreEqual((double[])[0.2, 0.2, 1, 1, 0.4, 0.4], Array.ConvertAll((double[])[0, 0.33, 0.34, 0.66, 0.67, 1], value => FilterReference.GetFromSteps(value, table)));
        Assert.AreEqual(0.3, FilterReference.GetFromTable(0.3, []));
        Assert.AreEqual(0.7, FilterReference.GetFromTable(0.3, [0.7]));
    }

    [TestMethod]
    public void FunctionsOfCss_ChangeNothingWithTheirInitialValue()
    {
        var color = new Vector4D(0.1, 0.2, 0.4, 0.5);
        foreach (var (function, amount) in ((string, double)[])[("grayscale", 0), ("sepia", 0), ("saturate", 1), ("hue-rotate", 0), ("hue-rotate", 360), ("invert", 0), ("brightness", 1), ("contrast", 1), ("opacity", 1)])
        {
            Assert.IsLessThan(1e-12, Vector4D.GetError(color, FilterReference.ApplyMatrix(color, FilterReference.CreateMatrix(function, amount))), function);
        }

        // More than the whole amount counts as the whole one, where the specification says so.
        CollectionAssert.AreEqual(FilterReference.CreateMatrix("sepia", 1), FilterReference.CreateMatrix("sepia", 7));
        Assert.AreEqual(new(0.4, 0.3, 0.1, 0.5), Round(FilterReference.ApplyMatrix(color, FilterReference.CreateMatrix("invert", 1))));

        // Each step is cut: twice the light and then half of it is not the color from before.
        var bright = FilterReference.ApplyMatrix(color, FilterReference.CreateMatrix("brightness", 2));
        Assert.AreEqual(new(0.1, 0.2, 0.25, 0.5), Round(FilterReference.ApplyMatrix(bright, FilterReference.CreateMatrix("brightness", 0.5))));

        static Vector4D Round(Vector4D color) => new(Math.Round(color.X, 12), Math.Round(color.Y, 12), Math.Round(color.Z, 12), Math.Round(color.W, 12));
    }

    // The kernels of section 9.10: the column and the row of the pixel in an area of 3 × 3, the factor, and the nine weights for x and then for y.
    [TestMethod]
    [DataRow(0, 0, 2 / 3.0, new[] { 0, 0, 0, 0, -2, 2, 0, -1, 1 }, 2 / 3.0, new[] { 0, 0, 0, 0, -2, -1, 0, 2, 1 })]
    [DataRow(1, 0, 1 / 3.0, new[] { 0, 0, 0, -2, 0, 2, -1, 0, 1 }, 1 / 2.0, new[] { 0, 0, 0, -1, -2, -1, 1, 2, 1 })]
    [DataRow(2, 0, 2 / 3.0, new[] { 0, 0, 0, -2, 2, 0, -1, 1, 0 }, 2 / 3.0, new[] { 0, 0, 0, -1, -2, 0, 1, 2, 0 })]
    [DataRow(0, 1, 1 / 2.0, new[] { 0, -1, 1, 0, -2, 2, 0, -1, 1 }, 1 / 3.0, new[] { 0, -2, -1, 0, 0, 0, 0, 2, 1 })]
    [DataRow(1, 1, 1 / 4.0, new[] { -1, 0, 1, -2, 0, 2, -1, 0, 1 }, 1 / 4.0, new[] { -1, -2, -1, 0, 0, 0, 1, 2, 1 })]
    [DataRow(2, 1, 1 / 2.0, new[] { -1, 1, 0, -2, 2, 0, -1, 1, 0 }, 1 / 3.0, new[] { -1, -2, 0, 0, 0, 0, 1, 2, 0 })]
    [DataRow(0, 2, 2 / 3.0, new[] { 0, -1, 1, 0, -2, 2, 0, 0, 0 }, 2 / 3.0, new[] { 0, -2, -1, 0, 2, 1, 0, 0, 0 })]
    [DataRow(1, 2, 1 / 3.0, new[] { -1, 0, 1, -2, 0, 2, 0, 0, 0 }, 1 / 2.0, new[] { -1, -2, -1, 1, 2, 1, 0, 0, 0 })]
    [DataRow(2, 2, 2 / 3.0, new[] { -1, 1, 0, -2, 2, 0, 0, 0, 0 }, 2 / 3.0, new[] { -1, -2, 0, 1, 2, 0, 0, 0, 0 })]
    public void SlopesOfASurface_HaveTheKernelsOfTheSpecification(int x, int y, double factorX, int[] kernelX, double factorY, int[] kernelY)
    {
        var random = new RandomNumbers(x + 3 * y);
        var source = new FilterPixels(3, 3, (_, _) => new(0, 0, 0, random.Next(0, 1)));
        var (sumX, sumY) = (0.0, 0.0);
        for (var i = 0; i < 9; i++)
        {
            var height = source[x + i % 3 - 1, y + i / 3 - 1].W;
            (sumX, sumY) = (sumX + kernelX[i] * height, sumY + kernelY[i] * height);
        }
        var slope = LightReference.GetSlope(source, x, y, source.Area);
        Assert.AreEqual(factorX * sumX, slope.X, 1e-12);
        Assert.AreEqual(factorY * sumY, slope.Y, 1e-12);
    }

    [TestMethod]
    public void Light_IsAsStrongAsItsAngle()
    {
        var flat = new FilterPixels(5, 5, (_, _) => new(0, 0, 0, 1));
        var color = new Vector4D(1, 0.5, 0, 1);

        // From above, all of the light comes back. From 30 degrees above the surface, it is the half.
        Assert.IsLessThan(1e-12, Vector4D.GetError(color, LightReference.CreateDistant(0, 90).ApplyDiffuse(flat, 2, 2, flat.Area, color, 1, 1)));
        Assert.IsLessThan(1e-12, Vector4D.GetError(new(0.5, 0.25, 0, 1), LightReference.CreateDistant(45, 30).ApplyDiffuse(flat, 2, 2, flat.Area, color, 1, 1)));

        // Between the light at 30 degrees and the viewer are 30 degrees to each: cos(30°)² = 0.75.
        Assert.IsLessThan(1e-12, Vector4D.GetError(new(0.75, 0.375, 0, 0.75), LightReference.CreateDistant(45, 30).ApplySpecular(flat, 2, 2, flat.Area, color, 1, 1, 2)));

        // A lamp above the pixel in the middle, whose cone does not reach the corner.
        var lamp = new LightReference(new(2.5, 2.5, 3), Target: new(2.5, 2.5, 0), ConeDegrees: 45);
        Assert.IsLessThan(1e-12, Vector4D.GetError(color, lamp.ApplyDiffuse(flat, 2, 2, flat.Area, color, 1, 1)));
        Assert.AreEqual(new(0, 0, 0, 1), lamp.ApplyDiffuse(flat, 0, 0, flat.Area, color, 1, 1));

        // A slope of 45 degrees to the left points at a light from the right.
        var slope = new FilterPixels(5, 5, (x, _) => new(0, 0, 0, 1 - 0.25 * x));
        var normal = LightReference.GetNormal(slope, 2, 2, slope.Area, 2);
        Assert.AreEqual(Math.Sqrt(0.5), normal.X, 1e-12);
        Assert.AreEqual(Math.Sqrt(0.5), normal.Z, 1e-12);
    }

    [TestMethod]
    public void RandomNumbers_AreTheOnesOfTheSpecification()
    {
        var number = 1L;
        for (var i = 0; i < 10_000; i++)
        {
            number = NoiseReference.GetNext(number);
        }
        Assert.AreEqual(1043618065, number); // The number that the comment in the program has
    }

    [TestMethod]
    [DataRow("color-interpolation-filters=sRGB", 0.03, 0.03, 1, 0, false, false, BlendSpace.EncodedSrgb)]
    [DataRow("type=fractalNoise", 0.1, 0.1, 1, 0, true, false, BlendSpace.Linear)]
    [DataRow("baseFrequency=0.05-0.01", 0.05, 0.01, 1, 0, false, false, BlendSpace.Linear)]
    [DataRow("numOctaves=5", 0.05, 0.05, 5, 0, false, false, BlendSpace.Linear)]
    [DataRow("seed=-20", 0.05, 0.05, 1, -20, false, false, BlendSpace.Linear)]
    [DataRow("seed=1.5", 0.05, 0.05, 1, 1.5, false, false, BlendSpace.Linear)]
    [DataRow("stitchTiles=stitch", 0.03, 0.03, 1, 0, false, true, BlendSpace.Linear)]
    public void Noise_IsTheOneOfResvg(string name, double frequencyX, double frequencyY, int octaves, double seed, bool isFractal, bool isStitched, BlendSpace space)
    {
        // The pictures have 300 pixels for 200 units, and the region of the filter goes from 40 to 160. resvg takes the corner of a pixel.
        using var archive = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "Svg", "Suite", "resvg.zip"));
        using var stream = archive.GetEntry($"filters/feTurbulence/{name}.png")!.Open();
        var data = new MemoryStream();
        stream.CopyTo(data);
        var expected = Bitmap.Decode(data.ToArray()).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var noise = new NoiseReference(seed);
        var worst = (Error: 0.0, Text: "");
        for (var y = 61; y < 239; y++)
        {
            for (var x = 61; x < 239; x++)
            {
                var color = noise.GetColor(x / 1.5, y / 1.5, new(frequencyX, frequencyY), octaves, isFractal, isStitched ? new RectF64(40, 40, 160, 160) : null);
                color = new Vector4D(color.X, color.Y, color.Z, 1) * color.W;
                var bytes = expected.GetRow(y).Slice(4 * x, 4);
                var picture = new Vector4D(bytes[0] / 255.0, bytes[1] / 255.0, bytes[2] / 255.0, 1) * (bytes[3] / 255.0);
                var error = Vector4D.GetError(color, FilterReference.Convert(picture, BlendSpace.EncodedSrgb, space));
                if (error > worst.Error)
                {
                    worst = (error, $"{x}, {y}: {color}, but resvg has {picture}");
                }
            }
        }
        Assert.IsLessThan(2 / 255.0, worst.Error, worst.Text); // resvg rounds several times to 8 bits
    }
}
