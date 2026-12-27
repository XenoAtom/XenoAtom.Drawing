using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Pictures;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests which images a picture shows, and how large they are.</summary>
[TestClass]
public sealed class VisibleImagesTests
{
    private static readonly Size32 s_size = new(120, 90);
    private static readonly Rect32 s_view = new(0, 0, 120, 90);

    [TestMethod]
    public void ImagesThatChangeAPixel_AreListed()
    {
        // The same scene comes again with another image in the place of one. If a pixel changes, somebody can see it.
        var (renderer, images, target) = (new BitmapRenderer(), new VisibleImages(), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        var (visible, listed, all) = (0, 0, 0);
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new RandomNumbers(seed + 1000);
            var (left, top) = (random.NextInt(100), random.NextInt(70));
            var pixels = seed % 3 == 0 ? s_view : Rect32.FromSize(left, top, 1 + random.NextInt(s_size.Width - left), 1 + random.NextInt(s_size.Height - top));
            var sources = Enumerable.Range(0, 8).Select(static i => CreateSource(i, Colors.Teal)).ToArray();
            var picture = RecordScene(seed, sources);
            var expected = Render(picture, pixels);
            images.Update(picture, pixels);
            Assert.IsTrue(images.IsComplete);
            var list = images.Items.ToArray().Select(static item => item.Image).ToArray();
            Assert.AreEqual(list.Length, list.Distinct().Count());
            for (var i = 0; i < sources.Length; i++)
            {
                ImageSource[] others = [.. sources];
                others[i] = CreateSource(i, Colors.Red);
                var isVisible = !Render(RecordScene(seed, others), pixels).AsSpan().SequenceEqual(expected);
                var isListed = list.Contains(sources[i]);
                Assert.IsTrue(!isVisible || isListed, $"Seed {seed}, image {i}");
                if (GetInner(sources[i]) is { } inner)
                {
                    Assert.AreEqual(isListed, list.Contains(inner), $"Seed {seed}, what is in image {i}");
                }
                visible += isVisible ? 1 : 0;
                listed += isListed ? 1 : 0;
                all++;
            }
        }

        // It is only useful if it leaves out most of what nobody can see.
        Assert.IsGreaterThan(all / 10, visible);
        Assert.IsLessThan(all * 9 / 10, visible);
        Assert.IsLessThan(visible + (all - visible) / 2, listed);

        // Bitmaps, bitmaps whose pixels change, slots and picture images
        static ImageSource CreateSource(int index, Color color)
        {
            var size = new Size32(8, 6);
            var bitmap = CreateBitmap(size, color);
            switch (index % 4)
            {
                case 0:
                    return bitmap;
                case 1:
                    var writable = new WritableBitmap(size, bitmap.Format, bitmap.Alpha);
                    using (var writer = writable.LockWrite())
                    {
                        for (var y = 0; y < size.Height; y++)
                        {
                            bitmap.Pixels.Slice(y * bitmap.Stride, size.Width * 4).CopyTo(writer.GetRow(y));
                        }
                    }
                    return writable;
                case 2:
                    var slot = new ImageSlot(size);
                    slot.SetContent(bitmap);
                    return slot;
                default:
                    return new PictureImage(Record(recorder => recorder.DrawImage(bitmap, new(0, 0, 8, 6))), new(0, 0, 8, 6), size);
            }
        }

        static ImageSource? GetInner(ImageSource source) => source is PictureImage image ? image.Picture.Content.Objects.ToArray().OfType<ImageSource>().Single() : null;

        static Picture RecordScene(int seed, ImageSource[] images) => Record(recorder => VisibleImageFinderTests.DrawScene(recorder, new(seed), images, depth: 0));

        byte[] Render(Picture picture, Rect32 pixels)
        {
            renderer.Render(target, picture, new RenderOptions { Background = Colors.White });
            var (bitmap, result) = (target.ToBitmap(), new byte[pixels.Width * pixels.Height * 4]);
            for (var y = 0; y < pixels.Height; y++)
            {
                bitmap.Pixels.Slice((pixels.Top + y) * bitmap.Stride + pixels.Left * 4, pixels.Width * 4).CopyTo(result.AsSpan(y * pixels.Width * 4));
            }
            return result;
        }
    }

    [TestMethod]
    public void TheSize_IsThatOfTheWholeImage()
    {
        var image = CreateBitmap(new(40, 20), Colors.Teal);
        var center = new RectF64(10, 5, 20, 15);
        Check(new(40, 20), recorder => recorder.DrawImage(image, new(10, 20, 50, 40)));
        Check(new(20, 60), recorder => recorder.DrawImage(image, new(10, 20, 30, 80)));
        Check(new(80, 40), recorder => recorder.DrawImage(image, new(10, 20, 50, 40)), Matrix3x2F64.CreateScale(2));
        Check(new(80, 60), recorder => recorder.DrawImage(image, new(0, 0, 40, 20), Matrix3x2F64.CreateScale(1, 3)), Matrix3x2F64.CreateScale(2, 1));

        // Only a quarter of the width is drawn.
        Check(new(160, 40), recorder => recorder.DrawImage(image, new(10, 20, 50, 40), new() { Source = new(10, 0, 20, 10) }));

        // The width stays the width when the image is turned.
        Check(new(80, 60), recorder => recorder.DrawImage(image, new(0, 0, 40, 20), Matrix3x2F64.CreateScale(2, 3) * Matrix3x2F64.CreateRotation(1) * Matrix3x2F64.CreateTranslation(50, 20)));
        Check(new(50, 20), recorder => recorder.DrawImage(image, new(0, 0, 40, 20), new Matrix3x2F64(1, 0.75, 0, 1, 0, 0)));

        // Nine parts: the middle grows most.
        Check(new(320, 60), recorder => recorder.DrawImage(image, new(0, 0, 110, 40), new() { NineSliceCenter = center }));

        // A repeat of a pattern has the size of the image.
        Check(new(40, 20), recorder => recorder.FillRect(new(0, 0, 100, 80), CreatePattern(Matrix3x2F64.Identity)));
        Check(new(60, 10), recorder => recorder.FillRect(new(0, 0, 10, 8), CreatePattern(Matrix3x2F64.CreateScale(0.5, 0.25)), Matrix3x2F64.CreateScale(3, 2)));
        Check(new(60, 10), recorder => recorder.StrokeRect(new(0, 0, 10, 8), new Stroke(2), CreatePattern(Matrix3x2F64.CreateScale(1.5, 0.5))));

        // In other pictures and layers
        Check(new(24, 24), recorder => recorder.Draw(Record(inner => inner.DrawImage(image, new(0, 0, 4, 4))), Matrix3x2F64.CreateScale(2)), Matrix3x2F64.CreateScale(3));
        Check(new(24, 24), recorder =>
        {
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, Matrix3x2F64.CreateScale(2)))
            {
                recorder.DrawImage(image, new(0, 0, 4, 4));
                recorder.DrawImage(image, new(2, 2, 6, 6));
            }
        }, Matrix3x2F64.CreateScale(3));

        // The largest one of each direction
        Check(new(50, 30), recorder =>
        {
            recorder.DrawImage(image, new(0, 0, 50, 10));
            recorder.DrawImage(image, new(0, 0, 20, 30));
            recorder.DrawImage(image, new(200, 0, 400, 300)); // Nobody sees this one
        });

        // A slot has its own size, whatever is in it.
        var slot = new ImageSlot(new(200, 100));
        foreach (var content in new ImageSource?[] { null, image })
        {
            slot.SetContent(content);
            var images = Update(Record(recorder => recorder.DrawImage(slot, new(0, 0, 20, 40), new() { Source = new(0, 0, 100, 100) })));
            Assert.AreEqual(new VisibleImage(slot, new(40, 40)), images.Items.ToArray().Single());
        }

        ImagePattern CreatePattern(Matrix3x2F64 transform) => new(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = transform };

        void Check(SizeF64 expected, Action<PictureRecorder> draw, Matrix3x2F64? transform = null)
        {
            var item = Update(Record(draw), transform ?? Matrix3x2F64.Identity).Items.ToArray().Single();
            Assert.AreEqual(image, item.Image);
            Assert.AreEqual(expected.Width, item.Size.Width, 1e-9);
            Assert.AreEqual(expected.Height, item.Size.Height, 1e-9);
        }
    }

    [TestMethod]
    public void WhatPictureImagesShow_IsListedToo()
    {
        // Its picture has twice as many pixels as numbers. All of it is drawn into its pixels, so what lies at its end counts, but not what is beside it.
        var (first, second, third) = (CreateBitmap(new(8, 8), Colors.Teal), CreateBitmap(new(8, 8), Colors.Red), CreateBitmap(new(8, 8), Colors.Gold));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(first, new(0, 0, 10, 10));
            recorder.DrawImage(second, new(90, 0, 100, 10));
            recorder.DrawImage(third, new(101, 0, 110, 10));
        });
        var image = new PictureImage(picture, new(0, 0, 100, 50), new(200, 100));
        var slot = new ImageSlot(new(20, 10));
        slot.SetContent(image);
        var outer = new PictureImage(Record(recorder => recorder.DrawImage(slot, new(0, 0, 30, 30))), new(0, 0, 30, 30), new(60, 60));
        foreach (var source in new ImageSource[] { image, slot, outer })
        {
            // Only its first pixels are visible.
            var images = Update(Record(recorder => recorder.DrawImage(source, new(110, 80, 310, 180))));
            Assert.IsTrue(images.IsComplete);
            var items = images.Items.ToArray();
            VisibleImage[] expected = [new(first, new(20, 20)), new(second, new(20, 20))];
            expected = source == outer ? [new(outer, new(200, 100)), new(slot, new(60, 60)), .. expected] : [new(source, new(200, 100)), .. expected];
            CollectionAssert.AreEqual(expected, items);
        }
    }

    [TestMethod]
    public void ImagesInThemselves_AreListedOnce()
    {
        var (first, second) = (new ImageSlot(new(10, 10)), new ImageSlot(new(10, 10)));
        first.SetContent(second);
        second.SetContent(first);
        var image = new PictureImage(Record(recorder =>
        {
            recorder.DrawImage(first, new(0, 0, 10, 10));
            recorder.DrawImage(second, new(0, 0, 10, 10));
        }), new(0, 0, 10, 10), new(10, 10));
        var third = new ImageSlot(new(10, 10));
        var fourth = new PictureImage(Record(recorder =>
        {
            recorder.DrawImage(third, new(0, 0, 10, 10));
            recorder.DrawImage(image, new(0, 0, 10, 10));
        }), new(0, 0, 10, 10), new(10, 10));
        third.SetContent(fourth);
        var images = Update(Record(recorder => recorder.DrawImage(third, new(0, 0, 10, 10))));
        Assert.IsTrue(images.IsComplete);
        CollectionAssert.AreEqual(new ImageSource[] { third, image, first, second }, images.Items.ToArray().Select(static item => item.Image).ToArray());
    }

    [TestMethod]
    public void OnlyThePixels_Count()
    {
        var (first, second, third) = (CreateBitmap(new(8, 8), Colors.Teal), CreateBitmap(new(8, 8), Colors.Red), CreateBitmap(new(8, 8), Colors.Gold));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(first, new(10, 10, 20, 20));
            recorder.DrawImage(second, new(10, 510, 20, 520)); // Below the window
            recorder.DrawImage(third, new(-60, -30, -50, -20)); // Left of it and above it
        });
        Check(picture, s_view, first);
        Check(picture, new(0, 0, 120, 600), first, second);
        Check(picture, new(0, 500, 120, 600), second);
        Check(picture, new(-100, -100, 5, 5), third);
        Check(picture, new(-45, -100, 5, 5));
        Check(picture, new(12, 12, 12, 30));
        Check(picture, default);
        Check(picture, new(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue), first, second, third);

        // A clip
        Check(Record(recorder =>
        {
            using (recorder.Clip(new RectF64(0, 0, 15, 200)))
            {
                recorder.DrawImage(first, new(10, 10, 20, 20));
                recorder.DrawImage(second, new(40, 10, 50, 20));
            }
        }), s_view, first);

        // A blur and an offset bring an image into the view.
        foreach (var (reach, options) in new[] { (30, new LayerOptions { Blur = 10 }), (0, new LayerOptions { Opacity = 0.5 }) })
        {
            var blurred = Record(recorder =>
            {
                using (recorder.Layer(options))
                {
                    recorder.DrawImage(first, new(125, 10, 150, 20));
                    recorder.FillRect(new(0, 0, 5, 5), Colors.Gold);
                }
            });
            Check(blurred, s_view, reach > 0 ? [first] : []);
        }

        // A backdrop shows what is beside the pixels, on each side.
        var backdrop = Record(recorder =>
        {
            recorder.DrawImage(first, new(125, 10, 150, 20));
            recorder.DrawImage(second, new(400, 10, 410, 20));
            recorder.DrawImage(third, new(-15, 10, -5, 20));
            recorder.DrawBackdrop(new RoundedRectF64(new RectF64(60, 0, 130, 60), 5), new Backdrop { Blur = 10 });
        });
        Check(backdrop, s_view, first);
        backdrop = Record(recorder =>
        {
            recorder.Draw(backdrop);
            recorder.DrawBackdrop(new RoundedRectF64(new RectF64(0, 0, 20, 60), 5), new Backdrop { Blur = 10 });
        });
        Check(backdrop, s_view, first, third);

        static void Check(Picture picture, Rect32 pixels, params ImageSource[] expected)
        {
            var images = new VisibleImages();
            images.Update(picture, pixels);
            Assert.IsTrue(images.IsComplete);
            CollectionAssert.AreEqual(expected, images.Items.ToArray().Select(static item => item.Image).ToArray(), $"{pixels}");
        }
    }

    [TestMethod]
    public void WithoutOpacity_NothingIsListed()
    {
        var image = CreateBitmap(new(8, 8), Colors.Teal);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(image, new(0, 0, 10, 10), new() { Opacity = 0 });
            using (recorder.Layer(0))
            {
                recorder.DrawImage(image, new(0, 0, 10, 10));
                recorder.DrawImage(image, new(5, 0, 15, 10));
            }
            using (recorder.Layer(new LayerOptions { Opacity = 0, Blur = 4 }))
            {
                recorder.DrawImage(image, new(0, 0, 10, 10));
            }
        });
        Assert.AreEqual(0, Update(picture).Items.Length);
    }

    [TestMethod]
    public void AnyMatrix_GivesASize()
    {
        var image = CreateBitmap(new(8, 8), Colors.Teal);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(image, new(0, 0, 10, 10));
            recorder.FillRect(new(0, 0, 10, 10), new ImagePattern(image) { TileX = ImageTile.Repeat });
        });
        double[] numbers = [0, 1, -3, 1e-300, 1e300, double.MaxValue, double.Epsilon, double.NaN, double.PositiveInfinity];
        var (images, random) = (new VisibleImages(), new RandomNumbers(3));
        for (var i = 0; i < 2000; i++)
        {
            var matrix = new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next());
            images.Update(picture, s_view, matrix);
            foreach (var item in images.Items)
            {
                Assert.IsTrue(item.Size.Width >= 0 && item.Size.Height >= 0, $"{matrix}: {item}");
            }
        }

        double Next() => numbers[random.NextInt(numbers.Length)];
    }

    [TestMethod]
    public void WhatTakesTooLong_IsNotComplete()
    {
        var image = CreateBitmap(new(8, 6), Colors.Teal);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, 8, 6));
        for (var i = 0; i < 40; i++)
        {
            var picture = recorder.Finish();
            recorder.Draw(picture);
            recorder.Draw(picture);
        }
        var images = new VisibleImages();
        images.Update(recorder, s_view);
        Assert.IsFalse(images.IsComplete);
        Assert.AreEqual(image, images.Items.ToArray().Single().Image);
        recorder.Clear();
        recorder.DrawImage(image, new(0, 0, 8, 6));
        images.Update(recorder, s_view);
        Assert.IsTrue(images.IsComplete);
        images.Update(Record(static recorder => recorder.FillRect(new(0, 0, 8, 6), Colors.Red)), s_view);
        Assert.IsTrue(images.IsComplete && images.Items.IsEmpty);
    }

    [TestMethod]
    public void ARecorder_IsAsItsPicture()
    {
        // Also with a layer that is still open, as a renderer shows it
        var sources = Enumerable.Range(0, 8).Select(static _ => (ImageSource)CreateBitmap(new(8, 6), Colors.Teal)).ToArray();
        var (images, expected) = (new VisibleImages(), new VisibleImages());
        for (var seed = 0; seed < 20; seed++)
        {
            var recorder = new PictureRecorder();
            _ = recorder.Layer(new LayerOptions { Opacity = 0.5 }, Matrix3x2F64.CreateTranslation(10, 5));
            VisibleImageFinderTests.DrawScene(recorder, new(seed), sources, depth: 0);
            images.Update(recorder, s_view);
            expected.Update(recorder.Finish(), s_view);
            CollectionAssert.AreEqual(expected.Items.ToArray(), images.Items.ToArray());
        }
    }

    [TestMethod]
    public void TheNextUpdate_AllocatesNothing()
    {
        var slot = new ImageSlot(new(8, 6));
        slot.SetContent(new PictureImage(Record(static recorder => recorder.DrawImage(CreateBitmap(new(8, 6), Colors.Red), new(0, 0, 8, 6))), new(0, 0, 8, 6), new(8, 6)));
        ImageSource[] sources = [.. Enumerable.Range(0, 30).Select(static _ => CreateBitmap(new(8, 6), Colors.Teal)), slot];
        var pictures = Enumerable.Range(0, 4).Select(seed => Record(recorder =>
        {
            recorder.DrawImage(slot, new(0, 0, 10, 10));
            VisibleImageFinderTests.DrawScene(recorder, new(seed), sources, depth: 0);
        })).ToArray();
        var images = new VisibleImages();
        UpdateAll();
        var before = GC.GetAllocatedBytesForCurrentThread();
        UpdateAll();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void UpdateAll()
        {
            foreach (var picture in pictures)
            {
                images.Update(picture, s_view);
                Assert.IsFalse(images.Items.IsEmpty);
            }
        }
    }

    [TestMethod]
    public void AfterClear_NothingIsKept()
    {
        var images = new VisibleImages();
        var references = Find();
        images.Clear();
        Assert.IsTrue(images.Items.IsEmpty);
        GC.Collect();
        Assert.IsTrue(Array.TrueForAll(references, static reference => !reference.TryGetTarget(out _)));
        GC.KeepAlive(images);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference<ImageSource>[] Find()
        {
            var (bitmap, slot) = (CreateBitmap(new(8, 6), Colors.Teal), new ImageSlot(new(8, 6)));
            var image = new PictureImage(Record(recorder => recorder.DrawImage(bitmap, new(0, 0, 8, 6))), new(0, 0, 8, 6), new(8, 6));
            slot.SetContent(image);
            images.Update(Record(recorder => recorder.DrawImage(slot, new(0, 0, 8, 6))), s_view);
            Assert.AreEqual(2, images.Items.Length);
            return [new(bitmap), new(slot), new(image)];
        }
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        var images = new VisibleImages();
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Update((Picture)null!, s_view));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Update((PictureRecorder)null!, s_view));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Update((Picture)null!, s_view, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Update((PictureRecorder)null!, s_view, Matrix3x2F64.Identity));
    }

    private static VisibleImages Update(Picture picture)
    {
        var images = new VisibleImages();
        images.Update(picture, s_view);
        return images;
    }

    private static VisibleImages Update(Picture picture, in Matrix3x2F64 transform)
    {
        var images = new VisibleImages();
        images.Update(picture, s_view, transform);
        return images;
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private static Bitmap CreateBitmap(Size32 size, Color color)
        => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (ColorRgba8)color, static (pixels, color) => MemoryMarshal.Cast<byte, ColorRgba8>(pixels).Fill(color));
}
