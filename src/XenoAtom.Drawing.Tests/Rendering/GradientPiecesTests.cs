using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Compares the pieces of gradients with the exact formulas, computed with <see cref="double"/>, as the numbers that a target stores.</summary>
[TestClass]
public sealed class GradientPiecesTests
{
    // An eighth of a step of 10 bits, and what a float loses on the way.
    private const double MaxError = 0.125 / 1023 * 1.05;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomGradients_HaveTheExactColors(bool isEncoded)
    {
        var random = new RandomNumbers(isEncoded ? 1 : 2);
        var (worst, message, most) = (0.0, "", 0);
        for (var i = 0; i < 3000; i++)
        {
            var gradient = CreateGradient(random, 2 + random.NextInt(7), i);
            var pieces = GetPieces(gradient, isEncoded);
            most = Math.Max(most, pieces.Pieces.Length);
            for (var j = 0; j < 100; j++)
            {
                // Also outside, and at the stops and right before them
                var place = j < 80 ? (float)random.Next(-0.1, 1.1) : (float)gradient.Stops[random.NextInt(gradient.Stops.Length)].Offset;
                place = j >= 90 ? MathF.BitDecrement(place) : place;
                foreach (var isClipped in new[] { true, false })
                {
                    var (actual, expected) = (pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped), GetExact(gradient, place, isEncoded, isClipped));
                    var error = GetError(actual, expected, isEncoded);
                    if (error > worst)
                    {
                        (worst, message) = (error, $"Gradient {i}, {gradient.Interpolation}, place {place}, {pieces.Pieces.Length} pieces: {actual} and not {expected}");
                    }
                }
            }
        }
        Console.WriteLine($"The largest error: {worst * 1023:F3} steps of 10 bits, {worst * 255:F3} of 8 bits. The most pieces: {most}. {message}");
        Assert.IsLessThan(MaxError, worst, message);
    }

    [TestMethod]
    public void ManyStops_AreFoundAsWithoutATable()
    {
        var random = new RandomNumbers(3);
        foreach (var count in new[] { 9, 20, 256, 3000, 70_000 })
        {
            foreach (var isEncoded in new[] { false, true })
            {
                var gradient = CreateGradient(random, count, 1);
                var pieces = GetPieces(gradient, isEncoded);
                Assert.IsLessThanOrEqualTo(Math.Max(1 << 16, count + 2), pieces.Pieces.Length); // Two more for hard changes at the ends
                Assert.AreEqual(pieces.Pieces.Length > GradientPieces.MaxCompared ? GradientPieces.Cells + 1 : 0, pieces.Table.Length);
                for (var i = 0; i < 2000; i++)
                {
                    var place = i % 3 == 0 ? pieces.Pieces[random.NextInt(pieces.Pieces.Length)].Start : (float)random.Next(-0.01, 1.01);
                    var expected = 0;
                    while (expected + 1 < pieces.Pieces.Length && pieces.Pieces[expected + 1].Start <= place)
                    {
                        expected++;
                    }
                    Assert.AreEqual(expected, pieces.Find(place), $"{count} stops, place {place}");
                }
            }
        }
    }

    [TestMethod]
    public void Pieces_BeginAndEndAtTheStops()
    {
        // Two colors in the numbers of the target, and Oklab in light with the same alpha or a color that only fades, are exact with one.
        Check(1, false, ColorInterpolation.Linear, new(0, Colors.Red), new(1, Colors.Blue.WithAlpha(0.2f)));
        Check(1, true, ColorInterpolation.EncodedSrgb, new(0, Colors.Red), new(1, Colors.Blue.WithAlpha(0.2f)));
        Check(1, false, ColorInterpolation.Oklab, new(0, Colors.Red), new(1, Colors.Blue));
        Check(1, false, ColorInterpolation.Oklab, new(0, Colors.Red.WithAlpha(0.3f)), new(1, Colors.Blue.WithAlpha(0.3f)));
        foreach (var interpolation in Enum.GetValues<ColorInterpolation>())
        {
            Check(1, false, interpolation, new(0, Colors.Teal), new(1, Colors.Transparent));
            Check(1, true, interpolation, new(0, Colors.Teal.WithAlpha(0.7f)), new(1, Colors.Teal.WithAlpha(0.1f)));
            Check(1, false, interpolation, [new(0.3, Colors.Teal)]); // One color
            Check(1, false, interpolation, new(0.3, Colors.Teal), new(0.6, Colors.Teal));

            // Two colors at the start and at the end each have a place of their own.
            Check(2, false, interpolation, new(0.5, Colors.Teal), new(0.5, Colors.Red));
            Check(3, false, ColorInterpolation.Linear, new(0, Colors.Teal), new(0, Colors.Red), new(1, Colors.Blue), new(1, Colors.Lime));
        }

        static void Check(int expected, bool isEncoded, ColorInterpolation interpolation, params ReadOnlySpan<GradientStop> stops)
        {
            var gradient = new LinearGradient(default, new(1, 0), stops) { Interpolation = interpolation };
            Assert.AreEqual(expected, GetPieces(gradient, isEncoded).Pieces.Length, $"{interpolation}, {stops.Length} stops");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHardChange_HasBothColors(bool isEncoded)
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < 500; i++)
        {
            var place = i % 5 == 0 ? 0 : i % 5 == 1 ? 1 : (float)random.Next(0, 1);
            Color before = CreateColor(random, i), after = CreateColor(random, i + 1);
            var gradient = new LinearGradient(default, new(1, 0), [new(0, Colors.Red), new(place, before), new(place, Colors.Gold), new(place, after), new(1, Colors.Blue)]) { Interpolation = (ColorInterpolation)(i % 3) };
            var pieces = GetPieces(gradient, isEncoded);
            Check(place, i % 5 == 1 ? Colors.Blue : after); // The last color at a place wins
            Check(MathF.BitDecrement(place), place == 0 ? Colors.Red : before);

            void Check(float place, Color color)
            {
                var expected = GetPieces(new LinearGradient(default, new(1, 0), [new(0, color)]) { Interpolation = gradient.Interpolation }, isEncoded).Pieces[0].GetColor(0, isClipped: true);
                Assert.IsLessThan(MaxError, GetError(pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true), (Vector4D)expected, isEncoded), $"Gradient {i}, place {place}");
            }
        }
    }

    [TestMethod]
    public void PlacesThatAreNoNumber_HaveAColor()
    {
        var random = new RandomNumbers(5);
        foreach (var count in new[] { 1, 2, 5, 40 })
        {
            foreach (var isEncoded in new[] { false, true })
            {
                var gradient = CreateGradient(random, count, 2);
                var pieces = GetPieces(gradient, isEncoded);
                foreach (var place in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, float.MinValue, float.MaxValue, -0f, float.Epsilon })
                {
                    var color = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                    var expected = pieces.Pieces[pieces.Find(place > 0.5f ? 1 : -1)].GetColor(place > 0.5f ? 1 : -1, isClipped: true);
                    if (Math.Abs(place) != float.Epsilon && place != 0)
                    {
                        Assert.IsLessThan(1e-5f, Vector4.Distance(expected, color), $"{count} stops, place {place}: {color} and not {expected}");
                    }
                    Assert.IsTrue(float.IsFinite(color.X + color.Y + color.Z + color.W));
                }
            }
        }

        // What nobody can see may have any color, but it must end.
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.MaxValue })
        {
            var gradient = new LinearGradient(default, new(1, 0), [new(0, Color.FromLinear(value, 0, -value, 0.5f)), new(double.NaN, Colors.Red), new(1, Colors.Blue)]);
            Assert.IsLessThanOrEqualTo(2 * 64, GetPieces(gradient, isEncoded: false).Pieces.Length);
            Assert.IsLessThanOrEqualTo(2 * 64, GetPieces(gradient, isEncoded: true).Pieces.Length);
        }
    }

    [TestMethod]
    public void Steps_AreTheOnesOfThePatternAgainstBands()
    {
        // A pattern that is too weak leaves a part of the bands, and one that is too strong can be seen. The size may be wrong where a color is almost black.
        var random = new RandomNumbers(6);
        var (all, wrong, smallest, largest) = (0, 0, 1.0, 1.0);
        for (var i = 0; i < 2000; i++)
        {
            var gradient = CreateGradient(random, 2, i);
            var piece = GetPieces(gradient, isEncoded: false).Pieces[0];
            for (var j = 1; j < 20; j++)
            {
                var u = j / 20f;
                var steps = (piece.Step2 * u + piece.Step1) * u + piece.Step0;
                if (piece.Scale == 0)
                {
                    Assert.AreEqual(Vector4.Zero, steps); // One color has no pattern
                    continue;
                }
                var color = piece.GetColor(piece.Start + u / piece.Scale, isClipped: true);
                foreach (var (step, light) in new[] { (steps.X, color.X), (steps.Y, color.Y), (steps.Z, color.Z) })
                {
                    var factor = step / Math.Max(1 / 12.92, 2.275 * Math.Pow(light, 0.58333333));
                    (all, wrong, smallest, largest) = (all + 1, wrong + (factor is > 0.75 and < 1.25 ? 0 : 1), Math.Min(smallest, factor), Math.Max(largest, factor));
                }
            }
        }
        Console.WriteLine($"{(double)wrong / all:P2} of the steps are more than 25 % wrong, from {smallest:F2} to {largest:F2} times the right one");
        Assert.IsLessThan(0.005, (double)wrong / all);

        // The usual one is right everywhere. In linear light, the first hundredth of the way from black passes 25 of the 255 numbers of sRGB. There, the
        // pattern is up to 2.7 times too strong, which is 1.3 steps of 8 bits between pixels that differ by whole steps.
        foreach (var interpolation in new[] { ColorInterpolation.Linear, ColorInterpolation.Oklab })
        {
            var piece = GetPieces(new LinearGradient(default, new(1, 0), Colors.Black, Colors.White) { Interpolation = interpolation }, isEncoded: false).Pieces[0];
            for (var u = 0f; u <= 1; u += 1 / 512f)
            {
                var factor = ((piece.Step2 * u + piece.Step1) * u + piece.Step0).X / Math.Max(1 / 12.92, 2.275 * Math.Pow(piece.GetColor(u, isClipped: true).X, 0.58333333));
                var limit = interpolation == ColorInterpolation.Linear && u < 0.02f ? 2.7 : 1.25;
                Assert.IsTrue(factor > 0.8 && factor < limit, $"{interpolation}, place {u}: {factor}");
            }
        }

        // The numbers of sRGB all have the same steps.
        var encoded = GetPieces(new LinearGradient(default, new(1, 0), Colors.Red, Colors.Blue), isEncoded: true).Pieces;
        foreach (ref readonly var piece in encoded)
        {
            Assert.AreEqual((new Vector4(1, 1, 1, 0), Vector4.Zero, Vector4.Zero), (piece.Step0, piece.Step1, piece.Step2));
        }
    }

    [TestMethod]
    public void AGradient_KeepsItsPiecesForAllThreads()
    {
        for (var i = 0; i < 50; i++)
        {
            var gradient = CreateGradient(new RandomNumbers(i), 100, i);
            var results = new GradientPieces[16];
            Parallel.For(0, results.Length, j => results[j] = GetPieces(gradient, j % 2 == 0));
            for (var j = 0; j < results.Length; j++)
            {
                Assert.AreSame(results[j % 2], results[j]);
                Assert.AreSame(results[j], GetPieces(gradient, j % 2 == 0));
            }
            Assert.AreNotSame(results[0], results[1]);
        }
    }

    // Each renderer has a cache of its own.
    private static GradientPieces GetPieces(Gradient gradient, bool isEncoded) => new GradientPiecesCache().GetPieces(gradient, isEncoded);

    private static LinearGradient CreateGradient(RandomNumbers random, int count, int kind)
    {
        var stops = new GradientStop[count];
        for (var i = 0; i < count; i++)
        {
            var offset = i == 0 && kind % 3 > 0 ? 0 : i == count - 1 && kind % 3 > 0 ? 1 : i > 0 && random.NextInt(5) == 0 ? stops[i - 1].Offset : random.Next(0, 1);
            stops[i] = new(offset, CreateColor(random, kind));
        }
        Array.Sort(stops, static (left, right) => left.Offset.CompareTo(right.Offset));
        return new LinearGradient(default, new(1, 0), stops) { Interpolation = (ColorInterpolation)(kind / 3 % 3) };
    }

    // All kinds: dark, at the limits, with another alpha or none, and with numbers outside of sRGB.
    private static Color CreateColor(RandomNumbers random, int kind)
    {
        var scale = random.NextInt(4) == 0 ? 0.02 : 1;
        var alpha = (kind % 4) switch { 0 => 1, 1 => 0.4, 2 => random.NextInt(3) == 0 ? 0 : 1, _ => random.Next(0, 1) };
        return random.NextInt(8) switch
        {
            0 => Color.FromLinear(random.NextInt(2), random.NextInt(2), random.NextInt(2), (float)alpha),
            1 => Color.FromLinear((float)random.Next(-0.2, 3), (float)random.Next(-0.2, 3), (float)random.Next(-0.2, 3), (float)alpha),
            _ => Color.FromSrgbF32((float)(random.Next(0, 1) * scale), (float)(random.Next(0, 1) * scale), (float)(random.Next(0, 1) * scale), (float)alpha),
        };
    }

    // The color as the docs of the gradients say it.
    private static Vector4D GetExact(LinearGradient gradient, float place, bool isEncoded, bool isClipped)
    {
        var stops = gradient.Stops;
        var values = gradient.Values;
        var next = 0;
        while (next < stops.Length && (float)stops[next].Offset <= place)
        {
            next++;
        }
        var (from, to) = ((Vector4D)values[Math.Max(next - 1, 0)], (Vector4D)values[Math.Min(next, stops.Length - 1)]);
        double start = (float)stops[Math.Max(next - 1, 0)].Offset, end = (float)stops[Math.Min(next, stops.Length - 1)].Offset;
        var share = end > start ? (place - start) / (end - start) : 0;
        var value = from * (1 - share) + to * share;
        if (value.W < Paint.MinAlpha)
        {
            return default;
        }
        double x = value.X / value.W, y = value.Y / value.W, z = value.Z / value.W;
        if (gradient.Interpolation == ColorInterpolation.Oklab)
        {
            double l = Cube(x + 0.39633778 * y + 0.21580376 * z), m = Cube(x - 0.10556135 * y - 0.06385417 * z), s = Cube(x - 0.08948418 * y - 1.2914855 * z);
            (x, y, z) = (4.0767416 * l - 3.3077116 * m + 0.23096990 * s, -1.2684380 * l + 2.6097574 * m - 0.34131938 * s, -0.0041960761 * l - 0.70341861 * m + 1.7076147 * s);
        }
        else if (gradient.Interpolation == ColorInterpolation.EncodedSrgb && !isEncoded)
        {
            (x, y, z) = (Decode(x), Decode(y), Decode(z));
        }
        if (isEncoded && gradient.Interpolation != ColorInterpolation.EncodedSrgb)
        {
            (x, y, z) = (Encode(x), Encode(y), Encode(z));
        }
        if (isClipped)
        {
            (x, y, z) = (Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1), Math.Clamp(z, 0, 1));
        }
        return new(x * value.W, y * value.W, z * value.W, value.W);

        static double Cube(double value) => value * value * value;
    }

    // The largest difference of the numbers that a target stores. A target with floats has numbers above 1, and there the relative error counts.
    private static double GetError(Vector4 actual, Vector4D expected, bool isEncoded)
    {
        var error = 0.0;
        for (var i = 0; i < 4; i++)
        {
            double left = actual[i], right = i switch { 0 => expected.X, 1 => expected.Y, 2 => expected.Z, _ => expected.W };
            var size = Math.Max(1, Math.Abs(right));
            var difference = i < 3 && !isEncoded ? (Encode(left) - Encode(right)) / size : (left - right) / size;
            error = double.IsNaN(difference) ? double.PositiveInfinity : Math.Max(error, Math.Abs(difference));
        }
        return error;
    }

    private static double Encode(double light) => Math.CopySign(Math.Abs(light) <= 0.0031308 ? Math.Abs(light) * 12.92 : 1.055 * Math.Pow(Math.Abs(light), 1 / 2.4) - 0.055, light);

    private static double Decode(double number) => Math.CopySign(Math.Abs(number) <= 0.04045 ? Math.Abs(number) / 12.92 : Math.Pow((Math.Abs(number) + 0.055) / 1.055, 2.4), number);
}
