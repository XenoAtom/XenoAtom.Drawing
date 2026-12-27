// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>Draws the graph of a <see cref="LayerFilter"/> step by step with <see cref="FilterReference"/>: slow, and in <see cref="double"/>.</summary>
/// <param name="source">What the layer has drawn, in the numbers of the frame. It needs as much room around what can be seen as the filter reaches.</param>
/// <param name="space">The numbers of the frame.</param>
/// <param name="scale">How many pixels a unit of the layer has.</param>
/// <param name="isArea">Whether the picture is the area of a backdrop. Each step ends there, and a blur sees its edges.</param>
public sealed class GraphReference(FilterPixels source, BlendSpace space, SizeF64 scale, bool isArea = false)
{
    // Of a place between two pixels, a renderer knows 8 bits.
    private const double PlacesPerPixel = 256;

    // The results of the steps. Several ones can read the same one.
    private readonly Dictionary<LayerFilter, StepResult> _results = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the place of the origin of the layer in the picture, in pixels. A <see cref="LayerFilter.Region"/>, a noise and a light depend on it.</summary>
    public PointF64 Origin { get; init; }

    /// <summary>Gets the picture after the last step, in the numbers of the frame.</summary>
    /// <param name="filter">The last step.</param>
    public FilterPixels Apply(LayerFilter filter) => Convert(GetResult(filter), space);

    /// <summary>Changes a color as <see cref="ColorMatrixFilter"/> does.</summary>
    /// <remarks>
    /// This is <see cref="FilterReference.ApplyMatrix"/>, except for colors whose alpha is below one step of 8 bits. They count in proportion, or a matrix that
    /// makes an alpha of the color would show a pixel that nobody could see before.
    /// </remarks>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="matrix">The matrix.</param>
    public static Vector4D ApplyMatrix(Vector4D color, in ColorMatrix matrix)
    {
        Vector4D light = color.W > 0 ? new(color.X / color.W, color.Y / color.W, color.Z / color.W, color.W) : default;
        var share = Math.Min(color.W * 255, 1);
        Vector4D visible = new(light.X * share, light.Y * share, light.Z * share, light.W);
        var constants = matrix.Constants;
        var alpha = GetNumber(visible, matrix.Alpha, constants.W);
        light = constants.W > 0 ? visible : light;
        return new(GetNumber(light, matrix.Red, constants.X) * alpha, GetNumber(light, matrix.Green, constants.Y) * alpha, GetNumber(light, matrix.Blue, constants.Z) * alpha, alpha);

        static double GetNumber(Vector4D color, Vector4 row, double constant)
            => Math.Clamp(color.X * row.X + color.Y * row.Y + color.Z * row.Z + color.W * row.W + constant, 0, 1);
    }

    private StepResult GetResult(LayerFilter step)
    {
        if (_results.TryGetValue(step, out var result))
        {
            return result;
        }
        result = Compute(step);
        if (step.Region is { } region)
        {
            var pixels = GetPixels(region);
            result = Settle(result);
            result = result with { Pixels = Cut(result.Pixels, pixels), Area = isArea ? Rect32.Intersect(pixels, source.Area) : pixels };
        }
        result = isArea ? result with { Area = result.Area ?? source.Area } : result;
        _results.Add(step, result);
        return result;
    }

    private StepResult Compute(LayerFilter step)
    {
        var spaceOfStep = step.BlendSpace ?? space;
        switch (step)
        {
            case CropFilter crop:
                return GetResult(crop.Input);
            case BlurFilter blur:
                var input = GetResult(blur.Input);
                if (blur.Edges == ImageTile.None || input.Area is not { } area)
                {
                    var moved = input.Space == spaceOfStep ? input : new(Convert(input, spaceOfStep), spaceOfStep); // A picture can be blurred before it moves
                    return moved with { Pixels = Blur(moved.Pixels, blur.Blur, ImageTile.None, moved.Pixels.Area), Area = null };
                }
                var blurred = Blur(Convert(input, spaceOfStep), blur.Blur, blur.Edges, area);
                return new(blur.Region is null ? Cut(blurred, area) : blurred, spaceOfStep) { Area = area };
            case ColorMatrixFilter filter:
                input = GetResult(filter.Input);
                return new(Convert(input, spaceOfStep).Change(color => ApplyMatrix(color, filter.Matrix)), spaceOfStep) { Area = input.Area };
            case ColorCurveFilter curves:
                input = GetResult(curves.Input);
                return new(Convert(input, spaceOfStep).Change(color => ApplyCurves(color, curves)), spaceOfStep) { Area = input.Area };
            case DropShadowFilter shadow:
                input = GetResult(shadow.Input);
                var (above, tint) = (Convert(input, spaceOfStep), GetColor(shadow.Color, spaceOfStep));
                var (x, y) = (input.ShiftX + Round(shadow.Offset.Width * scale.Width), input.ShiftY + Round(shadow.Offset.Height * scale.Height));

                // The blur also reaches what is beside the picture, and the shadow can move from there into it.
                var (moreX, moreY) = ((int)Math.Ceiling(Math.Abs(x)) + 1, (int)Math.Ceiling(Math.Abs(y)) + 1);
                var larger = new FilterPixels(above.Width + 2 * moreX, above.Height + 2 * moreY, (column, row) => input.Pixels[column - moreX, row - moreY]);
                var below = Blur(larger, shadow.Blur, ImageTile.None, larger.Area);
                return new(new(above.Width, above.Height, (column, row) =>
                    ReferenceBlender.Blend(above[column, row], tint * GetColor(below, column - x + moreX, row - y + moreY).W, BlendMode.SourceOver)), spaceOfStep);
            case OffsetFilter offset:
                input = GetResult(offset.Input);
                return input with { ShiftX = input.ShiftX + Round(offset.Offset.Width * scale.Width), ShiftY = input.ShiftY + Round(offset.Offset.Height * scale.Height), Area = null };
            case FloodFilter flood:
                var fill = GetColor(flood.Color, spaceOfStep);
                return new(new(source.Width, source.Height, (_, _) => fill), spaceOfStep);
            case MergeFilter merge:
                var merged = new FilterPixels(source.Width, source.Height, (_, _) => default);
                foreach (var next in merge.Inputs)
                {
                    merged = Mix(merged, Convert(GetResult(next), spaceOfStep), (lower, upper) => ReferenceBlender.Blend(upper, lower, BlendMode.SourceOver));
                }
                return new(merged, spaceOfStep) { Area = merge.Inputs.Length == 1 ? GetResult(merge.Inputs[0]).Area : null };
            case BlendFilter blend:
                return new(Mix(Convert(GetResult(blend.Below), spaceOfStep), Convert(GetResult(blend.Input), spaceOfStep), (lower, upper) =>
                {
                    var color = ReferenceBlender.Blend(upper, lower, blend.Mode);
                    return blend.Mode >= BlendMode.Plus ? FilterReference.Cut(color) : color;
                }), spaceOfStep);
            case ArithmeticFilter mix:
                return new(Mix(Convert(GetResult(mix.Below), spaceOfStep), Convert(GetResult(mix.Input), spaceOfStep),
                    (lower, upper) => FilterReference.Cut(FilterReference.ApplyArithmetic(upper, lower, mix.K1, mix.K2, mix.K3, mix.K4))), spaceOfStep);
            case MorphologyFilter or ConvolutionFilter or TileFilter or DisplacementFilter or NoiseFilter or DiffuseLightFilter or SpecularLightFilter:
                return ComputeWithNeighbors(step, spaceOfStep);
            default:
                return new(source, space);
        }

        static double Round(double offset) => Math.Round(offset * PlacesPerPixel) / PlacesPerPixel;
    }

    // The steps that read the pixels around each one, or make a picture of their own.
    private StepResult ComputeWithNeighbors(LayerFilter step, BlendSpace spaceOfStep)
    {
        switch (step)
        {
            case MorphologyFilter morphology:
                var input = GetResult(morphology.Input);
                var (radiusX, radiusY) = (GetRadius(morphology.Radius.Width * scale.Width), GetRadius(morphology.Radius.Height * scale.Height));
                if (radiusX == 0 && radiusY == 0)
                {
                    return input with { Area = null };
                }
                var pixels = Convert(input, spaceOfStep);
                return new(Create((x, y) => FilterReference.ApplyMorphology(pixels, x, y, radiusX, radiusY, isErosion: !morphology.IsDilation)), spaceOfStep);
            case ConvolutionFilter convolution:
                input = GetResult(convolution.Input);
                pixels = Convert(input, spaceOfStep);
                pixels = convolution.PreservesAlpha ? pixels.Change(GetVisible) : pixels;
                var kernel = new double[convolution.Rows, convolution.Columns];
                var sum = 0.0;
                for (var i = 0; i < kernel.Length; i++)
                {
                    sum += kernel[i / convolution.Columns, i % convolution.Columns] = convolution.Kernel[i];
                }
                var (divisor, target) = (convolution.Divisor != 0 ? convolution.Divisor : Math.Abs(sum) > Math.Pow(2, -23) * kernel.Cast<double>().Sum(Math.Abs) ? sum : 1, convolution.Target ?? new(convolution.Columns / 2, convolution.Rows / 2));
                var (edges, area) = input.Area is { } areaOfInput && convolution.Edges != ImageTile.None ? (convolution.Edges, areaOfInput) : (ImageTile.None, pixels.Area);
                var mixed = Create((x, y) => FilterReference.Cut(FilterReference.ApplyConvolution(pixels, x, y, kernel, target, divisor, convolution.Bias, area, edges, convolution.PreservesAlpha)));
                return edges == ImageTile.None ? new(mixed, spaceOfStep) : new(convolution.Region is null ? Cut(mixed, area) : mixed, spaceOfStep) { Area = area };
            case TileFilter tile:
                input = GetResult(tile.Input);
                if (input.Area is not { IsEmpty: false } part)
                {
                    return input with { Area = null };
                }
                pixels = Convert(input, input.Space);
                return new(Create((x, y) => FilterReference.ApplyTile(pixels, x, y, part)), input.Space);
            case DisplacementFilter displacement:
                input = GetResult(displacement.Input);
                if (displacement.Scale == 0)
                {
                    return input with { Area = null };
                }
                pixels = Convert(input, input.Space);
                var map = Convert(GetResult(displacement.Map), spaceOfStep);
                return new(Create((x, y) =>
                {
                    var color = GetVisible(map[x, y]);
                    var light = FilterReference.Cut(color.W > 0 ? new(color.X / color.W, color.Y / color.W, color.Z / color.W, 1) : default) with { W = color.W };
                    return GetColor(pixels, x + RoundUp(GetWay(light, displacement.ChannelX) * scale.Width), y + RoundUp(GetWay(light, displacement.ChannelY) * scale.Height));
                }), input.Space);

                static double RoundUp(double way) => Math.Floor(way * PlacesPerPixel + 0.5) / PlacesPerPixel;

                double GetWay(Vector4D light, ColorChannel channel)
                    => displacement.Scale * (Math.Clamp(channel switch { ColorChannel.Red => light.X, ColorChannel.Green => light.Y, ColorChannel.Blue => light.Z, _ => light.W }, 0, 1) - 0.5);
            case NoiseFilter noise:
                var reference = new NoiseReference(noise.Seed);
                return new(Create((x, y) =>
                {
                    var color = reference.GetColor((x - Origin.X) / scale.Width, (y - Origin.Y) / scale.Height, noise.Frequency, noise.OctaveCount, noise.IsFractal, noise.IsStitched ? noise.Region : null);
                    return new(color.X * color.W, color.Y * color.W, color.Z * color.W, color.W);
                }), spaceOfStep);
            case DiffuseLightFilter diffuse:
                return Light(diffuse.Input, diffuse.Light, diffuse.Color, (light, pixels, x, y, area, color) => light.ApplyDiffuse(pixels, x, y, area, color, diffuse.SurfaceScale, diffuse.Strength));
            case SpecularLightFilter specular:
                return Light(specular.Input, specular.Light, specular.Color, (light, pixels, x, y, area, color) => light.ApplySpecular(pixels, x, y, area, color, specular.SurfaceScale, specular.Strength, specular.Exponent));
            default:
                throw new ArgumentOutOfRangeException(nameof(step));
        }

        FilterPixels Create(Func<int, int, Vector4D> getColor) => new(source.Width, source.Height, getColor);

        // As many whole pixels as fit into it
        static int GetRadius(double radius) => (int)Math.Floor(Math.Max(radius, 0) + 1.0 / 1024);

        StepResult Light(LayerFilter surface, LightSource light, Color color, Func<LightReference, FilterPixels, int, int, Rect32, Vector4D, Vector4D> apply)
        {
            var input = GetResult(surface);
            var (pixels, values, everything) = (Convert(input, input.Space), GetColor(color.WithAlpha(1), spaceOfStep), new Rect32(-source.Width, -source.Height, 2 * source.Width, 2 * source.Height));
            var reference = GetLight(light) with { PixelsPerUnit = scale, Origin = Origin, EdgeOfCone = 0.016 };

            // A pixel beside the area knows nothing of its edges
            return new(Create((x, y) => FilterReference.Cut(apply(reference, pixels, x, y, input.Area is { } area && area.Contains(new Point32(x, y)) ? area : everything, values))), spaceOfStep);
        }
    }

    // The numbers of a light are not public.
    private static LightReference GetLight(LightSource light)
    {
        Span<double> numbers = stackalloc double[LightSource.NumberCount];
        light.CopyTo(numbers);
        var position = new Vector3D(numbers[1], numbers[2], numbers[3]);
        return (LightSourceKind)numbers[0] switch
        {
            LightSourceKind.Distant => LightReference.CreateDistant(numbers[1], numbers[2]),
            LightSourceKind.Point => new(position),
            _ => new(position, IsDistant: false, new Vector3D(numbers[4], numbers[5], numbers[6]), numbers[7], numbers[8]),
        };
    }

    // The whole pixels that a region touches. What is beside one by less than 1/2048 is on it.
    private Rect32 GetPixels(RectF64 region)
    {
        return region.IsEmpty ? default : new RectF64(Get(region.Left, scale.Width, Origin.X), Get(region.Top, scale.Height, Origin.Y), Get(region.Right, scale.Width, Origin.X), Get(region.Bottom, scale.Height, Origin.Y)).RoundOut();

        static double Get(double value, double scale, double origin) => Math.Round((value * scale + origin) * 1024) / 1024;
    }

    private static Vector4D ApplyCurves(Vector4D color, ColorCurveFilter curves)
    {
        // As with a matrix, the color of a pixel that nobody can see counts in proportion if the curves show it.
        return FilterReference.ApplyCurves(curves.Alpha.GetValue(0) > 0 ? GetVisible(color) : color, curves.Red.GetValue, curves.Green.GetValue, curves.Blue.GetValue, curves.Alpha.GetValue);
    }

    // What counts of a color, where a step shows it in other pixels: below one step of 8 bits, a share of it.
    private static Vector4D GetVisible(Vector4D color)
    {
        var share = Math.Min(color.W * 255, 1);
        return new(color.X * share, color.Y * share, color.Z * share, color.W);
    }

    private static Vector4D GetColor(Color color, BlendSpace space)
    {
        var light = color.ToLinear();
        return FilterReference.Convert(new(light.X * light.W, light.Y * light.W, light.Z * light.W, light.W), BlendSpace.Linear, space);
    }

    private static FilterPixels Cut(FilterPixels pixels, Rect32 area) => new(pixels.Width, pixels.Height, (x, y) => area.Contains(new Point32(x, y)) ? pixels[x, y] : default);

    private static FilterPixels Mix(FilterPixels below, FilterPixels above, Func<Vector4D, Vector4D, Vector4D> mix) => new(below.Width, below.Height, (x, y) => mix(below[x, y], above[x, y]));

    // Between two pixels, it is a mix of both.
    private static Vector4D GetColor(FilterPixels pixels, double x, double y)
    {
        var (column, row) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (shareX, shareY) = (x - column, y - row);
        return (pixels[column, row] * (1 - shareX) + pixels[column + 1, row] * shareX) * (1 - shareY)
            + (pixels[column, row + 1] * (1 - shareX) + pixels[column + 1, row + 1] * shareX) * shareY;
    }

    private FilterPixels Blur(FilterPixels pixels, SizeF64 blur, ImageTile edges, Rect32 area)
    {
        // The area can go on beyond the picture, which then needs as many pixels.
        var seen = Rect32.Union(area, pixels.Area);
        var colors = new Vector4[seen.Width * seen.Height];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = (Vector4)pixels[seen.Left + i % seen.Width, seen.Top + i / seen.Width];
        }
        var offset = new Size32(-seen.Left, -seen.Top);
        var result = BlurReference.Blur(colors, seen.Width, area.Offset(offset), pixels.Area.Offset(offset), new(blur.Width / 2 * scale.Width, blur.Height / 2 * scale.Height), edges);
        return new(pixels.Width, pixels.Height, (x, y) => result[y * pixels.Width + x]);
    }

    // Draws a picture at the place to which it has moved.
    private static StepResult Settle(StepResult result) => result.ShiftX == 0 && result.ShiftY == 0 ? result
        : result with { Pixels = new(result.Pixels.Width, result.Pixels.Height, (x, y) => GetColor(result.Pixels, x - result.ShiftX, y - result.ShiftY)), ShiftX = 0, ShiftY = 0 };

    private static FilterPixels Convert(StepResult result, BlendSpace space)
    {
        result = Settle(result);
        return result.Space == space ? result.Pixels : result.Pixels.Change(color => FilterReference.Convert(color, result.Space, space));
    }

    /// <summary>The result of a step. Several offsets in a row are one move, so it is not drawn before another step reads it.</summary>
    private sealed record StepResult(FilterPixels Pixels, BlendSpace Space)
    {
        /// <summary>The area whose edges a blur can see.</summary>
        public Rect32? Area { get; init; }

        public double ShiftX { get; init; }

        public double ShiftY { get; init; }
    }
}
