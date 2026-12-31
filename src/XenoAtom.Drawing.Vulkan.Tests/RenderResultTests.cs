using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Checks what the renderers say about a frame that lacks something. The limits have tests of their own, which look at the result too.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class RenderResultTests
{
    private const int Width = 128, Height = 64;
    private static readonly Rect32 s_view = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ANewPictureDoesNotInheritTheLimitsOfTheLastFrame(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var line = new PathBuilder().MoveTo(new(10, 30)).LineTo(new(110, 30)).Build();
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Teal);
        var rectangle = recorder.Finish();
        var image = new PictureImage(rectangle, s_view, s_view.Size);
        foreach (var draw in new Action<PictureRecorder>[]
        {
            r => r.DrawImage(image, s_view),
            r => { using var layer = r.Layer(new LayerOptions { Blur = 2 }); r.Draw(rectangle); },
            r => { using var plane = r.Plane(Matrix4x4F64.CreateRotationY(0.1)); r.Draw(rectangle); },
            r => r.Layer(new LayerOptions { Filter = new PictureFilter(rectangle) }).Dispose(),
        })
        {
            painter.Draw(r =>
            {
                r.Stroke(line, new Stroke(8) { Dashes = [1e-5, 1e-5] }, Colors.White);
                r.Draw(rectangle, maxWork: 1);
            });
            Assert.AreEqual(RenderLimitKinds.Work, painter.Result.OmittedBy);
            Assert.AreEqual(RenderLimitKinds.Paths, painter.Result.ReducedBy);
            for (var i = 0; i < 2; i++)
            {
                var pixels = painter.Draw(draw);
                Assert.AreEqual(default(RenderResult), painter.Result);
                Assert.IsTrue(pixels.Any(static pixel => pixel.W > 0));
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OnlyVisibleDashes_CountAgainstTheLimit(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        var builder = new PathBuilder().MoveTo(new(0, 8)).LineTo(new(300, 8));
        for (var i = 0; i < 1200; i++)
        {
            builder.LineTo(new(300, i % 2 == 0 ? 248 : 8));
        }
        var path = builder.LineTo(new(1024, 8)).Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1, 1] };

        // At first the vertical lines are only in the margin of the cache. Move them in and out of view.
        foreach (var x in new[] { 0, -42, -50, -42, 0 })
        {
            var matrix = Matrix3x2F64.CreateTranslation(x, 0);
            var expected = x == -50 ? new RenderResult { ReducedBy = RenderLimitKinds.Paths } : default;
            var copy = painter.Draw(recorder => recorder.Stroke(builder, stroke, Colors.White, matrix));
            Assert.AreEqual(expected, painter.Result, $"Copy at {x}");
            Assert.AreEqual(x == -50 ? 1f : 0f, copy[8 * 256 + 7].W);
            var actual = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White, matrix));
            Assert.AreEqual(expected, painter.Result, $"Object at {x}");
            CollectionAssert.AreEqual(copy, actual);
            if (x == -50)
            {
                // A smaller view fits in the same tiles, but now hides the vertical lines.
                var clipped = painter.Draw(recorder =>
                {
                    using var clip = recorder.Clip(new RectF64(0, 0, 240, 256));
                    recorder.Stroke(path, stroke, Colors.White, matrix);
                });
                Assert.AreEqual(default, painter.Result);
                Assert.AreEqual(0f, clipped[8 * 256 + 7].W);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AStrokeWithTooManyDashes_HasALowerQuality(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var line = new PathBuilder().MoveTo(new(10, 30)).LineTo(new(110, 30)).Build();
        var solid = painter.Draw(recorder => recorder.Stroke(line, new Stroke(8), Colors.White));
        Assert.AreEqual(default, painter.Result);
        for (var frame = 0; frame < 3; frame++)
        {
            // From the second frame on, a renderer can have its tiles from the last one.
            var pixels = painter.Draw(recorder => recorder.Stroke(line, new Stroke(8) { Dashes = [1e-5, 1e-5] }, Colors.White));
            Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.Paths }, painter.Result);
            CollectionAssert.AreEqual(solid, pixels);
        }
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsFalse(painter.Result.HasFullQuality);

        painter.Draw(recorder => recorder.Stroke(line, new Stroke(8) { Dashes = [1, 1] }, Colors.White));
        Assert.AreEqual(default, painter.Result);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false, false)]
    [DataRow(PainterKind.Gpu, true, false)]
    [DataRow(PainterKind.Gpu, true, true)]
    [DataRow(PainterKind.Cpu, false, false)]
    [DataRow(PainterKind.Cpu, true, false)]
    [DataRow(PainterKind.Cpu, true, true)]
    public void APathWithTooManyLines_IsOmitted(PainterKind kind, bool isClip, bool isOut)
    {
        // Nobody knows what such a clip hides, so nothing is drawn in it, also if it would only hide its inside.
        var points = new PointF64[TileBuilder.MaxEdges + 2];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(20 + i % 7, 20 + i % 5);
        }
        var path = new PathBuilder().AddPolygon(points).Build();
        using var painter = new TestPainter(kind, Width, Height);
        for (var frame = 0; frame < 2; frame++)
        {
            var pixels = painter.Draw(recorder =>
            {
                using (!isClip ? default : isOut ? recorder.ClipOut(path) : recorder.Clip(path))
                {
                    recorder.Fill(isClip ? new PathBuilder().AddEllipse(new(0, 0, 60, 60)).Build() : path, Colors.White);
                }
                recorder.FillRect(new(100, 0, 110, 10), Colors.White);
            });
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Paths }, painter.Result);
            Assert.AreEqual(100, pixels.Count(static pixel => pixel != Vector4.Zero));
        }
        Assert.IsFalse(painter.Result.IsComplete);
        Assert.IsTrue(painter.Result.HasFullQuality);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, SubpixelOrder.None)]
    [DataRow(PainterKind.Gpu, SubpixelOrder.Rgb)]
    [DataRow(PainterKind.Cpu, SubpixelOrder.None)]
    [DataRow(PainterKind.Cpu, SubpixelOrder.Rgb)]
    public void AGlyphWithTooManyLines_IsOmitted(PainterKind kind, SubpixelOrder order)
    {
        // A small glyph is an image, which stays for the next frames. The first run with it is new, and the second one is kept.
        var points = new PointF64[TileBuilder.MaxEdges + 2];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(200 + i % 7 * 50, 200 + i % 5 * 50);
        }
        var font = new InventedFont().Add(1, new PathBuilder().AddPolygon(points).Build()).Add(2, new PathBuilder().AddEllipse(new(100, 100, 600, 700)).Build());
        var options = new RenderOptions { Background = Colors.Black, SubpixelOrder = order };
        using var painter = new TestPainter(kind, Width, Height);
        var expected = painter.Draw(recorder => recorder.DrawGlyphs(new GlyphRun(font, 20, [2, 2], [new(10, 40), new(70, 40)]), Colors.White), options);
        Assert.AreEqual(default, painter.Result);
        Assert.IsTrue(expected.Any(static pixel => pixel.X > 0.9f));

        var run = new GlyphRun(font, 20, [2, 1, 2], [new(10, 40), new(40, 40), new(70, 40)]);
        for (var frame = 0; frame < 4; frame++)
        {
            var pixels = painter.Draw(recorder => recorder.DrawGlyphs(run, Colors.White), options);
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Paths }, painter.Result, $"Frame {frame}");
            CollectionAssert.AreEqual(expected, pixels, $"Frame {frame}");
        }

        // It is still known, but this frame does not have it.
        painter.Draw(recorder => recorder.DrawGlyphs(run.Slice(0, 1), Colors.White), options);
        Assert.AreEqual(default, painter.Result);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageThatIsTooLarge_IsLessSharp(PainterKind kind)
    {
        // With a GPU, DrawImage only needs a texture for the visible part. Patterns and nine parts can read all of the image, so they get a smaller copy if it is
        // larger than a texture. Without a GPU, the paints have no numbers for more than 65,535 pixels in one direction.
        var isCpu = kind == PainterKind.Cpu;
        var size = new Size32((isCpu ? ushort.MaxValue + 1 : (int)GpuTarget.Device.Adapter.Limits.MaxTextureSize) + 2, 4);
        var image = Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(byte.MaxValue));
        var reduced = new RenderResult { ReducedBy = RenderLimitKinds.ImageSize };
        using var painter = new TestPainter(kind, Width, Height);
        for (var frame = 0; frame < 2; frame++)
        {
            painter.Draw(recorder => recorder.DrawImage(image, new RectF64(0, 0, size.Width, size.Height)));
            Assert.AreEqual(isCpu ? reduced : default, painter.Result);

            // The copy has half of the pixels in each direction, so nobody sees it at half of the size.
            painter.Draw(recorder => recorder.DrawImage(image, new RectF64(0, 0, size.Width / 2, size.Height / 2)));
            Assert.AreEqual(default, painter.Result);
        }
        painter.Draw(static recorder => recorder.FillRect(s_view, Colors.White));
        Assert.AreEqual(default, painter.Result);

        // Only a part of such an image can be valid. Here, each pixel of the copy also shows others, so nothing is drawn without a GPU.
        var slot = new ImageSlot(size);
        slot.SetContent(image, new(0, 0, size.Width, 1));
        var pixels = painter.Draw(recorder => recorder.DrawImage(slot, new RectF64(0, 0, size.Width, size.Height)));
        Assert.AreEqual(isCpu ? new RenderResult { OmittedBy = RenderLimitKinds.ImageSize } : default, painter.Result);
        Assert.AreEqual((isCpu ? 0 : 1, 0), (pixels[0].W, pixels[Width].W));

        // Each side counts for itself, also if the image is turned, or drawn in parts of which some are empty. If one of them needs a level that is smaller than
        // the copy, the other one gets it too, as for each other image.
        var turned = Matrix3x2F64.CreateRotation(Math.PI / 2, new(Height / 2, Height / 2));
        foreach (var (scaleX, scaleY, isReduced) in new[] { (1, 1, true), (0.5, 0.5, false), (1, 0.25, false), (0.25, 1, false), (0.5, 1, true), (1, 0.6, true) })
        {
            foreach (var transform in new[] { Matrix3x2F64.Identity, turned })
            {
                var place = new RectF64(0, 0, size.Width * scaleX, size.Height * scaleY);
                Check(image, (recorder, source) => recorder.DrawImage(source, place, transform), isReduced && isCpu, $"{place}, {transform}");

                // The left one of the parts always has half of its columns, so only the rows count for it. They need the image if they are not drawn smaller.
                var parts = new ImageOptions { NineSliceCenter = new(2, 0, size.Width, size.Height), NineSlicePixelsPerUnit = 2 };
                Check(image, (recorder, source) => recorder.DrawImage(source, place, parts, transform), isReduced || scaleY == 1, $"Parts, {place}, {transform}");
                Check(image, (recorder, source) => recorder.FillRect(place, new ImagePattern(source) { Transform = Matrix3x2F64.CreateScale(scaleX, scaleY) }, transform), isReduced, $"Pattern, {place}, {transform}");
            }
        }

        // An image with one row, or with one column, only becomes smaller on its long side.
        foreach (var isColumn in new[] { false, true })
        {
            var line = Bitmap.Create(isColumn ? new(1, size.Width) : new(size.Width, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(byte.MaxValue));
            foreach (var (scale, isReduced) in new[] { (1, true), (0.5, false) })
            {
                foreach (var width in new[] { 1, 9 })
                {
                    var length = size.Width * scale;
                    var place = isColumn ? new RectF64(0, 0, width, length) : new(0, 0, length, width);
                    var pattern = new Func<ImageSource, ImagePattern>(source => new(source) { Transform = isColumn ? Matrix3x2F64.CreateScale(width, scale) : Matrix3x2F64.CreateScale(scale, width) });
                    Check(line, (recorder, source) => recorder.DrawImage(source, place, width == 1 ? Matrix3x2F64.Identity : turned), isReduced && isCpu, $"{line.Size}, {place}");
                    Check(line, (recorder, source) => recorder.FillRect(place, pattern(source), width == 1 ? Matrix3x2F64.Identity : turned), isReduced, $"Pattern, {line.Size}, {place}");
                }
            }
        }

        void Check(Bitmap image, Action<PictureRecorder, ImageSource> draw, bool isReduced, string text)
        {
            painter.Draw(recorder => draw(recorder, image));
            Assert.AreEqual(isReduced ? reduced : default, painter.Result, text);

            // A slot reports the same as its content.
            var slot = new ImageSlot(image.Size);
            slot.SetContent(image);
            painter.Draw(recorder => draw(recorder, slot));
            Assert.AreEqual(isReduced ? reduced : default, painter.Result, $"Slot, {text}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APictureThatIsTooDeep_IsMissing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.White);
        var deepest = recorder.Finish();
        while (deepest.Depth < Picture.MaxDepth)
        {
            recorder.Draw(deepest);
            deepest = recorder.Finish();
        }

        // The picture has nothing else, so it is empty. But it is not complete, and neither is what draws it.
        recorder.Draw(deepest);
        Assert.IsTrue(recorder.IsEmpty);
        Check(isComplete: false);
        var picture = recorder.Finish();
        Assert.AreEqual((true, RectF64.Empty), (picture.IsEmpty, picture.Bounds));
        Check(isComplete: true);
        recorder.Draw(picture);
        recorder.FillRect(new(0, 0, 10, 10), Colors.White);
        Check(isComplete: false);
        recorder.Clear();
        Check(isComplete: true);
        foreach (var (options, isComplete) in new (LayerOptions, bool)[]
        {
            (new() { Opacity = 0.5 }, false),
            (new() { BlendMode = BlendMode.DestinationIn }, false),
            (new() { Opacity = 0 }, true), // Nobody would see it
        })
        {
            foreach (var isAlone in new[] { true, false })
            {
                using (recorder.Layer(options))
                {
                    recorder.Draw(picture);
                    if (!isAlone)
                    {
                        recorder.FillRect(new(0, 0, 10, 10), Colors.White);
                        recorder.FillRect(new(5, 5, 20, 20), Colors.White);
                    }
                    Check(isComplete);
                }
                Check(isComplete);
                recorder.Clear();
            }
        }

        void Check(bool isComplete)
        {
            painter.Draw(recorder);
            Assert.AreEqual(new RenderResult { OmittedBy = isComplete ? RenderLimitKinds.None : RenderLimitKinds.Nesting }, painter.Result);
        }
    }

    [TestMethod]
    public void NewBitmaps_ComeWithTheirResult()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        foreach (var expected in new RenderResult[] { default, new() { ReducedBy = RenderLimitKinds.Paths } })
        {
            double[] dashes = expected == default ? [] : [1e-5, 1e-5];
            recorder.StrokeLine(new(10, 30), new(110, 30), new Stroke(8) { Dashes = dashes }, Colors.White);
            var picture = recorder.Finish();
            recorder.Draw(picture);
            var bitmaps = new Bitmap[4];
            var results = new RenderResult[4];
            bitmaps[0] = renderer.RenderToBitmap(picture, new(Width, Height), default, out results[0]);
            bitmaps[1] = renderer.RenderToBitmap(recorder, new(Width, Height), default, out results[1]);
            bitmaps[2] = picture.ToBitmap(new(Width, Height), default, out results[2]);
            bitmaps[3] = recorder.ToBitmap(new(Width, Height), default, out results[3]);
            recorder.Clear();
            for (var i = 0; i < results.Length; i++)
            {
                Assert.AreEqual(expected, results[i]);
                Assert.AreEqual(800, bitmaps[i].Pixels.Count(byte.MaxValue) / 4);
            }
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AnImageWithoutMemory_ComesBack(bool knowsResult, bool isInSlot)
    {
        var hasMemory = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (!hasMemory && resource is Texture { Width: 300, Height: 200 })
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        var image = Bitmap.Create(new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(byte.MaxValue));
        var options = new RenderOptions { Background = Colors.Black };
        var recorder = new PictureRecorder();
        var slot = new ImageSlot(new(30, 20));
        slot.SetContent(image);
        recorder.DrawImage(isInSlot ? slot : image, s_view);
        var history = new RedrawHistory();
        history.Update(recorder, options);
        Assert.AreEqual((new RenderResult { OmittedBy = RenderLimitKinds.Memory }, 0), DrawFrame());

        // The picture stays the same, so the history knows of no change. Only the program can say that the frame was not complete.
        hasMemory = true;
        history.Update(recorder, options);
        Assert.AreEqual(knowsResult, history.HasChanges(s_view.Size));
        if (!knowsResult)
        {
            history.Invalidate();
        }
        Assert.AreEqual((default(RenderResult), 1), DrawFrame());
        history.Update(recorder, options);
        Assert.IsFalse(history.HasChanges(s_view.Size));

        (RenderResult Result, float Red) DrawFrame()
        {
            var result = default(RenderResult);
            var area = history.GetArea(s_view.Size, age: 1);
            var pixels = target.DrawOver<Vector4>(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area }));
            if (knowsResult)
            {
                history.EndFrame(result);
            }
            else
            {
                history.EndFrame(default);
            }
            Assert.IsTrue(pixels.All(pixel => pixel == pixels[0]));
            return (result, pixels[0].X);
        }
    }
}
