using System.Diagnostics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests what is known of the pictures that steps of a filter draw, before something is rendered.</summary>
[TestClass]
public sealed class PictureFilterRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 30, 40);
    private static readonly Size32 s_size = new(200, 100);

    [TestMethod]
    public void NoPicture_Throws() => Assert.ThrowsExactly<ArgumentNullException>(static () => new PictureFilter(null!));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APictureOfAStep_IsNotDeeperThanTheLimit(bool isBelow)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var picture = recorder.Finish();
        for (var depth = 2; depth <= Picture.MaxDepth; depth++)
        {
            RecordStep(recorder, picture, isBelow);
            picture = recorder.Finish();
            Assert.IsFalse(picture.IsEmpty);
            Assert.AreEqual(depth, picture.Depth);
            Assert.AreEqual(PictureEffects.None, picture.Effects & PictureEffects.LacksPicture);
        }

        // One more is too deep. The frame knows it, also if a picture with this layer is drawn.
        RecordStep(recorder, picture, isBelow);
        Assert.IsTrue(recorder.IsEmpty);
        var last = recorder.Finish();
        recorder.Draw(last);
        foreach (var content in (Picture[])[last, recorder.Finish()])
        {
            Assert.AreEqual(RenderLimitKinds.Nesting, new BitmapRenderer().Render(new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear), content, default).OmittedBy);
        }
    }

    [TestMethod]
    public void ThePlaceOfAPicture_IsTheOneOfTheLayer()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var picture = recorder.Finish();
        RecordStep(recorder, picture, isBelow: false);
        Assert.AreEqual(s_rect, recorder.Finish().OuterBounds);

        // Only what a step after it shows of it counts, and an empty picture shows nothing.
        recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(100, 0)) { Input = new PictureFilter(picture) } }).Dispose();
        Assert.AreEqual(s_rect.Offset(new(100, 0)), recorder.Finish().OuterBounds);
        recorder.Layer(new LayerOptions { Filter = new PictureFilter(picture) { Region = new(0, 0, 20, 100) } }).Dispose();
        Assert.AreEqual(new RectF64(10, 20, 20, 40), recorder.Finish().OuterBounds);
        RecordStep(recorder, Picture.Empty, isBelow: false);
        Assert.IsTrue(recorder.Finish().OuterBounds.IsEmpty);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnImageInAStep_IsKnown(bool isBelow)
    {
        var bitmap = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (_, _) => { });
        foreach (var (image, isLive) in new (ImageSource, bool)[] { (bitmap, false), (new WritableBitmap(bitmap), true) })
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, s_rect);
            RecordStep(recorder, recorder.Finish(), isBelow);
            var picture = recorder.Finish();
            Assert.AreEqual((true, isLive), (picture.HasImages, picture.HasLiveImages));
            Assert.AreEqual((false, false), (recorder.Content.HasImages, recorder.Content.HasLiveImages));

            // The place where it is visible decides, and not the one of the picture.
            var images = new VisibleImages();
            images.Update(picture, default, new(0, 0, 200, 100));
            Assert.AreEqual(1, images.Items.Length);
            Assert.AreSame(image, images.Items[0].Image);
            images.Update(picture, default, new(100, 0, 200, 100));
            Assert.IsTrue(images.Items.IsEmpty);
            recorder.DrawImage(image, s_rect);
            recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(100, 0)) { Input = new PictureFilter(recorder.Finish()) } }).Dispose();
            images.Update(recorder.Finish(), default, new(100, 0, 200, 100));
            Assert.AreEqual(1, images.Items.Length);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangedImageInAStep_ChangesAllOfTheFilter(bool isBelow)
    {
        var bitmap = new WritableBitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_rect);
        var inner = recorder.Finish();
        recorder.FillRect(new(0, 0, 200, 100), Colors.White);
        recorder.Draw(inner, Matrix3x2F64.CreateTranslation(150, 50));
        RecordStep(recorder, inner, isBelow);
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        Update();
        Assert.IsTrue(Update().IsEmpty);

        using (bitmap.LockWrite(new(1, 1, 2, 2)))
        {
        }
        var area = Update();
        Assert.IsTrue(Contains(area, new Rect32(10, 20, 30, 40)), $"{area}");
        Assert.IsTrue(Contains(area, new Rect32(165, 75, 170, 80)), $"{area}");
        Assert.IsFalse(Contains(area, new Rect32(100, 0, 101, 1)), $"{area}");
        Assert.IsTrue(Update().IsEmpty);

        PixelArea Update()
        {
            history.Update(picture, default);
            var changes = history.GetArea(s_size, 1);
            history.EndFrame();
            return changes;
        }
    }

    /// <summary>An image can be a picture with such a step too. Its images are searched while the ones of the outer step are.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangedImageInAStepOfAPictureImage_ChangesBoth(bool isBelow)
    {
        var bitmaps = new WritableBitmap[4];
        var recorder = new PictureRecorder();
        for (var i = 0; i < bitmaps.Length; i++)
        {
            bitmaps[i] = new(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        }
        RecordStep(recorder, RecordImage(bitmaps[0]), isBelow);
        recorder.DrawImage(bitmaps[1], s_rect);
        var image = new PictureImage(recorder.Finish(), new(0, 0, 200, 100), new(200, 100));

        // What waits before the image, and what comes after it
        recorder.Draw(RecordImage(bitmaps[2]));
        using (recorder.Layer(0.5f))
        {
            recorder.DrawImage(bitmaps[3], s_rect);
        }
        recorder.DrawImage(image, new(0, 0, 200, 100));
        RecordStep(recorder, recorder.Finish(), isBelow);
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        Update();
        Assert.IsTrue(Update().IsEmpty);
        for (var i = 0; i < bitmaps.Length; i++)
        {
            using (bitmaps[i].LockWrite(new(1, 1, 2, 2)))
            {
            }
            var area = Update();
            Assert.IsTrue(Contains(area, new Rect32(10, 20, 30, 40)), $"{i}: {area}");
            Assert.IsTrue(Update().IsEmpty, $"{i}");
        }

        Picture RecordImage(WritableBitmap bitmap)
        {
            var inner = new PictureRecorder();
            inner.DrawImage(bitmap, s_rect);
            return inner.Finish();
        }

        PixelArea Update()
        {
            history.Update(picture, default);
            var changes = history.GetArea(s_size, 1);
            history.EndFrame();
            return changes;
        }
    }

    /// <summary>Many steps can draw the same picture, in a layer that other pictures draw very often. Then a change is not searched for ever.</summary>
    [TestMethod]
    public void ManyStepsWithTheSamePicture_AreCompared()
    {
        var bitmap = new WritableBitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4096; i++)
        {
            recorder.DrawImage(bitmap, s_rect);
        }
        var step = recorder.Finish();
        RecordStep(recorder, new MergeFilter([.. Enumerable.Range(0, 128).Select(_ => new PictureFilter(step))]), isBelow: false);
        var picture = recorder.Finish();
        for (var i = 0; i < 16; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        var (history, watch) = (new RedrawHistory(), Stopwatch.StartNew());
        for (var i = 0; i < 3; i++)
        {
            using (bitmap.LockWrite(new(1, 1, 2, 2)))
            {
            }
            history.Update(picture, default);
            Assert.IsTrue(Contains(history.GetArea(s_size, 1), new Rect32(10, 20, 30, 40)));
            history.EndFrame();
        }
        Assert.IsLessThan(10, watch.Elapsed.TotalSeconds);
    }

    private static bool Contains(PixelArea area, Rect32 rect) => Enumerable.Range(0, area.Count).Any(i => area[i].Contains(rect));

    // Without a content, only the step shows something.
    private static void RecordStep(PictureRecorder recorder, Picture picture, bool isBelow) => RecordStep(recorder, new PictureFilter(picture), isBelow);

    private static void RecordStep(PictureRecorder recorder, LayerFilter filter, bool isBelow)
        => recorder.Layer(isBelow ? new LayerOptions { BackdropFilter = filter, BackdropArea = s_rect } : new LayerOptions { Filter = filter }).Dispose();
}
