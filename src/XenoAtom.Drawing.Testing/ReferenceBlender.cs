using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// The blend modes as the formulas of the W3C in Compositing and Blending Level 1, for colors that are multiplied by their alpha. What the
/// numbers are does not matter here: linear light, or the numbers of sRGB.
/// </summary>
public static class ReferenceBlender
{
    /// <inheritdoc cref="Blend(Vector4D, Vector4D, BlendMode)" />
    public static Vector4 Blend(Vector4 source, Vector4 destination, BlendMode mode) => (Vector4)Blend((Vector4D)source, destination, mode);

    /// <summary>Blends a pixel that the source covers completely.</summary>
    /// <remarks>The formulas are for numbers from 0 to 1. Where others have no meaning, less counts as 0, and more as 1.</remarks>
    /// <param name="source">What is drawn.</param>
    /// <param name="destination">What was there.</param>
    /// <param name="mode">How both are mixed.</param>
    public static Vector4D Blend(Vector4D source, Vector4D destination, BlendMode mode)
    {
        double s = source.W, d = destination.W;
        var (sourcePart, destinationPart) = mode switch
        {
            BlendMode.Clear => (0.0, 0.0),
            BlendMode.Source => (1, 0),
            BlendMode.Destination => (0, 1),
            BlendMode.SourceOver => (1, 1 - s),
            BlendMode.DestinationOver => (1 - d, 1),
            BlendMode.SourceIn => (d, 0),
            BlendMode.DestinationIn => (0, s),
            BlendMode.SourceOut => (1 - d, 0),
            BlendMode.DestinationOut => (0, 1 - s),
            BlendMode.SourceAtop => (d, 1 - s),
            BlendMode.DestinationAtop => (1 - d, s),
            BlendMode.Xor => (1 - d, 1 - s),
            BlendMode.Plus => (1, 1),
            _ => (1 - d, 1 - s),
        };
        var result = source * sourcePart + destination * destinationPart;
        if (mode > BlendMode.Plus && s > 0 && d > 0)
        {
            // The formulas have the colors without their alpha. What both cover gets the mixed color.
            var (red, green, blue) = Mix(GetColor(source), GetColor(destination), mode);
            result += new Vector4D(red, green, blue, 1) * (s * d);
        }
        return result with { W = Math.Min(result.W, 1) };

        static (double Red, double Green, double Blue) GetColor(Vector4D color) => (color.X / color.W, color.Y / color.W, color.Z / color.W);
    }

    private static (double Red, double Green, double Blue) Mix((double Red, double Green, double Blue) source, (double Red, double Green, double Blue) destination, BlendMode mode)
    {
        if (mode is not (BlendMode.Multiply or BlendMode.Screen or BlendMode.Exclusion or BlendMode.Darken or BlendMode.Lighten or BlendMode.Difference))
        {
            (source, destination) = (Limit(source), Limit(destination));
        }
        return mode switch
        {
            BlendMode.Hue => SetLuminosity(SetSaturation(source, GetSaturation(destination)), GetLuminosity(destination)),
            BlendMode.Saturation => SetLuminosity(SetSaturation(destination, GetSaturation(source)), GetLuminosity(destination)),
            BlendMode.Color => SetLuminosity(source, GetLuminosity(destination)),
            BlendMode.Luminosity => SetLuminosity(destination, GetLuminosity(source)),
            _ => (Mix(source.Red, destination.Red, mode), Mix(source.Green, destination.Green, mode), Mix(source.Blue, destination.Blue, mode)),
        };

        static (double Red, double Green, double Blue) Limit((double Red, double Green, double Blue) color)
            => (Math.Clamp(color.Red, 0, 1), Math.Clamp(color.Green, 0, 1), Math.Clamp(color.Blue, 0, 1));
    }

    private static double Mix(double source, double destination, BlendMode mode) => mode switch
    {
        BlendMode.Multiply => source * destination,
        BlendMode.Screen => source + destination - source * destination,
        BlendMode.Overlay => Mix(destination, source, BlendMode.HardLight),
        BlendMode.Darken => Math.Min(source, destination),
        BlendMode.Lighten => Math.Max(source, destination),
        BlendMode.ColorDodge => destination <= 0 ? 0 : source >= 1 ? 1 : Math.Min(1, destination / (1 - source)),
        BlendMode.ColorBurn => destination >= 1 ? 1 : source <= 0 ? 0 : 1 - Math.Min(1, (1 - destination) / source),
        BlendMode.HardLight => source <= 0.5 ? 2 * source * destination : 1 - 2 * (1 - source) * (1 - destination),
        BlendMode.SoftLight => MixSoftLight(source, destination),
        BlendMode.Difference => Math.Abs(source - destination),
        BlendMode.Exclusion => source + destination - 2 * source * destination,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static double MixSoftLight(double source, double destination)
    {
        if (source <= 0.5)
        {
            return destination - (1 - 2 * source) * destination * (1 - destination);
        }
        var light = destination <= 0.25 ? ((16 * destination - 12) * destination + 4) * destination : Math.Sqrt(destination);
        return destination + (2 * source - 1) * (light - destination);
    }

    private static double GetLuminosity((double Red, double Green, double Blue) color) => color.Red * 0.3 + color.Green * 0.59 + color.Blue * 0.11;

    private static double GetSaturation((double Red, double Green, double Blue) color) => GetLargest(color) - GetSmallest(color);

    // Moves the color to a luminosity. What is then outside of 0 to 1 goes towards gray.
    private static (double Red, double Green, double Blue) SetLuminosity((double Red, double Green, double Blue) color, double luminosity)
    {
        color = Move(color, 0, 1, luminosity - GetLuminosity(color));
        double smallest = GetSmallest(color), largest = GetLargest(color);
        if (smallest < 0)
        {
            color = Move(color, luminosity, luminosity / (luminosity - smallest), luminosity);
        }
        if (largest > 1)
        {
            color = Move(color, luminosity, (1 - luminosity) / (largest - luminosity), luminosity);
        }
        return color;
    }

    // The smallest number becomes 0, the largest one the saturation, and the third one stays between them where it was.
    private static (double Red, double Green, double Blue) SetSaturation((double Red, double Green, double Blue) color, double saturation)
    {
        var smallest = GetSmallest(color);
        var range = GetLargest(color) - smallest;
        return range > 0 ? Move(color, smallest, saturation / range, 0) : default;
    }

    private static (double Red, double Green, double Blue) Move((double Red, double Green, double Blue) color, double from, double scale, double to)
        => ((color.Red - from) * scale + to, (color.Green - from) * scale + to, (color.Blue - from) * scale + to);

    private static double GetSmallest((double Red, double Green, double Blue) color) => Math.Min(color.Red, Math.Min(color.Green, color.Blue));

    private static double GetLargest((double Red, double Green, double Blue) color) => Math.Max(color.Red, Math.Max(color.Green, color.Blue));
}
