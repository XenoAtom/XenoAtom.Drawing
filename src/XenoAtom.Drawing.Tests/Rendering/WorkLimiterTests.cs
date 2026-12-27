using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests where a picture with a limit is cut. The tests of the renderer for Vulkan compare the pixels in both renderers.</summary>
[TestClass]
public sealed class WorkLimiterTests
{
    private static readonly Size32 s_size = new(200, 200);
    private static readonly RectF64 s_rect = new(20, 20, 60, 50);

    private static readonly Dictionary<string, Action<PictureRecorder>> s_kinds = new()
    {
        ["Rect"] = static recorder => recorder.FillRect(s_rect, Colors.Red),
        ["Rounded rect"] = static recorder => recorder.FillRoundedRect(new(s_rect, 5), Colors.Red),
        ["Ellipse"] = static recorder => recorder.FillEllipse(s_rect, Colors.Red),
        ["Line"] = static recorder => recorder.StrokeLine(new(10, 10), new(90, 70), new Stroke(3), Colors.Red),
        ["Stroked rect"] = static recorder => recorder.StrokeRect(s_rect, new Stroke(3), Colors.Red),
        ["Path"] = static recorder => recorder.Fill(CreateStar(), Colors.Red),
        ["Stroked path"] = static recorder => recorder.Stroke(CreateStar(), new Stroke(2) { Dashes = [3, 2] }, Colors.Red),
        ["Glyphs"] = static recorder => recorder.DrawGlyphs(new GlyphRun(CreateFont(4), 20, [1, 1, 1], [new(10, 50), new(30, 50), new(50, 50)]), Colors.Red),
        ["Glyphs with many edges"] = static recorder => recorder.DrawGlyphs(new GlyphRun(CreateFont(5000), 20, [1], [new(10, 50)]), Colors.Red),
        ["Gradient"] = static recorder => recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue)),
        ["Pattern"] = static recorder => recorder.FillRect(s_rect, new ImagePattern(CreateImage())),
        ["Image"] = static recorder => recorder.DrawImage(CreateImage(), s_rect),
        ["Image in parts"] = static recorder => recorder.DrawImage(CreateImage(), s_rect, new ImageOptions { NineSliceCenter = new(2, 2, 4, 4) }),
        ["Picture as an image"] = static recorder => recorder.DrawImage(new PictureImage(Record(DrawTwo), new(0, 0, 100, 100), new(50, 50)), s_rect),
        ["Picture"] = static recorder => recorder.Draw(Record(DrawTwo)),
        ["Shadow"] = static recorder => recorder.DrawShadow(new(s_rect, 4), new Shadow { Color = Colors.Black, Blur = 10 }),
        ["Backdrop"] = static recorder => recorder.DrawBackdrop(s_rect, new Backdrop { Blur = 5 }),
        ["Layer"] = static recorder => DrawLayer(recorder, new() { Opacity = 0.5 }),
        ["Layer with a mode"] = static recorder => DrawLayer(recorder, new() { BlendMode = BlendMode.Multiply }),
        ["Layer with a filter"] = static recorder => DrawLayer(recorder, new() { Filter = new MorphologyFilter(new(3, 3)) }),
        ["Layer with a picture in its filter"] = static recorder => DrawLayer(recorder, new() { Filter = new PictureFilter(Record(DrawTwo)) }),
        ["Layer with a backdrop"] = static recorder => DrawLayer(recorder, new() { BackdropFilter = new BlurFilter(4), BackdropArea = s_rect }),
        ["Seamless layer"] = static recorder => DrawLayer(recorder, new() { IsSeamless = true }),
        ["Plane"] = static recorder =>
        {
            using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.4), new PlaneOptions { Scale = 1 });
            DrawTwo(recorder);
        },
        ["Space"] = static recorder =>
        {
            using var space = recorder.Space();
            DrawTwo(recorder);
            using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.4));
            DrawTwo(recorder);
        },
        ["Clip by a path"] = static recorder =>
        {
            using var clip = recorder.Clip(CreateStar());
            recorder.FillRect(s_rect, Colors.Red);
        },
    };

    public static IEnumerable<object[]> Kinds => s_kinds.Keys.Select(static kind => new object[] { kind });

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EachKindOfWork_IsCut(string kind)
    {
        // A tenth of the price leaves about a tenth of a hundred equal things. What a renderer draws has the same commands.
        const int count = 100;
        var draw = s_kinds[kind];
        var one = GetCount(draw, 1, long.MaxValue);
        Assert.AreEqual(count * one, GetCount(draw, count, long.MaxValue));
        var low = 1L;
        for (var high = 1L << 50; low < high;)
        {
            var middle = low + (high - low) / 2;
            (low, high) = GetCount(draw, count, middle) == count * one ? (low, middle) : (middle + 1, high);
        }
        TestContext.WriteLine($"{kind}: {low / count} units");
        Assert.IsGreaterThan(count * 1024, low); // The least that a command can cost
        Assert.IsLessThan(count * 50_000_000L, low);
        var left = GetCount(draw, count, low / 10);
        Assert.IsGreaterThanOrEqualTo((count / 10 - 1) * one, left);
        Assert.IsLessThanOrEqualTo((count / 10 + 1) * one, left);

        // A renderer says why.
        var recorder = new PictureRecorder();
        recorder.Draw(Repeat(draw, 20), Matrix3x2F64.Identity, low / 10);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Work }, new BitmapRenderer().Render(new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), recorder));
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SixtyDoublings_EndAtTheLimit()
    {
        foreach (var isLayer in (bool[])[false, true])
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_rect, Colors.Red);
            var picture = recorder.Finish();
            for (var i = 0; i < 60; i++)
            {
                using (isLayer ? recorder.Layer(0.5) : default)
                {
                    recorder.Draw(picture);
                    recorder.Draw(picture, Matrix3x2F64.CreateTranslation(1, 0));
                }
                picture = recorder.Finish();
            }
            var total = PictureWork.Get(picture).Total.Total;
            Assert.IsTrue(total > Math.Pow(2, 60) * WorkPrices.Command && double.IsFinite(total));
            var left = GetCount(picture, 100_000_000, out var isCut);
            Assert.IsTrue(isCut);
            Assert.IsGreaterThan(100, left);
            Assert.IsLessThan(100_000_000 / WorkPrices.Command, left);
        }
    }

    [TestMethod]
    public void LimitsInSixtyDoublings_AreFoundInABoundedTime()
    {
        // Nobody has set a limit for all of it, but the search for the small ones in it has to end. A renderer has a limit of its own for the commands.
        var recorder = new PictureRecorder();
        recorder.Draw(Repeat(static recorder => recorder.FillRect(s_rect, Colors.Red), 100), Matrix3x2F64.Identity, 100_000);
        var picture = recorder.Finish();
        for (var i = 0; i < 60; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture, Matrix3x2F64.CreateTranslation(0.001, 0));
            picture = recorder.Finish();
        }
        recorder.Draw(picture);
        var limiter = new WorkLimiter();
        var content = limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, new());
        Assert.IsTrue((content.Effects & PictureEffects.IsCut) != 0);
        limiter.Clear();
    }

    [TestMethod]
    public void NumbersThatAreNoPrices_AreCut()
    {
        // Whatever the size, the result is the same each time, and nothing throws.
        Matrix3x2F64[] matrices =
        [
            Matrix3x2F64.CreateScale(1e200), Matrix3x2F64.CreateScale(1e-200), Matrix3x2F64.CreateScale(0), Matrix3x2F64.CreateScale(double.NaN), Matrix3x2F64.CreateScale(double.PositiveInfinity),
            new(1e308, 1e308, 1e308, 1e308, 1e308, 1e308), Matrix3x2F64.CreateTranslation(1e300, double.NaN), new(0, 0, 0, 0, double.NegativeInfinity, 0),
        ];
        RectF64[] rects = [new(-1e300, -1e300, 1e300, 1e300), new(0, 0, double.MaxValue, 1), new(-1e9, -1e9, 1e9, 1e9), new(0, 0, 1e-300, 1e-300), s_rect];
        foreach (var draw in s_kinds.Values)
        {
            foreach (var matrix in matrices)
            {
                foreach (var rect in rects)
                {
                    var picture = Record(recorder =>
                    {
                        recorder.FillRect(rect, Colors.Red);
                        recorder.StrokeRect(rect, new Stroke(1e200) { Dashes = [1e-300, 1] }, Colors.Red);
                        recorder.Draw(Record(draw), matrix);
                        using var clip = recorder.Clip(rect, matrix);
                        draw(recorder);
                    });
                    foreach (var limit in (long[])[1, 50_000, 10_000_000, long.MaxValue])
                    {
                        Assert.AreEqual(GetCount(picture, limit, out var isCut), GetCount(picture, limit, out var isCutAgain));
                        Assert.AreEqual(isCut, isCutAgain);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void AStrokeWithManyLengths_PaysBeforeAnybodyLooksAtThem()
    {
        var lengths = new double[1_000_000];
        lengths.AsSpan().Fill(5);
        var path = CreateStar();
        var many = Repeat(recorder => recorder.Stroke(path, new Stroke(1) { Dashes = [5, 5] }, Colors.Red), 10);
        Assert.AreEqual(10, GetCount(many, 100_000_000, out _));
        var stroke = new Stroke(1) { Dashes = lengths };
        Assert.AreEqual(1, GetCount(Repeat(recorder => recorder.Stroke(path, stroke, Colors.Red), 10), 100_000_000, out var isCut));
        Assert.IsTrue(isCut);
    }

    [TestMethod]
    public void AnImage_IsPaidOnce()
    {
        // The price of an image with 100 x 100 pixels is more than the one of the ten places where it is.
        var images = Enumerable.Range(0, 10).Select(static _ => CreateImage(100)).ToArray();
        var limit = (long)(2 * 100 * 100 * WorkPrices.ImagePixel);
        Assert.AreEqual(10, GetCount(Record(recorder => Draw(recorder, _ => images[0])), limit, out var isCut));
        Assert.IsFalse(isCut);
        Assert.AreEqual(1, GetCount(Record(recorder => Draw(recorder, i => images[i])), limit, out isCut));
        Assert.IsTrue(isCut);

        // With another limit for the headroom, a photo with a gain map has other colors.
        var channel = new GainMapChannel(0, 1, 1, 0.01, 0.01);
        var photo = new GainMapImage(images[0], images[1], new() { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 1, AlternateHeadroom = 4 });
        limit = (long)(2 * WorkPrices.GetImage(photo));
        foreach (var isPattern in (bool[])[false, true])
        {
            Assert.AreEqual(10, GetCount(Record(recorder => DrawPhoto(recorder, isPattern, static _ => 2)), limit, out isCut));
            Assert.IsFalse(isCut);
            Assert.AreEqual(1, GetCount(Record(recorder => DrawPhoto(recorder, isPattern, static i => 1 + i)), limit, out isCut));
            Assert.IsTrue(isCut);
        }
        limit = (long)(2 * 100 * 100 * WorkPrices.ImagePixel);

        // A slot costs what it shows in this frame.
        var slot = new ImageSlot(new(100, 100));
        Assert.AreEqual(10, GetCount(Record(recorder => Draw(recorder, i => i == 0 ? images[0] : slot)), limit, out _));
        slot.SetContent(images[1]);
        Assert.AreEqual(1, GetCount(Record(recorder => Draw(recorder, i => i == 0 ? images[0] : slot)), limit, out _));

        void DrawPhoto(PictureRecorder recorder, bool isPattern, Func<int, double> getHeadroom)
        {
            for (var i = 0; i < 10; i++)
            {
                var rect = RectF64.FromSize(0, i * 10, 9, 9);
                if (isPattern)
                {
                    recorder.FillRect(rect, new ImagePattern(photo) { MaxHeadroom = getHeadroom(i) });
                }
                else
                {
                    recorder.DrawImage(photo, rect, new ImageOptions { MaxHeadroom = getHeadroom(i) });
                }
            }
        }

        static void Draw(PictureRecorder recorder, Func<int, ImageSource> getImage)
        {
            for (var i = 0; i < 10; i++)
            {
                recorder.DrawImage(getImage(i), RectF64.FromSize(0, i * 10, 9, 9));
            }
        }
    }

    [TestMethod]
    public void AnImage_IsPaidByEachPictureWithALimit()
    {
        // The inner picture has a place for its image, but not for its price. It does not matter that the outer one has paid for the same image.
        var image = CreateImage(100);
        var inner = Record(recorder => recorder.DrawImage(image, s_rect));
        var limit = (long)(100 * 100 * WorkPrices.ImagePixel);
        foreach (var isFirst in (bool[])[false, true])
        {
            var picture = Record(recorder =>
            {
                if (isFirst)
                {
                    recorder.DrawImage(image, s_rect);
                }
                recorder.Draw(inner, Matrix3x2F64.Identity, limit);
                recorder.Draw(inner, Matrix3x2F64.Identity, limit * 2);
            });
            foreach (var isExact in (bool[])[false, true])
            {
                Assert.AreEqual(isFirst ? 2 : 1, GetCount(picture, long.MaxValue, out var isCut, isExact));
                Assert.IsTrue(isCut);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThePicturesOfABackdrop_GrowWithIt(bool isGroup)
    {
        // What a picture keeps is never less than what its commands cost one by one.
        var inner = Repeat(static recorder => recorder.FillRect(new(0, 0, 40, 40), Colors.Red), 50);
        var options = new LayerOptions { BackdropFilter = new PictureFilter(inner), BackdropArea = new RectF64(0, 0, 40, 40), Opacity = isGroup ? 0.5 : 1 };
        foreach (var scale in (double[])[0.5, 1, 4])
        {
            var picture = Record(recorder =>
            {
                using var layer = recorder.Layer(options, Matrix3x2F64.CreateScale(scale));
                recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
            });
            var (exact, kept) = (GetSmallestLimit(picture), PictureWork.Get(picture).Total.Total);
            Assert.IsGreaterThan(50 * 40 * 40 * scale * scale, exact);
            Assert.IsLessThanOrEqualTo(kept + 1, exact, $"{scale}");
        }
    }

    [TestMethod]
    public void APlane_PaysForItsPageAndForWhatItCovers()
    {
        // A page with few pixels can cover the whole target.
        var small = GetSmallestLimit(Record(static recorder => DrawPlane(recorder, 0.01)));
        var large = GetSmallestLimit(Record(static recorder => DrawPlane(recorder, 1)));
        Assert.IsGreaterThan(150 * 150 * WorkPrices.ShownPlanePixel, small);
        Assert.IsGreaterThan(small + 150 * 150 * WorkPrices.PlanePixel, large);

        static void DrawPlane(PictureRecorder recorder, double scale)
        {
            using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.1), new PlaneOptions { Scale = scale });
            recorder.FillRect(new(0, 0, 200, 200), Colors.Red);
        }
    }

    [TestMethod]
    public void ASpace_PaysForEachPlaneAndForThePieces()
    {
        // The pieces grow faster than the planes, up to their limit.
        var limits = ((int[])[1, 2, 10, 100, 200]).Select(static count => (Count: count, Limit: GetSmallestLimit(CreateSpace(count)))).ToArray();
        foreach (var (count, limit) in limits)
        {
            Assert.IsGreaterThan(count * WorkPrices.Group, limit, $"{count}");
        }
        Assert.IsGreaterThan(limits[2].Limit + 100 * 99 / 2 * WorkPrices.PlanePiece, limits[3].Limit);
        Assert.IsLessThan(4 * limits[3].Limit, limits[4].Limit);
        Assert.AreEqual(1, GetCount(CreateSpace(10), limits[2].Limit, out var isCut));
        Assert.IsFalse(isCut);
        Assert.AreEqual(0, GetCount(CreateSpace(10), limits[2].Limit - 1, out isCut)); // It is complete or missing
        Assert.IsTrue(isCut);

        // Planes that nobody can see are not free, because only they say where the space is.
        var hidden = GetSmallestLimit(Record(static recorder =>
        {
            recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
            DrawSpace(recorder, 200, 1000);
        }));
        Assert.IsGreaterThan(200 * WorkPrices.HiddenCommand, hidden);
        Assert.IsLessThan(limits[2].Limit, hidden);

        static Picture CreateSpace(int count) => Record(recorder => DrawSpace(recorder, count, 0));

        static void DrawSpace(PictureRecorder recorder, int count, double x)
        {
            using var space = recorder.Space(Matrix3x2F64.CreateTranslation(x, 0));
            for (var i = 0; i < count; i++)
            {
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.1 + i * 0.001));
                recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
            }
        }
    }

    [TestMethod]
    public void AKeptImage_StillSaysThatItIsCut()
    {
        // The second frame does not draw the picture again, because nothing in it has changed. Its pixels still lack something.
        var image = new PictureImage(Record(static recorder => recorder.Draw(Repeat(DrawTwo, 10), Matrix3x2F64.Identity, 50_000)), new(0, 0, 100, 100), new(100, 100));
        var (recorder, images, all) = (new PictureRecorder(), new LiveImages(), new Rect32(0, 0, 200, 200));
        recorder.DrawImage(image, s_rect);
        for (var frame = 0; frame < 3; frame++)
        {
            images.Update(recorder.Content, all, new(all), new RenderOptions());
            Assert.AreEqual(frame == 0 ? 1 : 0, images.Steps.Length, $"Frame {frame}");
            foreach (var step in images.Steps)
            {
                Assert.IsTrue((step.Picture.Effects & PictureEffects.IsCut) != 0);
                images.SetDrawn(step.Image, default(RenderResult).Add(step.Picture.Effects));
            }
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Work }, images.GetState(image)!.Result);
            images.EndFrame();
        }
    }

    [TestMethod]
    public void HiddenCommands_StillPayForTheirClips()
    {
        // The clips are visible and have long edges, but what is drawn in them is beside the target. The groups after the first one
        // are hidden, and their clips are not. Then come groups that are visible as a whole, which only pay for their own clips.
        var picture = Record(static recorder =>
        {
            recorder.FillRect(s_rect, Colors.Red);
            for (var i = 0; i < 3 * WorkBlocks.Length - 1; i++)
            {
                using var clip = recorder.Clip(new PathBuilder().AddPolygon([new(10, 10 + i * 0.1), new(1000, 20), new(1000, 900), new(20, 100)]).Build());
                recorder.FillRect(new(500, 500, 600, 600), Colors.Red);
            }
            for (var i = 0; i < 2 * WorkBlocks.Length; i++)
            {
                recorder.FillRect(new(50, 50, 60, 60), Colors.Red);
            }
        });
        var limit = GetSmallestLimit(picture);
        Assert.IsGreaterThan(5 * WorkBlocks.Length * WorkPrices.Command, limit);
        foreach (var part in (double[])[0.5, 0.9, 0.999, 1])
        {
            Assert.AreEqual(GetCount(picture, (long)(limit * part), out var isCutByOne, isExact: true), GetCount(picture, (long)(limit * part), out var isCut), $"{part}");
            Assert.AreEqual(isCutByOne, isCut);
        }
    }

    [TestMethod]
    public void AVeryDeepChain_IsNoException()
    {
        // Each picture shows the one before it as an image, much deeper than a stack has room for.
        var picture = Record(DrawTwo);
        for (var i = 0; i < 20_000; i++)
        {
            var image = new PictureImage(picture, new(0, 0, 100, 100), new(4, 4));
            picture = Record(recorder => recorder.DrawImage(image, s_rect));
        }
        NewThread.Run(() =>
        {
            var isDrawn = GetCount(picture, 1_000_000_000_000, out _) > 0;
            Assert.IsFalse(isDrawn); // It is as if it did not fit
        });
    }

    [TestMethod]
    public void EachLimit_ComesBackFromTheCommand()
    {
        var recorder = new PictureRecorder();
        var picture = Record(DrawTwo);
        foreach (var limit in (long[])[1, 2, (1 << 21) - 1, 1 << 21, (1L << 42) - 1, 1L << 42, 123_456_789_012_345_678, long.MaxValue - 1, long.MaxValue])
        {
            recorder.Clear();
            recorder.Draw(picture, Matrix3x2F64.Identity, limit);
            Assert.AreEqual(limit, recorder.Content.Commands[0].MaxWork);
            Assert.AreEqual(limit, recorder.Finish().Content.Commands[0].MaxWork);
        }
        recorder.Draw(picture);
        Assert.AreEqual(0, recorder.Content.Commands[0].MaxWork);
        Assert.IsTrue((recorder.Content.Effects & PictureEffects.HasLimits) == 0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => recorder.Draw(picture, Matrix3x2F64.Identity, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => recorder.Draw(picture, Matrix3x2F64.Identity, -1));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw(null!, Matrix3x2F64.Identity, 1));
    }

    [TestMethod]
    public void WhatIsNotOnTheTarget_CostsLittle()
    {
        // The same squares, beside the target, behind a clip and on it.
        var squares = Repeat(static recorder => recorder.FillRect(new(0, 0, 1000, 1000), Colors.Red), 50);
        const long limit = 1_000_000;
        Assert.IsLessThan(50, GetCount(squares, limit, out _));
        Assert.AreEqual(50, GetCount(Record(recorder => recorder.Draw(squares, Matrix3x2F64.CreateTranslation(300, 0))), limit, out _));
        Assert.AreEqual(50, GetCount(Record(recorder =>
        {
            using var clip = recorder.Clip(new RectF64(10, 10, 30, 30));
            recorder.Draw(squares);
        }), limit, out _));
    }

    private static int GetCount(Action<PictureRecorder> draw, int count, long limit) => GetCount(Repeat(draw, count), limit, out _);

    // The smallest limit with which nothing is missing, if each command decides for itself
    private static long GetSmallestLimit(Picture picture)
    {
        var low = 1L;
        for (var high = 1L << 50; low < high;)
        {
            var middle = low + (high - low) / 2;
            GetCount(picture, middle, out var isCut, isExact: true);
            (low, high) = isCut ? (middle + 1, high) : (low, middle);
        }
        return low;
    }

    // How many commands are left that draw something themselves
    private static int GetCount(Picture picture, long limit, out bool isCut, bool isExact = false)
    {
        var recorder = new PictureRecorder();
        recorder.Draw(picture, Matrix3x2F64.Identity, limit);
        var (limiter, slots) = (new WorkLimiter { IsExact = isExact }, new FrameSlots());
        var content = limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, slots);
        isCut = (content.Effects & PictureEffects.IsCut) != 0;
        var count = Count(content);
        limiter.Clear();
        return count;

        static int Count(in PictureContent content)
        {
            var count = 0;
            foreach (ref readonly var command in content.Commands)
            {
                count += command.Kind switch
                {
                    PictureCommandKind.Picture => Count(content.GetPicture(command).Content),
                    PictureCommandKind.Layer => Count(content.GetContent(content.GetLayer(command))),
                    PictureCommandKind.Plane => Count(content.GetContent(content.GetPlaneLayer(content.GetPlane(command)))),
                    _ => 1,
                };
            }
            return count;
        }
    }

    private static Picture Repeat(Action<PictureRecorder> draw, int count) => Record(recorder =>
    {
        for (var i = 0; i < count; i++)
        {
            draw(recorder);
        }
    });

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private static void DrawTwo(PictureRecorder recorder)
    {
        recorder.FillRect(s_rect, Colors.Red);
        recorder.FillRect(new(40, 30, 80, 70), Colors.Blue);
    }

    private static void DrawLayer(PictureRecorder recorder, LayerOptions options)
    {
        using var layer = recorder.Layer(options);
        DrawTwo(recorder);
    }

    private static GeometryPath CreateStar() => new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80), new(60, 0), new(60, 80)]).Build();

    private static InventedFont CreateFont(int count)
        => new InventedFont().Add(1, new PathBuilder().AddPolygon([.. Enumerable.Range(0, count).Select(static i => new PointF64(i * 137 % 700, i * 251 % 700))]).Build());

    private static Bitmap CreateImage(int size = 16) => Bitmap.Create(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(200));
}
