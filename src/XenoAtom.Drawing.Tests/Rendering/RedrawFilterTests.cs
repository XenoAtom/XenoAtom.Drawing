using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests which pixels change around a blur and a backdrop, and which ones a renderer has to draw for them.</summary>
[TestClass]
public sealed class RedrawFilterTests
{
    private const double Blur = 20;

    private static readonly Size32 s_size = new(2000, 1000);
    private static readonly Rect32 s_view = new(0, 0, 2000, 1000);
    private static readonly int s_reach = BlurFormula.GetReach(Blur / 2);
    private static readonly ColorMatrix s_gray = ColorMatrix.CreateSaturation(0);

    [TestMethod]
    public void AChangeInABlurredLayer_IsAsLargeAsItsBlur()
    {
        var recorder = new PictureRecorder();
        Assert.IsTrue(GetArea(Record(Colors.Red), Record(Colors.Red)).IsEmpty);
        CheckArea([new(500 - s_reach, 300 - s_reach, 520 + s_reach, 310 + s_reach)], GetArea(Record(Colors.Red), Record(Colors.Blue)));

        // It ends where the layer ends, or its clip.
        var end = 800 + (int)Math.Ceiling(Blur / 2 * PictureLayerFilter.ReachOfBlur);
        CheckArea([new(780 - s_reach, 300 - s_reach, end, 310 + s_reach)], GetArea(Record(Colors.Red, 780), Record(Colors.Blue, 780)));
        CheckArea([new(500 - s_reach, 300 - s_reach, 510, 310 + s_reach)], GetArea(Record(Colors.Red, clip: 510), Record(Colors.Blue, clip: 510)));

        // With another matrix, another opacity or another size, all of it changes.
        Rect32 all = new(400 - (end - 800), 200 - (end - 800), end, 600 + (end - 800));
        CheckArea([all], GetArea(Record(Colors.Red), Record(Colors.Red, scale: 1.5)), 4);
        CheckArea([all], GetArea(Record(Colors.Red), Record(Colors.Red, opacity: 0.6f)), 4);
        CheckArea([new(all.Left, all.Top, all.Right + 1, all.Bottom)], GetArea(Record(Colors.Red), Record(Colors.Red, right: 801)), 4);

        Picture Record(Color color, double left = 500, double clip = 2000, double scale = 1, float opacity = 0.5f, double right = 800)
        {
            recorder.FillRect(s_view, Colors.White);
            using (recorder.Clip(new RectF64(0, 0, clip, 1000)))
            using (recorder.Layer(new LayerOptions { Blur = Blur, Opacity = opacity, ColorMatrix = ColorMatrix.CreateBrightness((float)scale * 0.5f) }))
            {
                recorder.FillRect(new(400, 200, right, 600), Colors.Gold);
                recorder.FillRect(new(left, 300, left + 20, 310), color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AChangeInALayerWithAGraph_ReachesAsFarAsItsSteps()
    {
        var recorder = new PictureRecorder();
        var gray = new ColorMatrixFilter(s_gray);
        var shadow = new DropShadowFilter(new(30, 40), Blur, Colors.Black) { Input = gray };
        Assert.IsTrue(GetArea(Record(shadow, Colors.Red), Record(shadow, Colors.Red)).IsEmpty);
        CheckArea([new(500, 300, 520, 310)], GetArea(Record(gray, Colors.Red), Record(gray, Colors.Blue)));

        // The picture and its shadow. The way between them counts for all sides.
        var area = GetArea(Record(shadow, Colors.Red), Record(shadow, Colors.Blue));
        CheckArea([new(500, 300, 550 + s_reach, 350 + s_reach)], area, s_reach + 45);

        // Between two pixels, a picture that moves is in one more than its bounds.
        CheckArea([new(540, 300, 562, 310)], GetArea(RecordBetweenPixels(Colors.Red), RecordBetweenPixels(Colors.Blue)), 45);

        // Another number changes the whole layer, and so does another graph, also if its steps have the same numbers.
        var reach = (int)Math.Ceiling(Blur / 2 * PictureLayerFilter.ReachOfBlur);
        Rect32 all = new(400, 200, 830 + reach, 640 + reach);
        foreach (var after in (Picture[])[
            Record(shadow, Colors.Red, new FilterChange(shadow, new(30, 40), Blur, Colors.Teal)), Record(shadow, Colors.Red, new FilterChange(gray, ColorMatrix.CreateSaturation(0.5))),
            Record(new DropShadowFilter(new(30, 40), Blur, Colors.Black) { Input = gray }, Colors.Red)])
        {
            CheckArea([all], GetArea(Record(shadow, Colors.Red), after), reach + 5);
        }

        // Changes that give the numbers of the steps are none.
        Assert.IsTrue(GetArea(Record(shadow, Colors.Red), Record(shadow, Colors.Red, new FilterChange(gray, s_gray))).IsEmpty);

        Picture RecordBetweenPixels(Color color)
        {
            using (recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(40.5, 0)) }))
            {
                recorder.FillRect(new(500.5, 300, 520.5, 310), color);
            }
            return recorder.Finish();
        }

        Picture Record(LayerFilter filter, Color color, params ReadOnlySpan<FilterChange> changes)
        {
            recorder.FillRect(s_view, Colors.White);
            using (recorder.Layer(new LayerOptions { Filter = filter }, changes))
            {
                recorder.FillRect(new(400, 200, 800, 600), Colors.Gold);
                recorder.FillRect(new(500, 300, 520, 310), color);
            }
            return recorder.Finish();
        }
    }

    /// <summary>A tile without a region repeats its input everywhere. Only the steps after it say where this can be seen, however far away that is.</summary>
    [TestMethod]
    public void AChangeInATile_IsSeenWhereAStepAfterItShowsIt()
    {
        var recorder = new PictureRecorder();
        var tile = new TileFilter { Input = new CropFilter(new(0, 0, 8, 8)) };
        var filter = new CropFilter(new(1512, 0, 1520, 8)) { Input = tile };
        CheckArea([new(1512, 0, 1520, 8)], GetArea(Record(filter, Colors.Red), Record(filter, Colors.Blue)), 2000);
        filter = new CropFilter(new(1512, 700, 1520, 708)) { Input = new OffsetFilter(new(300, 200)) { Input = tile } };
        CheckArea([new(1512, 700, 1520, 708)], GetArea(Record(filter, Colors.Red), Record(filter, Colors.Blue)), 2000);

        Picture Record(LayerFilter filter, Color color)
        {
            using (recorder.Layer(new LayerOptions { Filter = filter }))
            {
                recorder.FillRect(new(0, 0, 8, 8), Colors.Gold);
                recorder.FillRect(new(2, 2, 6, 6), color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-300_000_000)] // The input itself is outside the usual comparison window.
    public void AnUnboundedTileChangesOnlyWithItsInputOrNumbers(int x)
    {
        var recorder = new PictureRecorder();
        var crop = new CropFilter(new(x, 0, x + 8, 8));
        var tile = new TileFilter { Input = crop };
        var first = Record(Colors.Red, 8);
        Assert.IsTrue(GetArea(first, Record(Colors.Red, 8)).IsEmpty);
        Assert.IsTrue(GetArea(first, Record(Colors.Blue, 8)).IsEverything);
        Assert.IsTrue(GetArea(first, Record(Colors.Red, 6)).IsEverything);

        Picture Record(Color color, int width)
        {
            using (recorder.Layer(new LayerOptions { Filter = tile }, [new FilterChange(crop, new RectF64(x, 0, x + width, 8))]))
            {
                recorder.FillRect(new(x, 0, x + 8, 8), Colors.Gold);
                recorder.FillRect(new(x + 2, 2, x + 6, 6), color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnUnboundedTileSeesLiveImages(bool inFilter)
    {
        var recorder = new PictureRecorder();
        var bitmap = new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var area = new RectF64(0, 0, 8, 8);
        recorder.DrawImage(bitmap, area);
        var image = recorder.Finish();
        var tile = new TileFilter { Input = new CropFilter(area) { Input = inFilter ? new PictureFilter(image) : LayerFilter.Source } };
        using (recorder.Layer(new LayerOptions { Filter = tile }))
        {
            if (!inFilter)
            {
                recorder.DrawImage(bitmap, area);
            }
        }
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        Frame(0);
        Assert.IsTrue(Frame(1).IsEmpty);
        using (var pixels = bitmap.LockWrite())
        {
            pixels.GetRow(0).Fill(255);
        }
        Assert.IsTrue(Frame(1).IsEverything);
        Assert.IsTrue(Frame(1).IsEmpty);

        PixelArea Frame(int age)
        {
            history.Update(picture, default);
            var changed = history.GetArea(s_size, age);
            history.EndFrame(default);
            return changed;
        }
    }

    [TestMethod]
    public void ATinyClipAndNestedCommandsAreComparedBeforeTiling()
    {
        var recorder = new PictureRecorder();
        var pixel = new RectF64(0, 0, 8e-9, 8e-9);
        var tile = new TileFilter { Input = new CropFilter(pixel) };
        var filter = new ColorMatrixFilter(s_gray);
        var first = Record(Colors.Red, s_gray);
        Assert.IsTrue(GetArea(first, Record(Colors.Red, s_gray)).IsEmpty);
        Assert.IsTrue(GetArea(first, Record(Colors.Blue, s_gray)).IsEverything);
        Assert.IsTrue(GetArea(first, Record(Colors.Red, ColorMatrix.Identity)).IsEverything);

        Picture Record(Color color, ColorMatrix matrix)
        {
            using (recorder.Layer(new LayerOptions { Filter = tile }, Matrix3x2F64.CreateScale(1e9)))
            using (recorder.Clip(pixel))
            using (recorder.Layer(new LayerOptions { Filter = filter }, [new FilterChange(filter, matrix)]))
            {
                recorder.FillRect(pixel, color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AWriteBesideTheSourceCanChangeAnUnboundedTile()
    {
        var recorder = new PictureRecorder();
        var image = new WritableBitmap(new(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var area = new RectF64(0, 0, 128, 128);
        var tile = new TileFilter { Input = new CropFilter(area) };
        using (recorder.Layer(new LayerOptions { Filter = tile }, Matrix3x2F64.CreateScale(1.0 / 64)))
        {
            recorder.DrawImage(image, area, new ImageOptions { Source = new RectF64(32, 0, 160, 128), ReadsBesideSource = true });
        }
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        history.Update(picture, default);
        history.GetArea(s_size, 0);
        history.EndFrame(default);
        using (var write = image.LockWrite(new Rect32(0, 0, 8, 128)))
        {
            for (var y = 0; y < 128; y++)
            {
                write.GetRow(y).Fill(255);
            }
        }
        history.Update(picture, default);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
    }

    [TestMethod]
    public void AnUnboundedTileComparesWhatIsInsideAPlane()
    {
        var recorder = new PictureRecorder();
        var area = new RectF64(0, 0, 8, 8);
        var tile = new TileFilter { Input = new CropFilter(area) };
        var first = Record(Colors.Red);
        Assert.IsTrue(GetArea(first, Record(Colors.Red)).IsEmpty);
        Assert.IsTrue(GetArea(first, Record(Colors.Blue)).IsEverything);

        Picture Record(Color color)
        {
            using (recorder.Layer(new LayerOptions { Filter = tile }))
            using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
            {
                recorder.FillRect(area, color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void RepeatedTilesRespectTheVisitBudget()
    {
        var recorder = new PictureRecorder();
        var area = new RectF64(0, 0, 8, 8);
        var tile = new TileFilter { Input = new CropFilter(area) };
        using (recorder.Layer(new LayerOptions { Filter = tile }))
        {
            recorder.DrawImage(new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), area);
            for (var i = 0; i < 2048; i++)
            {
                recorder.FillRect(area, Colors.Teal);
            }
        }
        var part = recorder.Finish();
        Assert.IsTrue(GetArea(Repeat(2), Repeat(2)).IsEmpty);
        Assert.IsTrue(GetArea(Repeat(512), Repeat(512)).IsEverything);

        Picture Repeat(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Draw(part);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AnUnboundedTileCanShowAChangeBelowAnUnchangedLayer()
    {
        var recorder = new PictureRecorder();
        var area = new RectF64(0, 0, 8, 8);
        var tile = new TileFilter { Input = new CropFilter(area) };
        var options = new LayerOptions { Filter = tile, BackdropFilter = new BlurFilter(2), BackdropArea = area };
        Assert.IsTrue(GetArea(Record(Colors.Red), Record(Colors.Red)).IsEmpty);
        Assert.IsTrue(GetArea(Record(Colors.Red), Record(Colors.Blue)).IsEverything);

        Picture Record(Color color)
        {
            recorder.FillRect(area, color);
            recorder.Layer(options).Dispose();
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void WhatIsBesideTheTarget_CanBeSeenInABlur()
    {
        var recorder = new PictureRecorder();
        CheckArea([new(0, 300 - s_reach, s_reach - 5, 310 + s_reach)], GetArea(Record(Colors.Red), Record(Colors.Blue)));

        // A backdrop can bring it there too, and the layer around it moves it farther.
        CheckArea([new(0, 300 - 2 * s_reach, s_reach - 20, 310 + 2 * s_reach)], GetArea(Record(Colors.Red, -30, -20), Record(Colors.Blue, -30, -20)));

        // The layer has no more pixels than its blur reads, and the backdrop repeats the last ones of them.
        Assert.IsTrue(GetArea(Record(Colors.Red, -s_reach - 2), Record(Colors.Blue, -s_reach - 2)).IsEmpty);
        Assert.IsTrue(GetArea(Record(Colors.Red, -s_reach - 2, -20), Record(Colors.Blue, -s_reach - 2, -20)).IsEmpty);

        Picture Record(Color color, double right = -5, double? glass = null)
        {
            using (recorder.Layer(new LayerOptions { Blur = Blur }))
            {
                recorder.FillRect(new(-600, 200, 800, 600), Colors.Gold);
                recorder.FillRect(new(right - 10, 300, right, 310), color);
                if (glass is { } edge)
                {
                    recorder.DrawBackdrop(new RectF64(edge - 40, 0, edge, 1000), new Backdrop { Blur = Blur });
                }
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AChangeBesideABackdrop_IsSeenInIt()
    {
        var recorder = new PictureRecorder();
        Assert.IsTrue(GetArea(Record(480, Colors.Red), Record(480, Colors.Red)).IsEmpty);

        // On the left of it, between two of them that read each other, and too far away
        CheckArea([new(480, 300, 500, 310), new(500, 300 - s_reach, 490 + s_reach, 310 + s_reach)], GetArea(Record(480, Colors.Red), Record(480, Colors.Blue)));
        CheckArea([new(695 - s_reach, 300 - 2 * s_reach, 705 + s_reach, 310 + 2 * s_reach)], GetArea(Record(695, Colors.Red), Record(695, Colors.Blue)));
        CheckArea([new(400, 300, 410, 310)], GetArea(Record(400, Colors.Red), Record(400, Colors.Blue)));

        // The colors of the second one come from the first one, which changes only on its right side. What is drawn later does not matter.
        CheckArea([new(1500, 300, 1510, 310)], GetArea(Record(480, Colors.Red, last: Colors.Red), Record(480, Colors.Red, last: Colors.Blue)));

        // Another backdrop
        CheckArea([new(500, 100, 700, 800)], GetArea(Record(480, Colors.Red), Record(480, Colors.Red, blur: 21)), 2 * s_reach);

        Picture Record(double left, Color color, double blur = Blur, Color? last = null)
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(left, 300, left + 10, 310), color);
            recorder.DrawBackdrop(new RectF64(500, 100, 700, 800), new Backdrop { Blur = blur });
            recorder.FillRect(new(0, 900, 2000, 1000), Colors.Gold);
            var inner = recorder.Finish();
            recorder.Draw(inner);
            recorder.DrawBackdrop(new RectF64(700, 100, 900, 800), new Backdrop { Blur = Blur });
            recorder.FillRect(new(1500, 300, 1510, 310), last ?? Colors.Red);
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void ABackdropInALayer_OnlySeesTheLayer()
    {
        var recorder = new PictureRecorder();
        CheckArea([new(480, 300, 490, 310)], GetArea(Record(Colors.Red, Colors.Red), Record(Colors.Blue, Colors.Red)));
        CheckArea([new(480, 300 - s_reach, 490 + s_reach, 310 + s_reach)], GetArea(Record(Colors.Red, Colors.Red), Record(Colors.Red, Colors.Blue)));

        Picture Record(Color below, Color inside)
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(480, 300, 490, 310), below);
            using (recorder.Layer(0.5f))
            {
                recorder.FillRect(new(480, 300, 490, 310), inside);
                recorder.FillRect(new(700, 300, 710, 310), Colors.Gold);
                recorder.DrawBackdrop(new RectF64(485, 100, 700, 800), new Backdrop { Blur = Blur });
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeBelowALayer_IsSeenInItsBackdrop(bool isGroup)
    {
        // The area has the pixels from 500 to 700, and the steps never see what is beside it.
        var recorder = new PictureRecorder();
        var blur = new BlurFilter(Blur);
        Assert.IsTrue(GetArea(Record(blur, 520, Colors.Red), Record(blur, 520, Colors.Red)).IsEmpty);
        CheckArea([new(500, 300 - s_reach, 530 + s_reach, 310 + s_reach)], GetArea(Record(blur, 520, Colors.Red), Record(blur, 520, Colors.Blue)));
        CheckArea([new(400, 300, 410, 310)], GetArea(Record(blur, 400, Colors.Red), Record(blur, 400, Colors.Blue)));
        var gray = new ColorMatrixFilter(s_gray);
        CheckArea([new(520, 300, 530, 310)], GetArea(Record(gray, 520, Colors.Red), Record(gray, 520, Colors.Blue)));

        // With repeated edges, the first pixels are read for the last ones.
        var repeated = new BlurFilter(Blur) { Edges = ImageTile.Repeat };
        CheckArea([new(501, 300 - s_reach, 700, 310 + s_reach)], GetArea(Record(repeated, 501, Colors.Red), Record(repeated, 501, Colors.Blue)), 700);

        // The comparison does not know whether a change was above or below the backdrop, so it can also include the reach of the blur.
        CheckArea([new(600, 400, 610, 410)], GetArea(Record(blur, 520, Colors.Red), Record(blur, 520, Colors.Red, Colors.Blue)), s_reach + 3);
        CheckArea([new(500, 100, 700, 800)], GetArea(Record(blur, 520, Colors.Red), Record(blur, 520, Colors.Red, null, new FilterChange(blur, 21))));
        CheckArea([new(500, 100, 700, 800)], GetArea(Record(blur, 520, Colors.Red), Record(new BlurFilter(Blur), 520, Colors.Red)));

        // The filter of the layer brings all of that farther, up to where a blurred layer ends.
        var outer = (int)Math.Ceiling(Blur / 2 * PictureLayerFilter.ReachOfBlur);
        CheckArea([new(500 - outer, 300 - 2 * s_reach, 530 + 2 * s_reach, 310 + 2 * s_reach)], GetArea(Record(blur, 520, Colors.Red, blur: Blur), Record(blur, 520, Colors.Blue, blur: Blur)), s_reach + 8);

        Picture Record(LayerFilter filter, double left, Color below, Color? inside = null, FilterChange? change = null, double blur = 0)
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(left, 300, left + 10, 310), below);
            using (recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(500, 100, 700, 800), IsCutOnce = isGroup, Blur = blur }, change is { } changed ? [changed] : []))
            {
                recorder.FillRect(new(600, 400, 610, 410), inside ?? Colors.Gold);
            }
            return recorder.Finish();
        }
    }

    /// <summary>A layer shows what is below it in its backdrop, and another backdrop in the layer brings this farther.</summary>
    [TestMethod]
    public void AChangeBelowALayer_IsSeenInTheBackdropsInIt()
    {
        var recorder = new PictureRecorder();
        var inversion = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
        CheckArea([new(680 - s_reach, 300 - s_reach, 690 + s_reach, 310 + s_reach)], GetArea(Record(680, Colors.Red, Blur), Record(680, Colors.Blue, Blur)));
        CheckArea([new(520, 300, 530, 310)], GetArea(Record(520, Colors.Red, 0), Record(520, Colors.Blue, 0)));

        // The layer never sees what is beside the area of its backdrop.
        CheckArea([new(400, 300, 410, 310)], GetArea(Record(400, Colors.Red, Blur), Record(400, Colors.Blue, Blur)));
        CheckArea([new(850, 300, 860, 310)], GetArea(Record(850, Colors.Red, Blur), Record(850, Colors.Blue, Blur)));

        Picture Record(double left, Color below, double blur)
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(left, 300, left + 10, 310), below);
            using (recorder.Layer(new LayerOptions { BackdropFilter = inversion, BackdropArea = new RectF64(500, 100, 700, 800), Opacity = 0.5 }))
            {
                recorder.DrawBackdrop(new RectF64(500, 100, 900, 800), new Backdrop { Blur = blur, ColorMatrix = s_gray });
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void TheSameMatrix_CanHaveAnotherPlaceInThePicture()
    {
        var recorder = new PictureRecorder();
        CheckArea([new(10, 10, 20, 20)], GetArea(Record(false, s_gray), Record(true, s_gray)));
        CheckArea([new(100, 100, 600, 200)], GetArea(Record(false, s_gray), Record(false, ColorMatrix.LuminanceToAlpha)));

        Picture Record(bool hasMore, ColorMatrix matrix)
        {
            recorder.FillRect(s_view, Colors.White);
            if (hasMore)
            {
                recorder.FillRect(new(10, 10, 20, 20), Colors.Red);
            }
            using (recorder.Layer(new LayerOptions { ColorMatrix = matrix }))
            {
                recorder.FillRect(new(100, 100, 200, 200), Colors.Red);
                recorder.FillRect(new(200, 100, 300, 200), Colors.Gold);
            }
            recorder.DrawBackdrop(new RectF64(300, 100, 600, 200), new Backdrop { ColorMatrix = matrix });
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AMatrixThatFillsWhatIsEmpty_ChangesItsWholeClip()
    {
        var fill = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f));
        var recorder = new PictureRecorder();
        Assert.IsTrue(GetArea(Record(100, fill), Record(100, fill)).IsEmpty);

        // What moves in the layer changes only itself, and another matrix changes all that it fills.
        CheckArea([new(100, 100, 120, 110), new(300, 100, 320, 110)], GetArea(Record(100, fill), Record(300, fill)));
        CheckArea([new(50, 60, 800, 500)], GetArea(Record(100, fill), Record(100, s_gray)));
        CheckArea([new(50, 60, 800, 500)], GetArea(Record(100, fill), Record(100, new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.25f)))));
        Assert.IsTrue(GetArea(Record(100, fill, hasClip: false), Record(100, s_gray)).IsEverything);

        Picture Record(double left, ColorMatrix matrix, bool hasClip = true)
        {
            recorder.FillRect(s_view, Colors.White);
            using (hasClip ? recorder.Clip(new RectF64(50, 60, 800, 500)) : default)
            using (recorder.Layer(new LayerOptions { ColorMatrix = matrix }))
            {
                recorder.FillRect(new(left, 100, left + 20, 110), Colors.Red);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void TheFirstShadow_DoesNotChangeEverything()
    {
        var recorder = new PictureRecorder();
        var area = GetArea(Record(false), Record(true));
        Assert.IsTrue(area.Count == 1 && new Rect32(50, 50, 250, 250).Contains(area[0]), $"{area}");

        Picture Record(bool hasShadow)
        {
            recorder.FillRect(s_view, Colors.White);
            if (hasShadow)
            {
                recorder.DrawShadow(new RectF64(100, 100, 200, 200), new Shadow { Color = Colors.Black, Blur = 10 });
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void HugeBlurs_AreQuick()
    {
        var recorder = new PictureRecorder();
        foreach (var blur in (double[])[1e4, 1e9, 1e300, double.MaxValue])
        {
            // A blur of millions of pixels leaves nothing that can be seen.
            var area = GetArea(Record(blur, Colors.Red), Record(blur, Colors.Blue));
            Assert.IsTrue(blur > 1e6 || !area.IsEmpty, $"{blur}");
            Assert.IsTrue(BackdropArea.GetAreaToDraw(Record(blur, Colors.Red).Content, Matrix3x2F64.Identity, new Rect32(5, 5, 6, 6), s_view).Contains(new(5, 5, 6, 6)), $"{blur}");
        }

        Picture Record(double blur, Color color)
        {
            Add(100);
            return recorder.Finish();

            void Add(int layers)
            {
                using (recorder.Layer(new LayerOptions { Blur = blur }))
                {
                    recorder.FillRect(new(layers, 0, 200, 100), color);
                    recorder.DrawBackdrop(new RectF64(0, 0, 100, 100), new Backdrop { Blur = blur });
                    if (layers > 1)
                    {
                        Add(layers - 1);
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void DeepPicturesAndLayers_FitOntoASmallStack(bool isBlurred, bool hasPictures)
    {
        // Windows gives a thread 1 MB or 1.5, and the program needs some of it. Where the stack ends, more pixels change, and nothing else happens.
        var changed = new Rect32(500, 300, 520, 310);
        var recorder = new PictureRecorder();
        var (before, after) = (Record(Colors.Red), Record(Colors.Blue));
        var (area, areaToDraw) = NewThread.Run(256 * 1024, () => (GetArea(before, after), BackdropArea.GetAreaToDraw(after.Content, Matrix3x2F64.Identity, changed, s_view)));
        Assert.IsTrue(area.Contains(changed), $"{area}");
        Assert.IsTrue(areaToDraw.Contains(changed), $"{areaToDraw}");

        Picture Record(Color color)
        {
            recorder.FillRect(changed, color);
            var picture = recorder.Finish();
            for (var i = 1; i < (hasPictures ? Picture.MaxDepth : 1000); i++)
            {
                recorder.Layer(new LayerOptions { Opacity = 0.99f, Blur = isBlurred ? 1 : 0 });
                recorder.FillRect(new(400, 200, 800, 600), Colors.Gold);
                if (isBlurred)
                {
                    recorder.DrawBackdrop(new RectF64(450, 250, 600, 400), new Backdrop { Blur = 1 });
                }
                if (hasPictures)
                {
                    recorder.Draw(picture);
                    picture = recorder.Finish();
                }
            }
            if (!hasPictures)
            {
                recorder.Draw(picture);
                picture = recorder.Finish();
            }
            return picture;
        }
    }

    [TestMethod]
    public void PicturesThatDrawEachOther_HaveALimit()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 100, 100), Colors.Red);
        recorder.DrawBackdrop(new RectF64(50, 50, 100, 100), new Backdrop { Blur = Blur });
        var picture = recorder.Finish();
        for (var i = 0; i < 60; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture, Matrix3x2F64.CreateTranslation(1, 0));
            picture = recorder.Finish();
        }
        recorder.Draw(picture);
        var before = recorder.Finish();
        recorder.FillRect(new(0, 0, 1, 1), Colors.Blue);
        recorder.Draw(picture);
        Assert.IsTrue(GetArea(before, recorder.Finish()).IsEverything);
        Assert.AreEqual(s_view, BackdropArea.GetAreaToDraw(before.Content, Matrix3x2F64.Identity, new Rect32(900, 900, 901, 901), s_view)[0]);
    }

    [TestMethod]
    public void AreaToDraw_HasAllThatItsBackdropsRead()
    {
        // Three that touch each other, and one with only a matrix, which reads no other pixel
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.White);
        for (var i = 2; i >= 0; i--)
        {
            recorder.DrawBackdrop(new RectF64(500 + i * 100, 100, 600 + i * 100, 300), new Backdrop { Blur = Blur });
        }
        recorder.DrawBackdrop(new RectF64(0, 500, 2000, 600), new Backdrop { ColorMatrix = s_gray });
        var picture = recorder.Finish();
        Check(new(0, 0, 10, 10), new(0, 0, 10, 10));
        Check(new(0, 500, 10, 510), new(0, 500, 10, 510));
        Check(new(480, 100, 490, 110), new(480, 100, 490, 110));
        Check(new(590, 290, 595, 295), new(500 - s_reach, 100 - s_reach, 800 + s_reach, 300 + s_reach));

        // A clip around a picture cuts the result of a backdrop, not the pixels that it reads from the target.
        using (recorder.Clip(new RectF64(520, 0, 2000, 1000)))
        {
            recorder.Draw(picture);
        }
        CheckArea([new(520 - s_reach, 100 - s_reach, 800 + s_reach, 300 + s_reach)],
            BackdropArea.GetAreaToDraw(recorder.Finish().Content, Matrix3x2F64.Identity, new Rect32(520, 200, 521, 201), s_view));

        // In a target that ends earlier, there is nothing beside it.
        CheckArea([new(500 - s_reach, 100 - s_reach, 520, 200)], BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, new Rect32(510, 110, 511, 111), new(0, 0, 520, 200)));
        Assert.IsTrue(BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, new Rect32(510, 110, 511, 111), new(0, 0, 100, 100)).IsEmpty);
        CheckArea([s_view], BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, PixelArea.Everything, s_view));

        // A layer only has a part of what is beside the backdrop, and its blur brings it to other pixels.
        using (recorder.Clip(new RectF64(480, 0, 2000, 1000)))
        using (recorder.Layer(0.5f))
        {
            recorder.Draw(picture);
        }
        picture = recorder.Finish();
        Check(new(590, 290, 595, 295), new(480, 100 - s_reach, 800 + s_reach, 300 + s_reach));
        Check(new(470, 200, 471, 201), new(470, 200, 471, 201));
        using (recorder.Layer(new LayerOptions { Blur = Blur }))
        {
            recorder.DrawBackdrop(new RectF64(-100, 100, -30, 300), new Backdrop { Blur = Blur });
            recorder.FillRect(new(-200, -200, 1000, 1000), Colors.Red);
        }
        picture = recorder.Finish();
        Check(new(5, 200, 6, 201), new(0, 100 - 2 * s_reach, 2 * s_reach - 30, 300 + 2 * s_reach));
        Check(new(100, 200, 101, 201), new(100, 200, 101, 201));

        // The matrix of the frame makes the blur larger.
        CheckArea([new(0, 200 - 2 * BlurFormula.GetReach(Blur), 2 * BlurFormula.GetReach(Blur) - 60, 600 + 2 * BlurFormula.GetReach(Blur))],
            BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.CreateScale(2), new Rect32(5, 400, 6, 401), s_view));

        // Many in a row
        for (var i = 40; i >= 0; i--)
        {
            recorder.DrawBackdrop(new RectF64(i * 40, 100, i * 40 + 20, 300), new Backdrop { Blur = Blur });
        }
        CheckArea([s_view], BackdropArea.GetAreaToDraw(recorder.Finish().Content, Matrix3x2F64.Identity, new Rect32(5, 105, 6, 106), s_view));

        void Check(Rect32 area, Rect32 expected) => CheckArea([Rect32.Intersect(expected, s_view)], BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, area, s_view));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AreaToDraw_HasWhatTheBackdropsOfLayersRead(bool isGroup)
    {
        // Two that touch each other. Each one is drawn completely, but nothing beside its area.
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.White);
        for (var i = 0; i < 2; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(Blur), BackdropArea = new RectF64(500 + i * 90, 100, 600 + i * 90, 300), IsCutOnce = isGroup });
        }
        using (recorder.Layer(new LayerOptions { BackdropFilter = new ColorMatrixFilter(s_gray), BackdropArea = new RectF64(0, 500, 2000, 600), IsCutOnce = isGroup }))
        {
        }
        var picture = recorder.Finish();
        Check(new(0, 0, 10, 10), new(0, 0, 10, 10));
        Check(new(0, 500, 10, 510), new(0, 500, 10, 510));
        Check(new(480, 100, 490, 110), new(480, 100, 490, 110));
        Check(new(510, 290, 511, 291), new(500, 100, 690, 300));
        Check(new(650, 290, 651, 291), new(500, 100, 690, 300));

        // The blur of the layer reads the backdrop for the pixels beside it.
        using (recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(Blur), BackdropArea = new RectF64(500, 100, 600, 300), Blur = Blur }))
        {
        }
        picture = recorder.Finish();
        Check(new(490, 200, 491, 201), new(500, 100, 600, 300), 12);
        Check(new(400, 200, 401, 201), new(400, 200, 401, 201));

        void Check(Rect32 area, Rect32 expected, int more = 3)
            => CheckArea([expected], BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, area, s_view), more);
    }

    [TestMethod]
    public void Frames_AllocateNothing()
    {
        var recorder = new PictureRecorder();
        var shadow = new DropShadowFilter(new(5, 5), Blur, Colors.Black);
        Picture[] pictures = [Record(Colors.Red), Record(Colors.Blue)];
        var history = new RedrawHistory();
        for (var i = 0; i < 2; i++)
        {
            Frame(i);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 2; i < 40; i++)
        {
            Frame(i);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame(int i)
        {
            var content = pictures[i % 2].Content;
            history.Update(pictures[i % 2], default);
            BackdropArea.GetAreaToDraw(content, Matrix3x2F64.Identity, history.GetArea(s_size, 1), s_view);
            history.EndFrame(default);
        }

        Picture Record(Color color)
        {
            using (recorder.Layer(new LayerOptions { Blur = Blur, ColorMatrix = s_gray }))
            {
                recorder.FillRect(new(480, 300, 490, 310), color);
                recorder.DrawBackdrop(new RectF64(480, 100, 700, 800), new Backdrop { Blur = Blur, ColorMatrix = s_gray });
            }
            using (recorder.Layer(new LayerOptions { Filter = shadow }, [new(shadow, new(5, 5), Blur, color)]))
            {
                recorder.FillRect(new(480, 300, 490, 310), color);
            }
            using (recorder.Layer(new LayerOptions { BackdropFilter = shadow, BackdropArea = new RectF64(470, 100, 700, 800), Opacity = 0.5 }))
            {
            }
            recorder.DrawBackdrop(new RectF64(480, 100, 700, 800), new Backdrop { Blur = Blur });
            return recorder.Finish();
        }
    }

    private static PixelArea GetArea(Picture before, Picture after)
    {
        var history = new RedrawHistory();
        history.Update(before, default);
        history.GetArea(s_size, 0);
        history.EndFrame(default);
        history.Update(after, default);
        return history.GetArea(s_size, 1);
    }

    // The area has all of the expected pixels, and not many more: some around each rectangle, and what is between rectangles that are near each other.
    private static void CheckArea(ReadOnlySpan<Rect32> expected, PixelArea area, int more = 3)
    {
        var all = default(Rect32);
        foreach (var rect in expected)
        {
            Assert.IsTrue(area.Contains(rect), $"{area} without {rect}");
            all = Rect32.Union(all, rect);
        }
        for (var i = 0; i < area.Count; i++)
        {
            Assert.IsTrue(all.Inflate(more).Contains(area[i]), $"{area} instead of {all}");
        }
    }
}

file static class PixelAreaExtensions
{
    public static bool Contains(this PixelArea area, Rect32 rect)
    {
        for (var i = 0; i < area.Count; i++)
        {
            if (area[i].Contains(rect))
            {
                return true;
            }
        }
        return false;
    }
}
