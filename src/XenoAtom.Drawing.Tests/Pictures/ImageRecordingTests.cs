namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class ImageRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly Bitmap s_image = Bitmap.Create(new(64, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (_, _) => { });

    [TestMethod]
    public void Images_KeepTheirNumbers()
    {
        var transform = Matrix3x2F64.CreateScale(2);
        var recorder = new PictureRecorder();
        recorder.DrawImage(s_image, s_rect);
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Source = new RectF64(1, 2, 3.5, 4), Filter = ImageFilter.Cubic, Opacity = 0.5f }, transform);
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new RectF64(8, -5, 56, 20), NineSlicePixelsPerUnit = 2 });
        Assert.AreEqual(new RectF64(10, 20, 220, 140), recorder.Bounds);
        var content = recorder.Finish().Content;

        Assert.AreEqual(1, content.Objects.Length);
        Check(content, 0, PictureCommandKind.Image, ImageFilter.LinearMipmap, 1, new(0, 0, 64, 32));
        Check(content, 1, PictureCommandKind.Image, ImageFilter.Cubic, 0.5f, new(1, 2, 3.5, 4));
        Assert.AreEqual(transform, content.GetTransform(content.Commands[1].Transform));
        Check(content, 2, PictureCommandKind.ImageInParts, ImageFilter.LinearMipmap, 1, new(0, 0, 64, 32));

        // What is outside of the image does not count, so there is no part at the top.
        Assert.AreEqual(new RectF64(14, 20, 106, 64), content.GetImageParts(content.Commands[2].Shape).Middle);

        static void Check(PictureContent content, int index, PictureCommandKind kind, ImageFilter filter, float opacity, RectF64 source)
        {
            var command = content.Commands[index];
            Assert.AreEqual(kind, command.Kind);
            Assert.AreEqual(filter, command.Filter);
            Assert.IsTrue(command.IsImage && command.HasSource);
            Assert.AreEqual(opacity, command.Opacity);
            Assert.AreSame(s_image, content.GetImage(command));
            Assert.AreEqual((source, s_rect), content.GetImageRects(command.Shape));
        }
    }

    [TestMethod]
    public void Images_KeepTheirTint()
    {
        // The color comes after the numbers of the place, also after those of nine parts. Light above 1 stays, and an alpha above 1 is 1.
        var recorder = new PictureRecorder();
        recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = Color.FromLinear(3, -0.25f, 0.5f, 0.75f), ReadsBesideSource = true });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = Color.FromLinear(0, 1, 0, 7), NineSliceCenter = new RectF64(8, 8, 16, 16) });
        recorder.DrawImage(s_image, s_rect);
        var content = recorder.Finish().Content;
        var (first, second, third) = (content.Commands[0], content.Commands[1], content.Commands[2]);
        Assert.AreEqual((true, true, false), (first.HasTint, second.HasTint, third.HasTint));
        Assert.AreEqual((true, false, false), (first.ReadsBesideSource, second.ReadsBesideSource, third.ReadsBesideSource));
        Assert.AreEqual(Color.FromLinear(3, -0.25f, 0.5f, 0.75f), content.GetTint(first));
        Assert.AreEqual(Color.FromLinear(0, 1, 0, 1), content.GetTint(second));
        Assert.AreEqual((12, 17, 8), (content.GetNumbersOfImage(first).Length, content.GetNumbersOfImage(second).Length, content.GetNumbersOfImage(third).Length));
        Assert.AreEqual((new RectF64(0, 0, 64, 32), s_rect), content.GetImageRects(first.Shape));
        Assert.AreEqual(new RectF64(18, 28, 62, 54), content.GetImageParts(second.Shape).Middle);
    }

    [TestMethod]
    public void Images_TakeOptionsOrAMatrix()
    {
        // The compiler could take new() and default for both.
        var transform = Matrix3x2F64.CreateScale(2);
        var recorder = new PictureRecorder();
        recorder.DrawImage(s_image, s_rect, transform);
        recorder.DrawImage(s_image, s_rect, new() { Opacity = 0.5 });
        recorder.DrawImage(s_image, s_rect, default);
        var content = recorder.Finish().Content;
        Assert.AreEqual((1f, transform), (content.Commands[0].Opacity, content.GetTransform(content.Commands[0].Transform)));
        Assert.AreEqual((0.5f, Matrix3x2F64.Identity), (content.Commands[1].Opacity, content.GetTransform(content.Commands[1].Transform)));
        Assert.AreEqual((1f, Matrix3x2F64.Identity), (content.Commands[2].Opacity, content.GetTransform(content.Commands[2].Transform)));
    }

    [TestMethod]
    public void TheDefaultOptions_ChangeNothing()
    {
        ImageOptions options = default;
        Assert.IsNull(options.Source);
        Assert.IsNull(options.NineSliceCenter);
        Assert.AreEqual(1, options.NineSlicePixelsPerUnit);
        Assert.AreEqual(1, options.Opacity);
        Assert.AreEqual(ImageFilter.LinearMipmap, options.Filter);
        Assert.IsNull(options.TintColor);
        Assert.IsFalse(options.ReadsBesideSource);
    }

    [TestMethod]
    public void EachOption_Counts()
    {
        ImageOptions[] all =
        [
            default, new() { Source = s_rect }, new() { NineSliceCenter = s_rect }, new() { NineSlicePixelsPerUnit = 2 }, new() { Filter = ImageFilter.Pixelated }, new() { Opacity = 0.5 },
            new() { TintColor = Colors.Red }, new() { TintColor = Colors.White }, new() { ReadsBesideSource = true },
        ];
        for (var i = 0; i < all.Length; i++)
        {
            for (var j = 0; j < all.Length; j++)
            {
                Assert.AreEqual(i == j, all[i] == all[j], $"{i}, {j}");
            }
        }
    }

    [TestMethod]
    public void AFilterThatDoesNotExist_IsTheDefault()
    {
        foreach (var value in new[] { -1, 5, 16, 0x7FFFFFFF, int.MinValue })
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(s_image, s_rect, new ImageOptions { Filter = (ImageFilter)value });
            var command = recorder.Content.Commands[0];
            Assert.AreEqual(PictureCommandKind.Image, command.Kind);
            Assert.AreEqual(ImageFilter.LinearMipmap, command.Filter);
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void NumbersThatAreNotFinite_DrawNothing(double bad)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4; i++)
        {
            var rect = new RectF64(i == 0 ? bad : 10, i == 1 ? bad : 10, i == 2 ? bad : 20, i == 3 ? bad : 20);
            recorder.DrawImage(s_image, rect);
            recorder.DrawImage(s_image, s_rect, new ImageOptions { Source = rect });
            recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = rect });
        }
        for (var i = 0; i < 6; i++)
        {
            var transform = new Matrix3x2F64(i == 0 ? bad : 1, i == 1 ? bad : 0, i == 2 ? bad : 0, i == 3 ? bad : 1, i == 4 ? bad : 0, i == 5 ? bad : 0);
            recorder.DrawImage(s_image, s_rect, transform);
        }
        for (var i = 0; i < 4; i++)
        {
            var tint = Color.FromLinear((float)(i == 0 ? bad : 1), (float)(i == 1 ? bad : 1), (float)(i == 2 ? bad : 1), (float)(i == 3 ? bad : 1));
            recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = tint });
        }
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Opacity = bad });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new RectF64(8, 8, 16, 16), NineSlicePixelsPerUnit = bad });
        Assert.IsTrue(recorder.IsEmpty);
    }

    [TestMethod]
    public void WhatCannotBeSeen_IsNotRecorded()
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(s_image, default);
        recorder.DrawImage(s_image, new(20, 10, 10, 20));
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Source = default(RectF64) });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Source = new RectF64(-1e308, 0, 1e308, 32) }); // Its width is infinite
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = default(RectF64) });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new RectF64(64, 0, 80, 32) }); // Beside the image
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new RectF64(8, 8, 16, 16), NineSlicePixelsPerUnit = 0 });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Opacity = 0 });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { Opacity = -1 });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = Colors.Red.WithAlpha(0) });
        recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = Colors.Red.WithAlpha(-1) });
        using (recorder.Clip(new RectF64(200, 200, 300, 300)))
        {
            recorder.DrawImage(s_image, s_rect);
        }
        Assert.IsTrue(recorder.IsEmpty);

        foreach (var opacity in (double[])[2, double.MaxValue])
        {
            recorder.Clear();
            recorder.DrawImage(s_image, s_rect, new ImageOptions { Opacity = opacity });
            Assert.AreEqual(1, recorder.Content.Commands[0].Opacity);
        }
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(3.0)]
    [DataRow(double.NaN)]
    public void PixelsPerUnit_AreOnlyForNineParts(double value)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSlicePixelsPerUnit = value });
        recorder.DrawImage(s_image, s_rect);
        var content = recorder.Finish().Content;
        Assert.AreEqual(2, content.Commands.Length);
        Assert.AreEqual(content.Commands[1].Kind, content.Commands[0].Kind);
        Assert.AreEqual(content.GetImageRects(content.Commands[1].Shape), content.GetImageRects(content.Commands[0].Shape));
    }

    [TestMethod]
    public void Null_Throws()
    {
        var recorder = new PictureRecorder();
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawImage(null!, s_rect));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawImage(null!, s_rect, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawImage(null!, s_rect, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawImage(null!, s_rect, default, Matrix3x2F64.Identity));
    }

    [TestMethod]
    public void Recording_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 3; i++)
        {
            Record(recorder);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Record(recorder);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        static void Record(PictureRecorder recorder)
        {
            recorder.Clear();
            for (var i = 0; i < 50; i++)
            {
                recorder.DrawImage(s_image, s_rect);
                recorder.FillRect(s_rect, Colors.Red);
                recorder.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new RectF64(8, 8, 16, 16), Opacity = 0.5f }, Matrix3x2F64.CreateTranslation(i, i));
                recorder.DrawImage(s_image, s_rect, new ImageOptions { TintColor = Colors.Red, ReadsBesideSource = true });
            }
        }
    }

    [TestMethod]
    public void TheCornersOfParts_KeepTheirSize()
    {
        // Corners of 10 and 20 pixels to the left and to the right, and of 4 and 8 at the top and at the bottom.
        var (source, center) = (new RectF64(2, 1, 62, 31), new RectF64(12, 5, 42, 23));
        var parts = new ImageParts(source, center, 1, new(100, 200, 300, 260));
        Assert.AreEqual(new RectF64(110, 204, 280, 252), parts.Middle);
        Assert.AreEqual((new RectF64(2, 1, 12, 5), new RectF64(100, 200, 110, 204)), parts.GetPart(0, 0));
        Assert.AreEqual((new RectF64(12, 1, 42, 5), new RectF64(110, 200, 280, 204)), parts.GetPart(1, 0));
        Assert.AreEqual((center, parts.Middle), parts.GetPart(1, 1));
        Assert.AreEqual((new RectF64(42, 23, 62, 31), new RectF64(280, 252, 300, 260)), parts.GetPart(2, 2));

        // For a display with a scale of 2, the same number of pixels is half as large.
        parts = new ImageParts(source, center, 2, new(100, 200, 300, 260));
        Assert.AreEqual(new RectF64(105, 202, 290, 256), parts.Middle);
    }

    [TestMethod]
    public void TheCornersOfParts_ShrinkTogether()
    {
        // 30 pixels of corners in a width of 15, so all are half as large, also where there is room.
        var (source, center) = (new RectF64(2, 1, 62, 31), new RectF64(12, 5, 42, 23));
        var parts = new ImageParts(source, center, 1, new(100, 200, 115, 260));
        Assert.AreEqual(new RectF64(105, 202, 105, 256), parts.Middle);

        // The height decides.
        parts = new ImageParts(source, center, 1, new(100, 200, 200, 203));
        Assert.AreEqual(new RectF64(102.5, 201, 195, 201), parts.Middle);
    }

    [TestMethod]
    public void Parts_AreFinite_WithAnyNumbers()
    {
        double[] numbers = [0, double.Epsilon, 1e-300, 1e-9, 1, 50.5, 1e9, 1e300, double.MaxValue];
        var random = new Random(1);
        for (var i = 0; i < 100_000; i++)
        {
            var source = GetRect();
            var center = RectF64.Intersect(GetRect(), source);
            var destination = GetRect();
            var scale = numbers[random.Next(1, numbers.Length)];
            if (source.IsEmpty || !source.Size.IsFinite || center.IsEmpty || destination.IsEmpty)
            {
                continue;
            }
            var middle = new ImageParts(source, center, scale, destination).Middle;
            Assert.IsTrue(middle.IsFinite, $"{source}, {center}, {scale}, {destination}: {middle}");
            Assert.IsTrue(middle.Left >= destination.Left && middle.Left <= middle.Right && middle.Right <= destination.Right);
            Assert.IsTrue(middle.Top >= destination.Top && middle.Top <= middle.Bottom && middle.Bottom <= destination.Bottom);
        }

        RectF64 GetRect() => new(GetNumber(), GetNumber(), GetNumber(), GetNumber());

        double GetNumber() => numbers[random.Next(numbers.Length)] * (random.Next(2) * 2 - 1);
    }
}
