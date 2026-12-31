using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with <see cref="LayerOptions.IsSeamless"/>.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class SeamlessLayerTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The target has 16-bit floats.
    private const double Error = 0.002;

    private static readonly LayerOptions s_seamless = new() { IsSeamless = true };
    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RectF64 s_window = new(0, 0, Width, Height);
    private static readonly Color s_red = Color.FromLinear(1, 0, 0);
    private static readonly Vector4 s_green = new(0, 1, 0, 1);

    // The places of the samples in TileCoverage.glsl, in a sixteenth of a pixel.
    private static readonly double[] s_columns = [13.5, 4.5, 9.5, 0.5, 5.5, 14.5, 10.5, 3.5, 7.5, 12.5, 1.5, 6.5, 15.5, 11.5, 2.5, 8.5];

    [TestMethod]
    [DataRow("Lines")]
    [DataRow("Curves")]
    [DataRow("Rectangles")]
    [DataRow("TurnedRectangles")]
    [DataRow("RectangleAndPath")]
    [DataRow("RoundedRectangleAndPath")]
    [DataRow("Images")]
    [DataRow("ClipAndClipOut")]
    [DataRow("RoundedClipAndClipOut")]
    [DataRow("ShapeAndClipOut")]
    public void ASharedEdge_LeavesNothingOfTheBackground(string kind)
    {
        // Two red parts cover the whole target, and the edge between them moves over a green background.
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        var image = Bitmap.Create(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i % 4 is 0 or 3 ? 255 : 0);
            }
        });
        foreach (var painter in (TestPainter[])[gpu, cpu])
        {
            var largestWithout = 0f;
            for (var i = 0; i < 20; i++)
            {
                var offset = i * 0.137;
                largestWithout = Math.Max(largestWithout, GetLargestGreen(painter, default, offset));
                Assert.IsLessThanOrEqualTo(1e-6f, GetLargestGreen(painter, s_seamless, offset), $"{painter.Kind}, offset {offset}");
            }

            // Without the option, the line is there.
            Assert.IsGreaterThan(0.2f, largestWithout, $"{painter.Kind}");
        }

        float GetLargestGreen(TestPainter painter, LayerOptions options, double offset)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(options))
            {
                AddParts(recorder, kind, offset, image);
            }
            return painter.Draw(recorder, ground: s_green).Max(static pixel => pixel.Y);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void RandomPolygons_AreTheSameAsTheReference(PainterKind kind)
    {
        // The reference blends each of the 16 samples for itself.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(8);
        var (edgeCount, skippedCount) = (0, 0);
        for (var i = 0; i < 12; i++)
        {
            var recorder = new PictureRecorder();
            var opacity = (float)random.Next(0.3, 1);
            var samples = new Vector4D[Width * Height * 16];
            var isUnsure = new bool[Width * Height];
            using (recorder.Layer(new LayerOptions { IsSeamless = true, Opacity = opacity }))
            {
                for (var j = 0; j < 12; j++)
                {
                    var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), j % 2 == 0 ? 1 : (float)random.Next(0.1, 1));
                    if (j % 4 == 3)
                    {
                        // What is in a clip by a path, or outside of it.
                        var points = CreatePolygon();
                        using var clip = j % 8 == 3 ? recorder.Clip(CreatePath(points)) : recorder.ClipOut(CreatePath(points));
                        AddShape(j, color, [(points, j % 8 == 3)]);
                    }
                    else
                    {
                        AddShape(j, color, []);
                    }
                }
            }
            var pixels = painter.Draw(recorder);
            for (var j = 0; j < pixels.Length; j++)
            {
                var sum = default(Vector4D);
                var isEdge = false;
                for (var k = 0; k < 16; k++)
                {
                    sum += samples[j * 16 + k];
                    isEdge |= samples[j * 16 + k] != samples[j * 16];
                }
                edgeCount += isEdge ? 1 : 0;
                if (isUnsure[j])
                {
                    skippedCount++;
                    continue;
                }
                var expected = sum * (opacity / 16);
                CheckPixel(new((float)expected.X, (float)expected.Y, (float)expected.Z, (float)expected.W), pixels[j], Error, $"Picture {i}, pixel {j % Width}, {j / Width}");
            }

            void AddShape(int index, Color color, (PointF64[] Points, bool IsInside)[] clips)
            {
                PointF64[] points;
                if (index % 3 == 1)
                {
                    // A formula of its own.
                    var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 7), new(random.Next(0, Width), random.Next(0, Height)));
                    var rect = RectF64.FromPoints(new(random.Next(0, Width), random.Next(0, Height)), new(random.Next(0, Width), random.Next(0, Height)));
                    recorder.FillRect(rect, color, matrix);
                    points = [matrix.Transform(rect.TopLeft), matrix.Transform(rect.TopRight), matrix.Transform(rect.BottomRight), matrix.Transform(rect.BottomLeft)];
                }
                else
                {
                    points = CreatePolygon();
                    recorder.Fill(CreatePath(points), color);
                }
                var linear = color.ToLinear();
                var source = new Vector4D(linear.X, linear.Y, linear.Z, 1) * color.A;
                var shape = CreateReference(points);
                var clipShapes = Array.ConvertAll(clips, clip => (Shape: CreateReference(clip.Points), clip.IsInside));
                for (var j = 0; j < samples.Length; j++)
                {
                    var place = new PointF64(j / 16 % Width + s_columns[j % 16] / 16, j / 16 / Width + (j % 16 + 0.5) / 16);
                    if (shape.GetWinding(place) != 0 && clipShapes.All(clip => clip.Shape.GetWinding(place) != 0 == clip.IsInside))
                    {
                        samples[j] = source + samples[j] * (1 - source.W);
                    }

                    // A shape is larger by a small part of a pixel, so that rounding leaves no line. So close to an edge, both are right.
                    isUnsure[j / 16] |= IsNearEdge(points, place) || clips.Any(clip => IsNearEdge(clip.Points, place));
                }
            }
        }
        Assert.IsGreaterThan(5000, edgeCount);
        Assert.IsLessThan(edgeCount * 0.2, skippedCount);

        PointF64[] CreatePolygon() => [.. Enumerable.Range(0, 3 + random.NextInt(3)).Select(_ => new PointF64(random.Next(-20, Width + 20), random.Next(-20, Height + 20)))];

        static GeometryPath CreatePath(PointF64[] points) => new PathBuilder().AddPolygon(points).Build();

        static ReferenceRasterizer CreateReference(PointF64[] points)
        {
            var reference = new ReferenceRasterizer();
            reference.AddContour(points);
            return reference;
        }

        static bool IsNearEdge(PointF64[] points, PointF64 place)
        {
            for (var i = 0; i < points.Length; i++)
            {
                var (from, to) = (points[i], points[(i + 1) % points.Length]);
                double x = to.X - from.X, y = to.Y - from.Y;
                var t = Math.Clamp(((place.X - from.X) * x + (place.Y - from.Y) * y) / (x * x + y * y), 0, 1);
                if (Math.Max(Math.Abs(from.X + x * t - place.X), Math.Abs(from.Y + y * t - place.Y)) < 0.0025)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [TestMethod]
    public void FewPages_GiveTheSamePicture()
    {
        // Everything that a layer can have, with few pages for the layers in it.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.White);
        using (recorder.Clip(new RoundedRectF64(new(3.5, 3.5, Width - 3.5, Height - 3.5), 20)))
        using (recorder.Layer(new LayerOptions { IsSeamless = true, Opacity = 0.8f }))
        {
            recorder.FillRect(s_view, new LinearGradient(new(0, 0), new(Width, Height), Colors.Yellow, Colors.Blue));
            recorder.FillEllipse(new(20.3, 10.2, 90, 80), Colors.Red.WithAlpha(0.5f));
            recorder.Fill(CreateBlob(), new RadialGradient(new(80, 60), 50, Colors.White, Colors.Teal));
            recorder.Stroke(CreateBlob(), new Stroke(4) { Dashes = [9, 4] }, Colors.Black);
            for (var i = 0; i < 4; i++)
            {
                using var layer = recorder.Layer(0.5f);
                recorder.FillRect(new(5 + i * 38, 70, 35 + i * 38, 100), Colors.Purple);
                recorder.FillRect(new(15 + i * 38, 80, 38 + i * 38, 112), Colors.Orange);
                using var inner = recorder.Layer(new LayerOptions { IsSeamless = true, Opacity = 0.5f });
                recorder.FillEllipse(new(6 + i * 38, 72, 30 + i * 38, 110), Colors.Lime);
                recorder.FillEllipse(new(12 + i * 38, 82, 36 + i * 38, 110), Colors.Black);
            }
        }
        var expected = Draw(target, renderer, recorder);
        Assert.AreEqual((4, 4), (renderer.Layers.Passes.Length, renderer.TargetChanges));

        using var rentedOther = RendererPool.Rent(out var other);
        other.Layers.MaxPagesPerLevel = 1;
        Compare(expected, Draw(target, other, recorder), Error, "One page for each depth");
    }

    [TestMethod]
    public void TheListsStay_AsLongAsNothingChanges()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            AddParts(recorder, "Curves", 0, null!);
            recorder.Fill(CreateBlob(), new RadialGradient(new(80, 60), 50, Colors.White, Colors.Teal));
        }
        var picture = recorder.Finish();
        var expected = DrawAt(renderer, 0);
        for (var i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(expected, DrawAt(renderer, 0));
        }
        Assert.AreEqual(1, renderer.ListsCount);
        foreach (var offset in new[] { 0.3, 5, 5.5, 0 })
        {
            using var rentedOther = RendererPool.Rent(out var other);
            CollectionAssert.AreEqual(DrawAt(other, offset), DrawAt(renderer, offset), $"Offset {offset}");
        }
        Assert.AreEqual(5, renderer.ListsCount);

        // A frame without such a layer in between.
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, Picture.Empty, default));
        CollectionAssert.AreEqual(expected, DrawAt(renderer, 0));

        Vector4[] DrawAt(VulkanRenderer renderer, double offset)
            => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, new() { Transform = Matrix3x2F64.CreateTranslation(offset, 0) }));
    }

    /// <summary>The lists are used again when all bytes of the clips are the same. What was in the memory before does not count.</summary>
    [TestMethod]
    public void TheListsStay_WhateverWasInTheirMemory()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            AddParts(recorder, "ClipAndClipOut", 0, null!);
            AddParts(recorder, "RoundedClipAndClipOut", 0, null!);
        }
        var picture = recorder.Finish();
        for (var i = 0; i < 100; i++)
        {
            // The next frame writes its clips there. The compiler changes the code while the frames are drawn.
            var value = (byte)(i * 37 + 1);
            MemoryMarshal.AsBytes(GetLastClips(GetFrame(renderer)).AsSpan()).Fill(value);
            target.Draw(commands =>
            {
                FillStack(value);
                renderer.Render(commands, target.Framebuffer, picture, default);
            });
            Assert.AreEqual(1, renderer.ListsCount, $"Frame {i}");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void FillStack(byte value)
        {
            Span<byte> bytes = stackalloc byte[1 << 15];
            bytes.Fill(value);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_frame")]
        static extern ref FrameBuilder GetFrame(VulkanRenderer renderer);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lastClips")]
        static extern ref UnsafeList<FrameBuilder.ClipState> GetLastClips(FrameBuilder frame);
    }

    [TestMethod]
    public void AnAreaOfTheFrame_HasItsOwnSmallLists()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rentedComplete = RendererPool.Rent(out var complete);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsSeamless = true, Opacity = 0.8f }))
        {
            AddParts(recorder, "Curves", 0, null!);
            recorder.Fill(CreateBlob(), new RadialGradient(new(80, 60), 50, Colors.White, Colors.Teal));
            for (var i = 0; i < 100; i++)
            {
                recorder.FillRect(new(i % 10 * 16 + 0.3, i / 10 * 12 + 0.4, i % 10 * 16 + 16.3, i / 10 * 12 + 12.4), Colors.Gold.WithAlpha(0.3f));
            }
        }
        var picture = recorder.Finish();
        RenderOptions options = new() { Background = Colors.White };
        var expected = target.Draw(commands => complete.Render(commands, target.Framebuffer, picture, options));

        // The first two have the same size, so only their place is different. The third one is the second one again.
        PixelArea[] areas = [new Rect32(20, 30, 60, 50), new Rect32(70, 61, 110, 81), new Rect32(70, 61, 110, 81), new PixelArea(new Rect32(1, 2, 30, 9)).Union(new Rect32(90, 70, 110, 100)), PixelArea.Everything];
        var lists = 0;
        for (var i = 0; i < areas.Length; i++)
        {
            var area = areas[i];
            lists += i == 2 ? 0 : 1;
            var actual = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options with { Area = area }));
            for (var pixel = 0; pixel < actual.Length; pixel++)
            {
                Assert.AreEqual(RedrawRenderingTests.Contains(area, pixel % Width, pixel / Width) ? expected[pixel] : default, actual[pixel], $"Area {area}, pixel {pixel % Width}, {pixel / Width}");
            }
            Assert.AreEqual(lists, renderer.ListsCount, $"Area {area}");
            if (i < 3)
            {
                Assert.IsLessThan(complete.Lists.Entries.Count / 4, renderer.Lists.Entries.Count, $"Area {area}");
            }
        }
        Assert.AreEqual(complete.Lists.Entries.Count, renderer.Lists.Entries.Count);
    }

    [TestMethod]
    public void TheLists_AreFreedWhenNoFrameNeedsThem()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            AddParts(recorder, "Curves", 0, null!);
        }
        var picture = recorder.Finish();
        var expected = Draw(target, renderer, picture);
        for (var i = 1; i < WorkingTargets.MaxAge; i++)
        {
            Draw(target, renderer, Picture.Empty);
        }
        CollectionAssert.AreEqual(expected, Draw(target, renderer, picture));
        Assert.AreEqual(1, renderer.ListsCount);

        // The frame after this many without the lists frees them.
        for (var i = 0; i < WorkingTargets.MaxAge; i++)
        {
            Draw(target, renderer, Picture.Empty);
        }
        Assert.AreNotEqual(0, renderer.Lists.Entries.Capacity);
        Draw(target, renderer, Picture.Empty);
        Assert.AreEqual((0, 0), (renderer.Lists.Entries.Capacity, renderer.Lists.Cells.Capacity));
        CollectionAssert.AreEqual(expected, Draw(target, renderer, picture));
        Assert.AreEqual(2, renderer.ListsCount);
    }

    [TestMethod]
    public void WhatHasNoPlaceInTheLists_IsDrawnWithSeams()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedLimited = RendererPool.Rent(out var limited);
        using var rentedFew = RendererPool.Rent(out var few, minEdgeCapacity: 1024, minAtlasCapacity: 1024, maxTextures: 2); // Several draws
        var images = Enumerable.Range(0, 5).Select(i => Bitmap.Create(new(1100, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (byte)(50 * i), static (pixels, value) => pixels.Fill(value))).ToArray();
        var recorder = new PictureRecorder();

        // The second layer is small, and the third one is in the first one.
        var all = Record((true, true, true));
        var expected = Draw(target, renderer, all);
        var needed = renderer.Lists.Entries.Count;
        Assert.IsGreaterThan(500, needed);
        var (withFirst, withSecond) = (Draw(target, renderer, Record((true, false, true))), Draw(target, renderer, Record((false, true, false))));
        var none = Draw(target, renderer, Record((false, false, false)));
        CollectionAssert.AreNotEqual(expected, withFirst);
        CollectionAssert.AreNotEqual(expected, withSecond);
        limited.Lists.MaxEntries = needed;
        CollectionAssert.AreEqual(expected, Draw(target, limited, all));
        foreach (var limit in new[] { needed - 1, needed / 2, needed / 4, 100, 10, 1, 0 })
        {
            limited.Lists.MaxEntries = limit;
            var isKnown = false;
            var pixels = Draw(target, limited, all);
            Assert.IsLessThanOrEqualTo(limit, limited.Lists.Entries.Count);

            // Each layer is as a whole one or the other. No shape is lost.
            foreach (var first in new[] { true, false })
            {
                foreach (var second in new[] { true, false })
                {
                    foreach (var third in new[] { true, false })
                    {
                        isKnown |= GetDifference(Draw(target, renderer, Record((first, second, third))), pixels) <= 0.006;
                    }
                }
            }
            Assert.IsTrue(isKnown, $"{limit} entries");
            Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.SeamlessLayers }, DrawAll(limited));
        }
        Assert.IsLessThanOrEqualTo(0.006, GetDifference(none, Draw(target, limited, all)));
        few.Lists.MaxEntries = 0;
        Assert.IsLessThanOrEqualTo(0.006, GetDifference(none, Draw(target, few, all)));
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.SeamlessLayers }, DrawAll(few));
        limited.Lists.MaxEntries = needed;
        CollectionAssert.AreEqual(expected, Draw(target, limited, all));
        Assert.AreEqual(default, DrawAll(limited));

        RenderResult DrawAll(VulkanRenderer renderer)
        {
            var result = default(RenderResult);
            target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, all, default));
            return result;
        }

        Picture Record((bool First, bool Second, bool Third) isSeamless)
        {
            recorder.FillRect(s_view, Colors.White);
            using (recorder.Layer(new LayerOptions { IsSeamless = isSeamless.First, Opacity = 0.9f }))
            {
                AddParts(recorder, "Lines", 0.4, null!);
                for (var i = 0; i < 40; i++)
                {
                    recorder.Fill(new PathBuilder().AddPolygon(new(i * 3, 0), new(i * 4 + 9, 50), new(i, 100)).Build(), Colors.Blue.WithAlpha(0.2f));
                }
                for (var i = 0; i < images.Length; i++)
                {
                    recorder.DrawImage(images[i], new RectF64(10 + i * 25, 100, 35 + i * 25, 115));
                }
                using var layer = recorder.Layer(new LayerOptions { IsSeamless = isSeamless.Third, Opacity = 0.5f });
                AddTwo(20.4, 60.2);
            }
            using (recorder.Layer(new LayerOptions { IsSeamless = isSeamless.Second, Opacity = 0.7f }))
            {
                AddTwo(100.4, 20.2);
            }
            return recorder.Finish();
        }

        void AddTwo(double x, double y)
        {
            recorder.Fill(new PathBuilder().AddPolygon(new(x, y), new(x + 20, y + 1), new(x + 3, y + 20)).Build(), Colors.Teal);
            recorder.Fill(new PathBuilder().AddPolygon(new(x + 20, y + 1), new(x + 21, y + 22), new(x + 3, y + 20)).Build(), Colors.Teal);
        }
    }

    [TestMethod]
    public void ImagesSharingAnEdgeReportWhenTheTextureLimitSplitsTheirLayer()
    {
        using var target = new GpuTarget(32, 16);
        using var rented = RendererPool.Rent(out var renderer, maxTextures: 1);
        var images = Enumerable.Range(0, 5).Select(i => Bitmap.Create(new Size32(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque,
            i, static (pixels, _) => pixels.Fill(255))).ToArray();
        var recorder = new PictureRecorder();
        var nearest = new ImageOptions { Filter = ImageFilter.Nearest };
        // Fill the first page. The last two images below must then use different textures.
        for (var i = 0; i < 4; i++)
        {
            recorder.DrawImage(images[i], new RectF64(8 * i, 0, 8 * i + 8, 16), nearest);
        }
        var options = new RenderOptions { Background = Colors.Black };
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        recorder.Clear();
        using (recorder.Layer(s_seamless))
        {
            recorder.DrawImage(images[3], new RectF64(0, 0, 15.5, 16), nearest);
            recorder.DrawImage(images[4], new RectF64(15.5, 0, 32, 16), nearest);
        }
        var result = default(RenderResult);
        var before = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options));
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.SeamlessLayers }, result);
        Assert.AreEqual(new Vector4(0.75f, 0.75f, 0.75f, 1), before[15]);
        renderer.Trim();
        var after = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options));
        Assert.AreEqual(default(RenderResult), result);
        Assert.AreEqual(Vector4.One, after[15]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATextureChangeBetweenLayersOrInAnOrdinaryLayerKeepsFullQuality(bool separate)
    {
        using var target = new GpuTarget(32, 16);
        using var rented = RendererPool.Rent(out var renderer, maxTextures: 1);
        var recorder = new PictureRecorder();
        using (separate ? default : recorder.Layer(0.9))
        {
            for (var i = 0; i < 2; i++)
            {
                var image = Bitmap.Create(new Size32(257, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, i, static (pixels, _) => pixels.Fill(255));
                using var layer = separate ? recorder.Layer(s_seamless) : default;
                recorder.DrawImage(image, new RectF64(16 * i, 0, 16 * (i + 1), 16));
            }
        }
        var result = default(RenderResult);
        target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.IsGreaterThan(1, renderer.BatchCount);
        Assert.AreEqual(default(RenderResult), result);
    }

    [TestMethod]
    public void ImagesOfSeveralDraws_AreInTheirOrder()
    {
        // With two textures for a draw call, the seamless layer has several ones, each over the one before it.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedFew = RendererPool.Rent(out var few, minEdgeCapacity: 1024, minAtlasCapacity: 1024, maxTextures: 2);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            for (var i = 0; i < 9; i++)
            {
                var image = Bitmap.Create(new(1100, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (byte)(25 * i), static (pixels, value) => pixels.Fill(value));
                recorder.DrawImage(image, new RectF64(i * 11, i * 7, i * 11 + 60, i * 7 + 50));
                recorder.FillRect(new(i * 11 + 5, i * 7 + 5, i * 11 + 20, i * 7 + 20), Colors.Red.WithAlpha(0.5f));
            }
        }
        Compare(Draw(target, renderer, recorder), Draw(target, few, recorder), Error, "Two textures");
    }

    [TestMethod]
    public void ABackdropWithoutRoom_LeavesTheLayerSeamless()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 1, 1);
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(s_seamless);
            recorder.FillRect(new(0, 0, 1, 1), Colors.Lime);
            // The blur steps need more than the 64 pixels of this frame.
            recorder.DrawBackdrop(new RectF64(0, 0, 1, 1), new Backdrop { Blur = 16 });
            recorder.FillRect(new(0, 0, 0.5, 1), s_red);
            recorder.FillRect(new(0.5, 0, 1, 1), s_red);
        });
        CheckPixel(new(1, 0, 0, 1), pixels[0], Error, "The two red halves cover all samples.");
    }

    [TestMethod]
    public void AnInterruptedLayer_KeepsWhatItHas()
    {
        // The layers in it are as large as the target, so they need more pages than there are.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.Layers.MaxPagesPerLevel = 1;
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            for (var i = 0; i < 4; i++)
            {
                recorder.FillRect(new(i * 40, 0, i * 40 + 20, 60), s_red);
                using var layer = recorder.Layer(0.5f);
                recorder.FillRect(new(0, 60 + i * 12, Width, 70 + i * 12), Color.FromLinear(0, 1, 0));
                recorder.FillRect(new(0, 0, i * 10, 10), Color.FromLinear(0, 0, 1));
                recorder.FillRect(new(0, 0, i * 10, 10), Color.FromLinear(0, 0, 1));
                recorder.FillRect(new(0, 110, Width, Height), Color.FromLinear(0, 0, 1));
            }
        }
        var pixels = Draw(target, renderer, recorder);
        Assert.IsGreaterThan(4, renderer.Layers.Passes.Length);
        for (var i = 0; i < 4; i++)
        {
            CheckPixel(new(1, 0, 0, 1), pixels[30 * Width + i * 40 + 10], Error, $"Red {i}");
            CheckPixel(Vector4.Zero, pixels[30 * Width + i * 40 + 30], Error, $"Nothing {i}");
            CheckPixel(new(0, 0.5f, 0, 0.5f), pixels[(65 + i * 12) * Width + 50], Error, $"Green {i}");
        }
        CheckPixel(new(0, 0, 1 - 1 / 16f, 1 - 1 / 16f), pixels[115 * Width + 50], Error, "Four times blue");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SmallText_IsTheSame(PainterKind kind)
    {
        // It only has a coverage. This is what the share of all samples is multiplied with.
        using var painter = new TestPainter(kind, Width, Height);
        var font = new InventedFont().Add(1, new PathBuilder().AddEllipse(new(50, 0, 550, 700)).Build()).Add(2, new PathBuilder().AddPolygon(new(0, 0), new(600, 0), new(300, 700)).Build());
        var glyphs = new GlyphRun(font, 13, [.. Enumerable.Range(0, 14).Select(i => (uint)(1 + i % 2))], [.. Enumerable.Range(0, 14).Select(i => new PointF64(10 + i * 9.7, 40))]);
        var recorder = new PictureRecorder();
        Record(new LayerOptions { Opacity = 0.9f });
        var expected = painter.Draw(recorder);
        Assert.IsGreaterThan(500, expected.Count(static pixel => pixel.W > 0));
        Record(new LayerOptions { Opacity = 0.9f, IsSeamless = true });
        Compare(expected, painter.Draw(recorder), Error, "Text");

        void Record(LayerOptions options)
        {
            recorder.Clear();
            using var layer = recorder.Layer(options);
            recorder.DrawGlyphs(glyphs, Colors.Black);
            recorder.DrawGlyphs(glyphs, Colors.Red, Matrix3x2F64.CreateTranslation(0, 30));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WhatReachesBeyondTheTilesOfAClip_IsCut(PainterKind kind)
    {
        // The clip ends between two of its own tiles, so all pixels of it are inside. But the tiles of the path and of the glyph go on. The square is
        // not in the clip, so the layer does not end with it.
        using var painter = new TestPainter(kind, Width, Height);
        var clipPath = new PathBuilder().AddPolygon(new(0, 0), new(64, 0), new(64, 64), new(0, 64), new(20, 32)).Build();
        var path = new PathBuilder().AddPolygon(new(0, 0), new(30, 3), new(17, 19)).Build();
        var font = new InventedFont().Add(1, new PathBuilder().AddPolygon(new(0, 0), new(600, 50), new(300, 700)).Build());
        var expected = DrawInLayer(null);
        Assert.IsGreaterThan(100, expected.Index().Count(static item => item.Index % Width >= 64 && item.Item.W > 0));
        var pixels = DrawInLayer(clipPath);
        for (var i = 0; i < pixels.Length; i++)
        {
            var (y, x) = Math.DivRem(i, Width);
            if (x is >= 64 and < 100 || y is >= 64 and < 100)
            {
                Assert.AreEqual(Vector4.Zero, pixels[i], $"Pixel {x}, {y}");
            }
            else if (x >= 24)
            {
                CheckPixel(expected[i], pixels[i], Error, $"Pixel {x}, {y}");
            }
        }

        Vector4[] DrawInLayer(GeometryPath? clip)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(s_seamless))
            {
                recorder.FillRect(new(100, 100, 110, 110), s_red);
                using var scope = clip is null ? default : recorder.Clip(clip);
                for (var i = 0; i < 4; i++)
                {
                    recorder.Fill(path, s_red, Matrix3x2F64.CreateTranslation(43 + i * 1.3, 5 + i * 14));
                    recorder.DrawGlyphs(new GlyphRun(font, 60, [1], [new(0, 0)]), s_red, Matrix3x2F64.CreateTranslation(45, 70 - i * 13));
                }
            }
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    public void AfterAnExceptionInTheLayer_TheNextFrameIsNotInIt()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedOtherRenderer = RendererPool.Rent(out var otherRenderer);
        var source = new ThrowingSource();
        var glyphs = new GlyphRun(source, 20, [1], [new PointF64(10, 50)]);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            recorder.FillEllipse(s_window, Colors.Red);
            recorder.DrawGlyphs(glyphs, Colors.Blue);
        }
        source.IsThrowing = true;
        target.Commands.Begin();
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(target.Commands, target.Framebuffer, recorder, default));
        target.Commands.Reset();

        // The formula of an ellipse is not exactly the same as its tiles.
        recorder.Clear();
        recorder.FillEllipse(s_window, Colors.Red);
        CollectionAssert.AreEqual(Draw(target, otherRenderer, recorder), Draw(target, renderer, recorder));
    }

    [TestMethod]
    public void ALayerWithoutAnythingToShow_IsNotShown()
    {
        // The layers in the seamless one are open for so long that a mode would need another pass there, and this frame can have none. So the
        // seamless layer has no pixels of its own.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_window, Colors.White);
        var expected = Draw(target, renderer, recorder);
        using (recorder.Layer(s_seamless))
        {
            AddLayers(3);
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply });
            recorder.FillRect(new(10, 10, 90, 90), Colors.Red);
            recorder.FillRect(new(50, 50, 150, 100), Colors.Blue);
        }
        renderer.Layers.MaxInterrupts = 0;
        CollectionAssert.AreEqual(expected, Draw(target, renderer, recorder));

        // The window is between the shapes of these layers.
        void AddLayers(int count)
        {
            using var layer = recorder.Layer(0.5f);
            recorder.FillRect(new(-50, 0, -10, Height), Colors.Red);
            recorder.FillRect(new(Width + 10, 0, Width + 50, Height), Colors.Red);
            if (count > 1)
            {
                AddLayers(count - 1);
            }
        }
    }

    [TestMethod]
    public void LargeInnerPages_LeaveAfterTheLastSeamlessFrame()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            for (var i = 0; i < 20; i++)
            {
                using var layer = recorder.Layer(0.5f);
                recorder.FillRect(s_window, Colors.Red);
                recorder.FillRect(new(10, 10, 30, 30), Colors.Blue);
            }
        }
        Draw(target, renderer, recorder);
        Assert.AreEqual(21, renderer.LayerTargetCount);
        for (var i = 0; i < ListUse.FrameCount; i++)
        {
            Draw(target, renderer, Picture.Empty);
        }
        Assert.AreEqual(21, renderer.LayerTargetCount);
        Draw(target, renderer, Picture.Empty);
        Assert.AreEqual(0, renderer.LayerTargetCount);
    }

    [TestMethod]
    public void WithoutMemory_TheRestIsDrawn()
    {
        var textures = new List<Texture>();
        var failing = -1;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R16_G16_B16_A16_Float } texture)
                {
                    textures.Add(texture);
                    if (textures.Count == failing + 1)
                    {
                        throw new GraphicsException("There is no memory.");
                    }
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        var (without, with) = (new PictureRecorder(), new PictureRecorder());
        Record(without, hasLayer: false);
        Record(with, hasLayer: true);
        var expected = DrawNew(without);
        Assert.IsEmpty(textures);
        var withoutMiddle = new PictureRecorder();
        Record(withoutMiddle, hasLayer: true, skipMiddle: true);
        var expectedWithoutMiddle = DrawNew(withoutMiddle);
        textures.Clear();
        var all = DrawNew(with);
        CollectionAssert.AreNotEqual(expected, all);

        // First the three inner pages in order, then their seamless layer.
        var count = textures.Count;
        Assert.AreEqual(4, count);
        var hidden = 0;
        for (var i = 0; i < count; i++)
        {
            using var renderer = CreateRenderer();
            textures.Clear();
            failing = i;
            var pixels = Draw(target, renderer, with);
            CollectionAssert.AreNotEqual(all, pixels, $"Texture {i}");
            hidden += pixels.AsSpan().SequenceEqual(expected) ? 1 : 0;
            if (i == 1)
            {
                CollectionAssert.AreEqual(expectedWithoutMiddle, pixels);
            }
            failing = -1;
            CollectionAssert.AreEqual(all, Draw(target, renderer, with), $"After texture {i}");
        }
        Assert.AreEqual(1, hidden);

        Vector4[] DrawNew(PictureRecorder recorder)
        {
            using var renderer = CreateRenderer();
            Draw(target, renderer, recorder);
            return Draw(target, renderer, recorder);
        }

        VulkanRenderer CreateRenderer()
        {
            var renderer = new VulkanRenderer(device, EdgeStore.DefaultMinCapacity, AtlasStore.MaxCapacity);
            renderer.Layers.MaxPagesPerLevel = 1;
            return renderer;
        }

        static void Record(PictureRecorder recorder, bool hasLayer, bool skipMiddle = false)
        {
            recorder.FillRect(s_view, Colors.White);
            if (hasLayer)
            {
                using var layer = recorder.Layer(s_seamless);
                for (var i = 0; i < 3; i++)
                {
                    recorder.FillEllipse(new(i * 20, 0, i * 20 + 80, Height), Colors.Red);
                    if (skipMiddle && i == 1)
                    {
                        continue;
                    }
                    using var inner = recorder.Layer(0.5f);
                    recorder.FillEllipse(s_window, Colors.Blue);
                    recorder.FillEllipse(new(20, 20, 100, 100), Colors.Blue);
                }
            }
            recorder.FillRect(new(90, 30, 110, 60), Colors.Gray);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WrongNumbers_DoNoHarm(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(s_seamless))
        {
            foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.MaxValue, 1e300, 1e9, 1e-300 })
            {
                recorder.FillRect(new(value, 0, 10, 10), Colors.Blue);
                recorder.FillEllipse(new(-value, 100, value, 100 + value), Colors.Blue);
                recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(value, 0), new(0, 5)).Build(), Colors.Blue);
                recorder.StrokeLine(new(0, 0), new(value, 5), new Stroke(1), Colors.Blue);
                using var clip = recorder.Clip(new PathBuilder().AddPolygon(new(0, 0), new(value, 0), new(0, 5)).Build());
                recorder.FillRect(s_window, Colors.Blue);
            }
            recorder.FillRect(new(20, 40, 60, 80), s_red);
        }
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[60 * Width + 40]);
        Assert.IsTrue(pixels.All(static pixel => float.IsFinite(pixel.X + pixel.Y + pixel.Z + pixel.W)));
    }

    private static void AddParts(PictureRecorder recorder, string kind, double offset, Bitmap image)
    {
        // The edge of the two parts goes from the top to the bottom.
        PointF64 top = new(60.3 + offset, -10), bottom = new(80.7 + offset * 2, Height + 10), control1 = new(170 + offset, 30), control2 = new(-20, 70 + offset);
        PointF64 topLeft = new(-10, -10), bottomLeft = new(-10, Height + 10), topRight = new(Width + 10, -10), bottomRight = new(Width + 10, Height + 10);
        var large = new RectF64(-300, -300, 500, 500);
        var matrix = Matrix3x2F64.CreateRotation(0.3 + offset * 0.01, new(80, 60));
        var rect = new RectF64(30.2 + offset, 20.7, 120.4 + offset, 90.1 + offset);
        var frame = new PathBuilder().AddRect(large);
        switch (kind)
        {
            case "Lines":
                recorder.Fill(new PathBuilder().AddPolygon(topLeft, top, bottom, bottomLeft).Build(), s_red);
                recorder.Fill(new PathBuilder().AddPolygon(topRight, bottomRight, bottom, top).Build(), s_red);
                break;
            case "Curves":
                recorder.Fill(new PathBuilder().MoveTo(topLeft).LineTo(top).CubicTo(control1, control2, bottom).LineTo(bottomLeft).Close().Build(), s_red);
                recorder.Fill(new PathBuilder().MoveTo(topRight).LineTo(top).CubicTo(control1, control2, bottom).LineTo(bottomRight).Close().Build(), s_red);
                break;
            case "Rectangles":
                recorder.FillRect(new(-10, -10, top.X, Height + 10), s_red);
                recorder.FillRect(new(top.X, -10, Width + 10, rect.Top), s_red);
                recorder.FillRect(new(top.X, rect.Top, Width + 10, Height + 10), s_red);
                break;
            case "TurnedRectangles":
                recorder.FillRect(new(-300, -300, top.X, 500), s_red, matrix);
                recorder.FillRect(new(top.X, -300, 500, rect.Top), s_red, matrix);
                recorder.FillRect(new(top.X, rect.Top, 500, 500), s_red, matrix);
                break;
            case "RectangleAndPath":
                recorder.FillRect(rect, s_red, matrix);
                recorder.Fill(frame.AddRect(rect).Build(), FillRule.EvenOdd, s_red, matrix);
                break;
            case "RoundedRectangleAndPath":
                recorder.FillRoundedRect(new(rect, 12), s_red);
                recorder.Fill(frame.AddRoundedRect(new(rect, 12)).Build(), FillRule.EvenOdd, s_red);
                break;
            case "Images":
                recorder.DrawImage(image, new RectF64(-300, -300, top.X, 500), default, matrix);
                recorder.DrawImage(image, new RectF64(top.X, -300, 500, 500), default, matrix);
                break;
            case "ClipAndClipOut":
            {
                var path = new PathBuilder().MoveTo(rect.TopLeft).CubicTo(control1, control2, rect.BottomRight).LineTo(new(20, 100)).Close().Build();
                using (recorder.Clip(path))
                {
                    recorder.FillRect(large, s_red);
                }
                using (recorder.ClipOut(path))
                {
                    recorder.FillRect(large, s_red);
                }
                break;
            }
            case "RoundedClipAndClipOut":
            {
                using (recorder.Clip(new RoundedRectF64(rect, 12), matrix))
                {
                    recorder.FillRect(large, s_red);
                }
                using (recorder.ClipOut(new RoundedRectF64(rect, 12), matrix))
                {
                    recorder.FillRect(large, s_red);
                }
                break;
            }
            case "ShapeAndClipOut":
            {
                recorder.FillRect(rect, s_red, matrix);
                using var clip = recorder.ClipOut(rect, matrix);
                recorder.FillRect(large, s_red);
                break;
            }
            default:
                throw new ArgumentException(kind);
        }
    }

    private static GeometryPath CreateBlob() => new PathBuilder().MoveTo(new(20, 90)).QuadraticTo(new(60, -40), new(90, 60)).CubicTo(new(140, 100), new(60, 130), new(130, 20)).Close().Build();

    private static double GetDifference(Vector4[] expected, Vector4[] actual) => expected.Zip(actual, static (left, right) => Vector4D.GetError((Vector4D)left, right)).Max();

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, Picture picture) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, PictureRecorder recorder) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));

    private static void Compare(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            CheckPixel(expected[i], actual[i], error, $"{message}, pixel {i % Width}, {i / Width}");
        }
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, double error, string message)
    {
        var difference = Vector4.Abs(actual - expected);
        var largest = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
        Assert.IsLessThanOrEqualTo(error, largest, $"{message}: {actual} instead of {expected}");
    }

    private sealed class ThrowingSource : GlyphSource
    {
        public bool IsThrowing { get; set; }

        public override GlyphKind GetKind(uint glyph) => IsThrowing ? throw new NotSupportedException() : GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;
    }
}
