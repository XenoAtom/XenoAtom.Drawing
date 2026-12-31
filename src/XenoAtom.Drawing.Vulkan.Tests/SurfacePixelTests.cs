using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part5")]
public sealed class SurfacePixelTests
{
    private static readonly Size32 s_size = new(23, 12);
    private static readonly Rect32 s_all = new(Point32.Zero, s_size);
    private static readonly Rect32 s_area = new(3, 5, 14, 8);
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;
    private const BitmapFormat Bgra = BitmapFormat.Bgra8Srgb;
    private const BitmapAlpha Straight = BitmapAlpha.Straight;
    private const BitmapAlpha Opaque = BitmapAlpha.Opaque;
    private const BitmapAlpha Product = BitmapAlpha.PremultipliedEncoded;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheBytesOfEachRow_KeepTheirOrderAndLeaveTheGapAlone(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var random = new Random(0);
        foreach (var format in new[] { Rgba, Bgra })
        {
            foreach (var alpha in new[] { Straight, Opaque, Product })
            {
                var width = s_area.Width * 4;
                var source = new byte[(width + 3) * s_area.Height];
                random.NextBytes(source);
                surface.Write(s_area, format, alpha, source, width + 3);
                var stored = new Bitmap(s_area.Size, format, alpha, source, width + 3).ConvertTo(Rgba, BitmapAlpha.PremultipliedLinear);
                foreach (var (output, resultAlpha) in new[] { (Rgba, Straight), (Bgra, Straight), (Rgba, Product), (Bgra, Product) })
                {
                    using var read = surface.BeginRead(s_area, output, resultAlpha);
                    var result = new byte[(width + 7) * s_area.Height];
                    result.AsSpan().Fill(123);
                    read.CopyTo(result, width + 7);
                    Assert.IsTrue(read.IsCompleted);
                    var expected = stored.ConvertTo(output, resultAlpha);
                    for (var y = 0; y < s_area.Height; y++)
                    {
                        var row = result.AsSpan(y * (width + 7), width + 7);
                        Assert.IsTrue(row[..width].SequenceEqual(expected.GetRow(y)));
                        Assert.IsFalse(row[width..].ContainsAnyExcept((byte)123));
                    }
                }
            }
        }
        using var border = surface.BeginRead(new(0, 0, 3, s_size.Height), Rgba, Straight);
        var outside = new byte[3 * s_size.Height * 4];
        border.CopyTo(outside);
        Assert.IsFalse(outside.AsSpan().ContainsAnyExcept((byte)0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOpaqueSurface_IgnoresTheAlphaOfStraightBytes(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer, opaque: true);
        var source = new byte[s_size.Width * s_size.Height * 4];
        new Random(42).NextBytes(source);
        surface.Write(s_all, Rgba, Straight, source);
        using var read = surface.BeginRead(s_all, Bgra, Straight);
        var result = new byte[source.Length];
        read.CopyTo(result);
        for (var i = 0; i < result.Length; i += 4)
        {
            Assert.AreEqual(source[i + 2], result[i]);
            Assert.AreEqual(source[i + 1], result[i + 1]);
            Assert.AreEqual(source[i], result[i + 2]);
            Assert.AreEqual((byte)255, result[i + 3]);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AReadKeepsThePixelsOfItsCall_EvenAfterTheSurfaceIsGone(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var pixel = new Rect32(4, 6, 5, 7);
        surface.Write(pixel, Rgba, Straight, [1, 2, 3, 255]);
        using var first = surface.BeginRead(pixel, Rgba, Straight);
        if (!gpu) Assert.IsTrue(first.IsCompleted);
        using var saved = surface.Snapshot();
        surface.Write(pixel, Rgba, Straight, [45, 54, 65, 255]);
        using var second = surface.BeginRead(pixel, Rgba, Straight);
        var part = new PictureRecorder();
        part.DrawImage(saved, s_all);
        surface.Render(part);
        using var third = surface.BeginRead(pixel, Rgba, Straight);
        surface.Dispose();
        var result = new byte[4];
        second.CopyTo(result);
        CollectionAssert.AreEqual(new byte[] { 45, 54, 65, 255 }, result);
        first.CopyTo(result);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255 }, result);
        third.CopyTo(result);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255 }, result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StartingAnotherRead_DoesNotWaitForACopy(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var pixel = new Rect32(0, 0, 1, 1);
        surface.Write(pixel, Rgba, Straight, [1, 2, 3, 255]);
        using var first = surface.BeginRead(pixel, Rgba, Straight);
        var gate = GetLock(Reads((SurfaceView)surface.View)[0]);
        using var ready = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var worker = Task.Run(() =>
        {
            // Hold the lock that CopyTo keeps while it waits for the GPU.
            lock (gate)
            {
                ready.Set();
                Assert.IsTrue(go.Wait(TimeSpan.FromSeconds(5)));
                var bytes = new byte[4];
                first.CopyTo(bytes);
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255 }, bytes);
            }
            first.Dispose();
        });
        try
        {
            Assert.IsTrue(ready.Wait(TimeSpan.FromSeconds(5)));
            surface.Write(pixel, Rgba, Straight, [4, 5, 6, 255]);
            using var second = surface.BeginRead(pixel, Rgba, Straight);
            using var third = surface.BeginRead(pixel, Rgba, Straight);
            using var fourth = surface.BeginRead(pixel, Rgba, Straight); // Also evict the first buffer.
        }
        finally
        {
            go.Set();
            await worker;
        }
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = first.IsCompleted);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lock")]
        static extern ref Lock GetLock(SurfaceReadBuffer buffer);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AWorkerCopiesThePixelsOfEachFrame_WhileTheNextOnesAreDrawn(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        using var pending = new BlockingCollection<SurfaceRead>(3);
        var worker = Task.Run(() =>
        {
            var bytes = new byte[s_size.Width * s_size.Height * 4];
            var frame = 0;
            foreach (var read in pending.GetConsumingEnumerable())
            {
                using (read)
                {
                    read.CopyTo(bytes);
                    Assert.IsTrue(read.IsCompleted);
                    for (var i = 0; i < bytes.Length; i += 4)
                    {
                        Assert.AreEqual((byte)frame, bytes[i]);
                        Assert.AreEqual((byte)255, bytes[i + 3]);
                    }
                    frame++;
                }
            }
            return frame;
        });
        var recorder = new PictureRecorder();
        const int frames = 100;
        int copied;
        try
        {
            for (var i = 0; i < frames; i++)
            {
                recorder.Clear();
                recorder.FillRect(s_all, Color.FromSrgb((byte)i, 0, 0));
                Assert.IsTrue(surface.Render(recorder).IsComplete);
                var read = surface.BeginRead(s_all, Rgba, Straight);
                if (!pending.TryAdd(read, TimeSpan.FromSeconds(5)))
                {
                    read.Dispose();
                    Assert.Fail("The worker stopped taking reads.");
                }
            }
        }
        finally
        {
            pending.CompleteAdding();
            copied = await worker;
        }
        Assert.AreEqual(frames, copied);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_reads")]
    private static extern ref UnsafeList<SurfaceReadBuffer> Reads(SurfaceView view);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Trim_ReleasesSparePixelsAndKeepsSnapshotsAndReads(bool gpu)
    {
        using var device = gpu ? new TrackedDevice() : null;
        using var renderer = device is null ? null : new VulkanRenderer(device.Device);
        using var surface = Make(renderer);
        var view = (SurfaceView)surface.View;
        var bytes = new byte[s_size.Width * s_size.Height * 4];

        using var empty = surface.Snapshot();
        surface.Write(new(0, 0, 1, 1), Rgba, Straight, [255, 0, 0, 255]);
        using var first = surface.BeginRead(s_all, Rgba, Straight);
        first.CopyTo(bytes);
        var active = device?.CountAlive();
        using (surface.Snapshot())
        {
            surface.Write(new(1, 0, 2, 1), Rgba, Straight, [0, 255, 0, 255]);
        }
        using (var second = surface.BeginRead(s_all, Rgba, Straight))
        {
            second.CopyTo(bytes);
        }
        // All versions and reads here hold exactly one surface each. Only the second of each pair is idle.
        Assert.AreEqual(4 * bytes.Length, CachedBytes());
        surface.Trim();
        surface.Trim();
        Assert.AreEqual(0, CachedBytes());
        Assert.AreEqual(active, device?.CountAlive());
        first.CopyTo(bytes);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255, 0, 0, 0, 0 }, bytes[..8]);

        using var saved = surface.Snapshot();
        var part = new PictureRecorder();
        part.DrawImage(empty, s_all);
        part.FillRect(new(2, 0, 3, 1), Colors.Blue);
        Assert.IsTrue(surface.Render(part).IsComplete);
        surface.Write(new(3, 0, 4, 1), Rgba, Straight, [1, 2, 3, 255]);
        using var last = surface.BeginRead(s_all, Rgba, Straight);
        last.CopyTo(bytes);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 1, 2, 3, 255 }, bytes[..16]);
        Assert.AreEqual(2 * bytes.Length, CachedBytes());
        surface.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(surface.Trim);

        int CachedBytes() => (Spares(view).Count + Reads(view).Count) * bytes.Length;

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_spares")]
        static extern ref UnsafeList<SurfacePixels> Spares(SurfaceView view);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOldCopyOfARead_CannotDisposeTheNextOne(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var bytes = new byte[s_area.Width * s_area.Height * 4];
        var read = surface.BeginRead(s_area, Rgba, Straight);
        Assert.AreEqual(s_area.Size, read.Size);
        Assert.AreEqual(Rgba, read.Format);
        Assert.AreEqual(Straight, read.Alpha);
        var old = read;
        read.CopyTo(bytes);
        read.Dispose();
        using var next = surface.BeginRead(s_area, Rgba, Straight);
        old.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = old.IsCompleted);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = old.Size);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = old.Format);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = old.Alpha);
        Assert.ThrowsExactly<ObjectDisposedException>(() => old.CopyTo(bytes));
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = default(SurfaceRead).Size);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = default(SurfaceRead).Format);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = default(SurfaceRead).Alpha);
        Assert.ThrowsExactly<ObjectDisposedException>(() => default(SurfaceRead).CopyTo(bytes));
        next.CopyTo(bytes);
        Assert.IsTrue(next.IsCompleted);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShortRowOrAnInvalidArea_ChangesNothing(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var bytes = new byte[s_area.Width * s_area.Height * 4];
        var outside = new Rect32(-1, 0, 1, 1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.Write(outside, Rgba, Straight, bytes));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.BeginRead(default, Rgba, Straight));
        Assert.ThrowsExactly<ArgumentException>(() => surface.Write(s_area, Rgba, Straight, bytes.AsSpan(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.Write(s_area, Rgba, Straight, bytes, 2));
        Assert.ThrowsExactly<NotSupportedException>(() => surface.BeginRead(s_area, BitmapFormat.Gray8Srgb, Opaque));
        Assert.ThrowsExactly<NotSupportedException>(() => surface.BeginRead(s_area, Rgba, BitmapAlpha.PremultipliedLinear));
        Assert.ThrowsExactly<NotSupportedException>(() => surface.Write(s_area, Rgba, BitmapAlpha.PremultipliedLinear, bytes));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.BeginRead(s_area, Rgba, (BitmapAlpha)99));
        using var read = surface.BeginRead(s_area, Rgba, Straight);
        Assert.ThrowsExactly<ArgumentException>(() => read.CopyTo(bytes.AsSpan(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => read.CopyTo(bytes, 2));
        read.CopyTo(bytes);
        Assert.IsFalse(bytes.AsSpan().ContainsAnyExcept((byte)0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SeveralReads_KeepTheirRowsUntilTheyAreCopiedInReverseOrder(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var reads = new SurfaceRead[8];
        var bytes = new byte[s_size.Width * s_size.Height * 4];
        try
        {
            for (var i = 0; i < reads.Length; i++)
            {
                bytes.AsSpan().Fill((byte)(i + 1));
                surface.Write(s_all, Rgba, Opaque, bytes);
                reads[i] = surface.BeginRead(s_all, Rgba, Straight);
                // Discard another read without waiting for its copy on the GPU.
                surface.BeginRead(s_area, Rgba, Straight).Dispose();
            }
            surface.Dispose();
            for (var i = reads.Length - 1; i >= 0; i--)
            {
                reads[i].CopyTo(bytes);
                for (var j = 0; j < bytes.Length; j += 4)
                {
                    Assert.AreEqual((byte)(i + 1), bytes[j]);
                    Assert.AreEqual((byte)255, bytes[j + 3]);
                }
            }
        }
        finally
        {
            foreach (var read in reads)
            {
                read.Dispose();
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APartialWrite_KeepsTheOtherPixelsAcrossSeveralVersions(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer);
        var expected = new byte[s_size.Width * s_size.Height * 4];
        var result = new byte[expected.Length];
        for (var i = 0; i < 10; i++)
        {
            using var snapshot = surface.Snapshot();
            var pixel = new Rect32(i, i, i + 1, i + 1);
            var offset = (i * s_size.Width + i) * 4;
            expected[offset] = (byte)(100 + i);
            expected[offset + 3] = 255;
            surface.Write(pixel, Rgba, Straight, expected.AsSpan(offset, 4));
            using var read = surface.BeginRead(s_all, Rgba, Straight);
            read.CopyTo(result);
            CollectionAssert.AreEqual(expected, result);
        }
    }

    [TestMethod]
    public void AWrite_LeavesEarlierGpuCommandsTheirPixels()
    {
        using var rented = RendererPool.Rent(out var renderer);
        using var surface = Make(renderer);
        using var target = new GpuTarget(s_size.Width, s_size.Height);
        var page = new PictureRecorder();
        page.DrawImage(surface.View, s_all, new ImageOptions { Filter = ImageFilter.Nearest });
        var bytes = new byte[s_size.Width * s_size.Height * 4];
        bytes.AsSpan().Fill(255);
        surface.Write(s_all, Rgba, Opaque, bytes);
        target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, page, default));
        bytes.AsSpan().Clear();
        surface.Write(s_all, Rgba, Straight, bytes);
        using var read = surface.BeginRead(s_all, Rgba, Straight);
        read.CopyTo(bytes);
        Assert.IsFalse(bytes.AsSpan().ContainsAnyExcept((byte)0));
        Assert.IsTrue(target.Submit<Vector4>(target.Commands).All(pixel => pixel == Vector4.One));
    }

    [TestMethod]
    public void AFailedRead_CanBeTriedAgainAndTheRendererReleasesItsMemory()
    {
        using var device = new TrackedDevice();
        using var renderer = new VulkanRenderer(device.Device);
        using var surface = Make(renderer);
        var bytes = new byte[s_size.Width * s_size.Height * 4];
        using (var small = surface.BeginRead(s_area, Rgba, Straight))
        {
            small.CopyTo(bytes);
        }
        Assert.IsTrue(device.Fail(0, () => surface.BeginRead(s_all, Rgba, Straight).Dispose()));
        using var read = surface.BeginRead(s_all, Rgba, Straight);
        read.CopyTo(bytes);
        renderer.Dispose();
        Assert.AreEqual("", device.TakeAlive());
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = read.IsCompleted);
        Assert.ThrowsExactly<ObjectDisposedException>(() => read.CopyTo(bytes));
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Write(s_all, Rgba, Straight, bytes));
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.BeginRead(s_all, Rgba, Straight));
    }

    [TestMethod]
    public void AReadThatCannotFitInOneArray_ReportsItsArea()
    {
        // Check the argument without having to make a texture of four gigabytes.
        var size = new Size32(32768, 32768);
        var exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            SurfaceTransfer.Create(size, new(Point32.Zero, size), Rgba, Straight, default, BitmapAlpha.PremultipliedLinear));
        Assert.AreEqual("area", exception.ParamName);
    }

    [TestMethod]
    public void StripsInBothDirections_UseTheSameTwoTexturesAgain()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var surface = Make(renderer);
        var bytes = new byte[s_size.Width * 4];
        var horizontal = new Rect32(0, 0, s_size.Width, 1);
        var vertical = new Rect32(0, 0, 1, s_size.Height);
        for (var i = 0; i < 16; i++) ReadBoth();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 32; i++) ReadBoth();
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        void ReadBoth()
        {
            using (var read = surface.BeginRead(horizontal, Rgba, Straight))
            {
                read.CopyTo(bytes);
            }
            using (var read = surface.BeginRead(vertical, Rgba, Straight))
            {
                read.CopyTo(bytes);
            }
        }
    }

    [TestMethod]
    [DataRow(false, BlendSpace.Linear, false)]
    [DataRow(true, BlendSpace.Linear, false)]
    [DataRow(false, BlendSpace.EncodedSrgb, false)]
    [DataRow(true, BlendSpace.EncodedSrgb, false)]
    [DataRow(false, BlendSpace.EncodedDisplayP3, false)]
    [DataRow(true, BlendSpace.EncodedDisplayP3, false)]
    [DataRow(false, BlendSpace.Linear, true)]
    [DataRow(true, BlendSpace.Linear, true)]
    [DataRow(false, BlendSpace.EncodedSrgb, true)]
    [DataRow(true, BlendSpace.EncodedSrgb, true)]
    [DataRow(false, BlendSpace.EncodedDisplayP3, true)]
    [DataRow(true, BlendSpace.EncodedDisplayP3, true)]
    public void AFrameWithAWriteADrawAndARead_AllocatesNothingAfterWarmup(bool gpu, BlendSpace space, bool isFloat16)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Make(renderer, space: space, isFloat16: isFloat16);
        var transferFormat = isFloat16 ? BitmapFormat.RgbaF16Linear : space == BlendSpace.EncodedDisplayP3 ? BitmapFormat.Rgba8DisplayP3 : Rgba;
        var writeFormat = isFloat16 ? BitmapFormat.RgbaF16Linear : space == BlendSpace.EncodedDisplayP3 ? BitmapFormat.Rgba8DisplayP3 : Bgra;
        var bytes = new byte[s_area.Width * s_area.Height * transferFormat.BytesPerPixel];
        var part = new PictureRecorder();
        part.FillRect(s_area, Colors.Blue.WithAlpha(0.5));
        var page = new PictureRecorder();
        page.DrawImage(surface.View, s_all);
        using var window = Make(renderer, space: space, isFloat16: isFloat16);
        var allocated = XenoAtom.Drawing.Testing.AllocatedBytes.Count(
            () => { for (var i = 0; i < 16; i++) Draw(); },
            () => { for (var i = 0; i < 32; i++) Draw(); });
        Assert.AreEqual(0L, allocated);

        void Draw()
        {
            surface.Write(s_area, writeFormat, Straight, bytes);
            surface.Render(part);
            window.Render(page);
            using var read = window.BeginRead(s_area, transferFormat, Straight);
            read.CopyTo(bytes);
        }
    }

    private static DrawingSurface Make(VulkanRenderer? renderer, bool opaque = false, BlendSpace space = BlendSpace.Linear, bool isFloat16 = false)
    {
        var options = new SurfaceOptions { IsOpaque = opaque, BlendSpace = space, IsFloat16 = isFloat16 };
        return renderer is null ? new BitmapRenderer().CreateSurface(s_size, options) : renderer.CreateSurface(s_size, options);
    }
}
