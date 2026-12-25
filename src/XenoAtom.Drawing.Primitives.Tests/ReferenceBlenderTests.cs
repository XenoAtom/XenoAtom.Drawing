using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Checks the blend modes that other tests take as their reference.</summary>
[TestClass]
public sealed class ReferenceBlenderTests
{
    private static readonly Vector3 s_source = new(0.8f, 0.4f, 0.2f);
    private static readonly Vector3 s_destination = new(0.1f, 0.3f, 0.6f);

    // Calculated by hand from the formulas.
    [TestMethod]
    [DataRow(BlendMode.Multiply, 0.08f, 0.12f, 0.12f)]
    [DataRow(BlendMode.Screen, 0.82f, 0.58f, 0.68f)]
    [DataRow(BlendMode.Overlay, 0.16f, 0.24f, 0.36f)]
    [DataRow(BlendMode.Darken, 0.1f, 0.3f, 0.2f)]
    [DataRow(BlendMode.Lighten, 0.8f, 0.4f, 0.6f)]
    [DataRow(BlendMode.ColorDodge, 0.5f, 0.5f, 0.75f)]
    [DataRow(BlendMode.ColorBurn, 0, 0, 0)]
    [DataRow(BlendMode.HardLight, 0.64f, 0.24f, 0.24f)]
    [DataRow(BlendMode.SoftLight, 0.2176f, 0.258f, 0.456f)]
    [DataRow(BlendMode.Difference, 0.7f, 0.1f, 0.4f)]
    [DataRow(BlendMode.Exclusion, 0.74f, 0.46f, 0.56f)]
    [DataRow(BlendMode.Hue, 0.524667f, 0.191333f, 0.024667f)]
    [DataRow(BlendMode.Saturation, 0.0654f, 0.3054f, 0.6654f)]
    [DataRow(BlendMode.Color, 0.549664f, 0.183221f, 0)]
    [DataRow(BlendMode.Luminosity, 0.325f, 0.525f, 0.825f)]
    public void OpaqueColors_AreMixed(BlendMode mode, float red, float green, float blue)
        => Check(new(red, green, blue, 1), ReferenceBlender.Blend(new(s_source, 1), new(s_destination, 1), mode));

    [TestMethod]
    public void ColorBurn_OfLightColors() => Check(new(0.5f, 0.75f, 0.75f, 1), ReferenceBlender.Blend(new(s_source, 1), new(0.6f, 0.9f, 0.95f, 1), BlendMode.ColorBurn));

    [TestMethod]
    public void ModesThatMixColors_OnlyChangeWhereBothAre()
    {
        foreach (var mode in Enum.GetValues<BlendMode>().Where(mode => mode > BlendMode.Plus))
        {
            Vector4 source = new(s_source * 0.5f, 0.5f), destination = new(s_destination * 0.25f, 0.25f);
            Check(source, ReferenceBlender.Blend(source, default, mode));
            Check(destination, ReferenceBlender.Blend(default, destination, mode));

            // An eighth of the pixel has both, three eighths only the source, and another eighth only the destination.
            var mixed = ReferenceBlender.Blend(new(s_source, 1), new(s_destination, 1), mode);
            Check(new Vector4(s_source, 1) * 0.375f + new Vector4(s_destination, 1) * 0.125f + mixed * 0.125f, ReferenceBlender.Blend(source, destination, mode));
        }
    }

    private static void Check(Vector4 expected, Vector4 actual)
    {
        var difference = Vector4.Abs(actual - expected);
        Assert.IsLessThan(1e-5f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{actual} instead of {expected}");
    }
}
