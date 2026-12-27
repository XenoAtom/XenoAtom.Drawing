// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>A place or a direction in pixels. Z points to the viewer.</summary>
public readonly record struct Vector3D(double X, double Y, double Z)
{
    public static Vector3D operator +(Vector3D left, Vector3D right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    public static Vector3D operator -(Vector3D left, Vector3D right) => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    public static double Dot(Vector3D left, Vector3D right) => left.X * right.X + left.Y * right.Y + left.Z * right.Z;

    /// <summary>Returns the same direction with a length of 1, or 0 for no direction.</summary>
    public Vector3D Normalize()
    {
        var length = Math.Sqrt(Dot(this, this));
        return length > 0 ? new(X / length, Y / length, Z / length) : default;
    }
}

/// <summary>
/// <c>feDiffuseLighting</c> and <c>feSpecularLighting</c>, after sections 9.10 and 9.19 of Filter Effects Level 1. The alpha of the pixels is the height of a
/// surface.
/// </summary>
/// <param name="Position">Where the light is, in the units of the filter. For a distant one, the direction to it.</param>
/// <param name="IsDistant">Whether it is <c>feDistantLight</c>.</param>
/// <param name="Target">Where the axis of a <c>feSpotLight</c> points to.</param>
/// <param name="Exponent">How fast the light of a <c>feSpotLight</c> gets weaker beside its axis.</param>
/// <param name="ConeDegrees">The largest angle beside the axis that has light.</param>
public sealed record LightReference(Vector3D Position, bool IsDistant = false, Vector3D? Target = null, double Exponent = 1, double? ConeDegrees = null)
{
    /// <summary>Gets how many pixels a unit of the filter has.</summary>
    public SizeF64 PixelsPerUnit { get; init; } = new(1, 1);

    /// <summary>Gets the place of the origin of the filter, in pixels.</summary>
    public PointF64 Origin { get; init; }

    /// <summary>
    /// Gets how much larger than at the edge of a cone the cosine is where the light has all its strength. The specification has a hard edge, and browsers a soft one
    /// of 0.016.
    /// </summary>
    public double EdgeOfCone { get; init; }

    /// <summary>Creates a <c>feDistantLight</c>.</summary>
    public static LightReference CreateDistant(double azimuthDegrees, double elevationDegrees)
    {
        var ((sinX, cosX), (sinZ, cosZ)) = (Math.SinCos(azimuthDegrees * Math.PI / 180), Math.SinCos(elevationDegrees * Math.PI / 180));
        return new(new(cosX * cosZ, sinX * cosZ, sinZ), IsDistant: true);
    }

    /// <summary>Gets the color of a pixel with <c>feDiffuseLighting</c>, which is opaque.</summary>
    /// <param name="source">The pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="area">The pixels that the step can see.</param>
    /// <param name="color">The color of the light, which is opaque.</param>
    /// <param name="surfaceScale">The height of an opaque pixel.</param>
    /// <param name="strength">The constant of the formula.</param>
    public Vector4D ApplyDiffuse(FilterPixels source, int x, int y, Rect32 area, Vector4D color, double surfaceScale, double strength)
    {
        var (direction, share) = GetLight(x, y, surfaceScale * source[x, y].W);
        var light = strength * Math.Max(Vector3D.Dot(GetNormal(source, x, y, area, surfaceScale, PixelsPerUnit), direction), 0) * share;
        return new(color.X * light, color.Y * light, color.Z * light, 1);
    }

    /// <summary>Gets the color of a pixel with <c>feSpecularLighting</c>. Its alpha is the largest of its numbers.</summary>
    /// <param name="source"><inheritdoc cref="ApplyDiffuse" path="/param[@name='source']"/></param>
    /// <param name="x"><inheritdoc cref="ApplyDiffuse" path="/param[@name='x']"/></param>
    /// <param name="y"><inheritdoc cref="ApplyDiffuse" path="/param[@name='y']"/></param>
    /// <param name="area"><inheritdoc cref="ApplyDiffuse" path="/param[@name='area']"/></param>
    /// <param name="color"><inheritdoc cref="ApplyDiffuse" path="/param[@name='color']"/></param>
    /// <param name="surfaceScale"><inheritdoc cref="ApplyDiffuse" path="/param[@name='surfaceScale']"/></param>
    /// <param name="strength"><inheritdoc cref="ApplyDiffuse" path="/param[@name='strength']"/></param>
    /// <param name="exponent">How small a highlight is.</param>
    public Vector4D ApplySpecular(FilterPixels source, int x, int y, Rect32 area, Vector4D color, double surfaceScale, double strength, double exponent)
    {
        var (direction, share) = GetLight(x, y, surfaceScale * source[x, y].W);
        var half = (direction + new Vector3D(0, 0, 1)).Normalize();
        var light = strength * Math.Pow(Math.Max(Vector3D.Dot(GetNormal(source, x, y, area, surfaceScale, PixelsPerUnit), half), 0), exponent) * share;
        return new(color.X * light, color.Y * light, color.Z * light, Math.Max(color.X, Math.Max(color.Y, color.Z)) * light);
    }

    /// <summary>Gets the direction in which the surface points at a pixel.</summary>
    public static Vector3D GetNormal(FilterPixels source, int x, int y, Rect32 area, double surfaceScale) => GetNormal(source, x, y, area, surfaceScale, new(1, 1));

    private static Vector3D GetNormal(FilterPixels source, int x, int y, Rect32 area, double surfaceScale, SizeF64 pixelsPerUnit)
    {
        var (slopeX, slopeY) = GetSlope(source, x, y, area);
        return new Vector3D(-surfaceScale * slopeX * pixelsPerUnit.Width, -surfaceScale * slopeY * pixelsPerUnit.Height, 1).Normalize();
    }

    /// <summary>
    /// Gets how much the alpha changes from left to right and from top to bottom. The specification has a table with nine kernels, for the middle, the edges
    /// and the corners. All of them are twice the difference of two columns or rows, divided by their distance and by the sum of the weights.
    /// </summary>
    public static (double X, double Y) GetSlope(FilterPixels source, int x, int y, Rect32 area)
    {
        var (left, right) = (Math.Max(x - 1, area.Left), Math.Min(x + 1, area.Right - 1));
        var (top, bottom) = (Math.Max(y - 1, area.Top), Math.Min(y + 1, area.Bottom - 1));
        var (sumX, weightX, sumY, weightY) = (0.0, 0, 0.0, 0);
        for (var row = top; row <= bottom; row++)
        {
            var weight = row == y ? 2 : 1;
            (sumX, weightX) = (sumX + weight * (source[right, row].W - source[left, row].W), weightX + weight);
        }
        for (var column = left; column <= right; column++)
        {
            var weight = column == x ? 2 : 1;
            (sumY, weightY) = (sumY + weight * (source[column, bottom].W - source[column, top].W), weightY + weight);
        }
        return (right > left ? 2 * sumX / (weightX * (right - left)) : 0, bottom > top ? 2 * sumY / (weightY * (bottom - top)) : 0);
    }

    // The direction from the middle of a pixel to the light, and how much of it arrives.
    private (Vector3D Direction, double Share) GetLight(int x, int y, double height)
    {
        if (IsDistant)
        {
            return (Position, 1);
        }
        var direction = (Position - new Vector3D((x + 0.5 - Origin.X) / PixelsPerUnit.Width, (y + 0.5 - Origin.Y) / PixelsPerUnit.Height, height)).Normalize();
        if (Target is not { } target)
        {
            return (direction, 1);
        }
        var share = -Vector3D.Dot(direction, (target - Position).Normalize());
        var insideOfCone = ConeDegrees is { } cone ? share - Math.Cos(Math.Abs(cone) * Math.PI / 180) : 1;
        return (direction, share <= 0 || insideOfCone < 0 ? 0 : Math.Pow(share, Exponent) * (insideOfCone < EdgeOfCone ? insideOfCone / EdgeOfCone : 1));
    }
}
