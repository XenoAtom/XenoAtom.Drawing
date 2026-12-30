using System.Reflection;

namespace XenoAtom.Drawing.Processes.Tests;

[TestClass]
public sealed class PropertyTests
{
    [TestMethod]
    public void WriterAndLoaderAccountForAllProperties()
    {
        const string action = "Carry the new property in the writer and the loader, then add it to the list in PropertyTests.";
        var known = new HashSet<Type>();

        Check<PaintSource>();
        Check<Gradient>("Stops", "Interpolation", "Gamut", "HueDirection", "Spread", "IsAlphaSeparate", "Transform");
        Check<LinearGradient>("Start", "End");
        Check<RadialGradient>("StartCenter", "StartRadius", "EndCenter", "EndRadius");
        Check<SweepGradient>("Center", "StartAngle", "EndAngle");
        Check<GradientStop>("Offset", "Color", "Components", "MiddleOffset");
        Check<ImagePattern>("Image", "Source", "TileX", "TileY", "Transform", "Filter", "MaxHeadroom");
        Check<ImageOptions>("Source", "ReadsBesideSource", "NineSliceCenter", "NineSlicePixelsPerUnit", "Filter", "Opacity", "TintColor", "MaxHeadroom");
        Check<Stroke>("Width", "Join", "MiterLimit", "Cap", "Dashes", "DashOffset");
        Check<LayerOptions>("Opacity", "BlendMode", "BlendSpace", "IsSeamless", "IsCutOnce", "IsOpenToBackdrops", "Blur", "BlurQuality", "ColorMatrix",
            "IsLuminanceMask", "TintColor", "Filter", "BackdropFilter", "BackdropArea");
        Check<PlaneOptions>("IsBackHidden", "Scale");
        Check<Shadow>("Color", "Offset", "Blur", "Spread", "IsInner");
        Check<Backdrop>("Blur", "BlurQuality", "ColorMatrix");
        Check<GlyphOptions>("IsGray", "IsExact");
        CheckType(typeof(PictureReader), "Kind", "CanSkip", "MarkId", "Transform", "Paint", "Stroke", "Rect", "RoundedRect", "From", "To", "Path", "FillRule",
            "IsClipOut", "ClipShapeCount", "Picture", "MaxWork", "Glyphs", "GlyphOptions", "Image", "Destination", "ImageOptions", "Shadow", "Backdrop",
            "PlaneTransform", "PlaneOptions", "LayerOptions");

        Check<LayerFilter>("Source", "BlendSpace", "Region");
        Check<ArithmeticFilter>("K1", "K2", "K3", "K4", "Below", "Input");
        Check<BlendFilter>("Mode", "Below", "Input");
        Check<BlurFilter>("Blur", "Quality", "Input", "Edges");
        Check<ColorCurveFilter>("Input", "Red", "Green", "Blue", "Alpha");
        Check<ColorMatrixFilter>("Matrix", "Input");
        Check<ConvolutionFilter>("Columns", "Rows", "Kernel", "Divisor", "Bias", "Target", "Edges", "PreservesAlpha", "Input", "MaxSide");
        Check<CropFilter>("Input");
        Check<DiffuseLightFilter>("Light", "Color", "SurfaceScale", "Strength", "Input");
        Check<DisplacementFilter>("Map", "Scale", "ChannelX", "ChannelY", "Input");
        Check<DropShadowFilter>("Offset", "Blur", "Quality", "Color", "Input");
        Check<FloodFilter>("Color");
        Check<MergeFilter>("Inputs");
        Check<MorphologyFilter>("Radius", "IsDilation", "Input");
        Check<NoiseFilter>("Frequency", "OctaveCount", "Seed", "IsFractal", "IsStitched");
        Check<OffsetFilter>("Offset", "Input");
        Check<PictureFilter>("Picture");
        Check<SpecularLightFilter>("Light", "Color", "SurfaceScale", "Strength", "Exponent", "Input");
        Check<TileFilter>("Input");

        foreach (var type in typeof(LayerFilter).Assembly.GetExportedTypes())
        {
            if (type.IsSubclassOf(typeof(LayerFilter)) || type.IsSubclassOf(typeof(Gradient)))
            {
                Assert.IsTrue(known.Contains(type), $"Handle {type.Name} in the writer and the loader, then list its properties in PropertyTests.");
            }
        }

        void Check<T>(params string[] properties) => CheckType(typeof(T), properties);

        void CheckType(Type type, params string[] properties)
        {
            known.Add(type);
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var actual = type.GetProperties(flags).Select(static p => p.Name);
            Assert.AreEqual(string.Join(", ", properties.Order(StringComparer.Ordinal)), string.Join(", ", actual.Order(StringComparer.Ordinal)),
                $"{type.Name}. {action}");
        }
    }
}
