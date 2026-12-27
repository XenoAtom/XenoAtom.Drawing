using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Processes.Tests;

[TestClass]
public sealed class FrameTests
{
    private readonly ArrayBufferWriter<byte> _buffer = new();

    private readonly PictureWriter _writer = new();

    private readonly PictureLoader _loader = new();

    private Picture Send(Picture picture)
    {
        _buffer.ResetWrittenCount();
        _writer.Write(picture, _buffer);
        if (!_loader.TryLoad(_buffer.WrittenSpan, out var result, out var error))
        {
            throw new InvalidDataException(error);
        }
        return result;
    }

    private static Picture Show(ImageSource image)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, 16, 16));
        return recorder.Finish();
    }

    private static ImageSource FirstImage(Picture picture)
    {
        var r = picture.Read();
        Assert.IsTrue(r.MoveNext());
        return r.Image;
    }

    [TestMethod]
    public void StillFrameKeepsTheRootWithoutAllocations()
    {
        var recorder = new PictureRecorder();
        using (recorder.Mark(123))
        {
            recorder.FillRect(new(0, 0, 16, 16), Colors.Red);
        }
        var original = recorder.Finish();
        var copy = Send(original);
        var r = copy.Read();
        Assert.IsTrue(r.MoveNext());
        Assert.AreEqual(123, r.MarkId);
        Assert.IsTrue(r.MoveNext());
        Assert.AreEqual(Colors.Red, r.Paint.Color);
        Assert.IsTrue(r.MoveNext());
        Assert.AreEqual(PictureItemKind.EndMark, r.Kind);
        for (var i = 0; i < 10; i++)
        {
            Assert.AreSame(copy, Send(original));
        }
        Assert.AreEqual(29, _buffer.WrittenCount);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            if (Send(original) != copy)
            {
                Assert.Fail();
            }
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void DeepScopesUseAnExplicitStack()
    {
        var recorder = new PictureRecorder();
        var scopes = new RecordingScope[10_000];
        for (var i = 0; i < scopes.Length; i++)
        {
            scopes[i] = recorder.Clip(new RectF64(0, 0, 12_000 - i, 12_000 - i));
        }
        recorder.FillRect(new(0, 0, 10, 10), Colors.Teal);
        for (var i = scopes.Length - 1; i >= 0; i--)
        {
            scopes[i].Dispose();
        }
        var original = recorder.Finish();
        var copy = Send(original);
        Assert.IsTrue(original.ToBitmap(new(12, 12)).Pixels.SequenceEqual(copy.ToBitmap(new(12, 12)).Pixels));
    }

    [TestMethod]
    public void LimitsOfNestedPicturesMakeTheTrip()
    {
        const long limit = 0x0102030405060708;
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 16, 16), Colors.Red);
        var child = recorder.Finish();
        var move = Matrix3x2F64.CreateTranslation(3, 4);
        recorder.Draw(child, limit, move);
        recorder.Draw(child, move);
        var original = recorder.Finish();
        var r = Send(original).Read();
        Assert.IsTrue(r.MoveNext());
        Assert.AreEqual((limit, move), (r.MaxWork, r.Transform));
        var copyOfChild = r.Picture;
        Assert.IsTrue(r.MoveNext());
        Assert.IsNull(r.MaxWork);
        Assert.AreSame(copyOfChild, r.Picture);

        // A limit that no recorder takes
        _buffer.ResetWrittenCount();
        new PictureWriter().Write(original, _buffer);
        var bytes = _buffer.WrittenSpan.ToArray();
        var place = bytes.AsSpan().IndexOf(MemoryMarshal.AsBytes<long>([limit]));
        foreach (var value in (long[])[0, -1, long.MinValue])
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(place), value);
            Assert.IsFalse(new PictureLoader().TryLoad(bytes, out _, out _), $"{value}");
        }
    }

    [TestMethod]
    public void HdrAtTwoHeadrooms()
    {
        Half[] pixels = [(Half)4, (Half)2, (Half)1, (Half)1];
        var hdr = new Bitmap(new(1, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, MemoryMarshal.AsBytes(pixels.AsSpan()))
        {
            PeakLuminance = 1000,
        };
        var recorder = new PictureRecorder();
        recorder.DrawImage(hdr, new(0, 0, 4, 4), new ImageOptions { MaxHeadroom = 2 });
        recorder.FillRect(new(4, 0, 8, 4), new ImagePattern(hdr) { MaxHeadroom = 3 });
        var original = recorder.Finish();
        var copy = Send(original);
        var reader = copy.Read();
        Assert.IsTrue(reader.MoveNext());
        var bitmap = (Bitmap)reader.Image;
        Assert.AreEqual(1000d, bitmap.PeakLuminance);
        Assert.AreEqual(2d, reader.ImageOptions.MaxHeadroom);
        Assert.IsTrue(reader.MoveNext());
        var pattern = reader.Paint.Source as ImagePattern;
        Assert.IsNotNull(pattern);
        Assert.AreSame(bitmap, pattern.Image);
        Assert.AreEqual(3d, pattern.MaxHeadroom);

        var copiedLive = (WritableBitmap)FirstImage(Send(Show(new WritableBitmap(hdr))));
        Assert.AreEqual(1000d, copiedLive.PeakLuminance);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var low = Draw(original, 1);
        var high = Draw(original, 4);
        Assert.IsFalse(low.Pixels.SequenceEqual(high.Pixels));
        Assert.IsTrue(low.Pixels.SequenceEqual(Draw(copy, 1).Pixels));
        Assert.IsTrue(high.Pixels.SequenceEqual(Draw(copy, 4).Pixels));

        Bitmap Draw(Picture picture, double headroom)
        {
            renderer.Render(target, picture, new() { Output = new() { Curve = OutputCurve.Linear, Headroom = headroom } });
            return target.ToBitmap();
        }
    }

    [TestMethod]
    public void AllBitmapFormatsAndAlphaKinds()
    {
        var random = new Random(12);
        foreach (var format in Enum.GetValues<BitmapFormat>())
        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            if (!format.HasAlpha && alpha != BitmapAlpha.Opaque)
            {
                continue;
            }
            var bytes = new byte[16 * format.BytesPerPixel];
            random.NextBytes(bytes);
            var original = new Bitmap(new(4, 4), format, alpha, bytes);
            var copy = (Bitmap)FirstImage(Send(Show(original)));
            Assert.AreEqual((format, alpha), (copy.Format, copy.Alpha));
            Assert.IsTrue(original.Pixels.SequenceEqual(copy.Pixels));
            Assert.AreSame(copy, FirstImage(Send(Show(original))));
        }
    }

    [TestMethod]
    public void SlotCyclesAndChangesToARegion()
    {
        var slot = new ImageSlot(new(16, 16));
        var picture = Show(slot);
        var copy = Send(picture);
        var remote = (ImageSlot)FirstImage(copy);
        slot.SetContent(new PictureImage(picture, new(0, 0, 16, 16), slot.Size));
        Assert.AreSame(copy, Send(picture));
        Assert.AreSame(copy, (remote.GetContent(out _) as PictureImage)?.Picture);
        slot.SetContent(slot);
        Send(picture);
        Assert.AreSame(remote, remote.GetContent(out _));

        var bitmap = new WritableBitmap(new(128, 128), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var area = new Rect32(1, 2, 4, 5);
        slot.SetContent(bitmap, area);
        Assert.AreSame(copy, Send(picture));
        var loaded = (WritableBitmap?)remote.GetContent(out var valid);
        Assert.IsNotNull(loaded);
        Assert.AreEqual(area, valid);
        using (var write = bitmap.LockWrite(area))
        {
            write.GetRow(1).Fill(72);
        }
        Send(picture);
        Assert.AreEqual(29 + 1 + 4 + 16 + 3 * 3 * 4, _buffer.WrittenCount);
        Assert.AreSame(loaded, remote.GetContent(out _));
        Assert.IsTrue(bitmap.ToBitmap().Pixels.SequenceEqual(loaded.ToBitmap().Pixels));
        Send(picture);
        Assert.AreEqual(29, _buffer.WrittenCount);
        slot.SetContent(null);
        Send(picture);
        Assert.IsNull(remote.GetContent(out _));
    }

    [TestMethod]
    public void ReturnBeforeAndAfterExpiry()
    {
        var image = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [123]);
        var photo = Show(image);
        var first = Send(photo);
        for (var i = 0; i < 10; i++)
        {
            Send(Picture.Empty);
        }
        Assert.AreSame(first, Send(photo));
        Assert.AreEqual(29, _buffer.WrittenCount);
        for (var i = 0; i < 120; i++)
        {
            Send(Picture.Empty);
        }
        Assert.AreSame(first, Send(photo));
        for (var i = 0; i < 121; i++)
        {
            Send(Picture.Empty);
        }
        var again = Send(photo);
        Assert.AreNotSame(first, again);
        Assert.AreNotSame(FirstImage(first), FirstImage(again));
        Assert.IsTrue(_buffer.WrittenCount > 29);
    }

    [TestMethod]
    public void NewerImagesDisplaceAnOlderOne()
    {
        var photo = Show(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [123]));
        var original = FirstImage(Send(photo));
        for (var i = 0; i < 65; i++)
        {
            Send(Show(new WritableBitmap(new(512, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)));
        }
        Send(Picture.Empty);
        Assert.AreNotSame(original, FirstImage(Send(photo)));
    }

    [TestMethod]
    public void RecentlyUsedObjectsHaveMatchingLifetimes()
    {
        var random = new Random(219);
        var pages = Enumerable.Range(0, 50).Select(i => Show(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [(byte)i]))).ToArray();
        var history = new (int Frame, Picture? Last)[pages.Length];
        for (var frame = 0; frame < 3000; frame++)
        {
            var index = random.Next(pages.Length);
            var page = Send(pages[index]);
            var (previous, last) = history[index];
            var kept = last is not null && frame - previous <= 121;
            Assert.AreEqual(kept, last == page);
            Assert.AreEqual(kept, _buffer.WrittenCount == 29);
            Assert.AreEqual(index, (int)((Bitmap)FirstImage(page)).Pixels[0]);
            history[index] = (frame, page);
        }
    }

    [TestMethod]
    public void DroppedPicturesAreNotOwnedByTheWriter()
    {
        var (image, page) = LastUse();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(page.IsAlive);
        Assert.IsFalse(image.IsAlive);
        GC.KeepAlive(_writer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        (WeakReference, WeakReference) LastUse()
        {
            var original = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [123]);
            var picture = Show(original);
            Send(picture);
            return (new(original), new(picture));
        }
    }

    [TestMethod]
    public void ApplicationImageCanArriveLate()
    {
        var renderer = new BitmapRenderer();
        using var surface = renderer.CreateSurface(new(16, 16));
        var page = Show(surface.View);
        var ex = Assert.ThrowsExactly<NotSupportedException>(() => _writer.Write(page, _buffer));
        StringAssert.Contains(ex.Message, nameof(PictureWriter.GetImageId));
        StringAssert.Contains(ex.Message, surface.View.GetType().Name);
        var writer = new PictureWriter { GetImageId = _ => 75 };
        var image = new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        ulong handle = 0;
        var ready = false;
        var loader = new PictureLoader
        {
            GetImage = id =>
            {
                handle = id;
                return ready ? image : null;
            },
        };
        _buffer.ResetWrittenCount();
        writer.Write(page, _buffer);
        Assert.IsTrue(loader.TryLoad(_buffer.WrittenSpan, out var first, out var error), error);
        Assert.IsNotNull(first);
        Assert.AreEqual(75UL, handle);
        var slot = (ImageSlot)FirstImage(first);
        Assert.IsNull(slot.GetContent(out _));
        var wrong = new PictureLoader { GetImage = _ => new ImageSlot(new(1, 1)) };
        Assert.IsFalse(wrong.TryLoad(_buffer.WrittenSpan, out _, out _));
        var throws = new PictureLoader { GetImage = _ => throw new ArgumentException("application error") };
        Assert.ThrowsExactly<ArgumentException>(() => throws.TryLoad(_buffer.WrittenSpan, out _, out _));
        Assert.IsFalse(throws.TryLoad(_buffer.WrittenSpan, out _, out var reason));
        Assert.IsNotNull(reason);
        StringAssert.Contains(reason, "callback");
        ready = true;
        _buffer.ResetWrittenCount();
        writer.Write(page, _buffer);
        Assert.IsTrue(loader.TryLoad(_buffer.WrittenSpan, out var second, out error), error);
        Assert.AreSame(first, second);
        Assert.AreSame(image, slot.GetContent(out _));
    }
}
