using System.Numerics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The colors of a gradient in the most obvious way, with <see cref="double"/>.</summary>
internal static class GradientReference
{
    /// <summary>Gets the color at a point in the space of the gradient, multiplied by its alpha.</summary>
    public static Vector4 GetColor(Gradient gradient, PointF64 point)
    {
        var place = GetPlace(gradient, point);
        if (double.IsNaN(place))
        {
            return default;
        }
        var part = place - Math.Floor(place);
        place = gradient.Spread switch
        {
            GradientSpread.Repeat => part == 0 && place > 0 ? 1 : part,
            GradientSpread.Reflect => Math.Floor(place) % 2 == 0 ? part : 1 - part,
            _ => place,
        };
        var stops = gradient.Stops;
        var next = 0;
        while (next < stops.Length && stops[next].Offset <= place)
        {
            next++;
        }
        if (next == 0 || next == stops.Length)
        {
            return stops[next == 0 ? 0 : ^1].Color.ToPremultiplied();
        }
        var (from, to) = (stops[next - 1], stops[next]);
        return Color.Lerp(from.Color, to.Color, (float)((place - from.Offset) / (to.Offset - from.Offset)), gradient.Interpolation).ToPremultiplied();
    }

    // NaN is a place without a color.
    private static double GetPlace(Gradient gradient, PointF64 point)
    {
        switch (gradient)
        {
            case LinearGradient linear:
                var way = linear.End - linear.Start;
                return SizeF64.Dot(point - linear.Start, way) / way.LengthSquared;
            case SweepGradient sweep:
                var angle = Math.Atan2(point.Y - sweep.Center.Y, point.X - sweep.Center.X);
                return ((angle < 0 ? angle + Math.Tau : angle) - sweep.StartAngle) / (sweep.EndAngle - sweep.StartAngle);
            case RadialGradient radial:
                // The largest t with a circle around start + way * t that goes through the point, and has a radius that is not negative.
                var (toPoint, growth) = (point - radial.StartCenter, radial.EndRadius - radial.StartRadius);
                way = radial.EndCenter - radial.StartCenter;
                double a = way.LengthSquared - growth * growth, b = SizeF64.Dot(toPoint, way) + radial.StartRadius * growth, c = toPoint.LengthSquared - radial.StartRadius * radial.StartRadius;
                if (Math.Abs(a) < 1e-9 * way.LengthSquared)
                {
                    // The circles touch each other. All of them go through that point, and none through another one of the line across it.
                    return b != 0 ? Accept(c / (2 * b)) : c != 0 ? double.NaN : growth > 0 ? 1 : -radial.StartRadius / growth;
                }
                var root = Math.Sqrt(b * b - a * c);
                double first = Accept((b + root) / a), second = Accept((b - root) / a);
                return double.IsNaN(first) ? second : double.IsNaN(second) ? first : Math.Max(first, second);

                double Accept(double place) => double.IsFinite(place) && radial.StartRadius + growth * place >= 0 ? place : double.NaN;
            default:
                throw new NotSupportedException();
        }
    }
}
