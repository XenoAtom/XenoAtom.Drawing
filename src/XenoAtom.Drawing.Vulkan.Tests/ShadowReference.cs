namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The blur of a rounded rectangle as a numeric integral, with <see cref="double"/>.</summary>
internal static class ShadowReference
{
    /// <summary>Gets what throws a shadow, or the hole of an inner one: the radii of "Corner Shaping" in CSS Backgrounds and Borders 3.</summary>
    public static RoundedRectF64 GetSource(in RoundedRectF64 shape, in Shadow shadow)
    {
        var spread = shadow.Spread;
        if (shadow.IsInner || spread <= 0)
        {
            return shape.Inflate(shadow.IsInner ? -spread : spread).Offset(shadow.Offset);
        }
        var size = shape.Rect.Size;
        return new RoundedRectF64(shape.Rect.Inflate(spread), GetRadius(shape.TopLeftRadius), GetRadius(shape.TopRightRadius), GetRadius(shape.BottomRightRadius), GetRadius(shape.BottomLeftRadius))
            .Offset(shadow.Offset);

        SizeF64 GetRadius(SizeF64 radius)
        {
            var coverage = 2 * Math.Min(radius.Width / size.Width, radius.Height / size.Height);
            return new(GetLength(radius.Width), GetLength(radius.Height));

            double GetLength(double length) => length > spread || coverage > 1
                ? length + spread
                : length + spread * (1 - Math.Pow(1 - length / spread, 3) * (1 - Math.Pow(coverage, 3)));
        }
    }

    /// <summary>Gets how much a pixel has of a shadow, from 0 to 1: the average of four points in it.</summary>
    /// <param name="source">What throws the shadow.</param>
    /// <param name="deviation">The standard deviation of the blur, in the space of the source.</param>
    /// <param name="toShape">Moves pixels to this space.</param>
    /// <param name="x">The pixel.</param>
    /// <param name="y"><inheritdoc cref="GetShare(in RoundedRectF64, double, in Matrix3x2F64, int, int)" path="/param[@name='x']"/></param>
    public static double GetShare(in RoundedRectF64 source, double deviation, in Matrix3x2F64 toShape, int x, int y)
    {
        const double place = 0.28867513459481287; // The places of Gauss and Legendre, which are exact for a cubic function
        var sum = 0.0;
        for (var i = 0; i < 4; i++)
        {
            sum += GetShare(source, deviation, toShape.Transform(new PointF64(x + 0.5 + (i % 2 == 0 ? -place : place), y + 0.5 + (i < 2 ? -place : place))));
        }
        return sum / 4;
    }

    private static double GetShare(in RoundedRectF64 source, double deviation, PointF64 point)
    {
        const int steps = 40;
        var rect = source.Rect;

        // Between these rows, the width of the shape changes smoothly.
        Span<double> ends =
        [
            rect.Top, rect.Top + source.TopLeftRadius.Height, rect.Top + source.TopRightRadius.Height, rect.Bottom - source.BottomLeftRadius.Height,
            rect.Bottom - source.BottomRightRadius.Height, rect.Bottom,
        ];
        ends.Sort();
        var sum = 0.0;
        for (var i = 1; i < ends.Length; i++)
        {
            var (from, to) = (Math.Max(ends[i - 1], point.Y - 7 * deviation), Math.Min(ends[i], point.Y + 7 * deviation));
            for (var step = 0; step < steps && from < to; step++)
            {
                // More rows at both ends, where a round corner begins with a vertical tangent.
                var t = (step + 0.5) / steps;
                var row = from + (to - from) * t * t * (3 - 2 * t);
                var (left, right) = GetRow(source, row);
                var distance = (row - point.Y) / deviation;
                sum += (to - from) * 6 * t * (1 - t) / steps * Math.Exp(-0.5 * distance * distance) * (GetNormal((right - point.X) / deviation) - GetNormal((left - point.X) / deviation));
            }
        }
        return sum / (deviation * Math.Sqrt(Math.Tau));
    }

    private static (double Left, double Right) GetRow(in RoundedRectF64 source, double y)
    {
        var rect = source.Rect;
        return (rect.Left + Math.Max(GetCut(source.TopLeftRadius, y - rect.Top), GetCut(source.BottomLeftRadius, rect.Bottom - y)),
            rect.Right - Math.Max(GetCut(source.TopRightRadius, y - rect.Top), GetCut(source.BottomRightRadius, rect.Bottom - y)));

        static double GetCut(SizeF64 radius, double distance)
        {
            if (distance >= radius.Height)
            {
                return 0;
            }
            var height = 1 - distance / radius.Height;
            return radius.Width * (1 - Math.Sqrt(Math.Max(1 - height * height, 0)));
        }
    }

    // The share of a normal distribution below a value, with an error of 1e-7: the function erfcc of Numerical Recipes.
    private static double GetNormal(double value)
    {
        var x = Math.Abs(value) / Math.Sqrt(2);
        var t = 1 / (1 + 0.5 * x);
        var rest = 0.5 * t * Math.Exp(-x * x - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807
            + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277)))))))));
        return value < 0 ? rest : 1 - rest;
    }
}
