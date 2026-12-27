using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>The colors of a gradient in the most obvious way, with <see cref="double"/>.</summary>
public static class GradientReference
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
        var color = GetColorAt(gradient, place);
        return new((float)(color.X * color.W), (float)(color.Y * color.W), (float)(color.Z * color.W), (float)color.W);
    }

    /// <summary>Gets the exact color of a gradient.</summary>
    /// <param name="gradient">The gradient. Its spread and its geometry do not count.</param>
    /// <param name="place">Where to look: 0 is the start, 1 the end.</param>
    /// <returns>The linear light, not multiplied by the alpha, and the alpha.</returns>
    public static Vector4D GetColorAt(Gradient gradient, double place)
    {
        var stops = gradient.Stops;
        var next = 0;
        while (next < stops.Length && (float)stops[next].Offset <= place)
        {
            next++;
        }

        // Before the first and after the last color, the gradient goes on with this color alone. What is missing in it is 0 there.
        if (next == 0 || next == stops.Length)
        {
            var alone = GetComponents(stops[next == 0 ? 0 : ^1]);
            var own = ColorSpaceReference.ToLight(alone.Space, alone.First ?? 0, alone.Second ?? 0, alone.Third ?? 0);
            return Fit(own[0], own[1], own[2], alone.Alpha ?? 0);
        }

        var (from, to) = (stops[next - 1], stops[next]);
        double start = (float)from.Offset, end = (float)to.Offset;
        var share = (place - start) / (end - start);
        if (from.MiddleOffset is { } middle)
        {
            var half = Math.Clamp((middle - from.Offset) / (to.Offset - from.Offset), 0, 1);
            share = half == 0 ? 1 : half == 1 ? 0 : Math.Pow(share, Math.Log(0.5) / Math.Log(half));
        }
        var color = ColorSpaceReference.Mix(GetComponents(from), GetComponents(to), share, gradient.Interpolation, gradient.HueDirection, gradient.IsAlphaSeparate);
        var light = ColorSpaceReference.ToLight(gradient.Interpolation, color[0] ?? 0, color[1] ?? 0, color[2] ?? 0);
        return Fit(light[0], light[1], light[2], color[3] ?? 0);

        Vector4D Fit(double r, double g, double b, double alpha)
        {
            if (gradient.Gamut is not { } gamut)
            {
                return new(r, g, b, alpha);
            }
            var fitted = Color.FromLinear(r, g, b).FitTo(gamut);
            return new(fitted.R, fitted.G, fitted.B, alpha);
        }

        static ColorComponents GetComponents(in GradientStop stop)
            => stop.Components ?? new ColorComponents(ColorSpace.Linear, stop.Color.R, stop.Color.G, stop.Color.B, stop.Color.A);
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
                // How far the point is from the start, in the direction to the end
                var turn = sweep.EndAngle - sweep.StartAngle;
                var angle = (Math.Atan2(point.Y - sweep.Center.Y, point.X - sweep.Center.X) - sweep.StartAngle) * Math.Sign(turn);
                return (angle - Math.Floor(angle / Math.Tau) * Math.Tau) / Math.Abs(turn);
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
