using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests <see cref="PictureImage"/> without a GPU, and which pixels <see cref="RedrawHistory"/> finds for it.</summary>
[TestClass]
public sealed class PictureImageTests
{
    private static readonly Size32 s_size = new(200, 150);
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    private readonly BitmapRenderer _renderer = new();

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        var picture = Record(static _ => { });
        Assert.ThrowsExactly<ArgumentNullException>(() => new PictureImage(null!, new(0, 0, 1, 1), new(1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureImage(picture, new(0, 0, 1, 1), new(0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureImage(picture, new(0, 0, 1, 1), new(1, -1)));
        foreach (var area in new RectF64[] { default, new(1, 1, 1, 5), new(5, 1, 1, 5), new(double.NaN, 0, 1, 1), new(0, 0, double.PositiveInfinity, 1), new(-1e308, 0, 1e308, 1) })
        {
            Assert.ThrowsExactly<ArgumentException>(() => new PictureImage(picture, area, new(1, 1)));
        }

        var image = new PictureImage(picture, new(1, 2, 3, 4), new(40, 30));
        Assert.AreSame(picture, image.Picture);
        Assert.AreEqual(new RectF64(1, 2, 3, 4), image.Area);
        Assert.AreEqual(new Size32(40, 30), image.Size);
        Assert.AreEqual("PictureImage 40 × 30", image.ToString());
    }

    [TestMethod]
    public void Image_IsTheSameAsABitmapOfItsPicture()
    {
        var random = new Random(1);
        for (var i = 0; i < 60; i++)
        {
            var picture = CreatePicture(random);
            var area = RectF64.FromSize(random.NextDouble() * 20 - 10, random.NextDouble() * 20 - 10, 10 + random.NextDouble() * 90, 10 + random.NextDouble() * 90);
            var size = i % 10 == 0 ? new Size32(300, 270) : new Size32(random.Next(1, 90), random.Next(1, 90)); // The large ones do not share a texture
            var options = s_options with { BlendSpace = (BlendSpace)(i % 2), TextWeightCorrection = i % 3 * 0.5 };
            var space = i % 5 == 0 ? (BlendSpace?)(BlendSpace)(random.Next(2)) : null;
            var (image, bitmap) = (new PictureImage(picture, area, size) { BlendSpace = space }, DrawBitmap(picture, area, size, options with { BlendSpace = space ?? options.BlendSpace }));
            var seed = random.Next();
            var expected = Draw(recorder => DrawImages(recorder, new(seed), [bitmap], 6), options);
            AssertSame(expected, Draw(recorder => DrawImages(recorder, new(seed), [image], 6), options), $"Image {i}");
        }
    }

    [TestMethod]
    public void AnImageThatNobodySees_IsNotDrawn()
    {
        // An image in it that only a GPU can read shows whether somebody tries to draw it.
        var broken = new PictureImage(Record(static recorder => recorder.DrawImage(new GpuOnlyImage(), new(0, 0, 5, 5))), new(0, 0, 5, 5), new(5, 5));
        Picture[] hidden =
        [
            Record(recorder => recorder.DrawImage(broken, new(210, 10, 260, 60))),
            Record(recorder => recorder.FillRect(new(10, -60, 60, -10), new ImagePattern(broken))),
            Record(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(20, 20, 60, 60));
                recorder.DrawImage(broken, new(100, 20, 140, 60));
            }),
            Record(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(20, 20, 60, 60));
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
                recorder.Draw(Record(inner => inner.DrawImage(broken, new(0, 0, 40, 40))), Matrix3x2F64.CreateTranslation(100, 20));
            }),
            Record(recorder => recorder.DrawImage(new PictureImage(Record(inner => inner.DrawImage(broken, new(50, 0, 60, 10))), new(0, 0, 40, 40), new(40, 40)), new(10, 10, 50, 50))),
        ];
        foreach (var picture in hidden)
        {
            Assert.IsTrue(Render(picture, out _).IsComplete);
        }

        // Between two parts of an area, and in one of them.
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var visible = Record(recorder => recorder.DrawImage(broken, new(100, 60, 120, 80)));
        var (first, second) = (new Rect32(0, 0, 40, 150), new Rect32(160, 0, 200, 150));
        Assert.IsTrue(_renderer.Render(target, visible, s_options with { Area = new PixelArea(first).Union(second) }).IsComplete);
        Assert.ThrowsExactly<NotSupportedException>(() => _renderer.Render(target, visible, s_options with { Area = new PixelArea(first).Union(new Rect32(110, 0, 200, 150)) }));
        Assert.ThrowsExactly<NotSupportedException>(() => Render(visible, out _));

        // A blur brings something from beside the target into it.
        var blurred = Record(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 8 });
            recorder.DrawImage(broken, new(205, 10, 260, 60));
        });
        Assert.ThrowsExactly<NotSupportedException>(() => Render(blurred, out _));
    }

    [TestMethod]
    public void AnImage_IsDrawnOnce()
    {
        var live = new WritableBitmap(CreateImage(new(1), new(20, 20)));
        var still = new PictureImage(CreatePicture(new(1)), new(0, 0, 90, 90), new(30, 30));
        var changing = new PictureImage(Record(recorder => recorder.DrawImage(live, new(0, 0, 10, 10))), new(0, 0, 20, 20), new(30, 30));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(still, new(0, 0, 30, 30));
            recorder.DrawImage(changing, new(40, 0, 70, 30));
            recorder.FillEllipse(new(0, 40, 90, 90), new ImagePattern(still));
        });
        var (images, options) = (new LiveImages(), s_options);
        var view = new Rect32(Point32.Zero, s_size);
        CollectionAssert.AreEqual(new[] { still, changing }, Update());
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), Update());
        Write(live, new(3, 3, 5, 5));
        CollectionAssert.AreEqual(new[] { changing }, Update());

        // The options that change its pixels, and one that does not
        options = options with { BlendSpace = BlendSpace.EncodedSrgb };
        CollectionAssert.AreEqual(new[] { still, changing }, Update());
        options = options with { TextWeightCorrection = 0.7 };
        CollectionAssert.AreEqual(new[] { still, changing }, Update());
        options = options with { Transform = Matrix3x2F64.CreateScale(2), Background = Colors.Red };
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), Update());

        // Without the image in many frames, its pixels leave.
        for (var i = 0; i < 130; i++)
        {
            images.Update(Record(recorder => recorder.DrawImage(changing, new(40, 0, 70, 30))).Content, view, view, options);
            images.EndFrame();
        }
        CollectionAssert.AreEqual(new[] { still }, Update());

        PictureImage[] Update()
        {
            images.Update(picture.Content, view, view, options);
            var steps = images.Steps.ToArray();
            foreach (var step in steps)
            {
                images.SetDrawn(step.Image, default);
            }
            images.EndFrame();
            return [.. steps.Select(static step => step.Image)];
        }
    }

    [TestMethod]
    public void WithoutMemory_TheNextFrameTriesAgain()
    {
        // The first frame has memory only for the small image.
        var hasMemory = false;
        var small = new PictureImage(CreatePicture(new(1)), new(0, 0, 90, 90), new(10, 10));
        var large = new PictureImage(CreatePicture(new(2)), new(0, 0, 90, 90), new(50, 50));
        var both = Record(recorder =>
        {
            recorder.DrawImage(small, new(0, 0, 30, 30));
            recorder.DrawImage(large, new(40, 0, 90, 50));
        });
        var images = new LiveImages { Allocate = length => hasMemory || length <= 1000 ? new byte[length] : throw new OutOfMemoryException() };
        for (var i = 0; i < 2; i++)
        {
            Assert.ThrowsExactly<OutOfMemoryException>(() => Update(both));
            CollectionAssert.AreEqual(i == 0 ? new[] { small } : [], Update(Record(recorder => recorder.DrawImage(small, new(0, 0, 30, 30)))));
        }
        hasMemory = true;
        CollectionAssert.AreEqual(new[] { large }, Update(both));
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), Update(both));

        PictureImage[] Update(Picture picture) => DrawSteps(images, picture, default);
    }

    [TestMethod]
    public void WhatAnotherThreadHasCompleted_IsAlsoDrawnAgainInOtherImages()
    {
        // This thread has too little stack for the inner image, and the outer one shows what it got. Another thread then only needs the inner one.
        var inner = new PictureImage(CreatePicture(new(1)), new(0, 0, 90, 90), new(20, 20));
        var outer = new PictureImage(Record(recorder => recorder.DrawImage(inner, new(0, 0, 20, 20))), new(0, 0, 20, 20), new(20, 20));
        var images = new LiveImages();
        CollectionAssert.AreEqual(new[] { inner, outer }, Update(outer, RenderLimitKinds.Nesting));
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), Update(outer, RenderLimitKinds.Nesting));
        CollectionAssert.AreEqual(new[] { inner }, NewThread.Run(0, () => Update(inner, RenderLimitKinds.None)));
        CollectionAssert.AreEqual(new[] { outer }, Update(outer, RenderLimitKinds.None));

        // Now nothing is missing, so it does not matter who draws.
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), NewThread.Run(0, () => Update(outer, RenderLimitKinds.None)));
        CollectionAssert.AreEqual(Array.Empty<PictureImage>(), Update(outer, RenderLimitKinds.None));

        PictureImage[] Update(PictureImage image, RenderLimitKinds omitted) => DrawSteps(images, Record(recorder => recorder.DrawImage(image, new(0, 0, 30, 30))), new() { OmittedBy = omitted });
    }

    [TestMethod]
    public void WhatOnlyAGpuCanRead_IsKeptWithItsFallback()
    {
        // The image says that its pixels change in each frame. But this renderer draws a bitmap in its place, which never changes.
        var slot = new ImageSlot(new(20, 20));
        var image = new PictureImage(Record(recorder =>
        {
            recorder.DrawImage(new ImageDrawingTests.GpuOnlyImage(new(20, 20), CreateImage(new(1), new(20, 20))), new(0, 0, 10, 20));
            recorder.DrawImage(slot, new(10, 0, 20, 20));
        }), new(0, 0, 20, 20), new(20, 20));
        var picture = Record(recorder => recorder.DrawImage(image, new(0, 0, 30, 30)));
        var images = new LiveImages();
        for (var i = 0; i < 3; i++)
        {
            slot.SetContent(new ImageDrawingTests.GpuOnlyImage(new(20, 20), CreateImage(new(i), new(20, 20))));
            CollectionAssert.AreEqual(new[] { image }, DrawSteps(images, picture, default), $"Content {i}");
            CollectionAssert.AreEqual(Array.Empty<PictureImage>(), DrawSteps(images, picture, default), $"Content {i}");
        }
    }

    [TestMethod]
    public void OverTheLimit_OnlyWhatTheFrameNeedsStays()
    {
        // Three images have as many bytes as all can have. Two windows take turns, and each of them needs others.
        var all = Enumerable.Range(0, 6).Select(static seed => new PictureImage(CreatePicture(new(seed)), new(0, 0, 90, 90), new(20, 20))).ToArray();
        const int bytes = 20 * 20 * 8;
        var images = new LiveImages { MaxBytesOfPictures = 3 * bytes };
        for (var i = 0; i < 4; i++)
        {
            Assert.AreEqual(3, Update(all[..3]));
            Assert.AreEqual(3, Update(all[3..]));
        }
        Assert.AreEqual(3, Update(all, expectedCount: 6));
        Assert.AreEqual(0, Update(all[..3]));

        // The oldest one leaves first.
        Assert.AreEqual(0, Update(all[1..2]));
        Assert.AreEqual(0, Update(all[..1]));
        Assert.AreEqual(1, Update(all[4..5]));
        Assert.AreEqual(0, Update(all[..2]));
        Assert.AreEqual(1, Update(all[2..3]));

        int Update(PictureImage[] shown, int expectedCount = 3)
        {
            var view = new Rect32(Point32.Zero, s_size);
            images.Update(Record(recorder => Array.ForEach(shown, image => recorder.DrawImage(image, new(0, 0, 30, 30)))).Content, view, view, s_options);
            var steps = images.Steps.ToArray();
            foreach (var step in steps)
            {
                images.SetDrawn(step.Image, default);
            }
            images.EndFrame();
            Assert.IsLessThanOrEqualTo(expectedCount * bytes, images.BytesOfPictures);
            return steps.Length;
        }
    }

    [TestMethod]
    public void AThreadWithMoreStack_DrawsWhatWasTooDeep()
    {
        // Nothing in the image can change, so only what was missing says that it has to be drawn again.
        var recorder = new PictureRecorder();
        for (var i = 0; i < 60; i++)
        {
            var below = recorder.Finish();
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.9f });
            recorder.FillRect(new(0, 0, 40, 40), Colors.Red);
            recorder.FillEllipse(new(i, 0, 40 + i, 40), Colors.Blue);
            recorder.Draw(below);
        }
        var image = new PictureImage(recorder.Finish(), new(0, 0, 100, 40), new(100, 40));
        var picture = Record(recorder => recorder.DrawImage(image, new(10, 10, 110, 50)));
        var expected = NewThread.Run(NewThread.LargeStack, () => Draw(new(), out var result) is var pixels && result.IsComplete ? pixels : []);
        var parts = 0;
        for (var size = 160; size <= 400; size += 16)
        {
            var renderer = new BitmapRenderer();
            var (pixels, small) = NewThread.Run(size * 1024, () => (Draw(renderer, out var result), result));
            parts += small.OmittedBy == RenderLimitKinds.Nesting && pixels.AsSpan().ContainsAnyExcept((byte)255) ? 1 : 0;
            AssertSame(expected, NewThread.Run(NewThread.LargeStack, () => Draw(renderer, out _)), $"After {size} KB");
        }
        Assert.IsGreaterThan(0, parts);

        byte[] Draw(BitmapRenderer renderer, out RenderResult result)
        {
            result = Render(picture, out var pixels, renderer);
            return pixels;
        }
    }

    [TestMethod]
    public void AChangeBeforeAnException_IsNotLost()
    {
        // The frame that fails has seen the change of the first bitmap, but cannot read the second one, because this thread does so already. That one lies
        // outside of the image, so it does not lead to another reason to draw it.
        var (first, second) = (new WritableBitmap(CreateImage(new(1), new(20, 20))), new WritableBitmap(CreateImage(new(2), new(20, 20))));
        var content = Record(recorder =>
        {
            recorder.DrawImage(first, new(0, 0, 20, 20));
            recorder.DrawImage(second, new(100, 0, 120, 20));
        });
        var image = new PictureImage(content, new(0, 0, 20, 20), new(20, 20));
        var picture = Record(recorder => recorder.DrawImage(image, new(10, 10, 30, 30)));
        Render(picture, out var before);
        Write(first, new(3, 3, 15, 15));
        Write(second, new(3, 3, 15, 15));
        using (second.LockRead())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => Render(picture, out _));
        }
        Assert.IsTrue(Render(picture, out var after).IsComplete);
        Render(picture, out var expected, new BitmapRenderer());
        AssertSame(expected, after);
        CollectionAssert.AreNotEqual(before, after);
    }

    [TestMethod]
    public void ImagesInImages_AreTheSameAsBitmaps()
    {
        // Each one shows some of those before it.
        var random = new Random(3);
        for (var run = 0; run < 20; run++)
        {
            var (images, bitmaps) = (new List<ImageSource>(), new List<ImageSource>());
            for (var i = 0; i < 6; i++)
            {
                var (seed, area, size) = (random.Next(), new RectF64(0, 0, 100 + random.Next(100), 150), new Size32(random.Next(20, 100), random.Next(20, 100)));
                Picture CreateLevel(List<ImageSource> sources) => Record(recorder =>
                {
                    recorder.FillEllipse(new(seed % 50, 10, 120, 100), Color.FromEncodedSrgb(seed % 7 / 7.0, 0.5, 0.3, 0.7));
                    if (sources.Count > 0)
                    {
                        DrawImages(recorder, new(seed), [.. sources], 3);
                    }
                });
                images.Add(new PictureImage(CreateLevel(images), area, size));

                // An image whose pixels can change has more of the smaller copies than a small one that never changes.
                var bitmap = DrawBitmap(CreateLevel(bitmaps), area, size, s_options);
                bitmaps.Add(i > 0 ? new WritableBitmap(bitmap) : bitmap);
            }
            var last = random.Next();
            AssertSame(Draw(recorder => DrawImages(recorder, new(last), [.. bitmaps], 5)), Draw(recorder => DrawImages(recorder, new(last), [.. images], 5)), $"Run {run}");
        }
    }

    [TestMethod]
    public void ImagesThatContainThemselves_DrawNothing()
    {
        // The first one leads to a cycle of two, and also shows an ellipse. The slot closes the cycle.
        var slot = new ImageSlot(new(20, 20));
        var second = new PictureImage(CreateOf(slot), new(0, 0, 40, 40), new(20, 20));
        var third = new PictureImage(CreateOf(second), new(0, 0, 40, 40), new(20, 20));
        var first = new PictureImage(Record(recorder =>
        {
            recorder.FillEllipse(new(0, 0, 30, 30), Colors.Teal);
            recorder.DrawImage(third, new(10, 10, 40, 40));
        }), new(0, 0, 40, 40), new(20, 20));
        var ellipse = new PictureImage(Record(static recorder => recorder.FillEllipse(new(0, 0, 30, 30), Colors.Teal)), new(0, 0, 40, 40), new(20, 20));
        var content = CreateImage(new(1), new(20, 20));
        PictureImage[] all = [first, second, third];
        var (empty, onlyEllipse) = (Draw(static _ => { }), Draw(recorder => recorder.DrawImage(ellipse, new(10, 10, 60, 60))));
        foreach (var order in new int[][] { [0, 1, 2], [2, 1, 0], [1, 0, 2] })
        {
            slot.SetContent(third);
            foreach (var renderer in new[] { _renderer, new BitmapRenderer() })
            {
                foreach (var i in order)
                {
                    var picture = Record(recorder => recorder.DrawImage(all[i], new(10, 10, 60, 60)));
                    Assert.AreEqual(RenderLimitKinds.Nesting, Render(picture, out var pixels, renderer).OmittedBy);
                    AssertSame(i == 0 ? onlyEllipse : empty, pixels, $"Image {i}");
                }
            }

            // Without the cycle, all of them are there.
            slot.SetContent(content);
            foreach (var i in order)
            {
                Assert.IsTrue(Render(Record(recorder => recorder.DrawImage(all[i], new(10, 10, 60, 60))), out var pixels).IsComplete);
                Assert.IsFalse((i == 0 ? onlyEllipse : empty).AsSpan().SequenceEqual(pixels));
            }
        }

        // What nobody can see is not missing.
        slot.SetContent(third);
        Assert.IsTrue(Render(Record(recorder => recorder.DrawImage(second, new(300, 10, 360, 60))), out _).IsComplete);

        static Picture CreateOf(ImageSource image) => Record(recorder => recorder.DrawImage(image, new(0, 0, 40, 40)));
    }

    [TestMethod]
    [DataRow(200, 16 << 20)]
    [DataRow(20_000, 256 << 10)]
    public void ManyImagesInEachOther_DoNotEndTheProcess(int count, int stackSize)
    {
        ImageSource image = CreateImage(new(1), new(4, 4), BitmapAlpha.Opaque);
        for (var i = 0; i < count; i++)
        {
            var inner = image;
            image = new PictureImage(Record(recorder => recorder.DrawImage(inner, new(0, 0, 4, 4))), new(0, 0, 4, 4), new(4, 4));
        }
        var picture = Record(recorder => recorder.DrawImage(image, new(10, 10, 60, 60)));
        var isComplete = NewThread.Run(stackSize, () =>
        {
            var history = new RedrawHistory();
            history.Update(picture, s_options);
            history.EndFrame(default);
            history.Update(picture, s_options);
            var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            var result = _renderer.Render(target, picture, s_options with { History = history });
            Assert.IsTrue(result.OmittedBy is RenderLimitKinds.None or RenderLimitKinds.Nesting, $"{result}");
            return result.IsComplete;
        });
        Assert.AreEqual(count == 200, isComplete);
    }

    [TestMethod]
    public void AnImageWithTooManyPixels_HasFewer()
    {
        // 2^25 pixels, and one that is too wide
        foreach (var (size, pixels) in new[] { (new Size32(8192, 4096), new Size32(4096, 2048)), (new Size32(70_001, 3), new Size32(35_000, 1)), (new Size32(4096, 4096), new Size32(4096, 4096)) })
        {
            var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 10, 10), Colors.Teal)), new(0, 0, 10, 10), size);
            Assert.AreEqual(size, image.Size);
            Assert.AreEqual(pixels, image.PixelSize);
            if (size.Height > 3)
            {
                continue; // Its pixels take too long for a test
            }
            var result = Render(Record(recorder => recorder.DrawImage(image, new(10, 10, 60, 60))), out var actual);
            Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.ImageSize }, result);
            AssertSame(Draw(static recorder => recorder.FillRect(new(10, 10, 60, 60), Colors.Teal)), actual);
        }
    }

    [TestMethod]
    public void ColorsOutsideOfSrgb_Stay()
    {
        // The red of Display P3 has less than no green in sRGB. At whole pixels, the image has the same numbers as the bitmap in it.
        var size = new Size32(50, 40);
        var bitmap = new Bitmap(size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(Enumerable.Repeat(0xFF0000FF, 50 * 40).ToArray().AsSpan()));
        var image = new PictureImage(Record(recorder => recorder.DrawImage(bitmap, new(0, 0, 50, 40))), new(0, 0, 50, 40), size);
        var (expected, actual) = (DrawFloats(bitmap), DrawFloats(image));
        Assert.IsLessThan(-0.04, (double)expected[1]);
        CollectionAssert.AreEqual(expected, actual);

        Half[] DrawFloats(ImageSource source)
        {
            var pixels = new Half[size.Width * size.Height * 4];
            var target = new BitmapSpan(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(pixels.AsSpan()), size.Width * 8);
            Assert.IsTrue(_renderer.Render(target, Record(recorder => recorder.DrawImage(source, new(0, 0, 50, 40))), default).IsComplete);
            return pixels;
        }
    }

    [TestMethod]
    public void WhatIsMissingInAnImage_IsMissingInTheFrame()
    {
        // Two frames: the second one draws the kept pixels.
        var slot = new ImageSlot(new(5, 5));
        slot.SetContent(slot);
        var image = new PictureImage(Record(recorder => recorder.DrawImage(slot, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(10, 10));
        var picture = Record(recorder => recorder.DrawImage(image, new(10, 10, 60, 60)));
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(RenderLimitKinds.Nesting, Render(picture, out _).OmittedBy);
        }
        Assert.IsTrue(Render(Record(recorder => recorder.DrawImage(image, new(300, 10, 360, 60))), out _).IsComplete);
    }

    [TestMethod]
    public void WindowThatDrawsOnlyChanges_AlwaysShowsTheWholeFrame()
    {
        var (partialPixels, frameCount) = (0L, 0L);
        for (var run = 0; run < 20; run++)
        {
            var random = new Random(run);
            var lives = Enumerable.Range(0, 3).Select(_ => new WritableBitmap(CreateImage(random, new(random.Next(1, 50), random.Next(1, 50))))).ToArray();
            var slots = Enumerable.Range(0, 3).Select(_ => new ImageSlot(new(random.Next(1, 60), random.Next(1, 60)))).ToArray();
            var images = new List<ImageSource>([.. lives, .. slots]);
            for (var i = 0; i < 5; i++)
            {
                var sources = images.ToArray();
                var size = i == 4 && run % 5 == 0 ? new Size32(random.Next(66_000, 80_000), random.Next(2, 6)) : new Size32(random.Next(1, 90), random.Next(1, 90)); // Some have fewer pixels
                images.Add(new PictureImage(Record(recorder => DrawImages(recorder, random, sources, 3)), new(0, 0, 180, 130), size));
            }
            var picture = Record(recorder =>
            {
                recorder.FillEllipse(new(20, 20, 180, 130), Colors.Teal);
                DrawImages(recorder, random, [.. images], 4);
                using (recorder.Layer(new LayerOptions { Opacity = 0.7, Blur = run % 3 == 0 ? 3 : 0 }))
                {
                    DrawImages(recorder, random, [.. images], 2);
                }
            });

            var (history, renderer) = (new RedrawHistory(), new BitmapRenderer());
            var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            for (var frame = 0; frame < 40; frame++)
            {
                var actions = "";
                for (var i = random.Next(3); i > 0; i--)
                {
                    actions += Change();
                }
                history.Update(picture, s_options);
                var area = history.GetArea(s_size, 1);
                renderer.Render(target, picture, s_options with { Area = area, History = random.Next(2) == 0 ? history : null });
                history.EndFrame(default);
                Render(picture, out var expected, new BitmapRenderer());
                AssertSame(expected, target.ToBitmap().Pixels.ToArray(), $"Run {run}, frame {frame}, {area}: {actions}");
                if (frame > 0)
                {
                    frameCount++;
                    area = area.Intersect(new(Point32.Zero, s_size));
                    for (var i = 0; i < area.Count && !area.IsEmpty; i++)
                    {
                        partialPixels += (long)area[i].Width * area[i].Height;
                    }
                }
            }

            string Change()
            {
                if (random.Next(3) > 0)
                {
                    var live = lives[random.Next(lives.Length)];
                    var (left, top) = (random.Next(live.Size.Width), random.Next(live.Size.Height));
                    var area = new Rect32(left, top, random.Next(left + 1, live.Size.Width + 1), random.Next(top + 1, live.Size.Height + 1));
                    Write(live, area);
                    return $"; write {area}";
                }
                var (index, content) = (random.Next(slots.Length), random.Next(images.Count + 1)); // Sometimes this closes a cycle
                if (content < images.Count && random.Next(3) == 0)
                {
                    var (width, height) = (images[content].Size.Width, images[content].Size.Height);
                    var valid = new Rect32(0, 0, random.Next(width) + 1, random.Next(height) + 1);
                    slots[index].SetContent(images[content], valid); // A pattern then draws nothing
                    return $"; slot {index} = {valid} of {content}";
                }
                slots[index].SetContent(content == images.Count ? null : images[content]);
                return $"; slot {index} = {content}";
            }
        }
        Assert.IsLessThan(0.7, partialPixels / (double)(frameCount * s_size.Width * s_size.Height)); // Or the test shows nothing
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnAnimation_AllocatesNothing(bool changesPixels)
    {
        // The same pixels move over tiles, or all are drawn again in each frame.
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var live = new WritableBitmap(CreateImage(new(1), new(30, 20)));
        var inner = new PictureImage(Record(recorder => recorder.DrawImage(live, new(0, 0, 30, 20))), new(0, 0, 30, 30), new(30, 30));
        var image = new PictureImage(Record(recorder =>
        {
            recorder.FillEllipse(new(0, 0, 60, 50), Colors.Teal);
            recorder.DrawImage(inner, new(10, 10, 50, 50));
        }), new(0, 0, 60, 60), new(90, 90));
        var tiles = Record(recorder => recorder.FillRect(new RectF64(0, 0, s_size.Width, s_size.Height), new ImagePattern(inner) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror }));
        var (recorder, target) = (new PictureRecorder(), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        Play(200);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Play(200);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Play(int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (changesPixels)
                {
                    using var writer = live.LockWrite(new(5, 5, 20, 20));
                    writer.GetRow(5)[0] = (byte)i;
                }
                recorder.Clear();
                recorder.Draw(tiles);
                recorder.DrawImage(image, new(10, 10, 130, 90), Matrix3x2F64.CreateRotation(i % 50 * 0.01));
                renderer.Render(target, recorder, s_options);
            }
        }
    }

    // Does what the renderer does with the images of a frame, without pixels. Gets those that it has to draw.
    private static PictureImage[] DrawSteps(LiveImages images, Picture picture, RenderResult result)
    {
        try
        {
            var view = new Rect32(Point32.Zero, s_size);
            images.Update(picture.Content, view, view, s_options);
            var steps = images.Steps.ToArray();
            foreach (var step in steps)
            {
                images.SetDrawn(step.Image, result);
            }
            return [.. steps.Select(static step => step.Image)];
        }
        finally
        {
            images.EndFrame();
        }
    }

    // Shapes, gradients, clips and layers, some of them with a blur.
    private static Picture CreatePicture(Random random) => Record(recorder =>
    {
        for (var i = 0; i < 6; i++)
        {
            var rect = RectF64.FromSize(random.NextDouble() * 70, random.NextDouble() * 70, 5 + random.NextDouble() * 50, 5 + random.NextDouble() * 50);
            var color = Color.FromEncodedSrgb(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.Next(2) == 0 ? 1 : 0.6);
            switch (random.Next(4))
            {
                case 0:
                    recorder.FillRect(rect, color);
                    break;
                case 1:
                    recorder.FillEllipse(rect, new LinearGradient(new(rect.Left, rect.Top), new(rect.Right, rect.Bottom), Colors.Yellow, color));
                    break;
                case 2:
                    using (recorder.Clip(new RoundedRectF64(rect, 6)))
                    {
                        recorder.StrokeLine(new(0, 0), new(90, 90), new(7), color);
                    }
                    break;
                default:
                    using (recorder.Layer(new LayerOptions { Opacity = 0.7, Blur = random.Next(2) * 3 }))
                    {
                        recorder.FillEllipse(rect, color);
                    }
                    break;
            }
        }
    });

    private static void DrawImages(PictureRecorder recorder, Random random, ImageSource[] images, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var image = images[random.Next(images.Length)];
            var (width, height) = (image.Size.Width, image.Size.Height);
            var destination = RectF64.FromSize(random.NextDouble() * 150 - 10, random.NextDouble() * 100 - 10, 5 + random.NextDouble() * 80, 5 + random.NextDouble() * 80);
            var matrix = random.Next(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.NextDouble() * 0.3);
            var filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length);
            switch (random.Next(6))
            {
                case 0:
                    recorder.FillEllipse(destination, new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Filter = filter, Transform = Matrix3x2F64.CreateScale(30.0 / width, 20.0 / height) }, matrix);
                    break;
                case 1:
                    recorder.DrawImage(image, destination, new() { NineSliceCenter = new(width * 0.3, height * 0.3, width * 0.6, height * 0.6), Filter = filter }, matrix);
                    break;
                case 2:
                    recorder.DrawImage(image, destination, new() { Source = new(width * 0.2, height * 0.1, width * 0.8, height), Filter = filter, Opacity = 0.8 }, matrix);
                    break;
                default:
                    recorder.DrawImage(image, destination, new() { Filter = filter }, matrix);
                    break;
            }
        }
    }

    // What an image has to show: its picture, drawn alone on nothing, with floats.
    private static Bitmap DrawBitmap(Picture picture, RectF64 area, Size32 size, RenderOptions options)
    {
        var pixels = new byte[size.Width * size.Height * 8];
        var result = new BitmapRenderer().Render(new BitmapSpan(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, pixels, size.Width * 8), picture, new()
        {
            Transform = Matrix3x2F64.CreateFromRects(area, new(0, 0, size.Width, size.Height)),
            BlendSpace = options.BlendSpace,
            TextWeightCorrection = options.TextWeightCorrection,
        });
        Assert.IsTrue(result.IsComplete);
        return Bitmap.Create(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, pixels, static (span, pixels) => pixels.CopyTo(span));
    }

    private static Bitmap CreateImage(Random random, Size32 size, BitmapAlpha alpha = BitmapAlpha.Straight) => TestImages.CreateSmooth(random, size, BitmapFormat.Rgba8Srgb, alpha);

    private static void Write(WritableBitmap bitmap, Rect32 area)
    {
        using var writer = bitmap.LockWrite(area);
        for (var y = 0; y < area.Height; y++)
        {
            foreach (ref var value in writer.GetRow(y))
            {
                value ^= 0x55;
            }
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private byte[] Draw(Action<PictureRecorder> draw, RenderOptions? options = null)
    {
        Assert.IsTrue(Render(Record(draw), out var pixels, options: options).IsComplete);
        return pixels;
    }

    private RenderResult Render(Picture picture, out byte[] pixels, BitmapRenderer? renderer = null, RenderOptions? options = null)
    {
        pixels = new byte[s_size.Width * s_size.Height * 4];
        return (renderer ?? _renderer).Render(new BitmapSpan(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels, s_size.Width * 4), picture, options ?? s_options);
    }

    private static void AssertSame(byte[] expected, byte[] actual, string message = "")
    {
        var first = MemoryMarshal.Cast<byte, uint>(expected);
        var second = MemoryMarshal.Cast<byte, uint>(actual);
        var length = first.CommonPrefixLength(second);
        Assert.IsTrue(length == first.Length && length == second.Length, $"{message}: pixel {length % s_size.Width}, {length / s_size.Width}{(length < first.Length ? $" is {second[length]:X8} instead of {first[length]:X8}" : "")}");
    }

    private sealed class GpuOnlyImage : ImageSource
    {
        public override Size32 Size => new(5, 5);

        internal override bool IsOpaque => false;

        internal override ImageColors Colors => ImageColors.Srgb;
    }
}
