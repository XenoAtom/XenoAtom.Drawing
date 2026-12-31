using System.Globalization;
using System.Text;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests pictures with a limit, <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>, in both renderers.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class PictureLimitTests
{
    private const int Width = 160, Height = 120;
    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RenderResult s_cut = new() { OmittedBy = RenderLimitKinds.Work };

    // What a finished picture knows the price of. The one of a backdrop depends on what is below it.
    private const RandomSceneParts PartsWithPrice = RandomSceneParts.All & ~RandomSceneParts.Backdrops;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(RandomSceneParts.None, 20)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Text | RandomSceneParts.Shadows | RandomSceneParts.LongPaths, 20)]
    [DataRow(RandomSceneParts.AnyImages | RandomSceneParts.PictureImages | RandomSceneParts.Slots, 20)]
    [DataRow(RandomSceneParts.Clips | RandomSceneParts.ClipShapes | RandomSceneParts.Pictures | RandomSceneParts.SharpEdges, 12)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Modes | RandomSceneParts.Seamless | RandomSceneParts.Clips, 12)]
    [DataRow(RandomSceneParts.Filters | RandomSceneParts.FilterGraphs | RandomSceneParts.Backdrops | RandomSceneParts.Pictures, 12)]
    [DataRow(RandomSceneParts.All | RandomSceneParts.Slots | RandomSceneParts.PictureImages, 14)]
    public void ACutPicture_HasItsFirstShapes(RandomSceneParts parts, int count)
    {
        // The renderer without a GPU finds how many shapes are left. The one for Vulkan then has to show the same number.
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        var (random, recorder) = (new Random(7), new PictureRecorder());
        var (cut, complete, worst, worstWithGpu) = (0, 0, 0f, 0f);

        // If only one shape of a seamless layer is left, the recorder of the shapes has no layer for it. Its edges then have more than 16 steps.
        var limitOfDifference = (parts & RandomSceneParts.Seamless) != 0 ? 1f / 16 : 0.004f;
        for (var seed = 0; seed < 40; seed++)
        {
            var scene = new RandomScene(seed, s_size, count, parts);
            recorder.Clear();
            scene.Record(recorder);
            var picture = recorder.Finish();
            var left = int.MaxValue;
            scene.RecordFirst(recorder, ref left);
            recorder.Clear();
            var all = int.MaxValue - left;

            var limit = (long)(Math.Exp(random.NextDouble() * 7) * 50_000);
            Record(limit);
            var actual = cpu.Draw(recorder);
            if (cpu.Result == default)
            {
                Record(null);
                CollectionAssert.AreEqual(cpu.Draw(recorder), actual, $"Seed {seed}, limit {limit}");
                complete++;
                continue;
            }
            Assert.AreEqual(s_cut, cpu.Result, $"Seed {seed}, limit {limit}");
            cut++;

            // Shapes that nobody can see give the same pixels for several numbers. All but the last one is possible, because something is missing.
            var (best, nearest) = (float.PositiveInfinity, new List<int>());
            for (var i = 0; i < all; i++)
            {
                RecordFirst(i);
                var difference = GetDifference(cpu.Draw(recorder), actual);
                if (difference < best)
                {
                    best = difference;
                    nearest.Clear();
                }
                if (difference == best)
                {
                    nearest.Add(i);
                }
            }
            var first = nearest[0];
            worst = Math.Max(worst, best);
            Assert.IsLessThan(limitOfDifference, best, $"Seed {seed}, limit {limit}: {first} of {all} shapes are the nearest");

            // A shape can be hidden without a GPU and change an edge with one: after a backdrop in a seamless layer, the GPU has a seam. So one of these numbers is right.
            Record(limit);
            var drawn = gpu.Draw(recorder).ToArray();
            Assert.AreEqual(s_cut, gpu.Result, $"Seed {seed}, limit {limit}");
            var bestWithGpu = float.PositiveInfinity;
            foreach (var i in nearest)
            {
                RecordFirst(i);
                bestWithGpu = Math.Min(bestWithGpu, GetDifference(gpu.Draw(recorder), drawn));
                Assert.AreEqual(default, gpu.Result);
                if (bestWithGpu < limitOfDifference)
                {
                    break;
                }
            }
            worstWithGpu = Math.Max(worstWithGpu, bestWithGpu);
            Assert.IsLessThan(limitOfDifference, bestWithGpu, $"Seed {seed}, limit {limit}: {string.Join(", ", nearest)} of {all} shapes with a GPU");

            void Record(long? limit)
            {
                recorder.Clear();
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
                if (limit is { } maxWork)
                {
                    recorder.Draw(picture, maxWork, Matrix3x2F64.Identity);
                }
                else
                {
                    recorder.Draw(picture);
                }
                recorder.FillRect(new(0, 0, 10, 10), Colors.Lime); // What comes after it is always there
            }

            void RecordFirst(int count)
            {
                var inner = new PictureRecorder();
                scene.RecordFirst(inner, ref count);
                recorder.Clear();
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
                recorder.Draw(inner.Finish());
                recorder.FillRect(new(0, 0, 10, 10), Colors.Lime);
            }
        }
        TestContext.WriteLine($"{cut} pictures are cut and {complete} are complete, the largest difference is {worst}, and {worstWithGpu} with a GPU");
        Assert.IsGreaterThan(15, cut);
        Assert.IsGreaterThan(1, complete);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnArea_IsCutAsTheCompleteFrame(PainterKind kind)
    {
        // The area often has none of the shapes that need the most work, but it cannot show more than the complete frame.
        using var painter = new TestPainter(kind, Width, Height);
        var options = new RenderOptions { Background = Colors.White };
        var (random, recorder, cut) = (new Random(3), new PictureRecorder(), 0);
        for (var seed = 0; seed < 25; seed++)
        {
            var scene = new RandomScene(seed, s_size, 14, RandomSceneParts.All | RandomSceneParts.PictureImages);
            recorder.Clear();
            scene.Record(recorder);
            var picture = recorder.Finish();
            recorder.Draw(picture, (long)(Math.Exp(random.NextDouble() * 5) * 50_000), Matrix3x2F64.Identity);
            var expected = painter.Draw(recorder, options);
            var result = painter.Result;
            cut += result == s_cut ? 1 : 0;
            for (var i = 0; i < 4; i++)
            {
                var area = Rect32.FromSize(random.Next(Width - 20), random.Next(Height - 20), random.Next(5, 80), random.Next(5, 60));
                var actual = painter.Draw(recorder, options with { Area = area });
                Assert.AreEqual(result, painter.Result);
                for (var y = Math.Max(0, area.Top); y < Math.Min(Height, area.Bottom); y++)
                {
                    for (var x = area.Left; x < Math.Min(Width, area.Right); x++)
                    {
                        var difference = Vector4.Abs(expected[y * Width + x] - actual[y * Width + x]);
                        Assert.IsLessThan(0.004f, Vector4.Dot(difference, Vector4.One), $"Seed {seed}, pixel {x}, {y} of {area}");
                    }
                }
            }
        }
        Assert.IsGreaterThan(15, cut);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EachPlaceOfALimit_CutsOnlyWhatIsInIt(PainterKind kind)
    {
        // A column of 20 squares, of which the limit leaves some, and a lime square that is drawn after it.
        using var painter = new TestPainter(kind, Width, Height);
        const long limit = 100_000;
        var column = CreateColumn();
        var expected = Count(recorder => recorder.Draw(column, limit, Matrix3x2F64.Identity), isComplete: false);
        Assert.IsGreaterThan(3, expected);
        Assert.IsLessThan(20, expected);
        Assert.AreEqual(20, Count(recorder => recorder.Draw(column), isComplete: true));
        Assert.AreEqual(20, Count(recorder => recorder.Draw(column, 100 * limit, Matrix3x2F64.Identity), isComplete: true));

        // It is the same anywhere, and what is around it stays.
        var limited = Record(recorder => recorder.Draw(column, limit, Matrix3x2F64.Identity));
        Assert.AreEqual(expected, Count(recorder => recorder.Draw(limited), isComplete: false));
        Assert.AreEqual(expected, Count(recorder =>
        {
            using var layer = recorder.Layer(0.9);
            recorder.Draw(limited);
        }, isComplete: false));
        Assert.AreEqual(expected, Count(recorder =>
        {
            using var clip = recorder.Clip(new RoundedRectF64(new RectF64(0, 0, Width, Height), 2));
            recorder.Draw(limited);
        }, isComplete: false));
        Assert.AreEqual(expected, Count(recorder =>
        {
            using var plane = recorder.Plane(Matrix4x4F64.Identity);
            recorder.Draw(limited);
        }, isComplete: false));
        Assert.AreEqual(expected, Count(recorder =>
        {
            using var plane = recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 });
            recorder.Draw(limited);
        }, isComplete: false));
        var image = new PictureImage(limited, new(0, 0, Width, Height), s_size);
        for (var frame = 0; frame < 3; frame++)
        {
            // From the second frame on, the pixels of the image are the ones of the last frame.
            Assert.AreEqual(expected, Count(recorder => recorder.DrawImage(image, new RectF64(0, 0, Width, Height), new ImageOptions { Filter = ImageFilter.Nearest }), isComplete: false));
            Assert.AreEqual(kind == PainterKind.Gpu && frame == 0 ? 1 : 0, painter.Renderer?.PictureDraws ?? 0);
        }

        // What a filter draws is a part of it, so the layer is missing.
        Assert.AreEqual(0, Count(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = new PictureFilter(limited) });
            recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        }, isComplete: false));

        // The planes of a space hide each other, so it is missing too. It does not matter where in it the limit is.
        foreach (var isPlane in (bool[])[false, true])
        {
            Assert.AreEqual(3, Count(recorder =>
            {
                DrawSquares(recorder, 3);
                using var space = recorder.Space();
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
                using var plane = isPlane ? recorder.Plane(Matrix4x4F64.CreateRotationY(0.1)) : default;
                recorder.Draw(limited);
            }, isComplete: false));

            // The same if the limit around it is the one that ends.
            var space = Record(recorder =>
            {
                DrawSquares(recorder, 3);
                using var space = recorder.Space();
                recorder.FillRect(new(100, 100, 110, 110), Colors.White);
                using var plane = isPlane ? recorder.Plane(Matrix4x4F64.CreateRotationY(0.1)) : default;
                recorder.Draw(column);
            });
            Assert.AreEqual(3, Count(recorder => recorder.Draw(space, 3 * limit, Matrix3x2F64.Identity), isComplete: false));
        }

        // So is a mask. With a part of it, it would remove squares that the limit leaves.
        Assert.AreEqual(20, Count(recorder =>
        {
            recorder.Draw(column);
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn });
            recorder.Draw(limited);
        }, isComplete: false));

        int Count(Action<PictureRecorder> draw, bool isComplete)
        {
            var pixels = painter.Draw(recorder =>
            {
                draw(recorder);
                recorder.FillRect(new(100, 0, 110, 10), Colors.Lime);
            });
            Assert.AreEqual(isComplete ? default : s_cut, painter.Result);
            Assert.AreEqual(1f, pixels[5 * Width + 105].Y);
            var count = 0;
            while (count < 20 && pixels[(count * 6 + 2) * Width + 2].X > 0.5f)
            {
                count++;
            }
            for (var i = count; i < 20; i++)
            {
                Assert.AreEqual(0f, pixels[(i * 6 + 2) * Width + 2].X, $"Square {i} after {count}");
            }
            return count;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ALimitInALimit_IsTheSmallerOne(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var column = CreateColumn();
        var alone = Count(100_000, long.MaxValue);
        var outer = Count(long.MaxValue, 350_000);
        Assert.AreEqual((alone.Left, 20), alone); // The second column has no limit of its own, and the one around it is far away
        Assert.IsLessThan(20, alone.Left);
        Assert.AreEqual(20, outer.Left);
        Assert.IsLessThan(20, outer.Right); // What is left for it

        // With a small limit around, the second column does not begin.
        Assert.AreEqual(0, Count(long.MaxValue, 150_000).Right);

        // The first column stops at its own limit, and what it has not used is there for the second one.
        var both = Count(60_000, 350_000);
        Assert.IsLessThan(alone.Left, both.Left);
        Assert.IsGreaterThan(outer.Right, both.Right);

        (int Left, int Right) Count(long inner, long around)
        {
            var picture = Record(recorder =>
            {
                recorder.Draw(column, inner, Matrix3x2F64.Identity);
                recorder.Draw(column, Matrix3x2F64.CreateTranslation(50, 0));
            });
            var pixels = painter.Draw(recorder => recorder.Draw(picture, around, Matrix3x2F64.Identity));
            var counts = (CountAt(2), CountAt(52));
            Assert.AreEqual(counts == (20, 20) ? default : s_cut, painter.Result);
            return counts;

            int CountAt(int x) => Enumerable.Range(0, 20).Count(i => pixels[(i * 6 + 2) * Width + x].X > 0.5f);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageLargerThanATexture_PaysForAllItsPixels(PainterKind kind)
    {
        // A GPU has fewer pixels for it, but the same things are missing.
        using var painter = new TestPainter(kind, Width, Height);
        var bounds = new RectF64(0, 0, 32768, 16);
        var picture = Record(recorder => recorder.FillRect(bounds, Colors.White));
        foreach (var limit in (long[])[1_000_000, 4_000_000])
        {
            var image = new PictureImage(Record(recorder => recorder.Draw(picture, limit, Matrix3x2F64.Identity)), bounds, new(32768, 16));
            var pixels = painter.Draw(recorder => recorder.DrawImage(image, new RectF64(0, 0, Width, 16)));
            Assert.AreEqual(limit == 1_000_000 ? RenderLimitKinds.Work : RenderLimitKinds.None, painter.Result.OmittedBy);
            Assert.AreEqual(limit == 1_000_000 ? 0f : 1f, pixels[8 * Width + Width / 2].X);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ASpaceThatNobodySees_IsNotCut(PainterKind kind)
    {
        // The picture pays little for its hidden planes, so no renderer may look for the pieces of them. So many planes would be too many to cut.
        using var painter = new TestPainter(kind, Width, Height);
        var picture = Record(recorder =>
        {
            recorder.FillRect(new(0, 0, 10, 10), Colors.White);
            using (recorder.Space())
            {
                for (var i = 0; i < PlaneSpace.MaxSplitPlanes + 1; i++)
                {
                    using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.5 + i * 0.001) * Matrix4x4F64.CreateTranslation(80, 60, 0)))
                    {
                        recorder.FillRect(new(-30, -30, 30, 30), Colors.Red);
                    }
                }
            }
        });
        var pixels = painter.Draw(Draw);
        Assert.AreEqual(default, painter.Result);
        Assert.AreEqual(Vector4.One, pixels[5 * Width + 5]);

        void Draw(PictureRecorder recorder)
        {
            using (recorder.Clip(new RectF64(0, 0, 20, 20)))
            {
                recorder.Draw(picture, 1_000_000, Matrix3x2F64.Identity);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WhatIsTooDeep_LeavesTheImagesAfterIt(PainterKind kind)
    {
        // The search for the images of a frame does not end there.
        using var painter = new TestPainter(kind, Width, Height);
        var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 10, 10), Colors.White)), new RectF64(0, 0, 10, 10), new(10, 10));
        var picture = Record(recorder =>
        {
            for (var i = 0; i < 3000; i++)
            {
                _ = recorder.Layer(0.5);
                recorder.DrawImage(image, new(0, 0, 10, 10)); // So that it stays a layer
            }
        });
        var pixels = painter.Draw(recorder =>
        {
            recorder.Draw(picture);
            recorder.DrawImage(image, new RectF64(50, 0, 60, 10));
        });
        Assert.AreEqual(RenderLimitKinds.Nesting, painter.Result.OmittedBy & RenderLimitKinds.Nesting);
        Assert.AreEqual(Vector4.One, pixels[5 * Width + 55]);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageAfterTooManyCommands_IsMissing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var picture = Record(static recorder => recorder.FillRect(new(0, 0, 4, 4), Colors.White));
        for (var i = 0; i < 23; i++)
        {
            var inner = picture;
            picture = Record(recorder =>
            {
                recorder.Draw(inner);
                recorder.Draw(inner);
            });
        }
        var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 10, 10), Colors.White)), new RectF64(0, 0, 10, 10), new(10, 10));
        var pixels = painter.Draw(recorder =>
        {
            recorder.DrawImage(image, new RectF64(50, 0, 60, 10));
            recorder.Draw(picture);
            recorder.DrawImage(new PictureImage(image.Picture, image.Area, image.Size), new RectF64(70, 0, 80, 10));
        });
        Assert.AreEqual(RenderLimitKinds.Shapes, painter.Result.OmittedBy);
        Assert.AreEqual(Vector4.One, pixels[5 * Width + 55]);
        Assert.AreEqual(Vector4.Zero, pixels[5 * Width + 75]);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APageThatScrolls_OnlyPaysForWhatItShows(PainterKind kind)
    {
        // The limit has room for two of 50 screens. Whatever the place, nothing is missing on the target.
        using var painter = new TestPainter(kind, Width, Height);
        var page = Record(recorder =>
        {
            for (var i = 0; i < 50 * 20; i++)
            {
                recorder.FillRoundedRect(new(RectF64.FromSize(2 + i % 3, i * 6, 40, 5), 1), Colors.White);
            }
        });
        var limit = (long)(PictureWork.Get(page).Total.Total / 25);
        for (var y = 0; y < 49 * Height; y += 997)
        {
            var matrix = Matrix3x2F64.CreateTranslation(0, -y);
            var expected = painter.Draw(recorder => recorder.Draw(page, matrix));
            var actual = painter.Draw(recorder => recorder.Draw(page, limit, matrix));
            Assert.AreEqual(default, painter.Result, $"At {y}");
            CollectionAssert.AreEqual(expected, actual, $"At {y}");
        }

        // Without the matrix that hides the rest, all of it is on the target.
        painter.Draw(recorder => recorder.Draw(page, limit, Matrix3x2F64.CreateScale(1, 0.02)));
        Assert.AreEqual(s_cut, painter.Result);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FramesWithALimit_AllocateNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (scene, recorder) = (new RandomScene(5, s_size, 40, RandomSceneParts.Gradients | RandomSceneParts.Text | RandomSceneParts.Clips | RandomSceneParts.Layers | RandomSceneParts.Pictures | RandomSceneParts.Images), new PictureRecorder());
        scene.Record(recorder);
        var picture = recorder.Finish();
        var column = CreateColumn();
        var limited = Record(recorder =>
        {
            using (recorder.Layer(0.5))
            {
                recorder.Draw(column, 100_000, Matrix3x2F64.Identity);
            }
            using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
            {
                recorder.Draw(column, 150_000, Matrix3x2F64.Identity);
            }
        });
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        using var gpuTarget = kind == PainterKind.Cpu ? null : new GpuTarget(Width, Height);
        var result = default(RenderResult);
        DrawFrames(3 * ListUse.FrameCount); // The lists get their size, and the renderer finds what it keeps
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(20), () => DrawFrames(40)));
        Assert.AreEqual(s_cut, result);

        void DrawFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                recorder.Draw(picture, 300_000 + i % 4 * 100_000, Matrix3x2F64.CreateTranslation(i % 4, 0));
                recorder.Draw(limited);
                if (gpuTarget is null)
                {
                    result = renderer.Render(target, recorder, default);
                    continue;
                }
                gpuTarget.Commands.Begin(CommandBufferBeginFlags.OneTime);
                result = painter.Renderer!.Render(gpuTarget.Commands, gpuTarget.Framebuffer, recorder, default);
                gpuTarget.Commands.End();
                GpuTarget.Device.Submit(gpuTarget.Commands).Wait();
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AHistory_DrawsEverythingOnceAfterACut(PainterKind kind)
    {
        // The new square is before the others, so the last one that was there does not fit any more. It is far away from what has changed.
        using var painter = new TestPainter(kind, Width, Height);
        var (history, options) = (new RedrawHistory(), new RenderOptions { Background = Colors.Black });
        var shown = new Vector4[Width * Height];
        var before = Record(recorder => DrawSquares(recorder, 10));
        var limit = (long)PictureWork.Get(before).Total.Total + 1000;
        Assert.AreEqual(default, Show(before, out _));
        var after = Record(recorder =>
        {
            recorder.FillRect(new(100, 100, 120, 110), Colors.White);
            DrawSquares(recorder, 10);
        });
        Assert.AreEqual(s_cut, Show(after, out var area));
        Assert.IsFalse(area.IsEverything);
        Assert.AreEqual(s_cut, Show(after, out area)); // Without a change
        Assert.IsTrue(area.IsEverything);
        CollectionAssert.AreEqual(painter.Draw(recorder => recorder.Draw(after, limit, Matrix3x2F64.Identity), options), shown);
        Assert.IsFalse(history.HasChanges(s_size)); // Not again in each frame

        // As soon as it fits again, the next change shows all of it.
        Assert.AreEqual(default, Show(before, out area));
        Assert.IsTrue(area.IsEverything);
        CollectionAssert.AreEqual(painter.Draw(recorder => recorder.Draw(before), options), shown);

        RenderResult Show(Picture picture, out PixelArea area)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(picture, limit, Matrix3x2F64.Identity);
            history.Update(recorder, options);
            area = history.GetArea(s_size, 1);
            var pixels = painter.Draw(recorder, options with { Area = area });
            for (var i = 0; i < pixels.Length; i++)
            {
                shown[i] = RedrawRenderingTests.Contains(area, i % Width, i / Width) ? pixels[i] : shown[i];
            }
            history.EndFrame(painter.Result);
            return painter.Result;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AHistory_SeesAHiddenChangeOfACutPicture(PainterKind kind)
    {
        // Hidden squares have a price, so without them more of the picture fits. They are above the window, or beside a clip around the picture.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var isInClip in (bool[])[false, true])
        {
            var (history, options, shown) = (new RedrawHistory(), new RenderOptions { Background = Colors.Black }, new Vector4[Width * Height]);
            var limit = (long)(PictureWork.Get(CreateColumn()).Total.Total * 1.0001);
            Assert.AreEqual(s_cut, Show(20, out _), $"in a clip: {isInClip}");
            Assert.IsFalse(HasChanges(20)); // Not in each frame
            Assert.IsTrue(HasChanges(0));
            Assert.AreEqual(default, Show(0, out var area));
            Assert.IsTrue(area.IsEverything);
            CollectionAssert.AreEqual(painter.Draw(CreatePage(0), options), shown);

            // The other way round, the window keeps what it has: a frame without cuts. As soon as a frame draws a part of it, the next one draws the rest.
            Assert.IsFalse(HasChanges(20));
            history.Add(new Rect32(0, 0, 10, 10));
            Assert.AreEqual(s_cut, Show(20, out area));
            Assert.AreEqual(new PixelArea(new Rect32(0, 0, 10, 10)), area);
            Assert.AreEqual(s_cut, Show(20, out area));
            Assert.IsTrue(area.IsEverything);
            CollectionAssert.AreEqual(painter.Draw(CreatePage(20), options), shown);
            Assert.IsFalse(HasChanges(20));

            RenderResult Show(int hidden, out PixelArea area)
            {
                var recorder = CreatePage(hidden);
                history.Update(recorder, options);
                area = history.GetArea(s_size, 1);
                var pixels = painter.Draw(recorder, options with { Area = area });
                for (var i = 0; i < pixels.Length; i++)
                {
                    shown[i] = RedrawRenderingTests.Contains(area, i % Width, i / Width) ? pixels[i] : shown[i];
                }
                history.EndFrame(painter.Result);
                return painter.Result;
            }

            bool HasChanges(int hidden)
            {
                history.Update(CreatePage(hidden), options);
                return history.HasChanges(s_size);
            }

            PictureRecorder CreatePage(int hidden)
            {
                var (inner, recorder) = (new PictureRecorder(), new PictureRecorder());
                for (var i = 0; i < hidden; i++)
                {
                    inner.FillRect(RectF64.FromSize(isInClip ? 50 : i, isInClip ? i : -500, 40, 5), Colors.White);
                }
                DrawSquares(inner, 20);
                using (recorder.Clip(new RectF64(0, 0, isInClip ? 45 : Width, Height)))
                {
                    recorder.Draw(inner.Finish(), limit, Matrix3x2F64.Identity);
                }
                return recorder;
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnotherLimit_IsAChangeOfThePicture(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (history, column) = (new RedrawHistory(), CreateColumn());
        Assert.IsTrue(HasChanges(long.MaxValue));
        Assert.IsFalse(HasChanges(long.MaxValue));
        Assert.IsTrue(HasChanges(200_000));
        Assert.IsFalse(HasChanges(200_000));
        Assert.IsTrue(HasChanges(200_001));
        Assert.IsTrue(HasChanges(null));
        Assert.IsFalse(HasChanges(null));

        // A picture with another limit in it is another picture too, also in an image.
        var images = new[] { 200_000L, 100_000 }.Select(limit => new PictureImage(Record(recorder => recorder.Draw(column, limit, Matrix3x2F64.Identity)), new(0, 0, Width, Height), s_size)).ToArray();
        var slot = new ImageSlot(s_size);
        slot.SetContent(images[0]);
        var first = painter.Draw(recorder => recorder.DrawImage(slot, new RectF64(0, 0, Width, Height)));
        slot.SetContent(images[1]);
        CollectionAssert.AreNotEqual(first, painter.Draw(recorder => recorder.DrawImage(slot, new RectF64(0, 0, Width, Height))));

        bool HasChanges(long? limit)
        {
            var recorder = new PictureRecorder();
            if (limit is { } maxWork)
            {
                recorder.Draw(column, maxWork, Matrix3x2F64.Identity);
            }
            else
            {
                recorder.Draw(column);
            }
            history.Update(recorder, default);
            var hasChanges = history.HasChanges(s_size);
            history.EndFrame(default);
            return hasChanges;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ASurface_KeepsItsPixelsIfSomethingIsCut(PainterKind kind)
    {
        // A recording for a surface is shown completely or not at all.
        using var painter = new TestPainter(kind, Width, Height);
        using var surface = painter.Renderer is { } renderer ? renderer.CreateSurface(s_size) : new BitmapRenderer().CreateSurface(s_size);
        var (recorder, column) = (new PictureRecorder(), CreateColumn());
        recorder.Draw(column, long.MaxValue, Matrix3x2F64.Identity);
        Assert.AreEqual(default, surface.Render(recorder));
        var expected = painter.Draw(Show);
        recorder.Clear();
        recorder.FillRect(new(0, 0, Width, Height), Colors.Red);
        recorder.Draw(column, 100_000, Matrix3x2F64.Identity);
        Assert.AreEqual(s_cut, surface.Render(recorder));
        CollectionAssert.AreEqual(expected, painter.Draw(Show));

        void Show(PictureRecorder recorder) => recorder.DrawImage(surface.View, new RectF64(0, 0, Width, Height), new ImageOptions { Filter = ImageFilter.Nearest });
    }

    [TestMethod]
    public void TheExactPrice_IsNeverMoreThanTheOneThatAPictureKeeps()
    {
        // Only a frame knows what a slot shows, so with one in it, the limiter has to look at each command. Everything still fits in the price with an image in its place.
        var (random, slots, slot, image) = (new Random(11), new FrameSlots(), new ImageSlot(new(8, 8)), new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        slot.SetContent(image);
        var (recorder, limiter, walked) = (new PictureRecorder(), new WorkLimiter(), 0);
        for (var seed = 0; seed < 600; seed++)
        {
            var scene = new RandomScene(seed, s_size, seed % 5 == 0 ? 200 : 20, seed % 2 == 0 ? PartsWithPrice : PartsWithPrice | RandomSceneParts.PictureImages | RandomSceneParts.FilterGraphs);
            var matrix = Matrix3x2F64.CreateScale(Math.Exp(random.NextDouble() * 4 - 2), Math.Exp(random.NextDouble() * 2 - 1)) * Matrix3x2F64.CreateRotation(seed % 3 * random.NextDouble())
                * Matrix3x2F64.CreateTranslation(random.Next(-Width, Width), random.Next(-Height, Height));
            var limit = PictureWork.Get(Record(image)).Total.Transform(matrix).Total;
            if (limit > long.MaxValue / 2)
            {
                continue; // A filter that fills everything without a clip, or a mode that changes everything. More than half of the scenes have one.
            }
            var picture = Record(slot);
            Assert.AreEqual(double.PositiveInfinity, PictureWork.Get(picture).Total.Total);
            recorder.Draw(picture, (long)Math.Ceiling(limit * (1 + 1e-9)), matrix);
            var content = limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, slots);
            Assert.IsTrue((content.Effects & PictureEffects.IsCut) == 0, $"Seed {seed}, limit {limit}");
            limiter.Clear();
            recorder.Clear();
            walked++;

            Picture Record(ImageSource source)
            {
                recorder.Clear();
                scene.Record(recorder);
                recorder.DrawImage(source, new RectF64(0, 0, 8, 8));
                return recorder.Finish();
            }
        }
        Assert.IsGreaterThan(150, walked);
    }

    [TestMethod]
    public void TheCut_IsTheOneOfTheCommandsOneByOne()
    {
        // The first look asks for the price of whole pictures and of groups of commands. It never says that something fits which does not, and it never moves a cut.
        var (random, slots, recorder) = (new Random(23), new FrameSlots(), new PictureRecorder());
        var (limiter, exact) = (new WorkLimiter(), new WorkLimiter { IsExact = true });
        var (walked, inner, cut) = (0, Matrix3x2F64.CreateScale(0.7) * Matrix3x2F64.CreateTranslation(5, 9), 0);
        for (var seed = 0; seed < 200; seed++)
        {
            // With a backdrop, a picture knows no price, so the commands always decide
            var parts = seed % 5 == 1 ? RandomSceneParts.All | RandomSceneParts.LayerBackdrops : PartsWithPrice;
            parts |= seed % 2 == 0 ? RandomSceneParts.None : RandomSceneParts.PictureImages | RandomSceneParts.FilterGraphs;
            var matrix = Matrix3x2F64.CreateScale(Math.Exp(random.NextDouble() * 3 - 1.5)) * Matrix3x2F64.CreateRotation(seed % 3 * random.NextDouble())
                * Matrix3x2F64.CreateTranslation(random.Next(-Width / 2, Width / 2), random.Next(-Height / 2, Height / 2));

            // A page with others in it, of which some have a limit of their own. They show the same images.
            new RandomScene(seed + 1000, s_size, 30, parts).Record(recorder);
            var small = recorder.Finish();
            var limitOfSmall = (long)Math.Clamp(Math.Min(PictureWork.Get(small).Total.Total, 1e9) * random.NextDouble(), 1, 1e12);
            new RandomScene(seed, s_size, 150, parts).Record(recorder);
            recorder.Draw(small, limitOfSmall, inner);
            new RandomScene(seed + 2000, s_size, 80, parts & ~RandomSceneParts.Layers).Record(recorder);
            recorder.Draw(small);
            if (seed % 4 == 0)
            {
                using var space = recorder.Space(inner);
                recorder.Draw(small);
                for (var i = 0; i < 3; i++)
                {
                    using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.3 * i), new PlaneOptions { Scale = i == 1 ? 0.5 : null });
                    recorder.Draw(small, 1L << 50, inner);
                    recorder.FillRect(new(0, 0, 50 + i, 50), Colors.Red);
                }
            }
            var page = recorder.Finish();

            // From no limit to the smallest one with which everything is there, and then on both sides of it.
            double low = 1, high = 1e15;
            var all = GetLook(exact, page, 1L << 60);
            if (GetLook(exact, page, (long)high) != all)
            {
                continue; // It is endless
            }
            while (high - low > Math.Max(1, high * 1e-10))
            {
                var middle = (low + high) / 2;
                (low, high) = GetLook(exact, page, (long)middle) == all ? (low, middle) : (middle, high);
            }
            walked++;
            foreach (var part in (double[])[0.1, 0.5, 0.9, 0.999, 1 - 1e-5, 1 - 1e-6, 1 - 1e-7, 1 - 1e-8, 1 + 1e-8, 1 + 1e-7, 1 + 1e-6, 1 + 1e-5, 1.001, 2])
            {
                var limit = (long)Math.Max(1, high * part);
                var expected = GetLook(exact, page, limit);
                Assert.AreEqual(expected, GetLook(limiter, page, limit), $"Seed {seed}, {part} of {high}");
                Assert.AreEqual(expected, GetLook(new WorkLimiter(), page, limit), $"Seed {seed}, {part} of {high}, again");
                cut += expected != all ? 1 : 0;
            }

            string GetLook(WorkLimiter limiter, Picture picture, long limit)
            {
                recorder.Draw(picture, limit, matrix);
                var look = new StringBuilder();
                AddLook(look, limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, slots));
                limiter.Clear();
                recorder.Clear();
                return look.ToString();
            }
        }
        Assert.IsGreaterThan(50, walked);
        Assert.IsGreaterThan(walked * 6, cut);

        // The number of commands and what is missing, at each depth
        static void AddLook(StringBuilder look, in PictureContent content)
        {
            look.Append(CultureInfo.InvariantCulture, $"({content.Commands.Length},{content.Clips.Length},{(content.Effects & PictureEffects.IsCut) != 0}");
            foreach (ref readonly var command in content.Commands)
            {
                switch (command.Kind)
                {
                    case PictureCommandKind.Picture:
                        AddLook(look, content.GetPicture(command).Content);
                        break;
                    case PictureCommandKind.Layer:
                        AddLook(look, content.GetContent(content.GetLayer(command)));
                        break;
                    case PictureCommandKind.Plane:
                        AddLook(look, content.GetContent(content.GetPlaneLayer(content.GetPlane(command))));
                        break;
                }
            }
            look.Append(')');
        }
    }

    public static IEnumerable<object[]> ExpensiveNames => ExpensivePictures.All.Select(static picture => new object[] { picture.Name });

    [TestMethod]
    [DynamicData(nameof(ExpensiveNames))]
    public void AnExpensivePicture_EndsWithinItsLimit(string name)
    {
        // The limit that the docs suggest. The benchmarks draw the same pictures with a larger target and say how long a frame takes. Here, each has more work than
        // four times its limit, and each renderer says that something is missing.
        var expensive = ExpensivePictures.Find(name)!;
        const long limit = 4000L * Width * Height;
        var count = expensive.FirstCount;
        var picture = expensive.Create(count, s_size);
        while (!IsCut(picture, 4 * limit))
        {
            Assert.AreNotEqual(expensive.Count, count, "It is not expensive");
            count = expensive.GetNextCount(count);
            picture = expensive.Create(count, s_size);
        }
        TestContext.WriteLine($"{count} of {expensive.Count} things");
        foreach (var kind in (PainterKind[])[PainterKind.Gpu, PainterKind.Cpu])
        {
            using var painter = new TestPainter(kind, Width, Height);
            var pixels = painter.Draw(recorder =>
            {
                recorder.Draw(picture, limit, Matrix3x2F64.Identity);
                recorder.FillRect(new(100, 0, 110, 10), Colors.Lime);
            });
            Assert.IsTrue((painter.Result.OmittedBy & RenderLimitKinds.Work) != 0, $"{kind}: {painter.Result}");
            Assert.AreEqual(new Vector4(0, 1, 0, 1), pixels[5 * Width + 105], $"{kind}"); // What comes after it is there
        }

        static bool IsCut(Picture picture, long limit)
        {
            var (recorder, limiter) = (new PictureRecorder(), new WorkLimiter());
            recorder.Draw(picture, limit, Matrix3x2F64.Identity);
            var isCut = (limiter.Limit(recorder.Content, Matrix3x2F64.Identity, s_size, new()).Effects & PictureEffects.IsCut) != 0;
            limiter.Clear();
            return isCut;
        }
    }

    private static Picture CreateColumn() => Record(recorder => DrawSquares(recorder, 20));

    private static void DrawSquares(PictureRecorder recorder, int count)
    {
        for (var i = 0; i < count; i++)
        {
            recorder.FillRect(RectF64.FromSize(0, i * 6, 40, 5), Colors.White);
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private static float GetDifference(Vector4[] expected, Vector4[] actual)
    {
        var largest = 0f;
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Vector4.Abs(expected[i] - actual[i]);
            largest = Math.Max(largest, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)));
        }
        return largest;
    }
}
