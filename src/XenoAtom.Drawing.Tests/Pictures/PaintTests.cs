using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class PaintTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly GeometryPath s_triangle = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).LineTo(new(0, 10)).Close().Build();

    [TestMethod]
    public void APaint_IsAColorOrASource()
    {
        Paint color = Colors.Teal;
        Assert.AreEqual(Colors.Teal, color.Color);
        Assert.IsNull(color.Source);
        Assert.AreEqual(new Paint(Colors.Teal), color);
        Assert.AreEqual(new Paint(Colors.Teal), (Paint)(ColorRgba8)Colors.Teal);
        Assert.AreEqual(0.25f, color.MultiplyOpacity(0.25f).Color.A);
        Assert.AreEqual(Colors.Teal, color.MultiplyOpacity(0.25f).Color.WithAlpha(1));
        Assert.AreEqual(0.125f, color.MultiplyOpacity(0.25f).MultiplyOpacity(0.5f).Color.A);

        var gradient = CreateGradient();
        Paint paint = gradient;
        Assert.AreSame(gradient, paint.Source);
        Assert.AreEqual(Colors.White, paint.Color);
        Assert.AreEqual(new Paint(gradient), paint);
        Assert.AreEqual(new Paint(gradient).GetHashCode(), paint.GetHashCode());
        Assert.AreNotEqual(CreateGradient(), paint);
        Assert.IsTrue(paint != Colors.White);
        Assert.AreSame(gradient, paint.MultiplyOpacity(0.5f).Source);
        Assert.AreEqual(0.5f, paint.MultiplyOpacity(0.5f).Color.A);
        Assert.ThrowsExactly<ArgumentNullException>(() => new Paint(null!));

        // It is passed by value.
        Assert.AreEqual(24, Unsafe.SizeOf<Paint>());
    }

    [TestMethod]
    public void Commands_KeepTheirPaint()
    {
        var (first, second) = (CreateGradient(), CreateGradient());
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, first);
        recorder.Fill(s_triangle, FillRule.EvenOdd, new Paint(first).MultiplyOpacity(0.5f));
        recorder.Stroke(s_triangle, new Stroke(2), Colors.Red);
        recorder.Fill(s_triangle, first);
        recorder.FillEllipse(s_rect, second);
        var content = recorder.Finish().Content;

        Check(content, 0, PictureCommandKind.Rect, first);
        Check(content, 1, PictureCommandKind.Path, new Paint(first).MultiplyOpacity(0.5f));
        Assert.AreEqual(FillRule.EvenOdd, content.Commands[1].FillRule);
        Assert.AreSame(s_triangle, content.Objects[content.Commands[1].Shape]);
        Check(content, 2, PictureCommandKind.Path, Colors.Red);
        Check(content, 3, PictureCommandKind.Path, first);
        Check(content, 4, PictureCommandKind.Ellipse, second);

        // Each source is there once, although paths are between them.
        Assert.AreEqual(1, content.Objects.ToArray().Count(value => ReferenceEquals(value, first)));

        // The next picture does not find the sources of this one.
        recorder.FillRect(s_rect, second);
        content = recorder.Finish().Content;
        Check(content, 0, PictureCommandKind.Rect, second);

        static void Check(PictureContent content, int index, PictureCommandKind kind, Paint paint)
        {
            var command = content.Commands[index];
            Assert.AreEqual(kind, command.Kind);
            Assert.AreEqual(paint.Source is not null, command.HasSource);
            Assert.AreEqual(paint.Color.A, command.Opacity);
            if (command.HasSource)
            {
                Assert.AreSame(paint.Source, content.Objects[command.Source]);
            }
            else
            {
                Assert.AreEqual(paint.Color, command.Color);
            }
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void GradientsThatAreNotFinite_DrawNothing(double bad)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4; i++)
        {
            recorder.FillRect(s_rect, new LinearGradient(new(i == 0 ? bad : 0, i == 1 ? bad : 0), new(i == 2 ? bad : 9, i == 3 ? bad : 9), Colors.Red, Colors.Blue));
            var color = Color.FromLinear(i == 0 ? (float)bad : 1, i == 1 ? (float)bad : 1, i == 2 ? (float)bad : 1, i == 3 ? (float)bad : 1);
            recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), color, Colors.Blue));
            recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), Colors.Red, color));
        }
        for (var i = 0; i < 6; i++)
        {
            var transform = new Matrix3x2F64(i == 0 ? bad : 1, i == 1 ? bad : 0, i == 2 ? bad : 0, i == 3 ? bad : 1, i == 4 ? bad : 0, i == 5 ? bad : 0);
            recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), Colors.Red, Colors.Blue) { Transform = transform });
        }
        recorder.FillRect(s_rect, new Paint(CreateGradient()).MultiplyOpacity((float)bad));
        recorder.FillRect(s_rect, new Paint(Colors.Red).MultiplyOpacity((float)bad));
        Assert.IsTrue(recorder.IsEmpty);
    }

    [TestMethod]
    public void WhatIsTransparent_IsNotRecorded()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), Colors.Transparent, Colors.Red.WithAlpha(0)));
        recorder.FillRect(s_rect, new Paint(CreateGradient()).MultiplyOpacity(0));
        recorder.FillRect(s_rect, new Paint(CreateGradient()).MultiplyOpacity(-1));
        Assert.IsTrue(recorder.IsEmpty);

        recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), Colors.Transparent, Colors.Red));
        Assert.IsFalse(recorder.IsEmpty);
    }

    [TestMethod]
    public void AnOpacityThatAGpuTakesAs0_IsNotRecorded()
    {
        // An animation that multiplies the opacity in each frame gets there.
        var recorder = new PictureRecorder();
        foreach (var tiny in (float[])[1.17e-38f, 1e-40f, float.Epsilon])
        {
            recorder.FillRect(s_rect, new Paint(CreateGradient()).MultiplyOpacity(tiny));
            recorder.FillRect(s_rect, Colors.Red.WithAlpha(tiny));
            recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(9, 9), Colors.Red.WithAlpha(tiny), Colors.Blue.WithAlpha(tiny)));
        }
        Assert.IsTrue(recorder.IsEmpty);

        recorder.FillRect(s_rect, new Paint(CreateGradient()).MultiplyOpacity(1.18e-38f));
        Assert.IsFalse(recorder.IsEmpty);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(256)]
    [DataRow(0x10000001)]
    [DataRow(-1)]
    public void ValuesThatDoNotExist_CountAsTheDefault(int value)
    {
        var recorder = new PictureRecorder();
        recorder.Fill(s_triangle, (FillRule)value, Colors.Red);
        var command = recorder.Content.Commands[0];
        Assert.AreEqual((PictureCommandKind.Path, FillRule.NonZero, false), (command.Kind, command.FillRule, command.HasSource));

        var spread = value == 2 ? 3 : value;
        Assert.AreEqual(GradientSpread.Pad, new LinearGradient(new(0, 0), new(9, 9), Colors.Red, Colors.Blue) { Spread = (GradientSpread)spread }.Spread);
    }

    [TestMethod]
    public void Stops_AreInOrder_AndCanBeOutsideOfTheGradient()
    {
        var gradient = new LinearGradient(new(0, 0), new(9, 9), [new(-1, Colors.Red), new(0.5, Colors.Lime), new(0.2, Colors.Blue), new(7, Colors.White)]);
        CollectionAssert.AreEqual((double[])[-1, 0.5, 0.5, 7], gradient.Stops.ToArray().Select(stop => stop.Offset).ToArray());
        Assert.AreEqual(Colors.Blue, gradient.Stops[2].Color);
    }

    [TestMethod]
    public void GradientsWithoutColorsOrCircles_DrawNothing()
    {
        var recorder = new PictureRecorder();
        PointF64 center = new(5, 5), other = new(9, 5);
        Gradient[] gradients =
        [
            new LinearGradient(center, other, []), new RadialGradient(center, 5, []), new SweepGradient(center, []),
            new LinearGradient(center, other, [new(double.NaN, Colors.Red)]),
            new RadialGradient(center, -1, Colors.Red, Colors.Blue), new RadialGradient(center, double.NaN, Colors.Red, Colors.Blue),
            new RadialGradient(center, 5, other, -1, Colors.Red, Colors.Blue), new RadialGradient(center, 5, new(double.PositiveInfinity, 0), 1, Colors.Red, Colors.Blue),
            new RadialGradient(center, 0, other, 0, Colors.Red, Colors.Blue), // Two points
            new SweepGradient(new(0, double.NaN), [new(0, Colors.Red)]), new SweepGradient(center, double.NegativeInfinity, 1, [new(0, Colors.Red)]),
        ];
        foreach (var gradient in gradients)
        {
            recorder.FillRect(s_rect, gradient);
            Assert.IsTrue(recorder.IsEmpty, $"{Array.IndexOf(gradients, gradient)}");
        }
    }

    [TestMethod]
    public void ARadialGradient_IsOnlyOpaqueIfItIsEverywhere()
    {
        Assert.IsTrue(new RadialGradient(new(5, 5), 5, Colors.Red, Colors.Blue).IsOpaque);
        Assert.IsTrue(new RadialGradient(new(5, 5), 9, new(7, 5), 1, Colors.Red, Colors.Blue).IsOpaque);
        Assert.IsFalse(new RadialGradient(new(5, 5), 9, new(7, 5), 1, Colors.Red, Colors.Transparent).IsOpaque);
        Assert.IsFalse(new RadialGradient(new(5, 5), 1, new(9, 5), 5, Colors.Red, Colors.Blue).IsOpaque); // They touch
        Assert.IsFalse(new RadialGradient(new(5, 5), 1, new(50, 5), 5, Colors.Red, Colors.Blue).IsOpaque);

        // By rounding, some circles that touch seem to be in each other.
        for (var i = 1; i < 1000; i++)
        {
            var x = i * 0.1;
            Assert.IsFalse(new RadialGradient(new(x, 5), 0, new(x + 20, 5), 20, Colors.Red, Colors.Blue).IsOpaque, $"{x}");
            Assert.IsFalse(new RadialGradient(new(x + 20, 5), 20, new(x, 5), 0, Colors.Red, Colors.Blue).IsOpaque, $"{x}, turned");
        }
    }

    [TestMethod]
    public void AGradient_KnowsWhetherItIsOpaque()
    {
        Assert.IsTrue(CreateGradient().IsOpaque);
        Assert.IsFalse(new LinearGradient(new(0, 0), new(9, 9), Colors.Red, Colors.Red.WithAlpha(0.99f)).IsOpaque);

        // An alpha outside of 0 to 1 is not mixed.
        var gradient = new LinearGradient(new(0, 0), new(9, 9), Color.FromLinear(1, 0, 0, 3), Color.FromLinear(1, 0, 0, -2));
        Assert.AreEqual((1f, 0f), (gradient.Stops[0].Color.A, gradient.Stops[1].Color.A));
    }

    [TestMethod]
    public void AGradient_HasTheNumbersOfItsSpace()
    {
        var color = Color.FromLinear(0.2f, 0.4f, 0.6f, 0.5f);
        foreach (var interpolation in Enum.GetValues<ColorInterpolation>())
        {
            var gradient = new LinearGradient(new(0, 0), new(9, 9), color, Colors.White) { Interpolation = interpolation };
            var (x, y, z) = interpolation switch
            {
                ColorInterpolation.EncodedSrgb => color.ToSrgbF32(),
                ColorInterpolation.Oklab => color.ToOklab(),
                _ => (color.R, color.G, color.B),
            };
            Assert.AreEqual(new(x / 2, y / 2, z / 2, 0.5f), gradient.Values[0]);
        }
        Assert.AreEqual(new LinearGradient(new(0, 0), new(9, 9), color, color) { Interpolation = ColorInterpolation.Oklab }.Values[0], new LinearGradient(new(0, 0), new(9, 9), color, color).Values[0]);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    [DataRow(256)]
    public void AGradient_RefusesASpaceThatDoesNotExist(int value)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LinearGradient(new(0, 0), new(9, 9), Colors.Red, Colors.Blue) { Interpolation = (ColorInterpolation)value });

    [TestMethod]
    public void RecordingWithGradients_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        Paint paint = CreateGradient();
        Record();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Record();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Record()
        {
            recorder.Clear();
            for (var i = 0; i < 100; i++)
            {
                recorder.FillRect(s_rect, paint);
                recorder.Fill(s_triangle, paint.MultiplyOpacity(0.5f));
            }
        }
    }

    [TestMethod]
    public void Examples_OfTheDocs()
    {
        // The code of doc/paints.md. Change both together.
        var recorder = new PictureRecorder();
        var (card, circle) = (s_rect, s_rect);
        recorder.FillRect(card, Colors.SteelBlue);
        recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));

        var gradient = CreateGradient();
        recorder.FillEllipse(circle, new Paint(gradient).MultiplyOpacity(0.5));

        var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect };
        recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), stripes);

        var content = recorder.Finish().Content;
        Assert.AreEqual(4, content.Commands.Length);
        Assert.AreEqual(ColorInterpolation.Oklab, stripes.Interpolation);
        Assert.AreEqual(GradientSpread.Pad, gradient.Spread);
        Assert.AreSame(stripes, content.Objects[content.Commands[3].Source]);
    }

    [TestMethod]
    public void ExamplesOfTheOtherGradients_Compile()
    {
        var recorder = new PictureRecorder();
        var card = new RectF64(20, 20, 220, 120);
        recorder.FillRect(card, new LinearGradient(card.TopLeft, card.TopRight, [new(0, Colors.Red), new(0.3, Colors.Gold), new(1, Colors.Teal)]));

        var ball = new RadialGradient(new(40, 40), 0, new(50, 50), 50, Colors.White, Colors.SteelBlue);
        recorder.FillEllipse(new RectF64(0, 0, 100, 100), ball);

        var wheel = new SweepGradient(new(50, 50), [new(0, Colors.Red), new(1.0 / 3, Colors.Lime), new(2.0 / 3, Colors.Blue), new(1, Colors.Red)]);
        recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);
        Assert.AreEqual(3, recorder.Content.Commands.Length);
    }

    private static LinearGradient CreateGradient() => new(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
}
