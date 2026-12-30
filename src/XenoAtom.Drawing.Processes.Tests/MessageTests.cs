using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;

namespace XenoAtom.Drawing.Processes.Tests;

[TestClass]
public sealed class MessageTests
{
    private const long Budget = 8L << 20;

    public required TestContext TestContext { get; init; }

    private static byte[] Write(PictureWriter writer, Picture picture)
    {
        var bytes = new ArrayBufferWriter<byte>();
        writer.Write(picture, bytes);
        return bytes.WrittenSpan.ToArray();
    }

    [TestMethod]
    public void RefusalIsFinal()
    {
        var writer = new PictureWriter();
        var first = Write(writer, Picture.Empty);
        var next = Write(writer, Picture.Empty);
        Assert.AreEqual(29, next.Length);
        var wrongBuild = first.ToArray();
        wrongBuild[0] ^= 0x80;
        var loader = new PictureLoader();
        Assert.IsFalse(loader.TryLoad(wrongBuild, out var picture, out var error));
        Assert.IsNull(picture);
        Assert.IsNotNull(error);
        StringAssert.Contains(error, "build");
        Assert.IsFalse(loader.TryLoad(first, out picture, out var again));
        Assert.IsNull(picture);
        Assert.AreSame(error, again);
        Assert.IsFalse(new PictureLoader().TryLoad(next, out _, out _));
        Assert.IsFalse(new PictureLoader().TryLoad([.. first, .. next], out _, out _));
        loader = new PictureLoader();
        Assert.IsTrue(loader.TryLoad(first, out _, out _));
        Assert.IsFalse(loader.TryLoad(first, out _, out _));
        Assert.IsFalse(loader.TryLoad(next, out _, out _));
    }

    [TestMethod]
    public void UnknownBlurQualityIsRefused()
    {
        var exact = Record(BlurQuality.Exact);
        var fast = Record(BlurQuality.Fast);
        Assert.AreEqual(exact.Length, fast.Length);
        Assert.IsTrue(new PictureLoader().TryLoad(fast, out _, out _));
        var tags = 0;
        for (var i = 0; i < exact.Length; i++)
        {
            if (exact[i] == fast[i])
            {
                continue;
            }
            Assert.AreEqual((byte)BlurQuality.Exact, exact[i]);
            Assert.AreEqual((byte)BlurQuality.Fast, fast[i]);
            exact[i] = 2;
            Assert.IsFalse(new PictureLoader().TryLoad(exact, out _, out _));
            exact[i] = (byte)BlurQuality.Exact;
            tags++;
        }
        Assert.AreEqual(4, tags);

        static byte[] Record(BlurQuality quality)
        {
            var recorder = new PictureRecorder();
            var rect = new RectF64(0, 0, 20, 20);
            var blur = new BlurFilter(8) { Quality = quality };
            var shadow = new DropShadowFilter(new(1, 2), 8, Colors.Black) { Input = blur, Quality = quality };
            using (recorder.Layer(new LayerOptions { Filter = shadow }))
            using (recorder.Layer(new LayerOptions { Blur = 8, BlurQuality = quality }))
            {
                recorder.FillRect(rect, Colors.Teal);
                recorder.DrawBackdrop(rect, new Backdrop { Blur = 8, BlurQuality = quality });
            }
            return Write(new PictureWriter(), recorder.Finish());
        }
    }

    [TestMethod]
    public void CheckEveryCutAndUnknownIds()
    {
        var bytes = Corpus()[0];
        for (var i = 0; i < bytes.Length; i++)
        {
            Assert.IsFalse(new PictureLoader().TryLoad(bytes.AsSpan(0, i), out _, out _));
        }
        foreach (var id in new uint[] { 0, 1, uint.MaxValue })
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4), id);
            Assert.IsFalse(new PictureLoader().TryLoad(bytes, out _, out _));
        }
    }

    [TestMethod]
    public void UnexpectedExceptionEndsTheConnectionAndReleasesResources()
    {
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 8), Colors.Teal);
        var page = recorder.Finish();
        Assert.IsTrue(loader.TryLoad(Write(writer, page), out var old, out _));
        Assert.IsNotNull(old);

        // Simulate an internal fault during traversal, outside both the decoder's exception filter and the image callback.
        // Only this test injects a null child. The wire reader can never create one.
        loader.Table.Find(1).Children.Add(null!);
        recorder.Draw(page);
        var next = Write(writer, recorder.Finish());
        Assert.ThrowsExactly<NullReferenceException>(() => loader.TryLoad(next, out _, out _));
        Assert.AreEqual(0, loader.Table.Count);
        Assert.IsFalse(loader.TryLoad(Write(writer, page), out _, out var reason));
        Assert.AreEqual("The picture could not be loaded.", reason);
        Assert.IsFalse(old.IsEmpty);
    }

    [TestMethod]
    public void RefusalReleasesEarlierPictures()
    {
        var loader = new PictureLoader();
        var weak = LoadAndRefuse(loader);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(weak.IsAlive);
        Assert.AreEqual(0, loader.Table.Count);
        GC.KeepAlive(loader);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference LoadAndRefuse(PictureLoader loader)
        {
            Assert.IsTrue(loader.TryLoad(Corpus()[0], out var picture, out _));
            Assert.IsNotNull(picture);
            Assert.IsFalse(loader.TryLoad([], out _, out _));
            return new WeakReference(picture);
        }
    }

    [TestMethod]
    public void MismatchedAndMissingEndsAreRefused()
    {
        var recorder = new PictureRecorder();
        using (recorder.Mark(91))
        {
            recorder.FillRect(new(0, 0, 8, 8), Colors.Teal);
        }
        var bytes = Write(new PictureWriter(), recorder.Finish());
        Assert.AreEqual((byte)PictureItemKind.EndMark, bytes[^11]);
        var changed = bytes.ToArray();
        changed[^10]++;
        Assert.IsFalse(new PictureLoader().TryLoad(changed, out _, out _));
        changed[^11] = (byte)PictureItemKind.EndLayer;
        Assert.IsFalse(new PictureLoader().TryLoad(changed, out _, out _));
        Assert.IsFalse(new PictureLoader().TryLoad([.. bytes[..^11], .. bytes[^6..]], out _, out _));
        Assert.IsFalse(new PictureLoader().TryLoad([.. bytes[..^6], (byte)PictureItemKind.EndClip, .. bytes[^6..]], out _, out _));
    }

    [TestMethod]
    public void WrongResourceKindAndForwardReferencesAreRefused()
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [1]), new(0, 0, 8, 8));
        var writer = new PictureWriter();
        var first = recorder.Finish();
        var message = Write(writer, first);
        recorder.Draw(first);
        var nested = Write(writer, recorder.Finish());
        Assert.AreEqual((byte)PictureItemKind.Picture, nested[25]);
        Assert.AreEqual(2U, BinaryPrimitives.ReadUInt32LittleEndian(nested.AsSpan(27)));
        foreach (var id in new uint[] { 1, 3, 4 })
        {
            var loader = new PictureLoader();
            Assert.IsTrue(loader.TryLoad(message, out _, out _));
            BinaryPrimitives.WriteUInt32LittleEndian(nested.AsSpan(27), id);
            Assert.IsFalse(loader.TryLoad(nested, out _, out _));
        }
    }

    [TestMethod]
    public void InvalidAndDuplicatePixelEditsAreRefused()
    {
        var page = Corpus();
        var change = page[1];
        foreach (var right in new[] { 2, 9, int.MaxValue })
        {
            var loader = new PictureLoader();
            Assert.IsTrue(loader.TryLoad(page[0], out _, out _));
            var bytes = change.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24 + 1 + 4 + 8), right);
            Assert.IsFalse(loader.TryLoad(bytes, out _, out _));
        }
        var receiver = new PictureLoader();
        Assert.IsTrue(receiver.TryLoad(page[0], out _, out _));
        Assert.IsFalse(receiver.TryLoad([.. change[..^5], .. change[24..]], out _, out _));

        var inverted = change.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(inverted.AsSpan(37), 1);
        BinaryPrimitives.WriteInt32LittleEndian(inverted.AsSpan(41), 0);
        var other = new PictureLoader();
        Assert.IsTrue(other.TryLoad(page[0], out _, out _));
        Assert.IsFalse(other.TryLoad(inverted, out _, out _));
    }

    [TestMethod]
    public void LimitsApplyBeforeAllocation()
    {
        Assert.AreEqual(512L << 20, new PictureLoader().MaxBytes);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureLoader { MaxBytes = 0 });
        var recorder = new PictureRecorder();
        recorder.DrawImage(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [7]), new(0, 0, 1, 1));
        var bytes = Write(new PictureWriter(), recorder.Finish());
        Assert.IsFalse(new PictureLoader { MaxBytes = bytes.Length - 1 }.TryLoad(bytes, out _, out var error));
        Assert.IsNotNull(error);
        StringAssert.Contains(error, "MaxBytes");

        // The first definition is the bitmap. Its width and height follow the tag.
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(25), int.MaxValue);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(29), int.MaxValue);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var accepted = new PictureLoader { MaxBytes = Budget }.TryLoad(bytes, out _, out _);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsFalse(accepted);
        Assert.IsLessThan(Budget, allocated);
    }

    [TestMethod]
    public void EvictionReleasesTheRecordingBuffersWithThePicture()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 6000; i++)
        {
            recorder.FillRect(new(i, 0, i + 1, 1), Colors.Gold);
        }
        var writer = new PictureWriter();
        var first = Write(writer, recorder.Finish());
        var empty = Enumerable.Range(0, 121).Select(_ => Write(writer, Picture.Empty)).ToArray();
        var size = new Size32(2048, 4050);
        recorder.DrawImage(new Bitmap(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[size.Width * size.Height]), new(0, 0, 64, 64));
        var last = Write(writer, recorder.Finish());

        var initial = GC.GetTotalMemory(true);
        var loader = new PictureLoader { MaxBytes = Budget };
        Assert.IsTrue(loader.TryLoad(first, out _, out _));
        foreach (var frame in empty)
        {
            Assert.IsTrue(loader.TryLoad(frame, out _, out _));
        }
        Assert.IsTrue(loader.TryLoad(last, out _, out _));
        var retained = GC.GetTotalMemory(true) - initial;
        GC.KeepAlive(first);
        GC.KeepAlive(empty);
        GC.KeepAlive(last);
        GC.KeepAlive(loader);
        Assert.IsLessThanOrEqualTo(Budget, retained);
    }

    [TestMethod]
    public void SmallBudgetCoversTheManagedStorageEvenForAChangedMessage()
    {
        var recorder = new PictureRecorder();
        var common = new Bitmap(new(1024, 1024), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[1024 * 1024]);
        recorder.DrawImage(common, new(0, 0, 64, 64));
        var writer = new PictureWriter();
        var first = Write(writer, recorder.Finish());
        recorder.DrawImage(common, new(1, 1, 65, 65));
        recorder.DrawImage(new Bitmap(new(1024, 1024), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[4 << 20]), new(0, 0, 16, 16));
        var second = Write(writer, recorder.Finish());
        recorder.DrawImage(common, new(2, 2, 66, 66));
        for (var i = 0; i < 10_000; i++)
        {
            recorder.FillRect(new(i, 0, i + 1, 1), Colors.Gold);
        }
        var changed = Write(writer, recorder.Finish());
        Assert.IsLessThan(Budget, changed.LongLength);
        var start = GC.GetAllocatedBytesForCurrentThread();
        var loader = new PictureLoader { MaxBytes = Budget };
        var accepted = loader.TryLoad(first, out _, out _);
        accepted &= loader.TryLoad(second, out _, out _);
        var refused = !loader.TryLoad(changed, out _, out var error);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.IsTrue(accepted && refused);
        Assert.IsNotNull(error);
        StringAssert.Contains(error, "MaxBytes");
        Assert.IsLessThanOrEqualTo(Budget, allocated);
        TestContext.WriteLine(FormattableString.Invariant($"Allocated {allocated} bytes with a budget of {Budget}."));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FoldingLayersCannotMultiplyClipTransformsPastTheBudget(bool union)
    {
        // The recorder normally folds such layers before writing. Put them around a real clip on the wire.
        const int Layers = 300;
        const int Clips = 1000;
        var path = new PathBuilder().AddRect(new(0, 0, 16, 16)).Build();
        var recorder = new PictureRecorder();
        var scopes = new RecordingScope[union ? 1 : Clips];
        if (union)
        {
            var shapes = new ClipShape[Clips];
            for (var i = 0; i < Clips; i++)
            {
                shapes[i] = new ClipShape(path) { Transform = Matrix3x2F64.CreateTranslation(0, 1 + i % 2) };
            }
            scopes[0] = recorder.Clip(shapes);
        }
        else
        {
            for (var i = 0; i < Clips; i++)
            {
                scopes[i] = recorder.Clip(new RectF64(0, 0, 16, 16), Matrix3x2F64.CreateTranslation(0, 1 + i % 2));
            }
        }
        recorder.FillRect(new(0, 0, 24, 24), Colors.Red);
        for (var i = scopes.Length - 1; i >= 0; i--)
        {
            scopes[i].Dispose();
        }
        var message = Write(new PictureWriter(), recorder.Finish());
        var start = 25 + (union ? 9 + path.Verbs.Length + path.Points.Length * 16 : 0);
        Assert.AreEqual((byte)(union ? PictureItemKind.ClipUnion : PictureItemKind.ClipRect), message[start]);
        using var buffer = new MemoryStream();
        using var output = new BinaryWriter(buffer);
        output.Write(message.AsSpan(0, start));
        for (var i = 0; i < Layers; i++)
        {
            output.Write((byte)PictureItemKind.Layer);
            output.Write((byte)1); // Translation
            output.Write(1d);
            output.Write(0d);
            output.Write(1d); // Opacity
            output.Write(new byte[6 + 8 + 1 + 2 + 8 + 2]); // Mode, no space, flags, blur, blur quality, matrix, tint, filter ids, area and changes
        }
        output.Write(message.AsSpan(start, message.Length - start - 6));
        for (var i = 0; i < Layers; i++)
        {
            output.Write((byte)PictureItemKind.EndLayer);
        }
        output.Write(message.AsSpan(message.Length - 6));
        var bytes = buffer.ToArray();
        var loader = new PictureLoader { MaxBytes = Budget };
        var before = GC.GetAllocatedBytesForCurrentThread();
        var accepted = loader.TryLoad(bytes, out _, out var error);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsFalse(accepted);
        Assert.IsNotNull(error);
        StringAssert.Contains(error, "MaxBytes");
        Assert.IsLessThanOrEqualTo(Budget, allocated);
    }

    [TestMethod]
    public void ARefusedFrameDoesNotEmptyThePreviousSlot()
    {
        var bitmap = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]);
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap);
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(0, 0, 1, 1));
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        Assert.IsTrue(loader.TryLoad(Write(writer, recorder.Finish()), out var first, out _));
        Assert.IsNotNull(first);
        var reader = first.Read();
        Assert.IsTrue(reader.MoveNext());
        var loaded = (ImageSlot)reader.Image;
        var old = loaded.GetContent(out _);
        Assert.IsNotNull(old);

        // Insert an unreachable picture definition before the valid root id.
        recorder.FillRect(new(0, 0, 5, 5), Colors.Blue);
        var second = Write(writer, recorder.Finish());
        var third = Write(writer, Picture.Empty);
        var extra = third.AsSpan(24, third.Length - 29);
        byte[] bad = [.. second.AsSpan(0, second.Length - 5), .. extra, .. second.AsSpan(second.Length - 5)];
        Assert.IsFalse(loader.TryLoad(bad, out _, out _));
        Assert.AreSame(old, loaded.GetContent(out _));
    }

    [TestMethod]
    public void ARefusedFrameDoesNotApplyEarlierPixelChanges()
    {
        var bitmap = new WritableBitmap(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new(0, 0, 16, 16));
        var picture = recorder.Finish();
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        Assert.IsTrue(loader.TryLoad(Write(writer, picture), out var first, out _));
        Assert.IsNotNull(first);
        var old = first.ToBitmap(new(16, 16));
        bitmap.Write(new(0, 0, 1, 1), [255], 1);
        var changed = Write(writer, picture);
        Assert.IsFalse(loader.TryLoad(changed.AsSpan(0, changed.Length - 1), out _, out _));
        Assert.IsTrue(old.Pixels.SequenceEqual(first.ToBitmap(new(16, 16)).Pixels));
    }

    [TestMethod]
    public void ChangedMessagesAreRefusedOrDraw()
    {
        var seconds = Environment.GetEnvironmentVariable("XENOATOM_DRAWING_PROCESS_SECONDS") is { Length: > 0 } text
            ? int.Parse(text, CultureInfo.InvariantCulture) : 3;
        var seed = Environment.GetEnvironmentVariable("XENOATOM_DRAWING_PROCESS_SEED") is { Length: > 0 } value
            ? int.Parse(value, CultureInfo.InvariantCulture) : 319;
        var random = new Random(seed);
        var corpus = Corpus();
        var space = new byte[2 * corpus.Max(static bytes => bytes.Length)];
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(24, 24), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var process = Process.GetCurrentProcess();
        var first = process.WorkingSet64;
        long peak = first, longest = 0, cases = 0, drawn = 0;
        var clock = Stopwatch.StartNew();
        do
        {
            var index = random.Next(corpus.Length);
            var original = corpus[index];
            original.CopyTo(space, 0);
            var length = original.Length;
            var mode = random.Next(12);
            switch (mode)
            {
                case 0:
                    length = random.Next(length);
                    break;
                case 1:
                    var other = corpus[random.Next(corpus.Length)];
                    other.CopyTo(space, length);
                    length += other.Length;
                    break;
                case 2:
                    random.NextBytes(space.AsSpan(0, random.Next(length)));
                    break;
                case 3:
                    // Repeat an earlier frame or skip one.
                    break;
                default:
                    var changes = random.Next(1, 6);
                    for (var i = 0; i < changes; i++)
                    {
                        var offset = random.Next(24, length);
                        space[offset] ^= (byte)(1 << random.Next(8));
                    }
                    break;
            }

            var start = Stopwatch.GetTimestamp();
            var loader = new PictureLoader { MaxBytes = Budget };
            var prefix = mode == 3 ? (index + 1) % corpus.Length : index;
            for (var i = 0; i < prefix; i++)
            {
                if (!loader.TryLoad(corpus[i], out _, out var message))
                {
                    Assert.Fail(message);
                }
            }
            if (loader.TryLoad(space.AsSpan(0, length), out var picture, out var error))
            {
                renderer.Render(target, picture, default);
                drawn++;
            }
            else if (picture is not null || error is null)
            {
                Assert.Fail("A refusal must give a reason and no picture.");
            }
            longest = Math.Max(longest, Stopwatch.GetTimestamp() - start);
            if ((++cases & 127) == 0)
            {
                process.Refresh();
                peak = Math.Max(peak, process.WorkingSet64);
                Assert.IsLessThan(256L << 20, peak - first);
                Assert.IsLessThan(10 * Stopwatch.Frequency, longest);
            }
        }
        while (clock.Elapsed.TotalSeconds < seconds);
        Assert.IsGreaterThan(0L, drawn);
        Assert.IsGreaterThan(drawn, cases);
        process.Refresh();
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"seed={seed} seconds={clock.Elapsed.TotalSeconds:F2} cases={cases} drawn={drawn} refused={cases - drawn} longestMs={longest * 1000d / Stopwatch.Frequency:F3} workingSet={peak} growth={peak - first} processPeak={process.PeakWorkingSet64}"));
    }

    private static byte[][] Corpus()
    {
        var recorder = new PictureRecorder();
        var bitmap = new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap);
        var path = new PathBuilder().MoveTo(new(1, 1)).CubicTo(new(8, 3), new(6, 9), new(1, 6)).Close().Build();
        var paint = new LinearGradient(new(1, 1), new(7, 7), Colors.Red, Colors.Blue);
        var blur = new BlurFilter(2);
        var filter = new MergeFilter(blur, new OffsetFilter(new(1, 1)) { Input = blur });
        using (recorder.Mark(77))
        using (recorder.Clip(path))
        using (recorder.Layer(new LayerOptions { Filter = filter }, [new FilterChange(blur, 1.5)]))
        {
            recorder.Fill(path, paint);
            recorder.DrawImage(slot, new(0, 0, 8, 8));
        }
        var first = recorder.Finish();
        var writer = new PictureWriter();
        var a = Write(writer, first);
        bitmap.Write(new(2, 1, 3, 2), [128, 16, 8, 255], 4);
        var b = Write(writer, first);
        recorder.Draw(first, Matrix3x2F64.CreateTranslation(2, 1));
        recorder.Stroke(path, new Stroke(2) { Dashes = [2, 5] }, paint);
        recorder.DrawGlyphs(new GlyphRun(new ResourceTests.Icons(), 9, [1, 2], [new(0, 10), new(10, 10)]), Colors.Orange);
        slot.SetContent(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]));
        return [a, b, Write(writer, recorder.Finish())];
    }
}
