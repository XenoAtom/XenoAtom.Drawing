using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Layers with a blur, a matrix for their colors or one color.</summary>
[TestClass]
public sealed class LayerFilterRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);

    // Half of the blur is its standard deviation, which reaches 3.5 times as far.
    private static readonly RectF64 s_blurred = s_rect.Inflate(8 * 0.5 * 3.5);

    [TestMethod]
    public void Options_ChangeNothingByDefault()
    {
        Assert.AreEqual((0, null, false, null), (default(LayerOptions).Blur, default(LayerOptions).ColorMatrix, default(LayerOptions).IsLuminanceMask, default(LayerOptions).TintColor));
        foreach (var options in (LayerOptions[])[new() { Blur = 0 }, new() { Blur = -5 }, new() { ColorMatrix = ColorMatrix.Identity }])
        {
            Assert.AreEqual("Rect", GetKinds(Record(options)));
        }
    }

    [TestMethod]
    public void ABlur_IsRecordedWithItsReach()
    {
        var picture = Record(new() { Blur = 8, Opacity = 0.5f });
        Assert.AreEqual("Layer", GetKinds(picture));
        Assert.AreEqual((s_blurred, s_blurred), (picture.Bounds, picture.OuterBounds));
        ref readonly var layer = ref picture.Content.GetLayer(picture.Content.Commands[0]);
        Assert.AreEqual((s_rect, s_blurred), (layer.Bounds, picture.Content.GetOuterBounds(layer)));
        Assert.AreEqual(new PictureLayerFilter(4, 0, null), layer.Style.Filter);
        Assert.AreEqual(0.5f, picture.Content.Commands[0].Opacity);
    }

    [TestMethod]
    public void AClipAroundABlur_CutsWhatIsBlurred()
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 60, 60)))
        using (recorder.Layer(new LayerOptions { Blur = 8 }))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.AreEqual(RectF64.Intersect(s_blurred, new(0, 0, 60, 60)), recorder.Bounds);

        // A clip in the layer is blurred with it.
        recorder.Clear();
        using (recorder.Layer(new LayerOptions { Blur = 8 }))
        using (recorder.Clip(new RectF64(0, 0, 60, 60)))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.AreEqual(new RectF64(10, 20, 60, 60).Inflate(14), recorder.Bounds);
    }

    [TestMethod]
    public void OpenLayers_HaveTheBoundsOfTheirBlur()
    {
        var recorder = new PictureRecorder();
        var outer = recorder.Layer(new LayerOptions { Blur = 8 });
        var inner = recorder.Layer(new LayerOptions { Blur = 2 });
        recorder.FillRect(s_rect, Colors.Red);
        var expected = s_rect.Inflate(3.5).Inflate(14);
        Check();
        inner.Dispose();
        Check();
        outer.Dispose();
        Check();

        void Check()
        {
            Assert.AreEqual(expected, recorder.Bounds);
            var content = recorder.Content;
            ref readonly var layer = ref content.GetLayer(content.Commands[0]);
            Assert.AreEqual((s_rect.Inflate(3.5), expected), (layer.Bounds, content.GetOuterBounds(layer)));
            content = content.GetContent(layer);
            Assert.AreEqual(s_rect, content.GetLayer(content.Commands[0]).Bounds);
        }
    }

    [TestMethod]
    public void WrongNumbers_DrawNothing()
    {
        var wrong = ColorMatrix.Identity;
        wrong = new(wrong.Red, wrong.Green with { W = float.NaN }, wrong.Blue, wrong.Alpha, wrong.Constants);
        foreach (var options in (LayerOptions[])[
            new() { Blur = double.NaN }, new() { Blur = double.PositiveInfinity }, new() { Blur = double.MaxValue }, new() { Blur = double.NegativeInfinity }, new() { ColorMatrix = wrong },
            new() { ColorMatrix = ColorMatrix.CreateBrightness(float.PositiveInfinity) }, new() { ColorMatrix = new(default, default, default, default, new(0, 0, 0, float.PositiveInfinity)) }, new() { TintColor = Colors.Transparent }, new() { TintColor = Color.FromLinear(float.NaN, 0, 0) }])
        {
            var picture = Record(options);
            Assert.AreEqual("", GetKinds(picture));
            Assert.IsTrue(picture.Bounds.IsEmpty);

            // It is as if the layer were empty, so this one hides what is below it.
            Assert.AreEqual("Layer", GetKinds(Record(options with { BlendMode = BlendMode.SourceIn })));
        }
    }

    [TestMethod]
    public void AMatrixAndAColor_AreInThePicture()
    {
        var matrix = new ColorMatrix(new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 12), new(13, 14, 15, 16), new(17, 18, 19, 0));
        var recorder = new PictureRecorder();
        for (var i = 0; i < 3; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { ColorMatrix = i == 1 ? matrix : ColorMatrix.LuminanceToAlpha, TintColor = i == 2 ? Colors.Teal : null });
            recorder.FillRect(s_rect, Colors.Red);
        }
        var content = recorder.Finish().Content;
        for (var i = 0; i < 3; i++)
        {
            ref readonly var layer = ref content.GetLayer(content.Commands[i]);
            Assert.AreEqual(s_rect, content.GetOuterBounds(layer));
            Assert.AreEqual(i == 1 ? matrix : ColorMatrix.LuminanceToAlpha, content.GetColorMatrix(layer.Style.Filter));
            Assert.AreEqual(i == 2 ? Colors.Teal : (Color?)null, layer.Style.Filter.Color);
        }
    }

    [TestMethod]
    public void Matrices_ChangeColors()
    {
        var color = new Vector4(0.2f, 0.5f, 0.8f, 1);
        Assert.AreEqual(color, Apply(ColorMatrix.Identity));
        AssertNear(color, Apply(ColorMatrix.CreateSaturation(1)));
        AssertNear(new(0.1f, 0.25f, 0.4f, 1), Apply(ColorMatrix.CreateBrightness(0.5f)));
        AssertNear(new(0, 0, 0, 0.2f * 0.2126f + 0.5f * 0.7152f + 0.8f * 0.0722f), Apply(ColorMatrix.LuminanceToAlpha));
        AssertNear(new(0, 0, 0, 1), Apply(ColorMatrix.AlphaOnly));
        AssertNear(color with { W = 0.25f }, Apply(ColorMatrix.CreateOpacity(0.25)));
        AssertNear(new(0.8f, 0.5f, 0.2f, 1), Apply(new([-1, 0, 0, 0, 1, 0, -1, 0, 0, 1, 0, 0, -1, 0, 1, 0, 0, 0, 1, 0])));

        Assert.IsTrue(ColorMatrix.Identity == ColorMatrix.CreateBrightness(1));
        Assert.AreEqual(ColorMatrix.Identity.GetHashCode(), ColorMatrix.CreateBrightness(1).GetHashCode());
        Assert.IsTrue(ColorMatrix.Identity != ColorMatrix.LuminanceToAlpha);
        Assert.IsFalse(ColorMatrix.Identity.Equals(null));

        Vector4 Apply(ColorMatrix matrix) => matrix.Constants
            + new Vector4(Vector4.Dot(matrix.Red, color), Vector4.Dot(matrix.Green, color), Vector4.Dot(matrix.Blue, color), Vector4.Dot(matrix.Alpha, color));

        static void AssertNear(Vector4 expected, Vector4 actual) => Assert.IsLessThan(1e-6f, Vector4.Distance(expected, actual), $"{actual} instead of {expected}");
    }

    public static IEnumerable<(string, Func<double, ColorMatrix>, double)> FunctionsOfCss =>
    [
        ("brightness", ColorMatrix.CreateBrightness, 1), ("contrast", ColorMatrix.CreateContrast, 1), ("grayscale", ColorMatrix.CreateGrayscale, 0),
        ("hue-rotate", ColorMatrix.CreateHueRotationDegrees, 0), ("invert", ColorMatrix.CreateInversion, 0), ("opacity", ColorMatrix.CreateOpacity, 1),
        ("saturate", ColorMatrix.CreateSaturation, 1), ("sepia", ColorMatrix.CreateSepia, 0),
    ];

    [TestMethod]
    [DynamicData(nameof(FunctionsOfCss))]
    public void FunctionsOfCss_HaveTheNumbersOfTheSpecification(string name, Func<double, ColorMatrix> create, double initial)
    {
        Assert.AreEqual(ColorMatrix.Identity, create(initial)); // Exactly, so that the recorder finds that nothing changes
        Assert.IsFalse(create(double.NaN).IsFinite);
        Span<double> numbers = stackalloc double[ColorMatrix.Length];
        foreach (var amount in (double[])[0, 0.25, 0.5, 1, .. name is "opacity" ? (double[])[] : [1.8, 30], .. name == "hue-rotate" ? (double[])[-90, 200, 360, 1e6] : []])
        {
            create(amount).CopyTo(numbers);
            var expected = FilterReference.CreateMatrix(name, amount);
            for (var i = 0; i < numbers.Length; i++)
            {
                Assert.AreEqual(expected[i], numbers[i], 1e-6 * Math.Max(1, Math.Abs(expected[i])), $"{name}({amount}), number {i}");
            }
        }

        // Less than nothing counts as nothing, where more than all counts as all.
        if (name is "grayscale" or "invert" or "sepia")
        {
            Assert.AreEqual(ColorMatrix.Identity, create(-1));
            Assert.AreEqual(create(1), create(2));
        }
    }

    [TestMethod]
    public void TwentyNumbers_AreInTheOrderOfSvg()
    {
        double[] numbers = [.. Enumerable.Range(1, 20)];
        var matrix = new ColorMatrix(numbers);
        Assert.AreEqual(new ColorMatrix(new(1, 2, 3, 4), new(6, 7, 8, 9), new(11, 12, 13, 14), new(16, 17, 18, 19), new(5, 10, 15, 20)), matrix);
        foreach (var length in (int[])[0, 4, 5, 16, 19])
        {
            Assert.AreEqual("values", Assert.ThrowsExactly<ArgumentException>(() => new ColorMatrix(numbers.AsSpan(0, length))).ParamName);
        }
        Assert.ThrowsExactly<ArgumentException>(() => new ColorMatrix([.. numbers, 21]));
    }

    [TestMethod]
    public void AMatrixThatGivesAnAlphaToNothing_FillsItsClip()
    {
        var fill = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f));
        RectF64 clip = new(-30, 0, 60, 200);
        var recorder = new PictureRecorder();
        foreach (var hasShape in (bool[])[false, true])
        {
            using (recorder.Clip(clip))
            {
                var layer = recorder.Layer(new LayerOptions { ColorMatrix = fill });
                if (hasShape)
                {
                    recorder.FillRect(s_rect, Colors.Red);
                }
                Assert.IsFalse(recorder.IsEmpty);
                Assert.AreEqual(clip, recorder.Bounds); // Also while the layer is open
                layer.Dispose();
            }
            Assert.IsFalse(recorder.IsEmpty);
            Assert.AreEqual(clip, recorder.Finish().Bounds);
        }

        // Without a clip, it is everything. With one in the layer, it is still the outer one.
        using (recorder.Layer(new LayerOptions { ColorMatrix = fill }))
        using (recorder.Clip(clip))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        var bounds = recorder.Finish().Bounds;
        Assert.IsTrue(bounds.IsFinite && bounds.Left < -1e12 && bounds.Top < -1e12 && bounds.Right > 1e12 && bounds.Bottom > 1e12, $"{bounds}");

        // An opacity of 0 hides also what the matrix fills.
        using (recorder.Layer(new LayerOptions { ColorMatrix = fill, Opacity = 0 }))
        {
        }
        Assert.IsTrue(recorder.Finish().IsEmpty);

        // A backdrop has an area of its own, also over nothing.
        recorder.DrawBackdrop(s_rect, new Backdrop { ColorMatrix = fill });
        Assert.AreEqual(s_rect, recorder.Finish().Bounds);

        // The others leave what is empty as it is.
        foreach (var matrix in (ColorMatrix[])[ColorMatrix.CreateOpacity(5), ColorMatrix.LuminanceToAlpha, new(default, default, default, Vector4.UnitW, new(1, 1, 1, 0)), new(default, default, default, Vector4.UnitW, new(1, 1, 1, -1))])
        {
            Assert.AreEqual(s_rect, Record(new() { ColorMatrix = matrix }).Bounds);
            using (recorder.Layer(new LayerOptions { ColorMatrix = matrix }))
            {
            }
            Assert.IsTrue(recorder.Finish().IsEmpty);
        }
    }

    [TestMethod]
    public void Recording_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        var fill = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f));
        Draw(3);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Draw(100);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                for (var j = 0; j < 20; j++)
                {
                    using var layer = recorder.Layer(new LayerOptions { Blur = 5, ColorMatrix = j % 2 == 0 ? ColorMatrix.LuminanceToAlpha : fill, TintColor = Colors.Red });
                    recorder.FillRect(s_rect, Colors.Red);
                    Assert.IsFalse(recorder.Content.Commands.IsEmpty);
                }
            }
        }
    }

    private static Picture Record(LayerOptions options)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(options))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        return recorder.Finish();
    }

    private static string GetKinds(Picture picture) => string.Join(", ", picture.Content.Commands.ToArray().Select(command => command.Kind));
}
