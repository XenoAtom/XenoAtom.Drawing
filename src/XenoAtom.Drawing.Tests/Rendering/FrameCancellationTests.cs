using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

[TestClass]
public sealed class FrameCancellationTests
{
    private const int Width = 96;
    private const int Height = 64;
    private const int Stride = Width * 4;
    private const BitmapFormat Format = BitmapFormat.Rgba8Srgb;
    private static readonly Size32 s_size = new(Width, Height);
    private static readonly Rect32 s_area = new(5, 6, Width - 3, Height - 4);
    private static readonly RenderOptions s_options = new() { Background = Colors.White, Area = s_area };

    [TestMethod]
    public void LongSortChecksInBatchesAndPreservesTheOrder()
    {
        var shared = new CellShared(CellLimits.Default);
        using var source = new CancellationTokenSource();
        using var scope = shared.BeginCancellation(source.Token);
        var random = new Random(19);
        var values = Enumerable.Range(0, 150_000).Select(_ => (ulong)random.NextInt64()).ToArray();
        var expected = (ulong[])values.Clone();
        expected.AsSpan().SortNumbers();
        var checks = 0;
        shared.OnCancellationCheck = () => checks++;
        values.AsSpan().SortNumbers(scope);
        CollectionAssert.AreEqual(expected, values);
        Assert.IsInRange(2, values.Length - 1, checks);

        checks = 0;
        shared.OnCancellationCheck = () =>
        {
            if (++checks == 2)
            {
                source.Cancel();
            }
        };
        var error = Assert.ThrowsExactly<OperationCanceledException>(() => values.AsSpan().SortNumbers(scope));
        Assert.AreEqual(source.Token, error.CancellationToken);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void DenseTileCanStopInTheAreaAndSamplePasses(int stop)
    {
        var shared = new CellShared(CellLimits.Default);
        using var source = new CancellationTokenSource();
        using var scope = shared.BeginCancellation(source.Token);
        var edges = new TileEdge[FrameCancellation.Interval + 1];
        Array.Fill(edges, new TileEdge(0, 0, 16384, 16384));
        shared.OnCancellationCheck = () =>
        {
            if (--stop == 0)
            {
                source.Cancel();
            }
        };
        var error = Assert.ThrowsExactly<OperationCanceledException>(() =>
            TileCoverage.Compute(edges, 0, FillRule.EvenOdd, TileFlags.MayOverlap, new byte[256], scope));
        Assert.AreEqual(source.Token, error.CancellationToken);
    }

    [TestMethod]
    public void StopBeforeOrderingPictureImages()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_area, Colors.Red);
        var content = recorder.Finish();
        recorder.Clear();
        recorder.DrawImage(new PictureImage(content, s_area, s_size), s_area);
        recorder.DrawImage(new PictureImage(content, s_area, s_size), s_area);
        var shared = new CellShared(CellLimits.Default);
        using var source = new CancellationTokenSource();
        using var scope = shared.BeginCancellation(source.Token);
        var slots = new FrameSlots { Cancellation = scope };
        var plan = new PictureImagePlan(shared.Limiter);
        shared.OnCancellationCheck = () =>
        {
            if (plan.Steps.Length == 2)
            {
                source.Cancel();
            }
        };
        var error = Assert.ThrowsExactly<OperationCanceledException>(() =>
            plan.Find(recorder.Content, Matrix3x2F64.Identity, s_area, s_area, slots, shared.Images));
        Assert.AreEqual(source.Token, error.CancellationToken);
    }

    [TestMethod]
    public void AlreadyCancelledLeavesTheTargetAndHistoryAlone()
    {
        var bitmap = new WritableBitmap(s_size, Format, BitmapAlpha.Straight);
        var revision = bitmap.Revision;
        var pixels = new byte[Stride * Height];
        var renderer = new BitmapRenderer();
        var recorder = new PictureRecorder();
        recorder.FillRect(s_area, Colors.Red);
        var picture = recorder.Finish();
        var token = new CancellationToken(canceled: true);
        var history = new RedrawHistory();
        history.Update(picture, s_options);
        var options = s_options with { Area = history.GetArea(s_size, 1), History = history };
        Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(null!, picture, options, token));
        Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(bitmap, (Picture)null!, options, token));
        Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(Span(pixels), (PictureRecorder)null!, options, token));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(default(BitmapSpan), recorder, options, token));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(bitmap, recorder, new RenderOptions { Area = s_area }, token));
        var incompatible = new RenderOptions { Output = new() { Curve = OutputCurve.Linear } };
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(bitmap, picture, incompatible, token));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(Span(pixels), recorder, incompatible, token));
        Check(() => renderer.Render(bitmap, picture, options, token));
        Check(() => renderer.Render(bitmap, recorder, s_options, token));
        Check(() => renderer.Render(Span(pixels), picture, s_options, token));
        Check(() => renderer.Render(Span(pixels), recorder, s_options, token));
        Assert.AreEqual(revision, bitmap.Revision);
        CollectionAssert.AreEqual(new byte[pixels.Length], pixels);
        Assert.IsTrue(history.HasChanges(s_size));
        history.EndFrame(renderer.Render(bitmap, picture, options, CancellationToken.None));
        Assert.IsFalse(history.HasChanges(s_size));

        void Check(Action draw) => Assert.AreEqual(token, Assert.ThrowsExactly<OperationCanceledException>(draw).CancellationToken);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void StopAtEveryCheckAndReuseTheRenderer(int threads)
    {
        var picture = CreatePicture();
        var expected = new byte[Stride * Height];
        Array.Fill(expected, (byte)37);
        var result = new BitmapRenderer { MaxThreads = 1 }.Render(Span(expected), picture, s_options);
        var pixels = new byte[expected.Length];
        using var active = new CancellationTokenSource();
        for (var stop = 1; ; stop++)
        {
            using var source = new CancellationTokenSource();
            var left = stop;
            var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = threads };
            renderer.OnCancellationCheck = () =>
            {
                if (Interlocked.Decrement(ref left) == 0)
                {
                    source.Cancel();
                }
            };
            Array.Fill(pixels, (byte)37);
            try
            {
                var complete = renderer.Render(Span(pixels), picture, s_options, source.Token);
                Assert.IsFalse(source.IsCancellationRequested);
                Assert.IsGreaterThan(20, stop);
                Assert.AreEqual(result, complete);
                CollectionAssert.AreEqual(expected, pixels);
                break;
            }
            catch (OperationCanceledException error)
            {
                Assert.AreEqual(source.Token, error.CancellationToken);
                Assert.IsTrue(source.IsCancellationRequested);
            }
            renderer.OnCancellationCheck = null;
            for (var y = 0; y < Height; y++)
            {
                var row = pixels.AsSpan(y * Stride, Stride);
                if (y >= s_area.Top && y < s_area.Bottom)
                {
                    Assert.IsFalse(row[..(4 * s_area.Left)].ContainsAnyExcept((byte)37));
                    row = row[(4 * s_area.Right)..];
                }
                Assert.IsFalse(row.ContainsAnyExcept((byte)37));
            }

            Assert.AreEqual(result, renderer.Render(Span(pixels), picture, s_options));
            CollectionAssert.AreEqual(expected, pixels, $"After check {stop}");
            CheckSteady(renderer, picture, pixels, expected, active.Token);
        }
    }

    /// <summary>A frame that has too few surfaces counts them for its halves. A stop in this walk must not change what the next frame counts.</summary>
    [TestMethod]
    public void StopAtEveryCheckOfADividedFrame()
    {
        var limits = CellLimits.Default with { SurfacePixels = 1 << 16 };
        var recorder = new PictureRecorder();
        for (var i = 0; i < 12; i++)
        {
            var area = RectF64.FromSize(i % 2 == 0 ? 8 : 60, 8 + i, 24, 24);
            using (recorder.Layer(new LayerOptions { Blur = 1 }))
            {
                recorder.FillRect(area, Color.FromSrgb((byte)(i * 20), 120, 90, 60));
            }
            using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.1) * Matrix4x4F64.CreatePerspective(900)))
            {
                recorder.FillRect(area, Color.FromSrgb(90, (byte)(i * 20), 120, 60));
            }
            recorder.DrawBackdrop(area, new Backdrop { Blur = 1 });
        }
        var picture = recorder.Finish();
        var (expected, pixels) = (new byte[Stride * Height], new byte[Stride * Height]);
        var renderer = new BitmapRenderer(limits) { MaxThreads = 1 };
        var result = renderer.Render(Span(expected), picture, s_options);
        Assert.IsLessThan(limits.Divisions, renderer.DivisionsLeft);
        for (var stop = 1; ; stop++)
        {
            using var source = new CancellationTokenSource();
            var left = stop;
            renderer.OnCancellationCheck = () =>
            {
                if (--left == 0)
                {
                    source.Cancel();
                }
            };
            try
            {
                Assert.AreEqual(result, renderer.Render(Span(pixels), picture, s_options, source.Token));
                Assert.IsGreaterThan(100, stop);
                break;
            }
            catch (OperationCanceledException error)
            {
                Assert.AreEqual(source.Token, error.CancellationToken);
            }
            renderer.OnCancellationCheck = null;
            Array.Clear(pixels);
            Assert.AreEqual(result, renderer.Render(Span(pixels), picture, s_options), $"After check {stop}");
            Assert.IsTrue(expected.AsSpan().SequenceEqual(pixels), $"After check {stop}");
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void RandomStopsOnOneRendererLeaveEveryNextFrameIntact(int threads)
    {
        var random = new Random(19);
        var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = threads };
        var pixels = new byte[Stride * Height];
        var expected = new byte[pixels.Length];
        var picture = CreatePicture();
        using var active = new CancellationTokenSource();
        var checks = 0;
        renderer.OnCancellationCheck = () => Interlocked.Increment(ref checks);
        renderer.Render(Span(pixels), picture, s_options, active.Token);
        checks = 0;
        renderer.Render(Span(pixels), picture, s_options, active.Token);
        var count = checks;
        var target = new WritableBitmap(s_size, Format, BitmapAlpha.Straight);
        var recorder = new PictureRecorder();
        recorder.Draw(picture);
        for (var i = 0; i < 100; i++)
        {
            using var source = new CancellationTokenSource();
            var left = random.Next(1, count + 1);
            renderer.OnCancellationCheck = () =>
            {
                if (Interlocked.Decrement(ref left) == 0)
                {
                    source.Cancel();
                }
            };
            var error = Assert.ThrowsExactly<OperationCanceledException>(() => renderer.Render(target, recorder, s_options, source.Token));
            Assert.AreEqual(source.Token, error.CancellationToken);
            renderer.OnCancellationCheck = null;
            var result = new BitmapRenderer { MaxThreads = 1 }.Render(Span(expected), picture, s_options);
            Assert.AreEqual(result, renderer.Render(target, recorder, s_options));
            using var reader = target.LockRead();
            Assert.IsTrue(reader.Pixels.SequenceEqual(expected), $"Stop {i}");
            CheckSteady(renderer, picture, pixels, expected, active.Token);
        }
    }

    private static void CheckSteady(BitmapRenderer renderer, Picture picture, byte[] pixels, byte[] expected, CancellationToken token)
    {
        // Let the caller draw every row once. Otherwise a helper can get the largest row in every warmup.
        var threads = renderer.MaxThreads;
        renderer.MaxThreads = 1;
        renderer.Render(Span(pixels), picture, s_options, token);
        renderer.MaxThreads = threads;
        renderer.Render(Span(pixels), picture, s_options, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 3; frame++)
        {
            renderer.Render(Span(pixels), picture, s_options, token);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        CollectionAssert.AreEqual(expected, pixels);
    }

    [TestMethod]
    [DataRow(16, 512)]
    [DataRow(512, 16)]
    public void TallItemsAndLongRowsDrawTheSameAcrossBatches(int width, int height)
    {
        var size = new Size32(width, height);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4200; i++)
        {
            var color = Color.FromSrgb((byte)i, (byte)(i >> 4), 80).WithAlpha(0.01);
            recorder.FillRect(new(0, 0, width - i % 3, height - i % 5), color);
        }
        var target = new WritableBitmap(size, Format, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.White };
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        renderer.Render(target, recorder, options);
        var expected = target.ToBitmap();
        using var source = new CancellationTokenSource();
        var checks = 0;
        renderer.OnCancellationCheck = () => checks++;
        renderer.Render(target, recorder, options, source.Token);
        Assert.IsGreaterThan(height / 16 + 5, checks);
        Assert.IsTrue(expected.Pixels.SequenceEqual(target.ToBitmap().Pixels));
    }

    [TestMethod]
    [DataRow(1, 4096)]
    [DataRow(15, 240)]
    public void DenseCellsCanStopWhilePainting(int columns, int copies)
    {
        var all = new Rect32(0, 0, columns * 16, 16);
        var path = ExpensivePictures.Find("long edges")!.Create(240, new(16, 16));
        var recorder = new PictureRecorder();
        for (var x = 0; x < columns; x++)
        {
            for (var i = 0; i < copies; i++)
            {
                recorder.Draw(path, Matrix3x2F64.CreateTranslation(x * 16, 0));
            }
        }
        var shared = new CellShared(CellLimits.Default);
        var renderer = new CellRenderer(CellLimits.Default, shared);
        using var source = new CancellationTokenSource();
        using var cancellation = shared.BeginCancellation(source.Token);
        shared.Begin(recorder.Content, all, all, default);
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, all, BlendSpace.Linear, true, 8, default);
        Assert.IsTrue(renderer.TryBuild(recorder.Content, options, all));
        var checks = 0;
        shared.OnCancellationCheck = () =>
        {
            if (++checks == 2) // The first one claims the row.
            {
                source.Cancel();
            }
        };
        var pixels = new byte[all.Width * all.Height * 4];
        var error = Assert.ThrowsExactly<OperationCanceledException>(() =>
            renderer.DrawRows(new(new BitmapSpan(all.Size, Format, BitmapAlpha.Straight, pixels), all, BlendSpace.Linear, null)));
        Assert.AreEqual(source.Token, error.CancellationToken);
    }

    [TestMethod]
    public void StopDuringPreparationOfOneLongPath()
    {
        var picture = ExpensivePictures.Find("short edges")!.Create(1_000_000, s_size);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        using var stop = new CancellationTokenSource();
        var checks = 0;
        renderer.OnCancellationCheck = () =>
        {
            if (++checks == 10)
            {
                stop.Cancel();
            }
        };
        var bitmap = new WritableBitmap(s_size, Format, BitmapAlpha.Straight);
        var revision = bitmap.Revision;
        Assert.ThrowsExactly<OperationCanceledException>(() => renderer.Render(bitmap, picture, s_options, stop.Token));
        Assert.AreEqual(revision, bitmap.Revision);
        var next = ExpensivePictures.Find("short edges")!.Create(200, s_size);
        renderer.Render(bitmap, next, s_options);
        var expected = new WritableBitmap(s_size, Format, BitmapAlpha.Straight);
        new BitmapRenderer().Render(expected, next, s_options);
        CollectionAssert.AreEqual(expected.ToBitmap().Pixels.ToArray(), bitmap.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStopWhileALimitCutsALongPicture_LeavesTheSameCutForTheNextFrame(bool isKnown)
    {
        // A page that is known has prices for whole blocks of commands. A new one is measured first.
        const int count = 40_000;
        var limit = (long)(PictureWork.Get(CreateCommands()).Total.Total / 2);
        var (known, shared, slots) = (CreatePage(limit), new CellShared(CellLimits.Default), new FrameSlots());
        var expected = GetCount(new WorkLimiter(), known);
        Assert.IsTrue(expected is > count / 4 and < count * 3 / 4, $"{expected}");
        GetCount(new WorkLimiter(), known); // The second frame finds the blocks

        for (var stop = 2; ; stop += 37)
        {
            var page = isKnown ? known : CreatePage(limit);
            using var source = new CancellationTokenSource();
            var checks = 0;
            shared.OnCancellationCheck = () =>
            {
                if (++checks == stop)
                {
                    source.Cancel();
                }
            };
            var isStopped = false;
            using (shared.BeginCancellation(source.Token))
            {
                try
                {
                    GetCount(shared.Limiter, page);
                }
                catch (OperationCanceledException)
                {
                    isStopped = true;
                }
            }
            Assert.AreEqual(source.IsCancellationRequested, isStopped);
            Assert.IsNull(shared.Limiter.Cancellation);
            Assert.AreEqual(expected, GetCount(shared.Limiter, page), $"After check {stop}");
            if (!isStopped)
            {
                Assert.IsGreaterThan(expected / WorkBlocks.Length, checks);
                break;
            }
        }

        int GetCount(WorkLimiter limiter, Picture page)
        {
            try
            {
                var cut = limiter.Limit(page.Content, Matrix3x2F64.Identity, s_size, slots);
                return cut.GetPicture(cut.Commands[0]).Content.Commands.Length;
            }
            finally
            {
                limiter.Clear();
            }
        }

        static Picture CreatePage(long limit)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(CreateCommands(), limit);
            return recorder.Finish();
        }

        static Picture CreateCommands()
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < count; i++)
            {
                recorder.FillRect(new RectF64(i % 90, i % 60, i % 90 + 3, i % 60 + 3), Colors.Teal);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void InterruptedBlurBatchReleasesItsPicturesAndCanRunAgain(bool fault)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 6; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 2 });
            recorder.FillRect(RectF64.FromSize(6 + i * 14, 8, 12, 12), Colors.Blue);
        }
        var view = new Rect32(Point32.Zero, s_size);
        var shared = new CellShared(CellLimits.Default, costPerHelper: 1) { MaxHelpers = 3 };
        var renderer = new CellRenderer(CellLimits.Default, shared);
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, true, 8, default);
        using var source = new CancellationTokenSource();
        using (shared.BeginCancellation(source.Token))
        {
            shared.Begin(recorder.Content, view, view, default);
            var checks = 0;
            shared.OnCancellationCheck = () =>
            {
                // All five layers have been queued. Stop inside the batch, not while collecting the commands.
                if (renderer.Frame.PendingBlurs.Length == 5 && Interlocked.Increment(ref checks) == 6)
                {
                    if (fault)
                    {
                        throw new InvalidOperationException("Worker fault");
                    }
                    source.Cancel();
                }
            };
            void Build() => renderer.TryBuild(recorder.Content, options, view);
            if (fault)
            {
                Assert.AreEqual("Worker fault", Assert.ThrowsExactly<InvalidOperationException>(Build).Message);
            }
            else
            {
                Assert.AreEqual(source.Token, Assert.ThrowsExactly<OperationCanceledException>(Build).CancellationToken);
            }
            shared.OnCancellationCheck = null;
            renderer.Frame.Clear();
            Assert.AreEqual(0L, shared.Surfaces.UsedPixels);
            Assert.AreEqual(0, renderer.Frame.PendingBlurs.Length);
            shared.EndFrame();
        }
        shared.MaxHelpers = 1;
        shared.Begin(recorder.Content, view, view, default);
        var actual = new byte[Stride * Height];
        renderer.Draw(recorder.Content, options, view, new(Span(actual), view, BlendSpace.Linear, null));
        renderer.Frame.Clear();
        shared.EndFrame();
        var expected = new byte[actual.Length];
        var single = new BitmapRenderer { MaxThreads = 1 };
        Assert.AreEqual(default, single.Render(Span(expected), recorder));
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void InterruptedSplitGroupDropsItsPendingPlanes()
    {
        var picture = ExpensivePictures.Find("spaces")!.Create(1, s_size);
        var shared = new CellShared(CellLimits.Default);
        var frame = new CellFrame(CellLimits.Default, shared);
        var view = new Rect32(Point32.Zero, s_size);
        for (var i = 0; i < 10; i++)
        {
            using var source = new CancellationTokenSource();
            using var cancellation = shared.BeginCancellation(source.Token);
            shared.OnCancellationCheck = () =>
            {
                if (frame.PendingPlanes > 0)
                {
                    source.Cancel();
                }
            };
            shared.Begin(picture.Content, view, view, default);
            Assert.ThrowsExactly<OperationCanceledException>(() => frame.TryBuildCells(picture.Content, Matrix3x2F64.Identity, view, view, false, true, 8, default, false));
            frame.Clear();
            shared.EndFrame();
            Assert.AreEqual(0, frame.PendingPlanes);
        }
    }

    [TestMethod]
    public void InterruptedCopiesAndLevelsAreMadeAgain()
    {
        var bitmap = new WritableBitmap(new(256, 192), Format, BitmapAlpha.Straight);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_area, new ImageOptions { Filter = ImageFilter.LinearMipmap });
        var image = new PictureImage(recorder.Finish(), s_area, s_size);
        recorder.Clear();
        recorder.DrawImage(image, s_area);
        var font = new InventedFont().Add(1, new PathBuilder().AddEllipse(new(50, 0, 450, 540)).Build());
        recorder.DrawGlyphs(new GlyphSpan(font, 15, [1u], [new(20, 20)]), Colors.Blue);
        recorder.Fill(new PathBuilder().AddEllipse(new(5, 5, 10, 10)), Colors.Red);
        var pixels = new byte[Stride * Height];
        var expected = new byte[pixels.Length];
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var changed = new byte[bitmap.Stride * bitmap.Height];
        for (var stop = 1; ; stop++)
        {
            Array.Fill(changed, (byte)(100 + stop % 155));
            bitmap.Write(new Rect32(Point32.Zero, bitmap.Size), changed, bitmap.Stride);
            var left = stop;
            using var source = new CancellationTokenSource();
            renderer.OnCancellationCheck = () =>
            {
                if (--left == 0)
                {
                    source.Cancel();
                }
            };
            try
            {
                renderer.Render(Span(pixels), recorder, s_options, source.Token);
                Assert.IsFalse(source.IsCancellationRequested);
                Assert.IsGreaterThan(10, stop);
                break;
            }
            catch (OperationCanceledException error)
            {
                Assert.AreEqual(source.Token, error.CancellationToken);
            }
            renderer.OnCancellationCheck = null;
            renderer.Render(Span(pixels), recorder, s_options);
            new BitmapRenderer().Render(Span(expected), recorder, s_options);
            CollectionAssert.AreEqual(expected, pixels, $"After check {stop}");
        }
    }

    private static BitmapSpan Span(byte[] pixels) => new(s_size, Format, BitmapAlpha.Straight, pixels);

    private static Picture CreatePicture()
    {
        var recorder = new PictureRecorder();
        recorder.FillEllipse(s_area, Colors.Teal);
        var image = new PictureImage(recorder.Finish(), s_area, s_size);
        recorder.Clear();
        recorder.DrawImage(image, s_area);
        recorder.DrawImage(image, new(8, 8, 76, 48), new ImageOptions { NineSliceCenter = new RectF64(16, 16, 64, 32) });
        recorder.StrokeLine(new(5, 6), new(63, 39), new Stroke(2) { Dashes = [2, 1] }, Colors.White);
        recorder.DrawShadow(new(s_area, 5), new Shadow { Color = Colors.Black, Blur = 2 });
        using (recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(2), BackdropArea = new RoundedRectF64(s_area, 0), Opacity = 0.8 }))
        {
            recorder.FillRoundedRect(new(s_area, 2, 4, 6, 8), Colors.Teal);
        }
        using (recorder.Layer(new LayerOptions { Filter = new DropShadowFilter(new(1, 2), 1, Colors.Black) }))
        {
            recorder.FillRoundedRect(new(s_area, 5), Colors.Coral);
        }
        foreach (var name in new[] { "small rectangles", "new paths", "clips by paths", "glyphs", "tiny writable images", "tiny gain maps",
            "layers", "blend modes", "seamless layer", "planes", "spaces", "small blurs", "backdrops" })
        {
            var count = name == "small rectangles" ? 4100 : 1;
            recorder.Draw(ExpensivePictures.Find(name)!.Create(count, s_size));
        }
        recorder.Draw(ExpensivePictures.Find("small rectangles")!.Create(200, s_size), maxWork: 1_000_000);
        return recorder.Finish();
    }
}
