// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>A step that reads the pixels around each one, or that makes a picture of its own.</summary>
public enum RareStep
{
    Morphology,
    Convolution,
    Tile,
    Displacement,
    Noise,
    DiffuseLight,
    SpecularLight,
}

/// <summary>Creates graphs with random steps.</summary>
public static class RandomFilters
{
    /// <summary>Creates a graph.</summary>
    /// <param name="next">Gives numbers from 0 to 1.</param>
    /// <param name="maxSteps">The most steps. There is at least one.</param>
    /// <param name="maxBlur">The most that a step blurs, or 0 for shadows without a blur and no other blurs.</param>
    /// <param name="maxOffset">How far a shadow can be from its picture.</param>
    public static LayerFilter Create(Func<double> next, int maxSteps, double maxBlur, double maxOffset)
    {
        var filter = LayerFilter.Source;
        for (var count = 1 + (int)(next() * maxSteps); count > 0; count--)
        {
            BlendSpace? space = (int)(next() * 3) switch { 0 => BlendSpace.Linear, 1 => BlendSpace.EncodedSrgb, _ => null };
            filter = (int)(next() * 5) switch
            {
                0 when maxBlur > 0 => new BlurFilter(NextBlur()) { Input = filter, BlendSpace = space, Edges = (ImageTile)(int)(next() * 4) }, // In a layer, they have no effect
                0 or 1 or 2 => new ColorMatrixFilter(NextMatrix()) { Input = filter, BlendSpace = space },
                _ => new DropShadowFilter(new(NextOffset(), NextOffset()), NextBlur(), Color.FromEncodedSrgb(next(), next(), next(), 0.3 + 0.7 * next())) { Input = filter, BlendSpace = space },
            };
        }
        return filter;

        SizeF64 NextBlur() => RandomFilters.NextBlur(next, maxBlur);

        double NextOffset() => next() < 0.5 ? Math.Round((next() * 2 - 1) * maxOffset) : (next() * 2 - 1) * maxOffset;

        ColorMatrix NextMatrix() => RandomFilters.NextMatrix(next);
    }

    /// <summary>Creates a graph whose steps can read any of the steps before them, and can have a region.</summary>
    /// <param name="next">Gives numbers from 0 to 1.</param>
    /// <param name="maxSteps">The most steps. There is at least one.</param>
    /// <param name="maxBlur">The most that a step blurs, or 0 for no blurs.</param>
    /// <param name="maxOffset">How far a picture can move.</param>
    /// <param name="area">Where the regions are.</param>
    /// <param name="scale">How many pixels a unit of the layer has. Most offsets and regions are whole pixels then.</param>
    public static LayerFilter CreateGraph(Func<double> next, int maxSteps, double maxBlur, double maxOffset, RectF64 area, SizeF64 scale)
    {
        var (steps, hasPart) = (new List<LayerFilter> { LayerFilter.Source }, false);
        for (var count = 1 + (int)(next() * maxSteps); count > 0; count--)
        {
            BlendSpace? space = (int)(next() * 3) switch { 0 => BlendSpace.Linear, 1 => BlendSpace.EncodedSrgb, _ => null };
            RectF64? region = next() < 0.4 ? NextRegion() : null;
            steps.Add((int)(next() * 20) switch
            {
                0 or 1 when maxBlur > 0 => new BlurFilter(NextBlur(next, maxBlur)) { Input = NextInput(), BlendSpace = space, Region = region, Edges = (ImageTile)(int)(next() * 4) },
                2 when maxBlur > 0 => new DropShadowFilter(NextOffset(), NextBlur(next, maxBlur), NextColor()) { Input = NextInput(), BlendSpace = space, Region = region },
                0 or 1 or 3 => new ColorMatrixFilter(NextMatrix(next)) { Input = NextInput(), BlendSpace = space, Region = region },
                2 or 4 => new ColorCurveFilter { Input = NextInput(), BlendSpace = space, Region = region, Red = NextCurve(), Green = NextCurve(), Alpha = next() < 0.5 ? default : NextCurve() },
                5 or 6 => new OffsetFilter(NextOffset()) { Input = NextInput(), BlendSpace = space, Region = region },
                7 => new FloodFilter(NextColor()) { BlendSpace = space, Region = region },
                8 or 9 => new MergeFilter([.. Enumerable.Range(0, 1 + (int)(next() * 4)).Select(_ => NextInput())]) { BlendSpace = space, Region = region },
                10 or 11 => new BlendFilter(s_modes[(int)(next() * s_modes.Length)], NextInput()) { Input = NextInput(), BlendSpace = space, Region = region },
                12 => new ArithmeticFilter(NextNumber(0, 1), NextNumber(-0.4, 1), NextNumber(-0.4, 1), next() < 0.5 ? 0 : NextNumber(-0.1, 0.1), NextInput()) { Input = NextInput(), BlendSpace = space, Region = region },
                13 => new CropFilter(NextRegion()) { Input = NextInput(), BlendSpace = space },
                var kind => CreateRare(next, kind < 19 ? (RareStep)(kind - 14) : next() < 0.5 ? RareStep.DiffuseLight : RareStep.SpecularLight, NextInput, NextRegion, space, region, area),
            });
        }
        return steps[^1];

        // Often the last step, or the result would only have few of them
        LayerFilter NextInput() => next() < 0.6 ? steps[^1] : steps[(int)(next() * steps.Count)];

        double NextNumber(double from, double to) => from + next() * (to - from);

        Color NextColor() => RandomFilters.NextColor(next);

        // Lines and tables that are not much steeper than the one that changes nothing, or the smallest error before them would become a large one
        ColorCurve NextCurve() => (int)(next() * 4) switch
        {
            0 => ColorCurve.CreateLine(0.5 + next() * 0.8, next() * 0.3 - 0.15),
            1 => ColorCurve.CreatePower(1, 0.7 + next() * 1.3, 0),
            2 => ColorCurve.CreateTable(next() * 0.2, 0.3 + next() * 0.4, 0.8 + next() * 0.2),
            _ => ColorCurve.CreateTable(1, next(), 0),
        };

        // Only one step moves by a part of a pixel. Two such moves in a row are one, and it depends on what is between them whether they are in a row.
        SizeF64 NextOffset()
        {
            var isPart = !hasPart && next() < 0.3;
            hasPart |= isPart;
            var (x, y) = ((next() * 2 - 1) * maxOffset, (next() * 2 - 1) * maxOffset);
            return isPart ? new(x, y) : new(Math.Round(x) / scale.Width, Math.Round(y) / scale.Height);
        }

        RectF64 NextRegion()
        {
            var (left, right) = NextSides(area.Left, area.Right, scale.Width);
            var (top, bottom) = NextSides(area.Top, area.Bottom, scale.Height);
            return next() < 0.03 ? new(right, top, left, bottom) : new(left, top, right, bottom); // Sometimes an empty one
        }

        // Often both sides are near the ones of the area
        (double First, double End) NextSides(double first, double end, double scale)
        {
            var (length, share) = (end - first, next() < 0.5 ? 0.2 : 0.7);
            (first, end) = (first + (next() * share - 0.1) * length, end - (next() * share - 0.1) * length);
            (first, end) = first < end ? (first, end) : (end, first + 1);
            return next() < 0.5 ? (Math.Round(first * scale) / scale, Math.Round(end * scale) / scale) : (first, end);
        }
    }

    /// <summary>Creates one of the rare steps. Its numbers are so small that it reads and moves a few pixels only.</summary>
    /// <param name="next">Gives numbers from 0 to 1.</param>
    /// <param name="kind">Which one.</param>
    /// <param name="nextInput">Gives the steps that it reads.</param>
    /// <param name="nextRegion">Gives the part that a tile repeats.</param>
    /// <param name="space">Its <see cref="LayerFilter.BlendSpace"/>.</param>
    /// <param name="region">Its <see cref="LayerFilter.Region"/>.</param>
    /// <param name="area">Where lamps are.</param>
    public static LayerFilter CreateRare(Func<double> next, RareStep kind, Func<LayerFilter> nextInput, Func<RectF64> nextRegion, BlendSpace? space, RectF64? region, RectF64 area)
    {
        switch (kind)
        {
            case RareStep.Morphology:
                return new MorphologyFilter(new(next() * 4 - 0.5, next() * 4 - 0.5)) { Input = nextInput(), BlendSpace = space, Region = region, IsDilation = next() < 0.5 };
            case RareStep.Convolution:
                var (columns, rows) = (1 + (int)(next() * 5), 1 + (int)(next() * 4));
                var kernel = new double[columns * rows];
                foreach (ref var factor in kernel.AsSpan())
                {
                    factor = next() - 0.15;
                }
                kernel[(int)(next() * kernel.Length)] += 1; // So that the sum of all is not much smaller than the largest one
                return new ConvolutionFilter(columns, rows, kernel)
                {
                    Input = nextInput(), BlendSpace = space, Region = region, Edges = (ImageTile)(int)(next() * 4), PreservesAlpha = next() < 0.5, Bias = next() < 0.5 ? 0 : next() * 0.3 - 0.15,
                    Target = next() < 0.5 ? null : new((int)(next() * columns), (int)(next() * rows)), Divisor = next() < 0.7 ? 0 : 1 + kernel.Length * 0.4,
                };
            case RareStep.Tile:
                return new TileFilter { Input = next() < 0.2 ? nextInput() : new CropFilter(nextRegion()) { Input = nextInput() }, BlendSpace = space, Region = region };
            case RareStep.Displacement:
                return new DisplacementFilter(nextInput(), next() < 0.05 ? 0 : next() * 12 - 6) { Input = nextInput(), BlendSpace = space, Region = region, ChannelX = NextChannel(), ChannelY = NextChannel() };
            case RareStep.Noise:
                return new NoiseFilter(new(NextFrequency(), NextFrequency()))
                {
                    BlendSpace = space, Region = region, OctaveCount = (int)(next() * 5), Seed = (int)(next() * 2000) - 1000, IsFractal = next() < 0.5, IsStitched = next() < 0.5,
                };
            case RareStep.DiffuseLight:
                return new DiffuseLightFilter(NextLight()) { Input = nextInput(), BlendSpace = space, Region = region, Color = NextColor(next), SurfaceScale = next() * 6 - 2, Strength = 0.5 + next() };
            default:
                return new SpecularLightFilter(NextLight()) { Input = nextInput(), BlendSpace = space, Region = region, Color = NextColor(next), SurfaceScale = next() * 6 - 2, Strength = 0.5 + next(), Exponent = 1 + next() * 9 };
        }

        ColorChannel NextChannel() => (ColorChannel)(int)(next() * 4);

        double NextFrequency() => next() < 0.1 ? 0 : Math.Exp(next() * 4 - 5);

        PointF64 NextPlace() => new(area.Left + (next() * 1.4 - 0.2) * area.Width, area.Top + (next() * 1.4 - 0.2) * area.Height);

        LightSource NextLight() => (int)(next() * 4) switch
        {
            0 => LightSource.CreateDistant(next() * 360, next() * 90),
            1 => LightSource.CreatePoint(NextPlace(), 10 + next() * 80),
            2 => LightSource.CreateSpot(NextPlace(), 20 + next() * 80, NextPlace(), 0, 1 + next() * 6),
            _ => LightSource.CreateSpot(NextPlace(), 20 + next() * 80, NextPlace(), 0, 1 + next() * 3, 15 + next() * 60),
        };
    }

    private static Color NextColor(Func<double> next) => Color.FromEncodedSrgb(next(), next(), next(), 0.3 + 0.7 * next());

    /// <summary>Creates a graph with each kind of step, whose region, offset, color and mix can change.</summary>
    /// <param name="offset">Gets a step that others read.</param>
    /// <param name="flood">Gets a step with a region.</param>
    /// <param name="mix">Gets the step before the last one.</param>
    public static LayerFilter CreateAllSteps(out OffsetFilter offset, out FloodFilter flood, out ArithmeticFilter mix)
    {
        var curves = new ColorCurveFilter { Red = ColorCurve.CreateTable(1, 0.4, 0), Blue = ColorCurve.CreatePower(1, 1.5, 0), Alpha = ColorCurve.CreateSteps(0, 0.5, 1) };
        offset = new(new(4, 3)) { Input = new BlurFilter(5) { Input = curves, Edges = ImageTile.Mirror, Region = new(5, 5, 200, 110) } };
        flood = new(Colors.Gold) { Region = new(10, 10, 90, 80) };
        mix = new(0.2, 0.7, 0.3, 0, below: offset) { Input = new BlendFilter(BlendMode.SourceIn, below: offset) { Input = flood }, BlendSpace = BlendSpace.EncodedSrgb };
        var noise = new TileFilter { Input = new NoiseFilter(new(0.05, 0.08)) { OctaveCount = 2, IsStitched = true, Region = new(0, 0, 60, 40) } };
        var waves = new DisplacementFilter(noise, 6) { Input = new MorphologyFilter(new(2, 1)) { IsDilation = true }, ChannelX = ColorChannel.Red, ChannelY = ColorChannel.Green };
        var sharp = new ConvolutionFilter(3, 3, 0, -1, 0, -1, 5, -1, 0, -1, 0) { Input = waves, PreservesAlpha = true };
        var light = new DiffuseLightFilter(LightSource.CreateSpot(new(20, 10), 60, new(80, 60), 0, 2, 60)) { SurfaceScale = 3 };
        var shine = new SpecularLightFilter(LightSource.CreateDistant(225, 40)) { Exponent = 12, SurfaceScale = 4 };
        return new MergeFilter(
            new BlendFilter(BlendMode.Multiply, below: mix), new DropShadowFilter(new(2, 2), 4, Colors.Black) { Input = new CropFilter(new(20, 20, 140, 90)) },
            new BlendFilter(BlendMode.Multiply, below: light) { Input = sharp }, new BlendFilter(BlendMode.SourceAtop, below: LayerFilter.Source) { Input = shine }, mix);
    }

    /// <summary>Creates a chain of steps, or a graph with all kinds of them, which is as frequent.</summary>
    /// <param name="next">Gives numbers from 0 to 1.</param>
    /// <param name="maxSteps">The most steps. There is at least one.</param>
    /// <param name="maxBlur">The most that a step blurs, or 0 for no blurs.</param>
    /// <param name="maxOffset">How far a picture can move.</param>
    /// <param name="area">Where the regions are.</param>
    /// <param name="scale">How many pixels a unit of the layer has.</param>
    public static LayerFilter CreateAny(Func<double> next, int maxSteps, double maxBlur, double maxOffset, RectF64 area, SizeF64 scale)
        => next() < 0.5 ? Create(next, maxSteps, maxBlur, maxOffset) : CreateGraph(next, maxSteps, maxBlur, maxOffset, area, scale);

    // The ones that do not make a small error large.
    private static readonly BlendMode[] s_modes =
    [
        BlendMode.SourceOver, BlendMode.Clear, BlendMode.Source, BlendMode.Destination, BlendMode.DestinationOver, BlendMode.SourceIn, BlendMode.DestinationIn, BlendMode.SourceOut,
        BlendMode.DestinationOut, BlendMode.SourceAtop, BlendMode.DestinationAtop, BlendMode.Xor, BlendMode.Plus, BlendMode.Multiply, BlendMode.Screen, BlendMode.Darken,
        BlendMode.Lighten, BlendMode.Difference, BlendMode.Exclusion,
    ];

    // Often the same length in both directions, and sometimes none
    private static SizeF64 NextBlur(Func<double> next, double maxBlur)
    {
        var (width, height) = (NextLength(), NextLength());
        return next() < 0.6 ? new(width, width) : new(width, height);

        double NextLength() => maxBlur == 0 || next() < 0.15 ? 0 : Math.Exp(next() * Math.Log(maxBlur + 1)) - 0.5;
    }

    private static ColorMatrix NextMatrix(Func<double> next)
    {
        return (int)(next() * 9) switch
        {
            0 => ColorMatrix.CreateBrightness(0.5 + next() * 0.8),
            1 => ColorMatrix.CreateContrast(0.4 + next()),
            2 => ColorMatrix.CreateHueRotationDegrees(next() * 360),
            3 => ColorMatrix.CreateSaturation(next() * 2),
            4 => ColorMatrix.CreateSepia(next()),
            5 => ColorMatrix.CreateInversion(next()),
            6 => ColorMatrix.CreateOpacity(0.5 + next() * 0.5),
            7 => new(new(0.8f, 0.1f, 0, 0.1f), new(0.1f, 0.7f, 0.1f, 0), new(0, 0.2f, 0.8f, 0), new(0.1f, 0.2f, 0, 0.7f), new(0.05f, 0, 0.1f, 0)), // It reads the alpha, and makes one
            _ => new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, new(0, 0, 0, 0.8f), new(0, 0.05f, 0.1f, (float)next() * 0.2f)), // It gives a color to what is empty
        };
    }
}
