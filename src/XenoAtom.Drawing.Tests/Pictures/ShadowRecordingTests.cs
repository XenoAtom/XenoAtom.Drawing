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
        // The code of doc/effects.md. Change both together.
        var recorder = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
        recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25f), Offset = new SizeF64(0, 4), Blur = 16 });
        recorder.FillRoundedRect(card, Colors.White);
        var field = new RoundedRectF64(new RectF64(40, 40, 200, 70), 4);
        recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3f), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true });

        PictureCommandKind[] expected = [PictureCommandKind.Shadow, PictureCommandKind.UniformRoundedRect, PictureCommandKind.Shadow];
        CollectionAssert.AreEqual(expected, recorder.Content.Commands.ToArray().Select(command => command.Kind).ToArray());
        Assert.AreEqual(new RectF64(-4, 0, 244, 148), recorder.Bounds);
    }
}
