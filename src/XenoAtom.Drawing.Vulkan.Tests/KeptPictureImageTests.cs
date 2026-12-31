using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests when the pixels that a renderer keeps of a <see cref="PictureImage"/> are old. A new renderer says how each frame has to look.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class KeptPictureImageTests
{
    private const int Length = 16;

    // The same shape at another place of a texture can differ in the last bits.
    private const float Tolerance = 0.004f;

    private static readonly RectF64 s_all = new(0, 0, Length, Length);
    private static readonly Size32 s_size = new(Length, Length);
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AWriteWhileAFrameBegins_IsInTheNextOne(PainterKind kind)
    {
        // The frame looks at the inner image, then another thread writes the bitmap, and then the frame looks at the outer image, which shows the inner one.
        var bitmap = CreateBitmap(Colors.Black);
        var inner = CreateImage(bitmap);
        var outer = CreateImage(inner);
        var write = default(Action);
        var between = new SlotWithAction { Read = () => write?.Invoke() };
        using var painter = new TestPainter(kind, Length, Length);
        painter.Draw(Draw, s_options);
        write = () => Fill(bitmap, Colors.Red);
        painter.Draw(Draw, s_options);
        write = null;
        var pixels = DrawAndCheck(painter, Draw, s_options);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[3]);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[12]);

        void Draw(PictureRecorder recorder)
        {
            recorder.DrawImage(inner, new(0, 0, 8, Length));
            recorder.DrawImage(between, s_all);
            recorder.DrawImage(outer, new(8, 0, Length, Length));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TwoClipsThatEndInOnePixel_ShowTheImageInIt(PainterKind kind)
    {
        // The finished layer is cut at 8.5, and the image in it too, on the other side. So a quarter of this pixel is black, although the clips share no point.
        var black = CreateBitmap(Colors.Black);
        var slot = new ImageSlot(s_size);
        var image = new PictureImage(Record(recorder => Draw(recorder, slot)), s_all, s_size);
        var history = new RedrawHistory();
        var shown = Record(recorder => recorder.DrawImage(image, s_all));
        using var painter = new TestPainter(kind, Length, Length);
        var expected = painter.Draw(recorder => Draw(recorder, black), s_options);
        Assert.IsLessThan(0.9f, expected[8].X);
        AssertSame(expected, painter.Draw(recorder => Draw(recorder, CreateImage(black)), s_options));

        // It is also there when it comes later.
        Assert.AreEqual(Vector4.One, painter.Draw(recorder => recorder.Draw(shown), s_options)[8]);
        history.Update(shown, s_options);
        history.EndFrame(default);
        slot.SetContent(black);
        history.Update(shown, s_options);
        Assert.IsFalse(history.GetArea(s_size, 1).Intersect(new Rect32(8, 0, 9, Length)).IsEmpty);
        AssertSame(expected, DrawAndCheck(painter, recorder => recorder.Draw(shown), s_options));

        static void Draw(PictureRecorder recorder, ImageSource image)
        {
            using (recorder.Clip(new RectF64(0, 0, 8.5, Length)))
            using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
            {
                recorder.FillRect(s_all, Colors.White);
                using (recorder.Clip(new RectF64(8.5, 0, Length, Length)))
                {
                    recorder.DrawImage(image, s_all);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TwoClipsThatEndInOnePixelOfALargeImage_ShowTheImageInIt(PainterKind kind)
    {
        // The image is wider than a texture, so a GPU draws it with half of the pixels. The clips end in two pixels of the image, and these are one then.
        var limits = GpuTarget.Device.Adapter.Limits;
        var size = new Size32((int)Math.Min(limits.MaxTextureSize, limits.MaxRenderTargetSize) + 2, 4);
        var area = new RectF64(0, 0, size.Width, size.Height);
        var black = CreateBitmap(Colors.Black);
        var slot = new ImageSlot(s_size);
        var image = CreateLargeImage(slot);
        var shown = Record(recorder => recorder.DrawImage(new PictureImage(Record(inner => inner.DrawImage(image, area)), s_all, s_size), s_all));
        var history = new RedrawHistory();
        using var painter = new TestPainter(kind, Length, Length);
        var expected = painter.Draw(recorder => recorder.DrawImage(CreateLargeImage(black), area), s_options);
        Assert.AreEqual(kind == PainterKind.Cpu, expected[8].X > 0.9f);
        AssertSame(expected, painter.Draw(recorder => recorder.DrawImage(CreateLargeImage(CreateImage(black)), area), s_options));

        // It is also there when it comes later, and where another image shows it.
        painter.Draw(recorder => recorder.Draw(shown), s_options);
        history.Update(shown, s_options);
        history.EndFrame(default);
        slot.SetContent(black);
        history.Update(shown, s_options);
        Assert.IsFalse(history.GetArea(s_size, 1).Intersect(new Rect32(8, 0, 10, 4)).IsEmpty);
        AssertSame(expected, DrawAndCheck(painter, recorder => recorder.Draw(shown), s_options));
        AssertSame(expected, DrawAndCheck(painter, recorder => recorder.DrawImage(image, area), s_options));

        PictureImage CreateLargeImage(ImageSource source) => new(Record(recorder =>
        {
            using (recorder.Clip(new RectF64(0, 0, 8.9, 4)))
            using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
            {
                recorder.FillRect(s_all, Colors.White);
                using (recorder.Clip(new RectF64(9.1, 0, Length, 4)))
                {
                    recorder.DrawImage(source, s_all);
                }
            }
        }), area, size);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageInOneWithABlendSpace_StillFollowsTheFrame(PainterKind kind)
    {
        var inner = new PictureImage(Record(recorder =>
        {
            recorder.FillRect(s_all, Colors.Black);
            recorder.FillRect(s_all, Colors.White.WithAlpha(0.5f));
        }), s_all, s_size);
        var outer = CreateImage(inner, BlendSpace.Linear);
        var alone = CreateImage(CreateBitmap(Colors.Teal), BlendSpace.Linear);
        using var painter = new TestPainter(kind, Length, Length);
        for (var i = 0; i < 4; i++)
        {
            var options = s_options with { BlendSpace = (BlendSpace)(i % 2) };
            DrawAndCheck(painter, recorder => recorder.DrawImage(outer, s_all), options);
            painter.Draw(recorder => recorder.DrawImage(alone, s_all), options);
            Assert.AreEqual(i == 0 ? 1 : 0, painter.Renderer?.PictureDraws ?? (i == 0 ? 1 : 0)); // For this one, the frame changes nothing
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASmallImageThatIsDrawnAgain_LooksAsBefore(PainterKind kind)
    {
        // It leaves the texture that it shares with others. Where it is shown much smaller, its smaller copies decide how it looks.
        var image = new PictureImage(Record(static recorder =>
        {
            recorder.FillRect(s_all, Colors.White);
            recorder.FillRect(new(4, 4, 12, 12), Colors.Black);
        }), s_all, s_size);
        using var painter = new TestPainter(kind, Length, Length);
        var expected = painter.Draw(Draw, s_options);
        painter.Draw(Draw, s_options with { TextWeightCorrection = 0.1 });
        AssertSame(expected, DrawAndCheck(painter, Draw, s_options));

        void Draw(PictureRecorder recorder)
        {
            recorder.DrawImage(image, new(0, 0, 1, 1));
            recorder.DrawImage(image, new(2, 0, 4, 2));
            recorder.DrawImage(image, new(5, 0, 10, 3));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageWhoseCycleOpens_IsDrawn(PainterKind kind)
    {
        // What closes the cycle lies outside of the image, so no pixel of its picture changes.
        var slot = new ImageSlot(s_size);
        var inner = new PictureImage(Record(recorder =>
        {
            recorder.FillRect(s_all, Colors.Red);
            recorder.DrawImage(slot, new(300, 0, 316, Length));
        }), s_all, s_size);
        var shown = Record(recorder => recorder.DrawImage(CreateImage(inner), s_all));
        var history = new RedrawHistory();
        using var painter = new TestPainter(kind, Length, Length);
        for (var i = 0; i < 4; i++)
        {
            var isCyclic = i % 2 == 0;
            slot.SetContent(isCyclic ? inner : null);
            history.Update(shown, s_options);
            Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty, $"Frame {i}");
            var pixels = DrawAndCheck(painter, recorder => recorder.Draw(shown), s_options);
            history.EndFrame(default);
            Assert.AreEqual(isCyclic ? RenderLimitKinds.Nesting : RenderLimitKinds.None, painter.Result.OmittedBy);
            Assert.AreEqual(isCyclic ? Vector4.One : new Vector4(1, 0, 0, 1), pixels[0]);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ARenderer_LetsGoOfTheImagesOfAHistory(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Length, Length);
        WeakReference[] images = [DrawOnce(hasHistory: false), DrawOnce(hasHistory: true)];
        for (var i = 0; i < 2; i++)
        {
            painter.Draw(static _ => { }, s_options);
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        CollectionAssert.AreEqual(new[] { false, false }, images.Select(static image => image.IsAlive).ToArray());

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference DrawOnce(bool hasHistory)
        {
            var image = CreateImage(new ImageSlot(s_size));
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, s_all);
            var history = new RedrawHistory();
            history.Update(recorder, s_options);
            painter.Draw(recorder, s_options with { History = hasHistory ? history : null });
            return new(image);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APartOfAnImageThatNobodySees_NeedsNothing(PainterKind kind)
    {
        // A pattern draws nothing before a slot has all pixels, so nobody misses what is in the image, or reads the bitmap, which this thread still writes.
        var cyclic = new ImageSlot(s_size);
        cyclic.SetContent(cyclic);
        var bitmap = CreateBitmap(Colors.Black);
        var slot = new ImageSlot(s_size);
        using var painter = new TestPainter(kind, Length, Length);
        foreach (var hidden in new ImageSource[] { cyclic, bitmap })
        {
            slot.SetContent(CreateImage(hidden), new(0, 0, 8, Length));
            using (bitmap.LockWrite())
            {
                painter.Draw(DrawPattern, s_options);
            }
            Assert.AreEqual(default, painter.Result);
            Assert.AreEqual(0, painter.Renderer?.PictureDraws ?? 0);
        }

        // As an image, a slot shows the pixels that it has. Here, a clip hides them.
        slot.SetContent(CreateImage(cyclic), new(0, 0, 8, Length));
        painter.Draw(recorder =>
        {
            using (recorder.Clip(new RectF64(10, 0, Length, Length)))
            {
                recorder.DrawImage(slot, s_all);
            }
        }, s_options);
        Assert.AreEqual(default, painter.Result);

        slot.SetContent(CreateImage(cyclic));
        painter.Draw(DrawPattern, s_options);
        Assert.AreEqual(RenderLimitKinds.Nesting, painter.Result.OmittedBy);

        void DrawPattern(PictureRecorder recorder) => recorder.FillRect(s_all, new ImagePattern(slot));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APatternWithoutAllPixels_HasNoChanges(PainterKind kind)
    {
        // As long as a pattern draws nothing, nobody reads its bitmap, which this thread still writes, and a change of it is not a reason to draw something.
        var bitmap = CreateBitmap(Colors.Black);
        var slot = new ImageSlot(s_size);
        var shown = Record(recorder => recorder.DrawImage(new PictureImage(Record(inner => inner.FillRect(s_all, new ImagePattern(slot))), s_all, s_size), s_all));
        var history = new RedrawHistory();
        using var painter = new TestPainter(kind, Length, Length);
        for (var round = 0; round < 3; round++)
        {
            slot.SetContent(bitmap, new(0, 0, 8, Length));
            for (var i = 0; i < 3; i++)
            {
                Fill(bitmap, i % 2 == 0 ? Colors.Red : Colors.Blue);
                using (bitmap.LockWrite())
                {
                    history.Update(shown, s_options);
                    Assert.AreEqual(i > 0, history.GetArea(s_size, 1).IsEmpty, $"Frame {i}");
                    var pixels = painter.Draw(recorder => recorder.Draw(shown), s_options);
                    Assert.AreEqual(Vector4.One, pixels[0]);
                    history.EndFrame(default);
                }
                Assert.AreEqual(i == 0 ? 1 : 0, painter.Renderer?.PictureDraws ?? (i == 0 ? 1 : 0), $"Frame {i}");
            }

            slot.SetContent(bitmap);
            history.Update(shown, s_options);
            Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty);
            Assert.AreEqual(new Vector4(1, 0, 0, 1), DrawAndCheck(painter, recorder => recorder.Draw(shown), s_options)[0]);
            history.EndFrame(default);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASlotInAPatternAndInAnImage_IsReadForTheImage(PainterKind kind)
    {
        // With a part of the pixels, the pattern draws nothing, but the image does.
        var bitmap = CreateBitmap(Colors.Black);
        var slot = new ImageSlot(s_size);
        var image = new PictureImage(Record(recorder =>
        {
            recorder.FillRect(new(0, 0, 4, Length), new ImagePattern(slot));
            recorder.DrawImage(slot, new(4, 0, 12, Length));
            recorder.FillRect(new(12, 0, Length, Length), new ImagePattern(slot));
        }), s_all, s_size);
        using var painter = new TestPainter(kind, Length, Length);
        var colors = new[] { Colors.Red, Colors.Blue, Colors.Teal };
        for (var i = 0; i < 12; i++)
        {
            if (i % 3 == 0)
            {
                slot.SetContent(bitmap, i % 2 == 0 ? new(0, 0, 8, Length) : new(0, 0, Length, Length));
            }
            Fill(bitmap, colors[i % 3]);
            var pixels = DrawAndCheck(painter, recorder => recorder.DrawImage(image, s_all), s_options);
            var isWhole = i / 3 % 2 == 1;
            Assert.AreEqual(!isWhole, pixels[1] == Vector4.One);
            Assert.AreEqual(!isWhole, pixels[14] == Vector4.One);
            Assert.AreNotEqual(Vector4.One, pixels[5]);
        }
    }

    // Draws a frame, and compares it with the first one of a new renderer.
    private static Vector4[] DrawAndCheck(TestPainter painter, Action<PictureRecorder> draw, RenderOptions options)
    {
        using var other = new TestPainter(painter.Kind, Length, Length);
        var expected = other.Draw(draw, options);
        var pixels = painter.Draw(draw, options);
        AssertSame(expected, pixels);
        Assert.AreEqual(other.Result, painter.Result);
        return pixels;
    }

    private static void AssertSame(Vector4[] expected, Vector4[] actual)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThan(Tolerance, Vector4.Distance(expected[i], actual[i]), $"Pixel {i % Length}, {i / Length} is {actual[i]} instead of {expected[i]}");
        }
    }

    // An image that shows another one, with the same size.
    private static PictureImage CreateImage(ImageSource image, BlendSpace? space = null) => new(Record(recorder => recorder.DrawImage(image, s_all)), s_all, s_size) { BlendSpace = space };

    private static WritableBitmap CreateBitmap(Color color)
    {
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Fill(bitmap, color);
        return bitmap;
    }

    private static void Fill(WritableBitmap bitmap, Color color)
    {
        using var writer = bitmap.LockWrite();
        for (var y = 0; y < bitmap.Height; y++)
        {
            MemoryMarshal.Cast<byte, ColorRgba8>(writer.GetRow(y)).Fill((ColorRgba8)color);
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // Draws nothing, and does something when a frame comes to it.
    private sealed class SlotWithAction : ImageSource
    {
        public required Action Read { get; init; }

        public override Size32 Size => s_size;

        internal override bool IsOpaque => false;

        internal override ImageColors Colors => ImageColors.Srgb;

        internal override bool IsSlot => true;

        internal override SlotState ReadSlot()
        {
            Read();
            return new(null, Rect32.Empty, 1);
        }
    }
}
