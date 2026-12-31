// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests reading <see cref="WritableBitmap"/> pixels directly under read locks in <see cref="BitmapRenderer"/>.</summary>
[TestClass]
public sealed class DirectWritableBitmapTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void DirectRead_ProducesExactSameBytesAsCopy_AcrossAllDrawKinds(int maxThreads)
    {
        var first = CreatePatternBitmap(new Size32(96, 64), seed: 1, BitmapAlpha.Opaque);
        var second = CreatePatternBitmap(new Size32(48, 48), seed: 2, BitmapAlpha.Straight);
        var slot = new ImageSlot(second.Size);
        slot.SetContent(second);

        var nestedRecorder = new PictureRecorder();
        nestedRecorder.DrawImage(first, new RectF64(10, 10, 106, 74), new ImageOptions { Filter = ImageFilter.Nearest });
        nestedRecorder.DrawImage(first, new RectF64(20, 80, 68, 112), new ImageOptions { Filter = ImageFilter.LinearMipmap }); // scaled down
        var nested = nestedRecorder.Finish();

        var pictureImageSource = new PictureRecorder();
        pictureImageSource.DrawImage(first, new RectF64(0, 0, 48, 32));
        var pictureImage = new PictureImage(pictureImageSource.Finish(), new RectF64(0, 0, 48, 32), new Size32(48, 32));

        var recorder = new PictureRecorder();
        recorder.DrawImage(first, new RectF64(0, 0, 96, 64), new ImageOptions { Filter = ImageFilter.Nearest });
        recorder.Draw(nested);
        recorder.DrawImage(slot, new RectF64(110, 12, 158, 60));
        recorder.FillRect(new RectF64(110, 76, 174, 124), new ImagePattern(second) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        recorder.DrawImage(pictureImage, new RectF64(180, 10, 228, 42));
        var picture = recorder.Finish();

        var targetSize = new Size32(240, 140);
        var copyPixels = new byte[targetSize.Width * targetSize.Height * 4];
        var directPixels = new byte[targetSize.Width * targetSize.Height * 4];
        var copyRenderer = new BitmapRenderer { MaxThreads = maxThreads, CollectsStatistics = true };
        var directRenderer = new BitmapRenderer { MaxThreads = maxThreads, ReadsWritableBitmapsDirectly = true, CollectsStatistics = true };
        var options = new RenderOptions { Background = Drawing.Colors.White };

        copyRenderer.Render(new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, copyPixels), picture, options);
        directRenderer.Render(new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, directPixels), picture, options);
        CollectionAssert.AreEqual(copyPixels, directPixels);

        // Modify a small rectangle in first and re-render both: still identical byte-for-byte.
        using (var writer = first.LockWrite(new Rect32(8, 8, 24, 24)))
        {
            for (var y = 0; y < writer.Area.Height; y++)
            {
                writer.GetRow(y).Fill(0xAB);
            }
        }
        copyRenderer.Render(new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, copyPixels), picture, options);
        directRenderer.Render(new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, directPixels), picture, options);
        CollectionAssert.AreEqual(copyPixels, directPixels);

        // Also compare rendering into WritableBitmap targets.
        var copyTarget = new WritableBitmap(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var directTarget = new WritableBitmap(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        copyRenderer.Render(copyTarget, picture, options);
        directRenderer.Render(directTarget, picture, options);
        CollectionAssert.AreEqual(copyTarget.ToBitmap().Pixels.ToArray(), directTarget.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    public void ImageCacheStatistics_ReportsZeroAtNativeSize_AndOnlyReducedLevelsWhenScaledDown()
    {
        var source = CreatePatternBitmap(new Size32(256, 256), seed: 7, BitmapAlpha.Opaque);
        var targetSize = new Size32(256, 256);
        var targetBytes = new byte[targetSize.Width * targetSize.Height * 4];
        var target = new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes);
        var options = new RenderOptions { Background = Drawing.Colors.Black };

        var nativeRecorder = new PictureRecorder();
        nativeRecorder.DrawImage(source, new RectF64(0, 0, 256, 256), new ImageOptions { Filter = ImageFilter.Nearest });
        var nativePicture = nativeRecorder.Finish();

        var copyRenderer = new BitmapRenderer { CollectsStatistics = true };
        copyRenderer.Render(target, nativePicture, options);
        var copyStats = copyRenderer.LastStatistics!.Value;
        Assert.AreEqual(256L * 256 * 4, copyStats.ImageCache.Bytes);
        Assert.AreEqual(1, copyStats.ImageCache.Entries);

        var directRenderer = new BitmapRenderer { ReadsWritableBitmapsDirectly = true, CollectsStatistics = true };
        directRenderer.Render(target, nativePicture, options);
        var directNativeStats = directRenderer.LastStatistics!.Value;
        Assert.AreEqual(0L, directNativeStats.ImageCache.Bytes);
        Assert.AreEqual(0, directNativeStats.ImageCache.Entries);

        // Even with LinearMipmap at 1:1, no reduced levels are created.
        var mipNativeRecorder = new PictureRecorder();
        mipNativeRecorder.DrawImage(source, new RectF64(0, 0, 256, 256), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        directRenderer.Render(target, mipNativeRecorder.Finish(), options);
        Assert.AreEqual(0L, directRenderer.LastStatistics!.Value.ImageCache.Bytes);
        Assert.AreEqual(0, directRenderer.LastStatistics!.Value.ImageCache.Entries);

        // Now draw scaled down (0.5x -> level 1 = 128 x 128 x 4 bytes, level 0 is NOT counted).
        var smallRecorder = new PictureRecorder();
        smallRecorder.DrawImage(source, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        var smallPicture = smallRecorder.Finish();
        directRenderer.Render(target, smallPicture, options);
        var scaledStats = directRenderer.LastStatistics!.Value;
        Assert.IsGreaterThan(0L, scaledStats.ImageCache.Bytes);
        Assert.IsLessThan(256L * 256 * 4, scaledStats.ImageCache.Bytes);
        Assert.AreEqual(1, scaledStats.ImageCache.Entries);

        // Compare pixels against copy renderer for scaled draw too.
        var expectedSmall = new byte[targetBytes.Length];
        copyRenderer.Render(new BitmapSpan(targetSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, expectedSmall), smallPicture, options);
        CollectionAssert.AreEqual(expectedSmall, targetBytes);

        // Trim preserves ReadsWritableBitmapsDirectly and drops the reduced levels.
        directRenderer.Trim();
        Assert.IsTrue(directRenderer.ReadsWritableBitmapsDirectly);
        directRenderer.Render(target, nativePicture, options);
        Assert.AreEqual(0L, directRenderer.LastStatistics!.Value.ImageCache.Bytes);
        Assert.AreEqual(0, directRenderer.LastStatistics!.Value.ImageCache.Entries);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(0L)]
    public void DirectRead_AllocatesNothingInSteadyState(long? imageBudget)
    {
        var source = CreatePatternBitmap(new Size32(128, 128), seed: 11, BitmapAlpha.Opaque);
        var targetBytes = new byte[128 * 128 * 4];
        var recorder = new PictureRecorder();
        recorder.DrawImage(source, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        var picture = recorder.Finish();
        var options = new RenderOptions { Background = Drawing.Colors.Black };
        var renderer = new BitmapRenderer(new CacheBudgets { Images = imageBudget }) { MaxThreads = 1, ReadsWritableBitmapsDirectly = true, CollectsStatistics = true };
        var step = 0;

        void DrawOne()
        {
            using (var writer = source.LockWrite(new Rect32(0, 0, 16, 16)))
            {
                writer.GetRow(0)[0] = (byte)(++step);
            }
            renderer.Render(new BitmapSpan(new Size32(128, 128), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes), picture, options);
        }

        var allocated = 0L;
        Assert.IsTrue(SpinWait.SpinUntil(() => (allocated = AllocatedBytes.Count(DrawOne, DrawOne)) == 0, TimeSpan.FromSeconds(30)), $"{allocated} bytes");
        Assert.AreEqual(0L, renderer.LastStatistics!.Value.ImageCache.Bytes);
        Assert.AreEqual(0, renderer.LastStatistics!.Value.ImageCache.Entries);
    }

    [TestMethod]
    public void SelfReferencingPicture_FallsBackToCopyForTarget_AndMatchesDefaultPixels()
    {
        var targetDirect = CreatePatternBitmap(new Size32(64, 64), seed: 3, BitmapAlpha.Opaque);
        var targetCopy = new WritableBitmap(targetDirect.ToBitmap());
        var other = CreatePatternBitmap(new Size32(32, 32), seed: 4, BitmapAlpha.Opaque);

        var recorderDirect = new PictureRecorder();
        recorderDirect.DrawImage(targetDirect, new RectF64(4, 4, 68, 68)); // self-reference
        recorderDirect.DrawImage(other, new RectF64(0, 0, 32, 32)); // direct read

        var recorderCopy = new PictureRecorder();
        recorderCopy.DrawImage(targetCopy, new RectF64(4, 4, 68, 68));
        recorderCopy.DrawImage(other, new RectF64(0, 0, 32, 32));

        var copyRenderer = new BitmapRenderer { MaxThreads = 1 };
        var directRenderer = new BitmapRenderer { MaxThreads = 1, ReadsWritableBitmapsDirectly = true, CollectsStatistics = true };
        var options = new RenderOptions { Background = Drawing.Colors.White };

        copyRenderer.Render(targetCopy, recorderCopy, options);
        directRenderer.Render(targetDirect, recorderDirect, options);

        CollectionAssert.AreEqual(targetCopy.ToBitmap().Pixels.ToArray(), targetDirect.ToBitmap().Pixels.ToArray());
        // Only targetDirect was copied; other was read directly without a copy.
        Assert.AreEqual(64L * 64 * 4, directRenderer.LastStatistics!.Value.ImageCache.Bytes);
        Assert.AreEqual(1, directRenderer.LastStatistics!.Value.ImageCache.Entries);

        // Also test targetDirect referenced through an ImageSlot.
        var slot = new ImageSlot(targetDirect.Size);
        slot.SetContent(targetDirect);
        var slotRecorder = new PictureRecorder();
        slotRecorder.DrawImage(slot, new RectF64(2, 2, 66, 66));
        directRenderer.Render(targetDirect, slotRecorder, options);

        // Also test DrawingSurface drawing another WritableBitmap and its own snapshot.
        using var surface = directRenderer.CreateSurface(new Size32(32, 32));
        var init = new PictureRecorder();
        init.DrawImage(other, new RectF64(0, 0, 32, 32));
        surface.Render(init);

        using var snapshot = surface.Snapshot();
        var selfSurface = new PictureRecorder();
        selfSurface.DrawImage(snapshot, new RectF64(8, 8, 40, 40));
        surface.Render(selfSurface);
        var surfacePixels = new byte[32 * 32 * 4];
        using (var read = surface.BeginRead(new Rect32(0, 0, 32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight))
        {
            read.CopyTo(surfacePixels, 32 * 4);
        }
        Assert.IsTrue(surfacePixels.Any(static b => b != 0));
    }

    [TestMethod]
    public void WriterOnAnotherThread_WaitsUntilFrameFinishes_WithoutTearing()
    {
        var source = new WritableBitmap(new Size32(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        FillSolid(source, 0x11, 0x22, 0x33);

        var recorder = new PictureRecorder();
        recorder.DrawImage(source, new RectF64(0, 0, 256, 256), new ImageOptions { Filter = ImageFilter.Nearest });
        var picture = recorder.Finish();

        var stop = false;
        Exception? writerFailure = null;
        var writes = 0;
        var writerThread = new Thread(() =>
        {
            try
            {
                byte value = 0x20;
                while (!Volatile.Read(ref stop))
                {
                    value = value == 0x20 ? (byte)0xD0 : (byte)0x20;
                    FillSolid(source, value, (byte)(value + 1), (byte)(value + 2));
                    Interlocked.Increment(ref writes);
                }
            }
            catch (Exception ex)
            {
                writerFailure = ex;
            }
        });
        writerThread.Start();

        try
        {
            var renderer = new BitmapRenderer { MaxThreads = 4, ReadsWritableBitmapsDirectly = true };
            var targetBytes = new byte[256 * 256 * 4];
            var target = new BitmapSpan(new Size32(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes);
            var options = new RenderOptions { Background = Drawing.Colors.Black };

            for (var frame = 0; frame < 60; frame++)
            {
                renderer.Render(target, picture, options);
                // Every pixel in the rendered frame must match the very first pixel (no tearing!).
                byte r = targetBytes[0], g = targetBytes[1], b = targetBytes[2], a = targetBytes[3];
                for (var i = 4; i < targetBytes.Length; i += 4)
                {
                    if (targetBytes[i] != r || targetBytes[i + 1] != g || targetBytes[i + 2] != b || targetBytes[i + 3] != a)
                    {
                        Assert.Fail($"Frame {frame} tore at pixel {i / 4}: expected ({r},{g},{b},{a}), got ({targetBytes[i]},{targetBytes[i + 1]},{targetBytes[i + 2]},{targetBytes[i + 3]}).");
                    }
                }
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            writerThread.Join(TimeSpan.FromSeconds(10));
        }

        Assert.IsNull(writerFailure, writerFailure?.ToString());
        Assert.IsGreaterThan(0, writes);
    }

    [TestMethod]
    public void TwoRenderersWithOppositeBitmapOrders_NeverDeadlock()
    {
        var a = CreatePatternBitmap(new Size32(128, 128), seed: 10, BitmapAlpha.Opaque);
        var b = CreatePatternBitmap(new Size32(128, 128), seed: 20, BitmapAlpha.Opaque);

        // Case 1: BitmapSpan targets, pictures reference [A, B] vs [B, A].
        var picAB = new PictureRecorder();
        picAB.DrawImage(a, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        picAB.DrawImage(b, new RectF64(64, 0, 192, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        var pAB = picAB.Finish();

        var picBA = new PictureRecorder();
        picBA.DrawImage(b, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        picBA.DrawImage(a, new RectF64(64, 0, 192, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        var pBA = picBA.Finish();

        // Case 2: WritableBitmap targets drawing into each other: Render(A, pic(B)) vs Render(B, pic(A))!
        var picOnlyA = new PictureRecorder();
        picOnlyA.DrawImage(a, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        var pOnlyA = picOnlyA.Finish();

        var picOnlyB = new PictureRecorder();
        picOnlyB.DrawImage(b, new RectF64(0, 0, 128, 128), new ImageOptions { Filter = ImageFilter.Nearest });
        var pOnlyB = picOnlyB.Finish();

        Exception? error1 = null, error2 = null;
        using var start = new ManualResetEventSlim(false);

        var t1 = new Thread(() =>
        {
            try
            {
                var renderer = new BitmapRenderer { MaxThreads = 2, ReadsWritableBitmapsDirectly = true };
                var spanBytes = new byte[192 * 128 * 4];
                var span = new BitmapSpan(new Size32(192, 128), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, spanBytes);
                var options = new RenderOptions { Background = Drawing.Colors.Black };
                start.Wait();
                for (var i = 0; i < 80; i++)
                {
                    renderer.Render(span, pAB, options);
                    renderer.Render(a, pOnlyB, options);
                }
            }
            catch (Exception ex)
            {
                error1 = ex;
            }
        });

        var t2 = new Thread(() =>
        {
            try
            {
                var renderer = new BitmapRenderer { MaxThreads = 2, ReadsWritableBitmapsDirectly = true };
                var spanBytes = new byte[192 * 128 * 4];
                var span = new BitmapSpan(new Size32(192, 128), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, spanBytes);
                var options = new RenderOptions { Background = Drawing.Colors.Black };
                start.Wait();
                for (var i = 0; i < 80; i++)
                {
                    renderer.Render(span, pBA, options);
                    renderer.Render(b, pOnlyA, options);
                }
            }
            catch (Exception ex)
            {
                error2 = ex;
            }
        });

        t1.Start();
        t2.Start();
        start.Set();

        Assert.IsTrue(t1.Join(TimeSpan.FromSeconds(20)), "Thread 1 deadlocked.");
        Assert.IsTrue(t2.Join(TimeSpan.FromSeconds(20)), "Thread 2 deadlocked.");
        Assert.IsNull(error1, error1?.ToString());
        Assert.IsNull(error2, error2?.ToString());
    }

    [TestMethod]
    public void CanceledFrameAndExceptions_AlwaysReleaseEveryLock()
    {
        var a = CreatePatternBitmap(new Size32(64, 64), seed: 1, BitmapAlpha.Opaque);
        var b = CreatePatternBitmap(new Size32(64, 64), seed: 2, BitmapAlpha.Opaque);
        var target = new WritableBitmap(new Size32(128, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

        var recorder = new PictureRecorder();
        recorder.DrawImage(a, new RectF64(0, 0, 64, 64));
        recorder.DrawImage(b, new RectF64(64, 0, 128, 64));
        var picture = recorder.Finish();
        var options = new RenderOptions { Background = Drawing.Colors.White };

        // 1. Cancel at every successive cancellation check point.
        var renderer = new BitmapRenderer { MaxThreads = 1, ReadsWritableBitmapsDirectly = true };
        for (var cancelAt = 0; cancelAt < 25; cancelAt++)
        {
            using var cts = new CancellationTokenSource();
            var checks = 0;
            renderer.OnCancellationCheck = () =>
            {
                if (checks++ == cancelAt)
                {
                    cts.Cancel();
                }
            };
            try
            {
                renderer.Render(target, picture, options, cts.Token);
                break; // Reached completion before cancelAt checks.
            }
            catch (OperationCanceledException)
            {
                // Every lock must be released now.
                using var wa = a.LockWrite(new Rect32(0, 0, 1, 1));
                using var wb = b.LockWrite(new Rect32(0, 0, 1, 1));
                using var wt = target.LockWrite(new Rect32(0, 0, 1, 1));
            }
        }
        renderer.OnCancellationCheck = null;

        // 2. Exception thrown mid-frame (broken glyph source).
        var brokenRecorder = new PictureRecorder();
        brokenRecorder.DrawImage(a, new RectF64(0, 0, 64, 64));
        brokenRecorder.DrawImage(b, new RectF64(64, 0, 128, 64));
        brokenRecorder.DrawGlyphs(new GlyphRun(new ThrowingGlyphSource(), 32, [1], [new(10, 40)]), Drawing.Colors.Black);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target, brokenRecorder.Finish(), options));
        {
            using var wa = a.LockWrite(new Rect32(0, 0, 1, 1));
            using var wb = b.LockWrite(new Rect32(0, 0, 1, 1));
            using var wt = target.LockWrite(new Rect32(0, 0, 1, 1));
        }

        // 3. Re-entrant lock exception: caller already holds lock on b (second in Id order), so a and target must be released on failure!
        using (var heldB = b.LockRead())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target, picture, options));
        }
        {
            using var wa = a.LockWrite(new Rect32(0, 0, 1, 1));
            using var wb = b.LockWrite(new Rect32(0, 0, 1, 1));
            using var wt = target.LockWrite(new Rect32(0, 0, 1, 1));
        }

        // 4. Renderer still draws cleanly afterward.
        renderer.Render(target, picture, options);
    }

    [TestMethod]
    public void SwitchingModeBetweenFrames_UpdatesCacheAndPixels()
    {
        var source = CreatePatternBitmap(new Size32(64, 64), seed: 9, BitmapAlpha.Opaque);
        var targetBytes = new byte[64 * 64 * 4];
        var target = new BitmapSpan(new Size32(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes);
        var recorder = new PictureRecorder();
        recorder.DrawImage(source, new RectF64(0, 0, 64, 64), new ImageOptions { Filter = ImageFilter.Nearest });
        var picture = recorder.Finish();
        var options = new RenderOptions { Background = Drawing.Colors.Black };

        var renderer = new BitmapRenderer { CollectsStatistics = true };
        renderer.Render(target, picture, options);
        Assert.AreEqual(64L * 64 * 4, renderer.LastStatistics!.Value.ImageCache.Bytes);
        var expected = targetBytes.ToArray();

        renderer.ReadsWritableBitmapsDirectly = true;
        renderer.Render(target, picture, options);
        Assert.AreEqual(0L, renderer.LastStatistics!.Value.ImageCache.Bytes);
        Assert.AreEqual(1, renderer.LastStatistics!.Value.ImageCache.Evicted);
        CollectionAssert.AreEqual(expected, targetBytes);

        renderer.ReadsWritableBitmapsDirectly = false;
        renderer.Render(target, picture, options);
        Assert.AreEqual(64L * 64 * 4, renderer.LastStatistics!.Value.ImageCache.Bytes);
        CollectionAssert.AreEqual(expected, targetBytes);
    }

    [TestMethod]
    public void ReentrantTrimOrRender_ThrowsAndReleasesAllLocks()
    {
        var source = CreatePatternBitmap(new Size32(32, 32), seed: 12, BitmapAlpha.Opaque);
        var target = new WritableBitmap(new Size32(32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var renderer = new BitmapRenderer { MaxThreads = 1, ReadsWritableBitmapsDirectly = true };
        var simple = new PictureRecorder();
        simple.FillRect(new RectF64(0, 0, 8, 8), Drawing.Colors.Red);
        var simplePicture = simple.Finish();

        foreach (var mode in new[] { "trim", "render", "toggle" })
        {
            var glyphSource = new CallbackGlyphSource(() =>
            {
                switch (mode)
                {
                    case "trim":
                        renderer.Trim();
                        break;
                    case "render":
                        renderer.Render(target, simplePicture);
                        break;
                    case "toggle":
                        renderer.ReadsWritableBitmapsDirectly = false;
                        break;
                }
            });
            var run = new GlyphRun(glyphSource, 16, [1], [new PointF64(4, 20)]);
            var recorder = new PictureRecorder();
            recorder.DrawImage(source, new RectF64(0, 0, 32, 32), new ImageOptions { Filter = ImageFilter.Nearest });
            recorder.DrawGlyphs(run, Drawing.Colors.White);
            var picture = recorder.Finish();

            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target, picture));

            // Neither source nor target lock may be leaked on this thread or any other.
            using (source.LockWrite()) { }
            using (target.LockWrite()) { }
        }
    }

    [TestMethod]
    public void FailedModeTransition_DoesNotOvercountEvicted()
    {
        var source = CreatePatternBitmap(new Size32(32, 32), seed: 13, BitmapAlpha.Opaque);
        var targetBytes = new byte[16 * 16 * 4];
        var target = new BitmapSpan(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes);
        var recorder = new PictureRecorder();
        recorder.DrawImage(source, new RectF64(0, 0, 16, 16));
        var picture = recorder.Finish();

        var renderer = new BitmapRenderer { MaxThreads = 1, CollectsStatistics = true, ReadsWritableBitmapsDirectly = true };
        renderer.Render(target, picture, new RenderOptions { Background = Drawing.Colors.Black });
        var evictedBefore = renderer.LastStatistics!.Value.ImageCache.Evicted;

        // Switch back to copy mode while holding the bitmap's lock on this thread -> UpdateCopied throws.
        renderer.ReadsWritableBitmapsDirectly = false;
        using (source.LockWrite())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                renderer.Render(new BitmapSpan(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, targetBytes), picture, new RenderOptions { Background = Drawing.Colors.Black }));
        }

        // Now render again in direct mode; the cached direct entry should not have been falsely counted as evicted.
        renderer.ReadsWritableBitmapsDirectly = true;
        renderer.Render(target, picture, new RenderOptions { Background = Drawing.Colors.Black });
        Assert.AreEqual(evictedBefore, renderer.LastStatistics!.Value.ImageCache.Evicted);
    }

    private sealed class CallbackGlyphSource(Action callback) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -0.8, 0.7, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            callback();
            return false;
        }
    }

    private static WritableBitmap CreatePatternBitmap(Size32 size, int seed, BitmapAlpha alpha)
    {
        var bitmap = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, alpha);
        var random = new Random(seed);
        using var writer = bitmap.LockWrite();
        for (var y = 0; y < size.Height; y++)
        {
            var row = writer.GetRow(y);
            random.NextBytes(row);
            if (alpha == BitmapAlpha.Opaque)
            {
                for (var x = 3; x < row.Length; x += 4)
                {
                    row[x] = 255;
                }
            }
        }
        return bitmap;
    }

    private static void FillSolid(WritableBitmap bitmap, byte r, byte g, byte b)
    {
        using var writer = bitmap.LockWrite();
        for (var y = 0; y < bitmap.Height; y++)
        {
            var row = writer.GetRow(y);
            for (var x = 0; x < row.Length; x += 4)
            {
                row[x] = r;
                row[x + 1] = g;
                row[x + 2] = b;
                row[x + 3] = 255;
            }
        }
    }

    private sealed class ThrowingGlyphSource : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -0.8, 0.7, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => throw new InvalidOperationException("Boom");
    }
}
