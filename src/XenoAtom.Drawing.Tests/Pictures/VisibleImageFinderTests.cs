using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests the search for the images that a frame can show.</summary>
[TestClass]
public sealed class VisibleImageFinderTests
{
    private static readonly Size32 s_size = new(120, 90);
    private static readonly RectF64 s_view = new(0, 0, 120, 90);

    [TestMethod]
    public void ImagesThatChangeAPixel_AreFound()
    {
        // Each image gets another color, one after the other. If a pixel of the target changes, somebody can see it.
        var renderer = new BitmapRenderer();
        var images = Enumerable.Range(0, 8).Select(static _ => new WritableBitmap(new(8, 6), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)).ToArray();
        var (visible, found, all) = (0, 0, 0);
        for (var seed = 0; seed < 60; seed++)
        {
            foreach (var image in images)
            {
                Fill(image, Colors.Teal);
            }
            var recorder = new PictureRecorder(); // It is not finished, so it still has the paths of builders
            DrawScene(recorder, new(seed), images, depth: 0);
            var list = Find(recorder.Content, out var isComplete);
            Assert.IsTrue(isComplete);
            var expected = Render(recorder);
            foreach (var image in images)
            {
                Fill(image, Colors.Red);
                var isVisible = !Render(recorder).AsSpan().SequenceEqual(expected);
                Fill(image, Colors.Teal);
                Assert.IsTrue(!isVisible || list.Contains(image), $"Seed {seed}, image {Array.IndexOf(images, image)}");
                visible += isVisible ? 1 : 0;
                found += list.Contains(image) ? 1 : 0;
                all++;
            }
        }

        // It is only useful if it leaves out most of what nobody can see.
        Assert.IsGreaterThan(all / 10, visible);
        Assert.IsLessThan(all * 9 / 10, visible);
        Assert.IsLessThan(visible + (all - visible) / 2, found);

        byte[] Render(PictureRecorder picture)
        {
            var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            renderer.Render(target, picture);
            return target.ToBitmap().Pixels.ToArray();
        }
    }

    [TestMethod]
    public void EdgesWithinAPixel_HideNothingThatChangesIt()
    {
        // Clips, layers and pictures that end at quarters of a pixel, at almost the same place. Two that share no point can both show a part of one pixel.
        var renderer = new BitmapRenderer();
        var size = new Size32(16, 2);
        var image = new WritableBitmap(new(4, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var (visible, found) = (0, 0);
        const int count = 4000;
        for (var seed = 0; seed < count; seed++)
        {
            Fill(image, Colors.Teal);
            var random = new RandomNumbers(seed);
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 16, 2), Colors.White);
            DrawEdges(recorder, random, image, depth: 0);
            var picture = recorder.Finish();
            var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(seed % 3 == 0 ? 0.5 : 1, 1) };
            var (visitor, visitsLeft) = (new Counter(), VisibleImageFinder.MaxVisits);
            Assert.IsTrue(VisibleImageFinder.TryFind(picture.Content, options.Transform, new(0, 0, size.Width, size.Height), visitor, findsAll: false, ref visitsLeft));
            var history = new RedrawHistory();
            history.Update(picture, options);
            history.EndFrame(default);
            var before = Render(picture, options);
            Fill(image, Colors.Red);
            history.Update(picture, options);
            var area = history.GetArea(size, 1);
            var after = Render(picture, options);
            var isVisible = false;
            for (var i = 0; i < after.Length; i++)
            {
                if (after[i] != before[i])
                {
                    var pixel = Rect32.FromSize(i % size.Width, i / size.Width, 1, 1);
                    Assert.IsFalse(area.Intersect(pixel).IsEmpty, $"Seed {seed}, pixel {pixel}");
                    isVisible = true;
                }
            }
            Assert.IsTrue(!isVisible || visitor.Count > 0, $"Seed {seed}");
            visible += isVisible ? 1 : 0;
            found += visitor.Count > 0 ? 1 : 0;
        }
        Assert.IsGreaterThan(count / 5, visible);
        Assert.IsLessThan(count * 4 / 5, visible);
        Assert.IsLessThan(visible + (count - visible) / 2, found);

        ColorRgba8[] Render(Picture picture, RenderOptions options)
        {
            var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            renderer.Render(target, picture, options);
            return MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().Pixels).ToArray();
        }

        static void DrawEdges(PictureRecorder recorder, RandomNumbers random, WritableBitmap image, int depth)
        {
            var start = 6 + random.NextInt(16) / 4.0;
            var rect = random.NextInt(2) == 0 ? new RectF64(start, 0, 16, 2) : new RectF64(0, 0, start, 2);
            switch (depth == 4 ? 0 : random.NextInt(5))
            {
                case 0:
                    recorder.DrawImage(image, rect);
                    break;
                case 1:
                case 2:
                    using (recorder.Clip(rect))
                    {
                        DrawEdges(recorder, random, image, depth + 1);
                    }
                    break;
                case 3:
                    using (recorder.Clip(rect))
                    using (recorder.Layer(new LayerOptions { IsCutOnce = random.NextInt(4) != 0, Blur = random.NextInt(4) == 0 ? 0.5 : 0 }))
                    {
                        recorder.FillRect(new(0, 0, 16, 2), Colors.Gold);
                        DrawEdges(recorder, random, image, depth + 1);
                    }
                    break;
                default:
                    var inner = new PictureRecorder();
                    DrawEdges(inner, random, image, depth + 1);
                    recorder.Draw(inner.Finish(), Matrix3x2F64.CreateTranslation(random.NextInt(5) / 4.0 - 0.5, 0));
                    break;
            }
        }
    }

    [TestMethod]
    public void FilterPictures_UseTheFrameQualityWhenKnown()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        var picture = recorder.Finish();
        var blur = new BlurFilter(4) { Input = new PictureFilter(picture) };
        using (recorder.Layer(new LayerOptions { Filter = blur }))
        {
            recorder.FillRect(s_view, Colors.Blue);
        }
        var content = recorder.Finish().Content;
        var command = content.Commands[0];
        var matrix = Matrix3x2F64.Identity;
        foreach (var quality in (BlurQuality?[])[BlurQuality.Exact, BlurQuality.Fast, null])
        {
            var visible = VisibleImageFinder.GetVisibleInFilter(content, command, blur.Graph, picture, matrix, s_view, s_view, out var reach, quality);
            var expected = BlurFormula.GetReach(2, isFast: quality != BlurQuality.Exact);
            Assert.AreEqual(new Size32(expected, expected), reach);
            Assert.AreEqual(s_view.Inflate(expected), visible);
        }
    }

    [TestMethod]
    public void ACommand_ComesWithItsPictureAndItsMatrix()
    {
        var (first, second) = (new ImageSlot(new(40, 20)), new ImageSlot(new(10, 10)));
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 10), new ImagePattern(second), Matrix3x2F64.CreateScale(2));
        var inner = recorder.Finish();
        recorder.DrawImage(first, new(10, 20, 50, 40));
        using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, Matrix3x2F64.CreateTranslation(30, 0)))
        {
            recorder.FillRect(new(0, 0, 5, 5), Colors.Red);
            recorder.Draw(inner, Matrix3x2F64.CreateTranslation(0, 7));
        }
        var visitor = new Visitor();
        var visitsLeft = VisibleImageFinder.MaxVisits;
        Assert.IsTrue(VisibleImageFinder.TryFind(recorder.Finish().Content, Matrix3x2F64.CreateScale(0.5), s_view, visitor, findsAll: false, ref visitsLeft));
        CollectionAssert.AreEqual(new ImageSource[] { first, second }, visitor.Images);
        CollectionAssert.AreEqual(new[] { Matrix3x2F64.CreateScale(0.5), Matrix3x2F64.CreateTranslation(15, 3.5) }, visitor.Matrices);
        Assert.AreEqual(VisibleImageFinder.MaxVisits - 5, visitsLeft);
    }

    [TestMethod]
    public void WhatTakesTooLong_IsGivenUp()
    {
        var image = new WritableBitmap(new(8, 6), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

        // Twice as many commands with each picture
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, 8, 6));
        for (var i = 0; i < 40; i++)
        {
            var picture = recorder.Finish();
            recorder.Draw(picture);
            recorder.Draw(picture);
        }
        Find(recorder.Finish().Content, out var isComplete);
        Assert.IsFalse(isComplete);

        // Too deep for the stack. Each layer has a second thing, so that it stays a layer.
        for (var i = 0; i < 5000; i++)
        {
            _ = recorder.Layer(0.5);
            recorder.DrawImage(image, new(0, 0, 8, 6));
        }
        var content = recorder.Content;
        var visitsLeft = VisibleImageFinder.MaxVisits;
        Assert.IsFalse(VisibleImageFinder.TryFind(content, Matrix3x2F64.Identity, s_view, new Visitor(), findsAll: false, ref visitsLeft));
        Assert.IsGreaterThan(0, visitsLeft);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void WhatTakesTooLongInAPictureWithALimit_IsNotComplete(int depth)
    {
        // The search ends in a picture within others. Each of them has to say it.
        var (first, last) = (CreateBitmap(), CreateBitmap());
        var picture = Record(recorder => recorder.DrawImage(first, s_view));
        for (var i = 0; i < 22; i++)
        {
            var half = picture;
            picture = Record(recorder =>
            {
                recorder.Draw(half);
                recorder.Draw(half);
            });
        }
        var content = picture;
        picture = Record(recorder =>
        {
            recorder.Draw(content);
            recorder.DrawImage(last, s_view);
        });
        for (var i = 0; i < depth; i++)
        {
            var inner = picture;
            picture = Record(recorder => recorder.Draw(inner, long.MaxValue, Matrix3x2F64.Identity));
        }
        var images = new VisibleImages();
        images.Update(picture, new Rect32(0, 0, s_size.Width, s_size.Height));
        Assert.IsFalse(images.IsComplete);

        static Bitmap CreateBitmap() => Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(200));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnImageInManyMovedLayers_IsDrawn(bool isPicture)
    {
        // A renderer goes through layers that only move their content without a level of their own, and so does the search for the images.
        ImageSource image = isPicture
            ? new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 16, 16), Colors.Red)), new(0, 0, 16, 16), new(16, 16))
            : Bitmap.Create(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => MemoryMarshal.Cast<byte, ColorRgba8>(pixels).Fill((ColorRgba8)Colors.Red));
        var inside = Record(recorder => recorder.DrawImage(image, s_view));
        var recorder = new PictureRecorder();
        for (var i = 0; i < 130; i++)
        {
            recorder.Layer(default, Matrix3x2F64.CreateTranslation(i % 2 == 0 ? 1 : -1, 0));
        }
        recorder.Draw(inside);
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

        // They need 200 to 350 KB of the stack, and needed 390 to 570 KB when a layer that only moves its content took as much as one with pixels. Without
        // SIMD, a vector is a struct in memory, and x64 needs more than 1 MB.
        var stackSize = Vector128.IsHardwareAccelerated ? 448 * 1024 : NewThread.LargeStack;
        var result = NewThread.Run(stackSize, () => new BitmapRenderer().Render(target, recorder.Finish(), new RenderOptions { Background = Colors.White }));
        Assert.AreEqual(RenderLimitKinds.None, result.OmittedBy);
        Assert.AreEqual((ColorRgba8)Colors.Red, MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().Pixels)[s_size.Width * 40 + 60]);
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    [TestMethod]
    public void ASearch_AllocatesNothing()
    {
        var images = Enumerable.Range(0, 8).Select(static _ => new WritableBitmap(new(8, 6), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)).ToArray();
        var recorder = new PictureRecorder();
        DrawScene(recorder, new(1), images, depth: 0);
        var picture = recorder.Finish();
        var visitor = new Counter();
        Count();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Count();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsGreaterThan(0, visitor.Count);

        void Count()
        {
            var visitsLeft = VisibleImageFinder.MaxVisits;
            VisibleImageFinder.TryFind(picture.Content, Matrix3x2F64.Identity, s_view, visitor, findsAll: false, ref visitsLeft);
        }
    }

    // Images and patterns with all that can hide them, also far outside of the target.
    internal static void DrawScene(PictureRecorder recorder, RandomNumbers random, ImageSource[] images, int depth)
    {
        var count = 3 + random.NextInt(4);
        var triangle = new PathBuilder();
        for (var i = 0; i < count; i++)
        {
            var place = Matrix3x2F64.CreateRotation(random.NextInt(3) == 0 ? random.Next(0, 6) : 0) * Matrix3x2F64.CreateScale(random.Next(0.3, 2), random.Next(0.3, 2))
                * Matrix3x2F64.CreateTranslation(random.Next(-90, 150), random.Next(-90, 120));
            var image = images[random.NextInt(images.Length)];
            switch (depth == 3 ? random.NextInt(3) : random.NextInt(7))
            {
                case 0:
                    recorder.DrawImage(image, RectF64.FromSize(0, 0, random.Next(1, 50), random.Next(1, 40)), place);
                    break;
                case 1:
                    var (size, pattern) = (new SizeF64(random.Next(1, 50), random.Next(1, 40)), new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
                    if (i % 2 == 0)
                    {
                        recorder.FillEllipse(new(default, size), pattern, place);
                    }
                    else
                    {
                        recorder.Fill(SetTriangle(size.Width, size.Height), pattern, place);
                    }
                    break;
                case 2:
                    recorder.FillRect(RectF64.FromSize(0, 0, random.Next(1, 30), random.Next(1, 30)), Colors.Gold, place);
                    break;
                case 3:
                    var (width, height) = (random.Next(1, 90), random.Next(1, 90));
                    using (i % 2 == 0 ? recorder.Clip(RectF64.FromSize(0, 0, width, height), place) : recorder.Clip(SetTriangle(width, height), place))
                    {
                        DrawScene(recorder, random, images, depth + 1);
                    }
                    break;
                case 4:
                    var inner = new PictureRecorder();
                    DrawScene(inner, random, images, depth + 1);
                    recorder.Draw(inner.Finish(), place);
                    break;
                default:
                    var options = new LayerOptions
                    {
                        Opacity = random.Next(0.3, 1), Blur = random.NextInt(2) * random.Next(0, 8), BlendMode = random.NextInt(5) == 0 ? BlendMode.DestinationIn : BlendMode.SourceOver,
                    };
                    using (recorder.Layer(options, random.NextInt(2) == 0 ? place : Matrix3x2F64.Identity))
                    {
                        DrawScene(recorder, random, images, depth + 1);
                        if (random.NextInt(4) == 0)
                        {
                            recorder.DrawBackdrop(new RoundedRectF64(new RectF64(10, 10, 80, 60), 5), new Backdrop { Blur = 6 });
                        }
                    }
                    break;
            }
        }

        PathBuilder SetTriangle(double width, double height)
        {
            triangle.Clear();
            return triangle.MoveTo(default).LineTo(new(width, 0)).LineTo(new(0, height)).Close();
        }
    }

    private static HashSet<ImageSource> Find(in PictureContent content, out bool isComplete)
    {
        var (visitor, visitsLeft) = (new Visitor(), VisibleImageFinder.MaxVisits);
        isComplete = VisibleImageFinder.TryFind(content, Matrix3x2F64.Identity, s_view, visitor, findsAll: false, ref visitsLeft);
        return [.. visitor.Images];
    }

    private static void Fill(WritableBitmap image, Color color)
    {
        using var writer = image.LockWrite();
        for (var y = 0; y < image.Height; y++)
        {
            MemoryMarshal.Cast<byte, ColorRgba8>(writer.GetRow(y)).Fill((ColorRgba8)color);
        }
    }

    private sealed class Visitor : IVisibleImageVisitor
    {
        public List<ImageSource> Images { get; } = [];

        /// <summary>From the space of each command to pixels.</summary>
        public List<Matrix3x2F64> Matrices { get; } = [];

        public void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
        {
            Images.Add(image);
            Matrices.Add(content.GetTransform(command.Transform) * matrix);
        }
    }

    private sealed class Counter : IVisibleImageVisitor
    {
        public int Count { get; private set; }

        public void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix) => Count++;
    }
}
