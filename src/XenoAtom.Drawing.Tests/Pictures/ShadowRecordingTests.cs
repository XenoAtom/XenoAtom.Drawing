namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class ShadowRecordingTests
{
    private static readonly RoundedRectF64 s_shape = new(new RectF64(10, 20, 110, 80), 8);

    [TestMethod]
    public void Shadow_HasTheRoomOfItsBlur()
    {
        var recorder = new PictureRecorder();
        recorder.DrawShadow(s_shape, new Shadow { Color = Colors.Black, Offset = new(1, 2), Blur = 10, Spread = 3 }, Matrix3x2F64.CreateScale(2, 2));
        var command = Assert.ContainsSingle(recorder.Content.Commands.ToArray());
        Assert.AreEqual((PictureCommandKind.Shadow, Colors.Black), (command.Kind, command.Color));
        var bounds = new RectF64(10 - 3 + 1 - 15, 20 - 3 + 2 - 15, 110 + 3 + 1 + 15, 80 + 3 + 2 + 15);
        Assert.AreEqual(bounds, recorder.Content.GetRect(command.Shape));
        Assert.AreEqual((new RoundedRectF64(new(8, 19, 114, 85), 11), 5.0), recorder.Content.GetShadow(command.Shape));
        Assert.AreEqual(new RectF64(bounds.Left * 2, bounds.Top * 2, bounds.Right * 2, bounds.Bottom * 2), recorder.Bounds);
    }

    [TestMethod]
    public void InnerShadow_StaysInTheShape()
    {
        var recorder = new PictureRecorder();
        recorder.DrawShadow(s_shape, new Shadow { Color = Colors.Black, Offset = new(1, 2), Blur = 10, Spread = 3, IsInner = true });
        var content = recorder.Content;
        var command = Assert.ContainsSingle(content.Commands.ToArray());
        Assert.AreEqual(PictureClipKind.Inside, content.GetClip(command.Clip).Kind);
        Assert.AreEqual((new RoundedRectF64(new(14, 25, 108, 79), 5), -5.0), content.GetShadow(command.Shape));
        Assert.AreEqual(s_shape.Rect, recorder.Bounds);

        // The clip ended.
        recorder.FillRect(new(0, 0, 200, 200), Colors.Red);
        Assert.AreEqual(0, recorder.Content.Commands[1].Clip);
    }

    [TestMethod]
    public void OuterShadow_HasTheCornersOfCss()
    {
        // The cases of box-shadow-radius-generated.html of web-platform-tests, and the radii of its reference: the top left, top right, bottom right
        // and bottom left corner, or one for all.
        (string Name, SizeF64 Size, double Spread, SizeF64[] Radii, SizeF64[] Expected)[] cases =
        [
            ("0px", new(50, 50), 50, [new(0, 0)], [new(0, 0)]),
            ("1px", new(50, 50), 50, [new(1, 1)], [new(3.943412, 3.943412)]),
            ("100%", new(10, 10), 70, [new(10, 10)], [new(75, 75)]),
            ("100px / 20px", new(200, 40), 50, [new(100, 20)], [new(150, 70)]),
            ("20px / 4px", new(200, 40), 50, [new(20, 4)], [new(59.2864, 15.377075)]),
            ("15px", new(300, 50), 30, [new(15, 15)], [new(41.25375, 41.25375)]),
            ("25px", new(300, 50), 30, [new(25, 25)], [new(54.861754, 54.861754)]),
            ("20px 20px 40px 40px", new(300, 60), 30, [new(20, 20), new(20, 20), new(40, 40), new(40, 40)], [new(48.891523, 48.891523), new(48.891523, 48.891523), new(70, 70), new(70, 70)]),
            ("1px 1px 49px 49px", new(300, 50), 30, [new(1, 1), new(1, 1), new(49, 49), new(49, 49)], [new(3.901119, 3.901119), new(3.901119, 3.901119), new(79, 79), new(79, 79)]),
            ("0px 0px 30px 30px", new(300, 60), 30, [new(0, 0), new(0, 0), new(30, 30), new(30, 30)], [new(0, 0), new(0, 0), new(60, 60), new(60, 60)]),
            ("50%", new(300, 50), 30, [new(150, 25)], [new(180, 55)]),
            ("50% 50% 1px 50%", new(300, 50), 30, [new(150, 25), new(150, 25), new(1, 1), new(150, 25)], [new(180, 55), new(180, 55), new(3.901119, 3.901119), new(180, 55)]),
            ("10% 90% 5%", new(200, 40), 50, [new(20, 4), new(180, 36), new(10, 2), new(180, 36)], [new(59.2864, 15.377075), new(230, 86), new(34.4256, 7.807437), new(230, 86)]),
            ("0 50% 50%", new(200, 40), 50, [new(0, 0), new(100, 20), new(100, 20), new(100, 20)], [new(0, 0), new(150, 70), new(150, 70), new(150, 70)]),
            ("10px", new(250, 30), 100, [new(10, 10)], [new(37.137325, 37.137325)]),
        ];
        foreach (var (name, size, spread, radii, expected) in cases)
        {
            var shape = Create(RectF64.FromSize(100, 200, size.Width, size.Height), radii);
            foreach (var blur in new[] { 0, 6 })
            {
                var recorder = new PictureRecorder();
                recorder.DrawShadow(shape, new Shadow { Color = Colors.Black, Offset = new(3, 4), Blur = blur, Spread = spread });
                var command = Assert.ContainsSingle(recorder.Content.Commands.ToArray());
                var actual = blur > 0 ? recorder.Content.GetShadow(command.Shape).Source
                    : recorder.Content.GetRoundedRect(command.Kind, command.Shape);
                var wanted = Create(shape.Rect.Inflate(spread).Offset(new SizeF64(3, 4)), expected);
                Assert.AreEqual(wanted.Rect, actual.Rect, name);
                CheckRadius(wanted.TopLeftRadius, actual.TopLeftRadius, name);
                CheckRadius(wanted.TopRightRadius, actual.TopRightRadius, name);
                CheckRadius(wanted.BottomRightRadius, actual.BottomRightRadius, name);
                CheckRadius(wanted.BottomLeftRadius, actual.BottomLeftRadius, name);
            }
        }

        static RoundedRectF64 Create(RectF64 rect, SizeF64[] radii) => new(rect, radii[0], radii[1 % radii.Length], radii[2 % radii.Length], radii[3 % radii.Length]);

        static void CheckRadius(SizeF64 expected, SizeF64 actual, string name)
        {
            Assert.AreEqual(expected.Width, actual.Width, 1e-5, name);
            Assert.AreEqual(expected.Height, actual.Height, 1e-5, name);
        }
    }

    [TestMethod]
    public void OtherSpreads_ChangeTheRadiiByTheirLength()
    {
        // The rule for small corners is only for an outer shadow that is larger than its shape.
        Assert.AreEqual(new RoundedRectF64(new(15, 25, 105, 75), 3), GetSource(new Shadow { Spread = -5 }));
        Assert.AreEqual(new RoundedRectF64(new(20, 30, 100, 70), 0), GetSource(new Shadow { Spread = -10 }));
        Assert.AreEqual(new RoundedRectF64(new(15, 25, 105, 75), 3), GetSource(new Shadow { Spread = 5, IsInner = true }));
        Assert.AreEqual(new RoundedRectF64(new(-10, 0, 130, 100), 28), GetSource(new Shadow { Spread = -20, IsInner = true }));

        static RoundedRectF64 GetSource(Shadow shadow)
        {
            var recorder = new PictureRecorder();
            recorder.DrawShadow(s_shape, shadow with { Color = Colors.Black, Blur = 4 });
            return recorder.Content.GetShadow(Assert.ContainsSingle(recorder.Content.Commands.ToArray()).Shape).Source;
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void WrongNumbers_DrawNothing(double number)
    {
        var recorder = new PictureRecorder();
        foreach (var isInner in new[] { false, true })
        {
            var shadow = new Shadow { Color = Colors.Black, Blur = 5, IsInner = isInner };
            recorder.DrawShadow(s_shape, shadow with { Blur = number });
            recorder.DrawShadow(s_shape, shadow with { Spread = number });
            recorder.DrawShadow(s_shape, shadow with { Offset = new(number, 0) });
            recorder.DrawShadow(s_shape, shadow, Matrix3x2F64.CreateTranslation(0, number));
            recorder.DrawShadow(new RectF64(0, 0, number, 10), shadow);
            recorder.DrawShadow(default, shadow);
            recorder.DrawShadow(s_shape, shadow with { Color = Colors.Transparent });
        }
        Assert.IsTrue(recorder.IsEmpty);
        Assert.AreEqual(default, recorder.Bounds);
    }

    [TestMethod]
    public void ALayerWithAShadow_GivesItItsOpacity()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5f))
        {
            recorder.DrawShadow(s_shape, new Shadow { Color = Colors.Black.WithAlpha(0.5f), Blur = 10 });
        }
        var command = Assert.ContainsSingle(recorder.Content.Commands.ToArray());
        Assert.AreEqual((PictureCommandKind.Shadow, 0.25f), (command.Kind, command.Color.A));
    }

    [TestMethod]
    public void Example_OfTheDocs()
    {
        // The code of site/docs/effects.md. Change both together.
        var recorder = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
        recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25), Offset = new SizeF64(0, 4), Blur = 16 });
        recorder.FillRoundedRect(card, Colors.White);
        var field = new RoundedRectF64(new RectF64(40, 40, 200, 70), 4);
        recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true });

        PictureCommandKind[] expected = [PictureCommandKind.Shadow, PictureCommandKind.UniformRoundedRect, PictureCommandKind.Shadow];
        CollectionAssert.AreEqual(expected, recorder.Content.Commands.ToArray().Select(command => command.Kind).ToArray());
        Assert.AreEqual(new RectF64(-4, 0, 244, 148), recorder.Bounds);
    }
}
