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

    private (FilterPixels Pixels, BlendSpace Space) GetResult(LayerFilter step)
    {
        var spaceOfStep = step.Space ?? space;
        switch (step)
        {
            case BlurFilter blur:
                return (Blur(Convert(GetResult(blur.Input), spaceOfStep), blur.Blur, isArea ? blur.Edges : ImageTile.None), spaceOfStep);
            case ColorMatrixFilter filter:
                return (Convert(GetResult(filter.Input), spaceOfStep).Change(color => ApplyMatrix(color, filter.Matrix)), spaceOfStep);
            case DropShadowFilter shadow:
                var input = Convert(GetResult(shadow.Input), spaceOfStep);
                var (light, x, y) = (shadow.Color.ToLinear(), Round(shadow.Offset.Width * scale.Width), Round(shadow.Offset.Height * scale.Height));
                Vector4D color = new(Encode(light.X) * light.W, Encode(light.Y) * light.W, Encode(light.Z) * light.W, light.W);

                // The blur also reaches what is beside the picture, and the shadow can move from there into it.
                var (moreX, moreY) = ((int)Math.Ceiling(Math.Abs(x)) + 1, (int)Math.Ceiling(Math.Abs(y)) + 1);
                var blurred = Blur(new(input.Width + 2 * moreX, input.Height + 2 * moreY, (column, row) => input[column - moreX, row - moreY]), shadow.Blur, ImageTile.None);
                return (new(input.Width, input.Height, (column, row) =>
                {
                    var (alpha, above) = (GetAlpha(blurred, column - x + moreX, row - y + moreY), input[column, row]);
                    return above + color * alpha * (1 - above.W);
                }), spaceOfStep);
            default:
                return (source, space);
        }

        double Encode(double value) => spaceOfStep == BlendSpace.EncodedSrgb ? FilterReference.Encode(value) : value;

        static double Round(double offset) => Math.Round(offset * PlacesPerPixel) / PlacesPerPixel;
    }

    // Between two pixels, it is a mix of both.
    private static double GetAlpha(FilterPixels pixels, double x, double y)
    {
        var (column, row) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (shareX, shareY) = (x - column, y - row);
        return (pixels[column, row].W * (1 - shareX) + pixels[column + 1, row].W * shareX) * (1 - shareY)
            + (pixels[column, row + 1].W * (1 - shareX) + pixels[column + 1, row + 1].W * shareX) * shareY;
    }

    private FilterPixels Blur(FilterPixels pixels, SizeF64 blur, ImageTile edges)
    {
        var colors = new Vector4[pixels.Width * pixels.Height];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = (Vector4)pixels[i % pixels.Width, i / pixels.Width];
        }
        var result = BlurReference.Blur(colors, pixels.Width, pixels.Area, pixels.Area, new(blur.Width / 2 * scale.Width, blur.Height / 2 * scale.Height), edges);
        return new(pixels.Width, pixels.Height, (x, y) => result[y * pixels.Width + x]);
    }

    private static FilterPixels Convert((FilterPixels Pixels, BlendSpace Space) result, BlendSpace space)
        => result.Space == space ? result.Pixels : result.Pixels.Change(color => FilterReference.Convert(color, result.Space, space));
}
