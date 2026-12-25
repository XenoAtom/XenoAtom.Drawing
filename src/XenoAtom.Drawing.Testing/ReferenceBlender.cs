using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// The blend modes as the formulas of the W3C in Compositing and Blending Level 1, for colors that are multiplied by their alpha. What the
/// numbers are does not matter here: linear light, or the numbers of sRGB.
/// </summary>
public static class ReferenceBlender
{
    /// <summary>Blends a pixel that the source covers completely.</summary>
    /// <param name="source">What is drawn.</param>
    /// <param name="destination">What was there.</param>
    /// <param name="mode">How both are mixed.</param>
    public static Vector4 Blend(Vector4 source, Vector4 destination, BlendMode mode)
    {
        float s = source.W, d = destination.W;
        var (sourcePart, destinationPart) = mode switch
        {
            BlendMode.Clear => (0f, 0f),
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
            result += s * d * new Vector4(Mix(source.AsVector3() / s, destination.AsVector3() / d, mode), 1);
        }
        return Vector4.Min(result, new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity, 1));
    }

    private static Vector3 Mix(Vector3 source, Vector3 destination, BlendMode mode) => mode switch
    {
        BlendMode.Hue => SetLuminosity(SetSaturation(source, GetSaturation(destination)), GetLuminosity(destination)),
        BlendMode.Saturation => SetLuminosity(SetSaturation(destination, GetSaturation(source)), GetLuminosity(destination)),
        BlendMode.Color => SetLuminosity(source, GetLuminosity(destination)),
        BlendMode.Luminosity => SetLuminosity(destination, GetLuminosity(source)),
        _ => new(Mix(source.X, destination.X, mode), Mix(source.Y, destination.Y, mode), Mix(source.Z, destination.Z, mode)),
    };

    private static float Mix(float source, float destination, BlendMode mode) => mode switch
    {
        BlendMode.Multiply => source * destination,
        BlendMode.Screen => source + destination - source * destination,
        BlendMode.Overlay => Mix(destination, source, BlendMode.HardLight),
        BlendMode.Darken => Math.Min(source, destination),
        BlendMode.Lighten => Math.Max(source, destination),
        BlendMode.ColorDodge => destination <= 0 ? 0 : source >= 1 ? 1 : Math.Min(1, destination / (1 - source)),
        BlendMode.ColorBurn => destination >= 1 ? 1 : source <= 0 ? 0 : 1 - Math.Min(1, (1 - destination) / source),
        BlendMode.HardLight => source <= 0.5f ? 2 * source * destination : 1 - 2 * (1 - source) * (1 - destination),
        BlendMode.SoftLight => MixSoftLight(source, destination),
        BlendMode.Difference => Math.Abs(source - destination),
        BlendMode.Exclusion => source + destination - 2 * source * destination,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static float MixSoftLight(float source, float destination)
    {
        if (source <= 0.5f)
        {
            return destination - (1 - 2 * source) * destination * (1 - destination);
        }
        var light = destination <= 0.25f ? ((16 * destination - 12) * destination + 4) * destination : MathF.Sqrt(destination);
        return destination + (2 * source - 1) * (light - destination);
    }

    private static float GetLuminosity(Vector3 color) => Vector3.Dot(color, new(0.3f, 0.59f, 0.11f));

    private static float GetSaturation(Vector3 color) => GetLargest(color) - GetSmallest(color);

    // Moves the color to a luminosity. What is then outside of 0 to 1 goes towards gray.
    private static Vector3 SetLuminosity(Vector3 color, float luminosity)
    {
        color += new Vector3(luminosity - GetLuminosity(color));
        float smallest = GetSmallest(color), largest = GetLargest(color);
        var gray = new Vector3(luminosity);
        if (smallest < 0)
        {
            color = gray + (color - gray) * luminosity / (luminosity - smallest);
        }
        if (largest > 1)
        {
            color = gray + (color - gray) * (1 - luminosity) / (largest - luminosity);
        }
        return color;
    }

    // The smallest number becomes 0, the largest one the saturation, and the third one stays between them where it was.
    private static Vector3 SetSaturation(Vector3 color, float saturation)
    {
        var smallest = GetSmallest(color);
        var range = GetLargest(color) - smallest;
        return range > 0 ? (color - new Vector3(smallest)) * saturation / range : Vector3.Zero;
    }

    private static float GetSmallest(Vector3 color) => Math.Min(color.X, Math.Min(color.Y, color.Z));

    private static float GetLargest(Vector3 color) => Math.Max(color.X, Math.Max(color.Y, color.Z));
}
