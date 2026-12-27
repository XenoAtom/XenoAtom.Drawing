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
        var isPile = (Record(draw).Effects & PictureEffects.HasBackdrop) != 0; // Each backdrop costs more than the one below it. So the first ones are cheap
        Assert.IsLessThanOrEqualTo((isPile ? count / 3 : count / 10 + 1) * one, left);

        // A renderer says why.
        var recorder = new PictureRecorder();
        recorder.Draw(Repeat(draw, count), low / 10, Matrix3x2F64.Identity);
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
        recorder.Draw(Repeat(static recorder => recorder.FillRect(s_rect, Colors.Red), 100), 100_000, Matrix3x2F64.Identity);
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
        var photo = CreatePhoto(images[0]);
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
                recorder.Draw(inner, limit, Matrix3x2F64.Identity);
                recorder.Draw(inner, limit * 2, Matrix3x2F64.Identity);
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
    [DataRow(1)]
    [DataRow(10)]
    public void ABackdrop_PaysForWhatIsBelowIt(double scale)
    {
        // Without a GPU, it paints all of that again.
        const int count = 50;
        var rect = new RectF64(4, 4, 8, 7);
        var matrix = Matrix3x2F64.CreateScale(scale);
        var area = rect.Width * rect.Height * scale * scale;
        var rects = Repeat(recorder => recorder.FillRect(rect, Colors.Red), count);
        var backdrop = Record(recorder => DrawBackdrop(recorder, matrix));
        var alone = GetSmallestLimit(backdrop);
        Action<PictureRecorder>[] ways =
        [
            recorder =>
            {
                for (var i = 0; i < count; i++)
                {
                    recorder.FillRect(matrix.TransformBounds(rect), Colors.Red);
                }
            },
            recorder => recorder.Draw(rects, matrix),
            recorder => recorder.Draw(rects, 1L << 40, matrix),
            recorder => DrawInLayer(recorder, new() { Opacity = 0.5 }),
            recorder => DrawInLayer(recorder, new() { BlendMode = BlendMode.Multiply }),
        ];
        foreach (var (way, draw) in ways.Index())
        {
            var below = GetSmallestLimit(Record(draw));
            Assert.IsGreaterThan(below + alone + count * area, GetSmallestLimit(Record(recorder => DrawBoth(recorder, draw, backdrop, 0))), $"{way}");
            Assert.AreEqual(below + alone, GetSmallestLimit(Record(recorder => DrawBoth(recorder, draw, backdrop, 120))), WorkPrices.Command * 2, $"{way}, beside each other");
        }

        // It is the same in an image
        var picture = Record(recorder => DrawBoth(recorder, ways[0], backdrop, 0));
        var image = new PictureImage(picture, new(0, 0, 200, 200), new(200, 200));
        Assert.IsGreaterThan(GetSmallestLimit(picture), GetSmallestLimit(Record(recorder => recorder.DrawImage(image, s_rect))));

        void DrawInLayer(PictureRecorder recorder, LayerOptions options)
        {
            using var layer = recorder.Layer(options, matrix);
            recorder.Draw(rects);
        }

        void DrawBackdrop(PictureRecorder recorder, Matrix3x2F64 matrix) => recorder.DrawBackdrop(matrix.TransformBounds(rect), new Backdrop { Blur = 1 });

        static void DrawBoth(PictureRecorder recorder, Action<PictureRecorder> draw, Picture backdrop, double way)
        {
            draw(recorder);
            recorder.Draw(backdrop, Matrix3x2F64.CreateTranslation(way, way));
        }
    }

    [TestMethod]
    public void ABackdrop_PaysForAnotherPictureWithALimitBelowIt()
    {
        const int count = 200;
        const long all = 1L << 40;
        var rect = new RectF64(20, 20, 60, 50);
        var rects = Repeat(recorder => recorder.FillRect(rect, Colors.Red), count);
        var backdrop = Record(recorder => recorder.DrawBackdrop(rect, new Backdrop { Blur = 1 }));
        var alone = GetLimit((recorder, limit) => recorder.Draw(backdrop, limit, Matrix3x2F64.Identity));
        Assert.AreEqual(alone, GetSmallestLimit(backdrop));

        // It paints them again, wherever they are in the frame
        Action<PictureRecorder, long>[] over =
        [
            DrawBoth,
            (recorder, limit) =>
            {
                recorder.Draw(Record(recorder => recorder.Draw(rects, all, Matrix3x2F64.Identity)));
                recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
            },
            (recorder, limit) => recorder.Draw(Record(recorder => DrawBoth(recorder, limit))),
            (recorder, limit) => DrawInOpenLayer(recorder, new LayerOptions { IsOpenToBackdrops = true }, limit),
            (recorder, limit) => DrawInOpenLayer(recorder, new LayerOptions { IsOpenToBackdrops = true, IsSeamless = true }, limit),
            (recorder, limit) =>
            {
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
                DrawBoth(recorder, limit);
            },
            (recorder, limit) =>
            {
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.1), new PlaneOptions { Scale = 1 });
                DrawBoth(recorder, limit);
            },
            (recorder, limit) => recorder.Draw(Record(recorder => DrawBoth(recorder, limit)), 4 * all, Matrix3x2F64.Identity), // Both limits fit in it
        ];
        foreach (var (way, draw) in over.Index())
        {
            Assert.IsGreaterThan(alone + count * rect.Width * rect.Height, GetLimit(draw), $"{way}");
        }

        // It does not see them, or nobody has given them a limit
        Action<PictureRecorder, long>[] beside =
        [
            (recorder, limit) =>
            {
                recorder.Draw(rects);
                recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
            },
            (recorder, limit) =>
            {
                recorder.Draw(rects, all, Matrix3x2F64.CreateTranslation(100, 100));
                recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
            },
            (recorder, limit) =>
            {
                recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
                recorder.Draw(rects, all, Matrix3x2F64.Identity);
            },
            (recorder, limit) =>
            {
                DrawBoth(recorder, all);
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
                recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
            },
        ];
        foreach (var (way, draw) in beside.Index())
        {
            Assert.AreEqual(alone, GetLimit(draw), 100, $"{way}"); // The filled part has a few more numbers than nothing
        }

        // What is in a layer is below the backdrops after it
        Assert.IsGreaterThan(alone + count * rect.Width * rect.Height, GetLimit((recorder, limit) =>
        {
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }))
            {
                DrawBoth(recorder, all);
            }
            recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
        }));

        void DrawBoth(PictureRecorder recorder, long limit)
        {
            recorder.Draw(rects, all, Matrix3x2F64.Identity);
            recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
        }

        void DrawInOpenLayer(PictureRecorder recorder, LayerOptions options, long limit)
        {
            recorder.Draw(rects, all, Matrix3x2F64.Identity);
            using var layer = recorder.Layer(options);
            recorder.Draw(backdrop, limit, Matrix3x2F64.Identity);
        }

        // The smallest limit with which nothing is cut. It is the same if the limiter looks at the commands one by one.
        static long GetLimit(Action<PictureRecorder, long> draw)
        {
            var (low, slots, recorder) = (1L, new FrameSlots(), new PictureRecorder());
            var (limiter, exact) = (new WorkLimiter(), new WorkLimiter { IsExact = true });
            for (var high = 1L << 40; low < high;)
            {
                var middle = low + (high - low) / 2;
                recorder.Clear();
                draw(recorder, middle);
                var isCut = IsCut(limiter);
                Assert.AreEqual(isCut, IsCut(exact), $"{middle}");
                (low, high) = isCut ? (middle + 1, high) : (low, middle);
            }
            return low;

            bool IsCut(WorkLimiter limiter)
            {
                var content = limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, slots);
                limiter.Clear();
                return (content.Effects & PictureEffects.IsCut) != 0;
            }
        }
    }

    [TestMethod]
    public void TheGlassOfAProgram_CountsNothing()
    {
        // Then a page with a limit below it needs no look at its commands.
        var (page, glass) = (Record(static recorder => recorder.FillRect(s_rect, Colors.Red)), Record(static recorder => recorder.DrawBackdrop(s_rect, new Backdrop { Blur = 1 })));
        Assert.AreEqual(PictureEffects.HasLimits, GetLimits(recorder => recorder.Draw(page, 1000, Matrix3x2F64.Identity)));
        Assert.AreEqual(PictureEffects.HasLimits, GetLimits(recorder =>
        {
            recorder.Draw(page, 1000, Matrix3x2F64.Identity);
            recorder.Draw(glass);
        }));
        Assert.AreEqual(PictureEffects.HasLimits | PictureEffects.HasLimitedBackdrop, GetLimits(recorder => recorder.Draw(glass, 1000, Matrix3x2F64.Identity)));

        static PictureEffects GetLimits(Action<PictureRecorder> draw) => Record(draw).Effects & (PictureEffects.HasLimits | PictureEffects.HasLimitedBackdrop);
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
        var image = new PictureImage(Record(static recorder => recorder.Draw(Repeat(DrawTwo, 10), 50_000, Matrix3x2F64.Identity)), new(0, 0, 100, 100), new(100, 100));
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
    [DataRow(false)]
    [DataRow(true)]
    public void AnImageThatNobodySees_IsNotDrawn(bool isBesideSomething)
    {
        // Its picture is hidden, so it pays nearly nothing for the image. It is drawn a million times, and the search for the images of a frame may not give up.
        var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 100, 100), Colors.Red)), new(0, 0, 100, 100), new(100, 100));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(image, new(1000, 0, 1100, 100));
            if (isBesideSomething)
            {
                recorder.FillRect(new(-100, 0, -50, 100), Colors.Red); // With both, the bounds of the picture are visible
            }
        });
        for (var i = 0; i < 20; i++)
        {
            var inner = picture;
            picture = Record(recorder =>
            {
                recorder.Draw(inner);
                recorder.Draw(inner);
            });
        }
        var (recorder, images, all) = (new PictureRecorder(), new LiveImages(), new Rect32(0, 0, 200, 200));
        recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
        recorder.Draw(picture);
        images.Update(recorder.Content, all, new(all), new RenderOptions());
        Assert.AreEqual(0, images.Steps.Length);
        Assert.AreEqual(RenderLimitKinds.None, images.OmittedBy);
        images.EndFrame();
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
    public void AClipThatHidesItsInside_IsPaidWhereItIs()
    {
        // As the shadow around a box: it has no end, but it has edges as a path. On a long page, most of them are far away.
        var near = GetSmallestLimit(CreatePage(1));
        var far = GetSmallestLimit(CreatePage(1001)) - near;
        Assert.IsGreaterThan(WorkPrices.Command + 2 * 100 * WorkPrices.EdgePixel, near);
        Assert.AreEqual(1000 * 2 * WorkPrices.HiddenCommand, far);

        static Picture CreatePage(int count) => Record(recorder =>
        {
            for (var i = 0; i < count; i++)
            {
                var box = new RoundedRectF64(new RectF64(50, 50 + i * 1000, 100, 100 + i * 1000), 4);
                using var clip = recorder.ClipOut(box);
                recorder.DrawShadow(box, new Shadow { Color = Colors.Black, Blur = 5 });
            }
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThingsBesideTheWindow_AreHiddenOneByOneAndTogether(bool isPicture)
    {
        // The pixels that a filter shows beside the bounds do not get smaller with the picture. So a group of commands must not say that nobody sees them.
        const double scale = 0.05;
        var filter = new LayerOptions { Filter = new OffsetFilter(new SizeF64(3, 3)) };
        for (var distance = 0.0; distance < 16; distance += 0.5)
        {
            var layer = Record(recorder => DrawFiltered(recorder));
            var picture = Record(recorder =>
            {
                recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
                for (var i = 0; i < 4 * WorkBlocks.Length; i++)
                {
                    if (isPicture)
                    {
                        recorder.Draw(layer);
                    }
                    else
                    {
                        DrawFiltered(recorder);
                    }
                }
            });
            var page = Record(recorder => recorder.Draw(picture, Matrix3x2F64.CreateScale(scale)));
            var limit = GetSmallestLimit(page);
            for (var frame = 0; frame < 3; frame++)
            {
                GetCount(page, limit, out var isCut);
                Assert.IsFalse(isCut, $"{distance} pixels, frame {frame}");
                GetCount(page, limit - 1, out isCut);
                Assert.IsTrue(isCut, $"{distance} pixels, frame {frame}");
            }

            void DrawFiltered(PictureRecorder recorder)
            {
                using var layer = recorder.Layer(filter);
                recorder.FillRect(new(0, (200 + distance) / scale, 1000, (220 + distance) / scale), Colors.Red);
            }
        }
    }

    [TestMethod]
    public void ThingsBesideTheirClip_AreHiddenOneByOneAndTogether()
    {
        // With a matrix that turns, the bounds of a thing and the ones of its clip can have pixels together, although the thing is outside of the clip.
        var random = new Random(3);
        for (var page = 0; page < 1000; page++)
        {
            // They only have a corner together
            var (clip, corner) = (new RectF64(0, 0, random.Next(20, 200), random.Next(20, 200)), random.Next(1, 9));
            var rect = new RectF64(clip.Right - corner, clip.Bottom - corner, clip.Right + random.Next(20, 200), clip.Bottom + random.Next(20, 200));
            var picture = Record(recorder =>
            {
                recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
                using var scope = recorder.Clip(clip);
                for (var i = 0; i < 3 * WorkBlocks.Length; i++)
                {
                    recorder.FillRect(rect, Colors.Red);
                }
            });
            var matrix = Matrix3x2F64.CreateScale(1, 0.2 + random.NextDouble()) * Matrix3x2F64.CreateRotation(page % 3 * random.NextDouble() * 3) * Matrix3x2F64.CreateTranslation(random.Next(-200, 300), random.Next(-200, 300));
            var limited = Record(recorder => recorder.Draw(picture, matrix));
            var limit = GetSmallestLimit(limited);
            for (var frame = 0; frame < 3 && limit > 1; frame++)
            {
                GetCount(limited, limit, out var isCut);
                Assert.IsFalse(isCut, $"Page {page}, frame {frame}");
                GetCount(limited, limit - 1, out isCut);
                Assert.IsTrue(isCut, $"Page {page}, frame {frame}");
            }
        }
    }

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(0.05)]
    public void ALongPage_IsCutAtTheSameCommand_InEachFrame(double scale)
    {
        // Most of it is above and below the window. The first frame looks at each command, and the next ones only at the groups that can be seen. Some commands have
        // pixels beside their bounds, whatever the scale is. With a backdrop, a picture keeps no price.
        var random = new Random(5);
        var filter = new LayerOptions { Filter = new OffsetFilter(new SizeF64(3, 3)) };
        var small = Record(recorder => DrawFiltered(recorder, new(0, 0, 60, 8)));
        for (var page = 0; page < 40; page++)
        {
            var picture = Record(recorder =>
            {
                var step = 10 / scale;
                for (var i = 0; i < 12 * WorkBlocks.Length; i++)
                {
                    var rect = new RectF64(random.Next(100), i * 0.1 * step, 150, (i + random.NextDouble() * 3) * 0.1 * step + 1);
                    switch (random.Next(page % 2 == 0 ? 4 : 40))
                    {
                        case 0:
                            DrawInClip(recorder, rect.Inflate(random.Next(-3, 30)), recorder => recorder.FillRect(rect, Colors.Red));
                            break;
                        case 1:
                            DrawFiltered(recorder, rect);
                            break;
                        case 2:
                            recorder.Draw(small, random.Next(2) == 0 ? 1L << 40 : 20_000, Matrix3x2F64.CreateTranslation(rect.Left, rect.Top));
                            break;
                        case 3:
                            recorder.DrawBackdrop(rect, new Backdrop { Blur = 2 });
                            break;
                        default:
                            recorder.FillRect(rect, Colors.Red);
                            break;
                    }
                }
            });
            var matrix = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(0, -random.Next(700) - random.NextDouble());
            var (exact, limiter) = (new WorkLimiter { IsExact = true }, new WorkLimiter());
            var (low, high) = (1L, 1L << 50);
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                (low, high) = GetLook(exact, middle).IsCut ? (middle + 1, high) : (low, middle);
            }
            foreach (var part in (double[])[0.01, 0.3, 0.7, 0.99, 1 - 1e-6, 1, 1 + 1e-7, 1.1])
            {
                var limit = Math.Max(1, (long)(low * part));
                var expected = GetLook(exact, limit);
                for (var frame = 0; frame < 3; frame++)
                {
                    Assert.AreEqual(expected, GetLook(limiter, limit), $"Page {page}, {part} of {low}, frame {frame}");
                }
            }

            (int Commands, int Clips, bool IsCut) GetLook(WorkLimiter limiter, long limit)
            {
                var recorder = new PictureRecorder();
                recorder.Draw(picture, limit, matrix);
                var content = limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, new FrameSlots());
                var rest = content.Commands.IsEmpty ? default : content.GetPicture(content.Commands[0]).Content;
                var look = (rest.Commands.Length, rest.Clips.Length, (content.Effects & PictureEffects.IsCut) != 0);
                limiter.Clear();
                return look;
            }
        }

        void DrawFiltered(PictureRecorder recorder, RectF64 rect)
        {
            using var layer = recorder.Layer(filter);
            recorder.FillRect(rect, Colors.Blue);
        }
    }

    [TestMethod]
    public void WhatAPictureKeeps_IsNeverLessThanItsCommandsOneByOne()
    {
        var turned = Matrix3x2F64.CreateRotation(0.6);
        var run = new GlyphRun(new InventedFont().Add(1, CreateStar(9)), 80, Enumerable.Repeat(1u, 40).ToArray(), Enumerable.Repeat(new PointF64(10, 90), 40).ToArray());
        var photo = CreatePhoto(CreateImage(100));
        var pictures = new Dictionary<string, Action<PictureRecorder>>
        {
            // A clip does not cut what a backdrop reads around it, and each glyph can fill all of it.
            ["Backdrop in a clip"] = static recorder => DrawInClip(recorder, new(0, 0, 40, 50), static recorder => recorder.DrawBackdrop(new RectF64(0, 0, 180, 180), new Backdrop { Blur = 40 })),
            ["Small backdrop"] = static recorder => recorder.DrawBackdrop(new RectF64(90, 90, 100, 100), new Backdrop { Blur = 40 }),
            ["Glyphs in a clip"] = recorder => DrawInClip(recorder, new(0, 0, 40, 50), recorder => recorder.DrawGlyphs(run, Colors.Red)),
            ["Turned rect in a clip"] = recorder => DrawInClip(recorder, new(0, 0, 40, 50), recorder => recorder.FillRect(new(-100, -100, 200, 200), Colors.Red, turned)),
            ["Rect in a turned clip"] = recorder =>
            {
                using var clip = recorder.Clip(new RectF64(60, -20, 160, -10), turned);
                recorder.FillRect(new(-100, -100, 200, 200), Colors.Red);
            },
            ["Stroke in a narrow clip"] = recorder => DrawInClip(recorder, new(20, 0, 20.5, 90), static recorder => recorder.Stroke(CreateStar(), new Stroke(30), Colors.Red)),

            // The same photo with other colors
            ["Two headrooms"] = recorder =>
            {
                recorder.DrawImage(photo, s_rect, new ImageOptions { MaxHeadroom = 2 });
                recorder.DrawImage(photo, s_rect);
            },
        };
        foreach (var (name, draw) in pictures)
        {
            foreach (var matrix in (Matrix3x2F64[])[Matrix3x2F64.Identity, turned, Matrix3x2F64.CreateScale(1.7, 0.4)])
            {
                var picture = Record(recorder =>
                {
                    recorder.Draw(Record(draw), matrix);
                    recorder.FillRect(new(0, 0, 9, 9), Colors.Blue);
                });
                var (exact, kept) = (GetSmallestLimit(picture), PictureWork.Get(picture).Total.Total);
                Assert.IsLessThanOrEqualTo(kept + 1, exact, name);
                foreach (var part in (double[])[0.1, 0.5, 0.9, 0.999, 1, 1.001, 2])
                {
                    var limit = (long)(exact * part);
                    Assert.AreEqual(GetCount(picture, limit, out var isCutByOne, isExact: true), GetCount(picture, limit, out var isCut), $"{name}, {part}");
                    Assert.AreEqual(isCutByOne, isCut, $"{name}, {part}");
                }
            }
        }
    }

    [TestMethod]
    public void Dashes_PayForEachDash()
    {
        // The length of the pattern says nothing about the dashes in it: all of them are in its first 63 units.
        var limit = GetSmallestLimit(Record(static recorder => recorder.StrokeLine(new(0, 10), new(64, 10), new Stroke(1) { Dashes = [.. Enumerable.Repeat(1.0, 63), 1e9] }, Colors.Red)));
        Assert.IsGreaterThan(32 * WorkPrices.Dash, limit);
        limit = GetSmallestLimit(Record(static recorder => recorder.StrokeLine(new(0, 10), new(64, 10), new Stroke(1) { Dashes = [.. Enumerable.Repeat(1.0, 62), 1e9] }, Colors.Red)));
        Assert.IsGreaterThan(31 * WorkPrices.Dash, limit);
    }

    [TestMethod]
    [DataRow(BlendMode.DestinationIn)]
    [DataRow(BlendMode.SourceIn)]
    [DataRow(BlendMode.Clear)]
    [DataRow(BlendMode.Source)]
    public void AModeThatReachesOut_PaysForAllThatItChanges(BlendMode mode)
    {
        // One pixel in the layer decides about each pixel of the clip around it.
        var all = GetSmallestLimit(Record(recorder => DrawPixel(recorder)));
        var small = GetSmallestLimit(Record(recorder => DrawInClip(recorder, new(0, 0, 20, 20), DrawPixel)));
        Assert.IsGreaterThan(200 * 200 * 4, all);
        Assert.IsGreaterThan(small + 150 * 200 * 4, all);

        void DrawPixel(PictureRecorder recorder)
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
            recorder.FillRect(new(5, 5, 6, 6), Colors.Red);
        }
    }

    [TestMethod]
    public void ASlot_PaysForThePixelsOfItsImage()
    {
        // The parts of a large image are read one by one, but a renderer without a GPU copies all pixels that can change.
        var (slot, size) = (new ImageSlot(new(10, 10)), new Size32(8193, 8192));
        var all = WorkPrices.GetPixelCount(size) * WorkPrices.ImagePixel;
        var picture = Record(recorder => recorder.DrawImage(slot, s_rect, new ImageOptions { Source = new RectF64(0, 0, 5, 5) }));
        slot.SetContent(new WritableBitmap(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
        Assert.IsGreaterThan(all, GetSmallestLimit(picture));
        slot.SetContent(Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (_, _) => { }));
        var part = GetSmallestLimit(Record(recorder => recorder.DrawImage(slot, new RectF64(0, 0, 4100, 4100), new ImageOptions { Source = new RectF64(0, 0, 5, 5) })));
        Assert.IsGreaterThan(all / 4, part);
        Assert.IsLessThan(all / 3, part);

        // It also makes a smaller copy of the whole image for a part that is drawn smaller
        var smaller = GetSmallestLimit(picture);
        var whole = WorkPrices.GetPixelCount(size) * WorkPrices.PixelOfLargeImage;
        Assert.IsGreaterThan(all / 4 + whole, smaller);
        Assert.IsLessThan(all / 3 + whole, smaller);
    }

    [TestMethod]
    public void EachPatternWithASource_PaysForItsPixels()
    {
        // A renderer can need a copy of the pixels that a pattern repeats.
        var image = CreateImage(256);
        var patterns = Enumerable.Range(0, 16).Select(i => new ImagePattern(image) { Source = new RectF64(1 + i, 1, 251 + i, 251), Transform = Matrix3x2F64.CreateScale(0.25) }).ToArray();
        var once = GetSmallestLimit(Record(recorder => Draw(recorder, static _ => 0)));
        var each = GetSmallestLimit(Record(recorder => Draw(recorder, static i => i)));
        Assert.IsGreaterThan(256 * 256 * WorkPrices.ImagePixel, once);
        Assert.IsGreaterThan(once + 14 * 250 * 250 * WorkPrices.ImagePixel, each);

        void Draw(PictureRecorder recorder, Func<int, int> getIndex)
        {
            for (var i = 0; i < 16; i++)
            {
                recorder.FillRect(RectF64.FromSize(0, i * 10, 9, 9), patterns[getIndex(i)]);
            }
        }
    }

    [TestMethod]
    public void APictureThatDoesNotFit_PaysForTheLookAtIt()
    {
        // Each inner picture has a limit that is enough to look at all its glyphs or edges, but not to draw them. The outer one pays for these looks.
        const int count = 1000;
        var run = new GlyphRun(CreateFont(4), 20, Enumerable.Repeat(1u, count).ToArray(), Enumerable.Range(0, count).Select(static i => new PointF64(i * 2, 50)).ToArray());
        var path = new PathBuilder().AddPolygon([.. Enumerable.Range(0, count).Select(static i => new PointF64(i * 971 % 5000 - 100, i * 577 % 5000 - 100))]).Build();
        foreach (var isPath in (bool[])[false, true])
        {
            var inner = Record(recorder =>
            {
                if (isPath)
                {
                    recorder.Fill(path, Colors.Red);
                }
                else
                {
                    recorder.DrawGlyphs(run, Colors.Red);
                }
            });
            var look = (long)(count * (isPath ? WorkPrices.Edge : WorkPrices.HiddenGlyph));
            var outer = Record(recorder =>
            {
                for (var i = 0; i < 20; i++)
                {
                    recorder.Draw(inner, look + 20_000, Matrix3x2F64.Identity);
                }
                recorder.FillRect(s_rect, Colors.Red);
            });
            Assert.AreEqual(1, GetCount(outer, long.MaxValue, out _));
            var limit = GetSmallestLimitOf(1);
            Assert.IsGreaterThan(20 * look, limit, $"{isPath}");

            long GetSmallestLimitOf(int left)
            {
                var low = 1L;
                for (var high = 1L << 40; low < high;)
                {
                    var middle = low + (high - low) / 2;
                    (low, high) = GetCount(outer, middle, out _) >= left ? (low, middle) : (middle + 1, high);
                }
                return low;
            }
        }
    }

    [TestMethod]
    public void AFont_IsOnlyReadAsFarAsSomebodyPays()
    {
        // Each glyph has an outline of its own, with 5,000 edges. Nobody has to look at all of them to see that they do not fit.
        const int count = 2000;
        var font = new InventedFont();
        for (var i = 0; i < count; i++)
        {
            font.Add((uint)(i + 1), CreateStar(5000));
        }
        var run = new GlyphRun(font, 20, Enumerable.Range(1, count).Select(static i => (uint)i).ToArray(), Enumerable.Range(0, count).Select(static i => new PointF64(i % 20 * 10, i / 200 * 10)).ToArray());
        var picture = Record(recorder =>
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.DrawGlyphs(run, Colors.Red);
        });
        var before = font.OutlineCount; // The run needs the bounds of its glyphs
        Assert.AreEqual(1, GetCount(picture, 100_000_000, out var isCut));
        Assert.IsTrue(isCut);
        Assert.IsLessThan(before + count / 4, font.OutlineCount);

        // Whoever pays for all of them gets them. It does not matter what is already known.
        var all = GetSmallestLimit(picture);
        Assert.IsGreaterThan(count * 5000 * WorkPrices.Edge, all);
        Assert.AreEqual(2, GetCount(picture, all, out _));
        Assert.AreEqual(1, GetCount(picture, all - 1, out _));
        Assert.AreEqual(1, GetCount(picture, 100_000_000, out _));
    }

    [TestMethod]
    public void ABitmapInAFont_PaysBeforeItIsDecoded()
    {
        // The file says how many pixels it has, but they are damaged. So a glyph whose price is known was not decoded.
        var file = CreateImage(300).Encode(new PngEncodeOptions());
        file.AsSpan(60, 20).Fill(0xAA);
        Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file));
        var painter = new GlyphPainter { ReadsPixels = false };
        Assert.IsTrue(painter.TryRecord(new FontWithFile(file), 1, Colors.Black, out var picture));
        Assert.AreEqual(300 * 300, painter.PixelsOfBitmaps);
        Assert.HasCount(1, picture.Content.Commands.ToArray());
        Assert.IsFalse(new GlyphPainter().TryRecord(new FontWithFile(file), 1, Colors.Black, out _));

        var limit = GetSmallestLimit(Record(recorder => recorder.DrawGlyphs(new GlyphRun(new FontWithFile(file), 20, [1], [new(10, 50)]), Colors.Red)));
        Assert.IsGreaterThan(300 * 300 * WorkPrices.FontPixel, limit);
    }

    private sealed class FontWithFile(byte[] file) : GlyphSource
    {
        private static readonly RectF64 s_bounds = new(0, -1, 1, 0);

        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => s_bounds;

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            painter.DrawBitmap(GlyphBitmap.FromFile(file, s_bounds));
            return true;
        }
    }

    [TestMethod]
    public void ImagesOfOnePicture_PayForTheLookAtAllOfIt()
    {
        // A renderer looks for images whose pixels change in the content of each image, also in what a limit in it cuts.
        var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 16, 16), Colors.Red)), new(0, 0, 16, 16), new(16, 16));
        const double most = 0.99; // Each limit is a whole number
        var (few, many) = (GetLimit(50), GetLimit(200));
        Assert.IsGreaterThan(most * (200 * 200 - 4 * 50 * 50) * WorkPrices.LiveCommand, many - 4 * few);

        long GetLimit(int count)
        {
            var inner = Repeat(recorder => recorder.DrawImage(image, s_rect), count);
            var shared = Record(recorder => recorder.Draw(inner, 1, Matrix3x2F64.Identity));
            return GetSmallestLimit(Repeat(recorder => recorder.DrawImage(new PictureImage(shared, new(0, 0, 16, 16), new(1, 1)), s_rect), count));
        }
    }

    [TestMethod]
    public void ATurnedClip_PaysForItsWholePath()
    {
        // The window of the clips around it is a rectangle again after the turn, so it can see more of the path than what is in these clips.
        var matrix = new Matrix3x2F64(1, 0.002, -1, 0.002, -40, 8);
        Assert.IsGreaterThan(GetLimit(100) + 4900 * WorkPrices.Edge, GetLimit(5000));

        long GetLimit(int count)
        {
            var points = Enumerable.Range(1, count).Select(static i => new PointF64(145 + i % 7, 95 + i % 2 * 5));
            var path = new PathBuilder().AddPolygon([new(95, 95), .. points, new(195, 195)]).Build();
            var picture = Record(recorder =>
            {
                using (recorder.Clip(new RectF64(0, 0, 100, 100)))
                using (recorder.Clip(path))
                {
                    recorder.FillRect(new(95, 95, 195, 195), Colors.Red);
                }
                recorder.FillRect(new(119, 69, 126, 77), Colors.Blue);
            });
            return GetSmallestLimit(Record(recorder => recorder.Draw(picture, matrix)));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARawBitmapInAFont_PaysForItsPixels(bool isLarge)
    {
        // The largest bitmap that a file can have in a font does not matter here, because nothing is decoded.
        var size = new Size32(isLarge ? 2049 : 2048, 128);
        var font = new InventedFont().Add(1, new byte[size.Width * size.Height * 4], size, new(0, 0, 800, 800));
        var limit = GetSmallestLimit(Record(recorder => recorder.DrawGlyphs(new GlyphRun(font, 14, [1], [new(2, 13)]), Colors.Red)));
        Assert.IsGreaterThan(WorkPrices.GetPixelCount(size) * WorkPrices.ImagePixel, limit);
    }

    [TestMethod]
    public void ABackdrop_PaysForEachGlyphBelowIt()
    {
        // All glyphs are at one place, and each backdrop paints them again.
        var (few, many) = (GetPriceOfBackdrops(100), GetPriceOfBackdrops(5000));
        Assert.IsGreaterThan(40 * few, many);

        static long GetPriceOfBackdrops(int count)
        {
            var run = new GlyphRun(CreateFont(4), 10, Enumerable.Repeat(1u, count).ToArray(), Enumerable.Repeat(new PointF64(4, 10), count).ToArray());
            var glyphs = Record(recorder => recorder.DrawGlyphs(run, Colors.Red));
            return GetSmallestLimit(Record(recorder =>
            {
                recorder.Draw(glyphs);
                DrawBackdrops(recorder);
            })) - GetSmallestLimit(glyphs);
        }
    }

    [TestMethod]
    public void ABackdrop_PaysForTheLookAtItsRow()
    {
        // Without a GPU, a renderer looks at all that is in a row of cells to find what is below a backdrop.
        var (far, below) = (GetPriceOfBackdrops(5000, 4), GetPriceOfBackdrops(5000, 100));
        Assert.IsGreaterThan(below + 50 * 5000 * WorkPrices.ItemInRow, far);

        static long GetPriceOfBackdrops(int count, double y)
        {
            var things = Repeat(recorder => recorder.FillRect(new(150, y, 154, y + 3), Colors.Red), count);
            return GetSmallestLimit(Record(recorder =>
            {
                recorder.Draw(things);
                DrawBackdrops(recorder);
            })) - GetSmallestLimit(things);
        }
    }

    private static void DrawBackdrops(PictureRecorder recorder)
    {
        for (var i = 0; i < 50; i++)
        {
            recorder.DrawBackdrop(new RectF64(4, 4, 8, 7), new Backdrop { Blur = 1 });
        }
    }

    [TestMethod]
    public void WhatIsInTheLastCell_IsPaid()
    {
        // A cell at the edge of a target ends behind it, and a renderer without a GPU goes through all pictures in it.
        var beside = Repeat(static recorder => recorder.FillRect(new(27, 0, 29, 6), Colors.Red), 70_000);
        for (var i = 0; i < 6; i++)
        {
            var half = beside;
            beside = Repeat(recorder => recorder.Draw(half), 2);
        }
        var page = Record(recorder =>
        {
            recorder.FillRect(new(2, 2, 3, 3), Colors.Red);
            recorder.Draw(beside);
        });
        var target = new WritableBitmap(new(17, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var result = new BitmapRenderer().Render(target, Record(recorder => recorder.Draw(page, 11_000, Matrix3x2F64.Identity)));
        Assert.AreEqual(RenderLimitKinds.Work, result.OmittedBy);
    }

    [TestMethod]
    public void ManyCutPictures_LeaveTheNextPictureAlone()
    {
        // Each copy loses one of its rectangles. What comes after the page has a picture with a limit too, which fits.
        var child = Record(DrawTwo);
        var limit = GetSmallestLimit(child) - 1;
        var page = Repeat(recorder => recorder.Draw(child, limit, Matrix3x2F64.Identity), 1 << 16);
        var toolbar = Record(static recorder =>
        {
            recorder.FillRect(s_rect, Colors.Blue);
            recorder.Draw(Record(DrawTwo), 10_000_000, Matrix3x2F64.Identity);
        });
        var frame = Record(recorder =>
        {
            recorder.Draw(page, 1L << 50, Matrix3x2F64.Identity);
            recorder.Draw(toolbar);
        });
        var limiter = new WorkLimiter();
        var content = limiter.Limit(frame.Content, Matrix3x2F64.Identity, s_size, new FrameSlots());
        Assert.AreNotEqual(PictureEffects.None, content.Effects & PictureEffects.IsCut);
        Assert.HasCount(2, content.Commands.ToArray());
        Assert.HasCount(2, content.GetPicture(content.Commands[1]).Content.Commands.ToArray());
        limiter.Clear();
    }

    [TestMethod]
    public void AFontThatSomebodyHasRead_ChangesNoCut()
    {
        // Large bitmaps use up what a font reads for nothing. After that, the price of a glyph is not known until somebody pays for it.
        var font = CreateFont(4);
        for (var glyph = 2u; glyph <= 5; glyph++)
        {
            font.Add(glyph, new byte[2048 * 2048 * 4], new(2048, 2048), new(0, 0, 800, 800));
        }
        _ = PictureWork.Get(Record(recorder => recorder.DrawGlyphs(new GlyphRun(font, 14, [2, 3, 4, 5], [new(2, 20), new(5, 20), new(8, 20), new(11, 20)]), Colors.Black)));
        var run = new GlyphRun(font, 10, [1], [new(40, 40)]);
        var counts = Enumerable.Range(0, 3).Select(_ =>
        {
            var inner = Record(recorder =>
            {
                recorder.DrawGlyphs(run, Colors.Black);
                for (var i = 0; i < 10; i++)
                {
                    recorder.FillRect(new(500, 500, 540, 530), Colors.Red);
                }
            });
            return GetCount(Record(recorder =>
            {
                recorder.Draw(inner, 1_000_000, Matrix3x2F64.Identity);
                recorder.FillRect(new(0, 0, 180, 180), Colors.Blue);
            }), 250_000, out var isCut);
        }).ToArray();
        CollectionAssert.AreEqual(new[] { counts[0], counts[0], counts[0] }, counts);
    }

    /// <summary>A page that is recorded again when others have used up what its font reads for nothing has the same price.</summary>
    [TestMethod]
    public void SimpleGlyphs_CostTheSameWhoeverReadsThem()
    {
        var (fresh, used) = (CreateFont(4), CreateFont(4));
        for (var glyph = 2u; glyph <= 5; glyph++)
        {
            used.Add(glyph, new byte[2048 * 2048 * 4], new(2048, 2048), new(0, 0, 800, 800));
        }
        _ = PictureWork.Get(Record(recorder => recorder.DrawGlyphs(new GlyphRun(used, 14, [2, 3, 4, 5], [new(2, 20), new(5, 20), new(8, 20), new(11, 20)]), Colors.Black)));
        var places = Enumerable.Range(0, 100).Select(i => new PointF64(20 + i % 10 * 12, 20 + i / 10 * 12)).ToArray();
        var limits = new[] { fresh, used }.Select(font => GetSmallestLimit(Record(recorder => recorder.DrawGlyphs(new GlyphRun(font, 10, new uint[100].Select(_ => 1u).ToArray(), places), Colors.Black)))).ToArray();
        Assert.AreEqual(limits[0], limits[1], 2);
    }

    [TestMethod]
    public void AClipThatNobodyUses_IsAChange()
    {
        // It draws nothing, but it costs something. So another thing can fit without it.
        var (with, without) = (CreatePage(hasUnusedClip: true), CreatePage(hasUnusedClip: false));
        var limit = GetSmallestLimit(without);
        Assert.IsGreaterThan(limit, GetSmallestLimit(with));
        var history = new RedrawHistory();
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        foreach (var (page, isCut) in ((Picture, bool)[])[(with, true), (without, false)])
        {
            var frame = Record(recorder => recorder.Draw(page, limit, Matrix3x2F64.Identity));
            history.Update(frame, new RenderOptions());
            Assert.IsTrue(history.HasChanges(s_size));
            var result = new BitmapRenderer().Render(target, frame);
            Assert.AreEqual(isCut ? RenderLimitKinds.Work : RenderLimitKinds.None, result.OmittedBy);
            history.EndFrame(result);
        }

        static Picture CreatePage(bool hasUnusedClip) => Record(recorder =>
        {
            if (hasUnusedClip)
            {
                using var unused = recorder.Clip(new RectF64(10, 10, 90, 90));
            }
            using var clip = recorder.Clip(new RectF64(10, 10, 90, 90));
            recorder.FillRect(s_rect, Colors.Red);
        });
    }

    [TestMethod]
    public void AClipThatNobodyUses_IsNoChangeWithoutALimit()
    {
        // Such as in the copy of a picture that somebody has read
        var history = new RedrawHistory();
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        foreach (var (i, hasUnusedClip) in ((bool[])[true, false, true]).Index())
        {
            var frame = Record(recorder =>
            {
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.1) * Matrix4x4F64.CreatePerspective(400));
                if (hasUnusedClip)
                {
                    using var unused = recorder.Clip(new RectF64(10, 10, 90, 90));
                }
                using var clip = recorder.Clip(new RectF64(10, 10, 90, 90));
                recorder.FillRect(s_rect, Colors.Red);
            });
            history.Update(frame, new RenderOptions());
            Assert.AreEqual(i == 0, history.HasChanges(s_size));
            history.EndFrame(new BitmapRenderer().Render(target, frame));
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
            recorder.Draw(picture, limit, Matrix3x2F64.Identity);
            Assert.AreEqual(limit, recorder.Content.Commands[0].MaxWork);
            Assert.AreEqual(limit, recorder.Finish().Content.Commands[0].MaxWork);
        }
        recorder.Draw(picture);
        Assert.AreEqual(0, recorder.Content.Commands[0].MaxWork);
        Assert.IsTrue((recorder.Content.Effects & PictureEffects.HasLimits) == 0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => recorder.Draw(picture, 0, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => recorder.Draw(picture, -1, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw(null!, 1, Matrix3x2F64.Identity));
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
        recorder.Draw(picture, limit, Matrix3x2F64.Identity);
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

    private static void DrawInClip(PictureRecorder recorder, RectF64 rect, Action<PictureRecorder> draw)
    {
        using var clip = recorder.Clip(rect);
        draw(recorder);
    }

    // A path in the units of a font
    private static GeometryPath CreateStar(int count) => new PathBuilder().AddPolygon([.. Enumerable.Range(0, count).Select(static i => new PointF64(i * 137 % 700, i * 251 % 700))]).Build();

    private static GeometryPath CreateStar() => new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80), new(60, 0), new(60, 80)]).Build();

    private static InventedFont CreateFont(int count) => new InventedFont().Add(1, CreateStar(count));

    private static GainMapImage CreatePhoto(Bitmap image)
    {
        var channel = new GainMapChannel { MinStops = 0, MaxStops = 1, Gamma = 1, BaseOffset = 0.01, AlternateOffset = 0.01 };
        return new(image, CreateImage(100), new() { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 1, AlternateHeadroom = 4 });
    }

    private static Bitmap CreateImage(int size = 16) => Bitmap.Create(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(200));
}
