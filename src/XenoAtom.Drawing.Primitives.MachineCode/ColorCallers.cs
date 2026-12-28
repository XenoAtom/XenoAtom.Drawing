using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>Operations on colors. No caller has more than four parameters: Windows passes the others on the stack.</summary>
public static class ColorCallers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorFromLinear(double r, double g, double b, ref Color result) => result = Color.FromLinear(r, g, b, r);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorFromVector(ref Vector4 value, ref Color result) => result = Color.FromLinear(value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorFromSrgb(byte r, byte g, byte b, ref Color result) => result = Color.FromSrgb(r, g, b);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorByName(ref Color result) => result = Colors.CornflowerBlue;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorFromRgba8(ref ColorRgba8 color, ref Color result) => result = color;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(60)]
    public static void ColorToRgba8(ref Color color, ref ColorRgba8 result) => result = (ColorRgba8)color;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorToPremultiplied(ref Color color, ref Vector4 result) => result = color.ToPremultiplied();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorFromPremultiplied(ref Vector4 value, ref Color result) => result = Color.FromPremultiplied(value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorWithAlpha(ref Color color, double alpha) => color = color.WithAlpha(alpha);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(70)]
    public static void ColorLerp(ref Color from, ref Color to, double amount) => from = Color.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(70)]
    public static void ColorLerpInLinearLight(ref Color from, ref Color to, double amount) => from = Color.Lerp(from, to, amount, ColorSpace.Linear);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool ColorEquality(ref Color left, ref Color right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool ColorEquals(ref Color left, ref Color right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool ColorIsFinite(ref Color color) => color.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float ColorDeconstruct(ref Color color)
    {
        var (r, g, b, alpha) = color;
        return (r + g + b) * alpha;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorBlend(Color[] colors, ref Vector4 result)
    {
        var sum = Vector4.Zero;
        foreach (var color in colors)
        {
            sum = color.ToPremultiplied() + sum * (1 - color.A);
        }
        result = sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ColorRgba8Numbers(ref ColorRgba8 color) => color.R + color.G + color.B + color.A;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ColorRgba8Create(byte r, byte g, byte b, ref ColorRgba8 result) => result = new ColorRgba8(r, g, b).WithAlpha(r);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool ColorRgba8Equality(ref ColorRgba8 left, ref ColorRgba8 right) => left == right;
}
