using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests <see cref="ImageSlot"/> without a GPU, and which pixels <see cref="RedrawHistory"/> finds for it.</summary>
[TestClass]
public sealed class ImageSlotTests
{
    private static readonly Size32 s_size = new(200, 150);
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    private readonly BitmapRenderer _renderer = new();

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageSlot(new(0, 5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageSlot(new(5, -1)));

        var slot = new ImageSlot(new(40, 30));
        var content = CreateImage(new(1), new(20, 10));
        foreach (var area in new Rect32[] { new(0, 0, 21, 10), new(0, 0, 20, 11), new(-1, 0, 5, 5), new(3, -1, 5, 5) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slot.SetContent(content, area));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slot.SetContent(null, new(0, 0, 1, 1)));
        Assert.IsNull(slot.GetContent(out _));
        Assert.AreEqual("ImageSlot 40 × 30, empty", slot.ToString());

        slot.SetContent(content, new(0, 0, 20, 10));
        Assert.AreSame(content, slot.GetContent(out _));
        Assert.AreEqual(new Size32(40, 30), slot.Size);
        slot.SetContent(null, Rect32.Empty);
        Assert.IsNull(slot.GetContent(out _));
        slot.SetContent(null, new(7, 7, 7, 9)); // Empty too
        Assert.IsNull(slot.GetContent(out _));
        slot.SetContent(slot);
        Assert.AreEqual("ImageSlot 40 × 30, ImageSlot 40 × 30", slot.ToString());
    }

    [TestMethod]
    public void Slot_ShowsItsContent()
    {
        // The content has the size of the slot, half of it or twice as much, and a slot can be in another one.
        var random = new Random(2);
        for (var i = 0; i < 150; i++)
        {
            var size = new Size32(random.Next(1, 40) * 2, random.Next(1, 30) * 2);
            var scale = (i % 3) switch { 0 => 1, 1 => 0.5, _ => 2 };
            var alpha = i % 2 == 0 ? BitmapAlpha.Straight : BitmapAlpha.Opaque;
            var bitmap = CreateImage(random, new((int)(size.Width * scale), (int)(size.Height * scale)), alpha);
            ImageSource content = i % 5 == 0 ? new WritableBitmap(bitmap) : bitmap;
            var slot = new ImageSlot(size);
            slot.SetContent(content);
            if (i % 7 == 0)
            {
                var inner = slot;
                slot = new(size);
                slot.SetContent(inner);
            }

            var source = new RectF64(random.Next(-3, size.Width / 2 + 1), random.Next(-3, size.Height / 2 + 1), random.Next(size.Width / 2 + 1, size.Width + 3), random.Next(size.Height / 2 + 1, size.Height + 3));
            var options = new ImageOptions { Filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length), Opacity = random.Next(2) == 0 ? 1 : 0.6, Source = random.Next(2) == 0 ? null : source, ReadsBesideSource = i % 4 < 2, TintColor = i % 3 == 0 ? Colors.Teal : null };
            var destination = RectF64.FromSize(random.Next(100) / 2.0, random.Next(80) / 2.0, random.Next(20, 160), random.Next(20, 120));
            var matrix = random.Next(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.NextDouble(), new(100, 75));
            var tile = (ImageTile)(i % 4);
            RectF64? part = i % 2 == 0 ? null : source;
            var pattern = new[]
            {
                new ImagePattern(slot) { Source = part, TileX = tile },
                new ImagePattern(content) { Source = part is null ? null : Scale(source), TileX = tile, Transform = Matrix3x2F64.CreateScale(1 / scale) },
            };

            var expected = Draw(recorder =>
            {
                recorder.DrawImage(content, destination, options with { Source = options.Source is null ? null : Scale(source) }, matrix);
                recorder.FillEllipse(new(100, 80, 190, 140), pattern[1]);
            });
            var actual = Draw(recorder =>
            {
                recorder.DrawImage(slot, destination, options, matrix);
                recorder.FillEllipse(new(100, 80, 190, 140), pattern[0]);
            });
            AssertSame(expected, actual, $"Image {i}, {options.Filter}, scale {scale}");

            RectF64 Scale(RectF64 rect) => new(rect.Left * scale, rect.Top * scale, rect.Right * scale, rect.Bottom * scale);
        }
    }

    [TestMethod]
    public void OpaqueContent_HidesWhatIsBelow_ButNotTheNextOne()
    {
        var slot = new ImageSlot(new(20, 20));
        slot.SetContent(CreateImage(new(1), new(20, 20), BitmapAlpha.Opaque));
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(0, 0, 200, 150), Colors.Teal);
        recorder.DrawImage(slot, new(-5, -5, 210, 160));
        var picture = recorder.Finish();
        Assert.AreEqual(1, CountItems(picture));
        slot.SetContent(CreateImage(new(1), new(20, 20), BitmapAlpha.Straight));
        Assert.AreEqual(2, CountItems(picture));
        slot.SetContent(null);
        Assert.AreEqual(1, CountItems(picture)); // Only the ellipse

        static int CountItems(Picture picture)
        {
            var shared = new CellShared(CellLimits.Default);
            var view = new Rect32(Point32.Zero, s_size);
            shared.Begin(picture.Content, view, view, default);
            var frame = new CellFrame(CellLimits.Default, shared);
            Assert.IsTrue(frame.TryBuildCells(picture.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: false));
            return frame.Items.Count;
        }
    }

    [TestMethod]
    public void PartOfTheContent_IsCutAtItsBorder()
    {
        var random = new Random(4);
        for (var i = 0; i < 100; i++)
        {
            var content = CreateImage(random, new(random.Next(2, 30), random.Next(2, 30)));
            var valid = CreateArea(random, content.Size);
            var slot = new ImageSlot(new(content.Width * 3, content.Height * 2));
            slot.SetContent(content, valid);
            var (scaleX, scaleY) = (random.Next(1, 5), random.Next(1, 5));
            var matrix = random.Next(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(0.3);
            var options = new ImageOptions { Filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length) };
            var expected = Draw(recorder => recorder.DrawImage(content, new(10 + valid.Left * scaleX, 5 + valid.Top * scaleY, 10 + valid.Right * scaleX, 5 + valid.Bottom * scaleY),
                options with { Source = new(valid.Left, valid.Top, valid.Right, valid.Bottom) }, matrix));
            var actual = Draw(recorder => recorder.DrawImage(slot, RectF64.FromSize(10, 5, content.Width * scaleX, content.Height * scaleY), options, matrix));
            AssertSame(expected, actual, $"Image {i}, {options.Filter}, {valid} of {content.Size}, scale {scaleX}, {scaleY}");
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    public void PartThatHidesAllBelow_IsStillCut(int gradientCount)
    {
        // The paints of what is below it are forgotten while it is added.
        var slot = new ImageSlot(new(4, 4));
        slot.SetContent(CreateMarkedImage(new(4, 4), new(1, 1, 3, 3)), new(1, 1, 3, 3));
        var expected = Draw(static recorder => recorder.FillRect(new(0, 0, 200, 150), Colors.Lime));
        var actual = Draw(recorder =>
        {
            for (var i = 0; i < gradientCount; i++)
            {
                recorder.FillRect(RectF64.FromSize(i * 10, 20, 50, 50), new LinearGradient(new(0, 0), new(200, 0), Colors.Red, Colors.Blue));
            }
            recorder.DrawImage(slot, new(-100, -75, 300, 225));
        });
        AssertSame(expected, actual);
    }

    [TestMethod]
    public void NarrowSources_OnlyShowValidPixels()
    {
        // Both edges of a source can be in the same half of a pixel, also in the first or in the last one that is valid.
        var (random, count) = (new Random(5), 0);
        for (var i = 0; i < 300; i++)
        {
            var size = new Size32(random.Next(1, 6), random.Next(1, 6));
            var valid = CreateArea(random, size);
            var slot = new ImageSlot(size);
            slot.SetContent(CreateMarkedImage(size, valid), valid);
            var ((left, right), (top, bottom)) = (CreateSource(size.Width, valid.Left, valid.Right), CreateSource(size.Height, valid.Top, valid.Bottom));
            var filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length);
            var source = new RectF64(left, top, right, bottom);
            var picture = Record(recorder => recorder.DrawImage(slot, new(10, 5, 60, 45), new ImageOptions { Source = source, Filter = filter }));
            Assert.IsTrue(Render(picture, out var pixels).IsComplete);
            for (var j = 0; j < pixels.Length; j += 4)
            {
                // Green, or white, or a mix of both at the border
                Assert.IsTrue(pixels[j] == pixels[j + 2] && pixels[j + 1] == 255, $"Image {i}, {source}, {filter}, {valid} of {size}: pixel {j / 4 % s_size.Width}, {j / 4 / s_size.Width} is {pixels[j]}, {pixels[j + 1]}, {pixels[j + 2]}");
            }
            count += pixels[(25 * s_size.Width + 35) * 4] == 0 ? 1 : 0;
        }
        Assert.IsGreaterThan(200, count);

        // Begins at an edge of a valid pixel, or somewhere in one.
        (double Start, double End) CreateSource(int length, int first, int last)
        {
            var start = random.Next(first, last) + random.Next(3) switch { 0 => 0, 1 => 0.9, _ => random.NextDouble() * 0.9 };
            return (start, Math.Min(length, start + 0.01 + random.NextDouble() * random.Next(1, 3) * 0.3));
        }
    }

    [TestMethod]
    public void PatternsAndNineParts_NeedAllPixels()
    {
        var content = CreateImage(new(1), new(20, 10), BitmapAlpha.Opaque);
        var slot = new ImageSlot(new(20, 10));
        Action<PictureRecorder>[] draws =
        [
            recorder => recorder.FillRect(new(10, 10, 90, 90), new ImagePattern(slot) { TileX = ImageTile.Repeat }),
            recorder => recorder.StrokeEllipse(new(10, 10, 90, 90), new Stroke(9), new ImagePattern(slot)),
            recorder => recorder.DrawImage(slot, new(10, 10, 90, 90), new() { NineSliceCenter = new(5, 3, 12, 7) }),
        ];
        var empty = Draw(static _ => { });
        foreach (var draw in draws)
        {
            slot.SetContent(content, new(0, 0, 20, 9));
            AssertSame(empty, Draw(draw));
            slot.SetContent(content, new(0, 0, 20, 10));
            Assert.IsFalse(empty.AsSpan().SequenceEqual(Draw(draw)));

            // Nobody reads the pixels of what is not drawn.
            var live = new WritableBitmap(content);
            slot.SetContent(live, new(0, 0, 20, 9));
            using (live.LockWrite())
            {
                AssertSame(empty, Draw(draw));
            }
        }
    }

    [TestMethod]
    public void SlotsThatContainThemselves_DrawNothing()
    {
        var slots = Enumerable.Range(0, 4).Select(static _ => new ImageSlot(new(10, 10))).ToArray();
        var (content, empty) = (CreateImage(new(1), new(10, 10), BitmapAlpha.Opaque), Draw(static _ => { }));
        var pictures = slots.Select(static slot => Record(recorder => recorder.DrawImage(slot, new(10, 10, 60, 60)))).ToArray();
        var patterns = slots.Select(static slot => Record(recorder => recorder.FillRect(new(10, 10, 60, 60), new ImagePattern(slot)))).ToArray();

        // The first one shows the second, this one the third, and this one the second again.
        slots[0].SetContent(slots[1]);
        slots[1].SetContent(slots[2]);
        slots[2].SetContent(slots[1]);
        slots[3].SetContent(slots[3], new(0, 0, 4, 4));
        foreach (var picture in (Picture[])[.. pictures, .. patterns])
        {
            Assert.AreEqual(RenderLimitKinds.Nesting, Render(picture, out var pixels).OmittedBy);
            AssertSame(empty, pixels);
        }

        // What nobody can see is not missing.
        Assert.AreEqual(RenderLimitKinds.None, Render(Record(recorder => recorder.DrawImage(slots[3], new(300, 10, 360, 60))), out _).OmittedBy);
        slots[2].SetContent(content);
        for (var i = 0; i < 3; i++)
        {
            Assert.IsTrue(Render(pictures[i], out var pixels).IsComplete);
            Assert.IsFalse(empty.AsSpan().SequenceEqual(pixels));
        }

        // A chain of any length
        for (var i = 0; i < 20_000; i++)
        {
            var next = new ImageSlot(new(10, 10));
            next.SetContent(slots[0]);
            slots[0] = next;
        }
        var history = new RedrawHistory();
        var end = Record(recorder => recorder.DrawImage(slots[0], new(10, 10, 60, 60)));
        for (var i = 0; i < 2; i++)
        {
            history.Update(end, s_options);
            Assert.IsTrue(Render(end, out var last).IsComplete);
            Assert.IsFalse(empty.AsSpan().SequenceEqual(last));
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void NobodyFollowsACycleForEver(int count)
    {
        // Each slot contains the next one, and the last one the first.
        var slots = Enumerable.Range(0, count).Select(static _ => new ImageSlot(new(10, 10))).ToArray();
        for (var i = 0; i < count; i++)
        {
            slots[i].SetContent(slots[(i + 1) % count]);
        }
        var (first, last) = (slots[0], slots[^1]);
        Assert.AreEqual("ImageSlot 10 × 10, ImageSlot 10 × 10", first.ToString());
        Assert.AreEqual(count, new HashSet<ImageSlot>([first, last]).Count);

        // A debugger shows the image of a pattern.
        var pattern = new ImagePattern(first);
        Assert.AreEqual(first.ToString(), $"{pattern.Image}");
        Assert.AreEqual(2, new HashSet<Paint>([pattern, pattern, new ImagePattern(last)]).Count);

        var inner = Record(recorder => recorder.DrawImage(last, new(0, 0, 20, 20)));
        Picture[] pictures =
        [
            .. new[] { first, last }.Select(slot => Record(recorder =>
            {
                recorder.DrawImage(slot, new(10, 10, 60, 60));
                recorder.DrawImage(slot, new(10, 10, 60, 60), new() { NineSliceCenter = new(2, 2, 8, 8) });
                recorder.FillEllipse(new(10, 10, 60, 60), pattern);
                using (recorder.Layer(new LayerOptions { Blur = 4, Opacity = 0.5f }))
                {
                    recorder.Draw(inner, Matrix3x2F64.CreateRotation(0.3));
                }
            })),
        ];
        var empty = Draw(static _ => { });
        var (history, renderer, target) = (new RedrawHistory(), new BitmapRenderer(), new WritableBitmap(new(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        foreach (var picture in (Picture[])[.. pictures, .. pictures])
        {
            Assert.IsFalse(picture.Bounds.IsEmpty);
            Assert.AreEqual(RenderLimitKinds.Nesting, Render(picture, out var pixels).OmittedBy);
            AssertSame(empty, pixels);

            history.Update(picture, s_options);
            Assert.IsTrue(history.HasChanges(target.Size));
            var options = s_options with { History = history, Area = history.GetArea(target.Size, 1) };
            Assert.AreEqual(s_options with { History = history, Area = options.Area }, options);
            Assert.AreEqual(RenderLimitKinds.Nesting, renderer.Render(target, picture, options).OmittedBy);
            history.EndFrame(default);
            renderer.Trim();
        }
    }

    [TestMethod]
    public void TwoThreadsWithACycle_DoNotWaitForEachOther()
    {
        var (first, second) = (new ImageSlot(new(10, 10)), new ImageSlot(new(10, 10)));
        first.SetContent(second);
        second.SetContent(first);
        var end = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        var threads = ((ImageSlot, ImageSlot)[])[(first, second), (second, first)];
        var tasks = threads.Select(pair => Task.Factory.StartNew(() =>
        {
            var (slot, other) = pair;
            var picture = Record(recorder => recorder.DrawImage(slot, new(0, 0, 20, 20)));
            var (history, renderer, target) = (new RedrawHistory(), new BitmapRenderer(), new WritableBitmap(new(20, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
            while (Stopwatch.GetTimestamp() < end)
            {
                slot.SetContent(null);
                slot.SetContent(other);
                history.Update(picture, s_options);
                renderer.Render(target, picture, s_options with { History = history });
                history.EndFrame(default);
                _ = slot.ToString();
            }
        }, TaskCreationOptions.LongRunning)).ToArray();
        Assert.IsTrue(Task.WaitAll(tasks, TimeSpan.FromSeconds(30)));
    }

    [TestMethod]
    [DataRow(1, 257, false, true)]
    [DataRow(2, 258, false, true)]
    [DataRow(2, 257, false, false)]
    [DataRow(2, 257, true, false)]
    public void NewRowsInASlot_OnlyChangeAStripAtTheSameLevel(int step, int rows, bool nested, bool strip)
    {
        var bitmap = new WritableBitmap(new(512, 512), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var slot = new ImageSlot(bitmap.Size);
        var outer = new ImageSlot(bitmap.Size);
        outer.SetContent(slot);
        var size = new Size32(512 / step, 512 / step);
        var picture = Record(r => r.DrawImage(nested ? outer : slot, new(PointF64.Zero, size)));
        var history = new RedrawHistory();
        Update(256);
        foreach (var bottom in new[] { rows, 256 })
        {
            var area = Update(bottom);
            Assert.AreEqual(1, area.Count);
            Assert.IsTrue(area[0].Contains(new Rect32(0, 256 / step, size.Width, 256 / step + 1)));
            if (strip)
            {
                Assert.IsTrue(area[0].Top > 256 / step - 24 && area[0].Bottom < 256 / step + 24, $"{area}");
            }
            else
            {
                // One more row breaks the exact alignment of the source at half size.
                Assert.IsTrue(area[0].Contains(new Rect32(Point32.Zero, size)), $"{area}");
            }
        }

        PixelArea Update(int validRows)
        {
            slot.SetContent(bitmap, new(0, 0, bitmap.Width, validRows));
            history.Update(picture, s_options);
            var area = history.GetArea(size, 1).Intersect(new(Point32.Zero, size));
            history.EndFrame(default);
            return area;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NewRowsInATintedSlot_UseTheLevelOfThePixelsRead(bool readsBeside)
    {
        var bitmap = new WritableBitmap(new(512, 512), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var slot = new ImageSlot(bitmap.Size);
        var picture = Record(recorder =>
        {
            // The first object of the picture is not the image of the slot.
            recorder.FillRect(new(0, 0, 256, 256), new LinearGradient(default, new(256, 0), Colors.Red, Colors.Blue));
            recorder.DrawImage(slot, new(0, 0, 256, 256), new() { Filter = ImageFilter.Pixelated, TintColor = Colors.Teal, ReadsBesideSource = readsBeside });
        });
        var history = new RedrawHistory();
        slot.SetContent(bitmap, new(0, 0, 512, 256));
        history.Update(picture, s_options);
        history.GetArea(new(256, 256), 1);
        history.EndFrame(default);
        slot.SetContent(bitmap, new(0, 0, 512, 257));
        history.Update(picture, s_options);
        var area = history.GetArea(new(256, 256), 1);
        Assert.AreEqual(1, area.Count);
        Assert.IsTrue(area[0].Contains(new Rect32(0, 128, 256, 129)));
        // At half size, an odd source height changes the level unless the filter reads the whole image.
        Assert.AreEqual(!readsBeside, area[0].Contains(new Rect32(0, 0, 256, 256)));
        history.EndFrame(default);
    }

    [TestMethod]
    public void OnlyWhatHasChanged_IsDrawnAgain()
    {
        var slot = new ImageSlot(new(100, 50));
        var (opaque, clear) = (CreateImage(new(1), new(100, 50), BitmapAlpha.Opaque), CreateImage(new(2), new(100, 50)));
        var small = CreateImage(new(3), new(10, 5));
        var live = new WritableBitmap(CreateImage(new(4), new(100, 50)));
        var picture = Record(recorder => recorder.DrawImage(slot, new(20, 10, 120, 60)));
        var history = new RedrawHistory();
        Check(PixelArea.Everything);
        Check(PixelArea.Empty);

        slot.SetContent(opaque, new(0, 0, 100, 10));
        Check(new Rect32(20, 10, 120, 20));
        slot.SetContent(opaque, new(0, 0, 100, 10));
        Check(PixelArea.Empty);
        slot.SetContent(opaque, new(0, 0, 100, 25)); // It grows
        Check(new Rect32(20, 20, 120, 35));
        slot.SetContent(opaque, new(0, 0, 100, 5)); // It gets smaller: the old pixels are drawn again
        Check(new Rect32(20, 15, 120, 35));
        slot.SetContent(opaque, new(30, 0, 100, 5));
        Check(new Rect32(20, 10, 50, 15));
        slot.SetContent(opaque, new(40, 7, 50, 9)); // Not only at one side
        Check(new Rect32(50, 10, 120, 19));
        slot.SetContent(clear, new(0, 40, 10, 50)); // Another one: both
        Check(new Rect32(20, 17, 70, 60));
        slot.SetContent(null);
        Check(new Rect32(20, 50, 30, 60));
        slot.SetContent(opaque, Rect32.Empty);
        Check(PixelArea.Empty);

        // A pixel of the content has 10 of the slot, and can be seen as far as the filter reaches.
        slot.SetContent(small, new(0, 0, 5, 5));
        Check(new Rect32(20, 10, 120, 60));

        slot.SetContent(live);
        Check(new Rect32(20, 10, 120, 60));
        Write(live, new(50, 20, 53, 22));
        Check(new Rect32(70, 30, 73, 32));
        slot.SetContent(live, new(0, 0, 51, 50));
        Write(live, new(50, 20, 53, 22));
        Check(new Rect32(70, 10, 120, 60)); // Around the pixel that was written and all that is not valid any more
        Write(live, new(60, 20, 63, 22));
        Check(PixelArea.Empty); // Nobody can see it
        slot.SetContent(live);
        Check(new Rect32(71, 10, 120, 60));

        // A content between two others that nobody has seen
        slot.SetContent(opaque);
        slot.SetContent(live);
        Check(PixelArea.Empty);

        // Somebody has seen it, and nobody knows where.
        slot.SetContent(opaque, new(0, 0, 1, 1));
        Render(picture, out _);
        slot.SetContent(live);
        Check(new Rect32(20, 10, 120, 60));

        void Check(PixelArea expected)
        {
            history.Update(picture, s_options);
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            if (expected.IsEverything)
            {
                Assert.AreEqual(new PixelArea(new Rect32(Point32.Zero, s_size)), area.Intersect(new(Point32.Zero, s_size)));
                return;
            }
            Assert.AreEqual(expected.IsEmpty, area.IsEmpty, $"{area}");
            if (!expected.IsEmpty)
            {
                // The filter and the edge of a shape can reach some pixels further, but not beyond the image.
                Assert.AreEqual(1, area.Count);
                var (exact, actual) = (expected[0], area[0]);
                Assert.IsTrue(actual.Contains(exact), $"{actual} for {exact}");
                Assert.IsTrue(exact.Inflate(20).Contains(actual), $"{actual} for {exact}");
            }
        }
    }

    [TestMethod]
    public void ACycle_IsDrawnAgainInAllOfItsSlots()
    {
        // The second slot stays as it is, but it draws nothing any more when the first one shows it.
        var (first, second) = (new ImageSlot(new(10, 10)), new ImageSlot(new(10, 10)));
        first.SetContent(CreateImage(new(1), new(10, 10)));
        second.SetContent(first);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(first, new(0, 0, 20, 20));
            recorder.DrawImage(second, new(100, 100, 120, 120));
        });
        var history = new RedrawHistory();
        AssertBothChange();
        first.SetContent(second);
        AssertBothChange();
        first.SetContent(CreateImage(new(2), new(10, 10)));
        AssertBothChange();

        void AssertBothChange()
        {
            history.Update(picture, s_options);
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            Assert.IsFalse(area.Intersect(new Rect32(0, 0, 20, 20)).IsEmpty);
            Assert.IsFalse(area.Intersect(new Rect32(100, 100, 120, 120)).IsEmpty);
        }
    }

    [TestMethod]
    public void AnAreaThatGrows_CanShowALargePixelAnew()
    {
        // The image in the inner slot has 10 pixels in a row for 100 of the slot. The fourth one comes when the area reaches its end.
        var (outer, inner) = (new ImageSlot(new(100, 50)), new ImageSlot(new(100, 50)));
        inner.SetContent(CreateImage(new(1), new(10, 5)));
        var picture = Record(recorder => recorder.DrawImage(outer, new(0, 0, 200, 100), new() { Filter = ImageFilter.Nearest }));
        AssertChangesAreEnough(picture, 100, i => outer.SetContent(inner, new(0, 0, i + 1, 50)));
    }

    [TestMethod]
    public void HighContentInAWideSlot_IsReadFromLargePixels()
    {
        // The content has 64 pixels on top of each other for one of the target. In the copy that has one for them, two cover the whole width.
        var slot = new ImageSlot(new(128, 16));
        var content = CreateImage(new(1), new(128, 1024));
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            var picture = Record(recorder => recorder.DrawImage(slot, new(10, 20, 138, 36), new() { Filter = filter }));
            AssertChangesAreEnough(picture, 256, i => slot.SetContent(content, new(0, 0, Math.Abs(128 - i), 1024)));
        }
    }

    [TestMethod]
    public void LargePixelThatIsNotValidAnyMore_LeavesNothing()
    {
        // One pixel is the whole content of the inner slot. When a part of that slot is not valid, nothing is left, and nothing tells how large the pixel was.
        var (outer, inner) = (new ImageSlot(new(128, 16)), new ImageSlot(new(128, 16)));
        inner.SetContent(CreateImage(new(1), new(1, 1), BitmapAlpha.Opaque));
        var picture = Record(recorder => recorder.DrawImage(outer, new(10, 20, 138, 36)));
        AssertChangesAreEnough(picture, 12, i => outer.SetContent(inner, new(0, 0, i % 3 == 0 ? 128 : 128 - i, 16)));
    }

    [TestMethod]
    public void SourcesOutsideOfAnImage_ShowItsBorder()
    {
        var live = new WritableBitmap(CreateImage(new(1), new(40, 30)));
        var slot = new ImageSlot(new(40, 30));
        slot.SetContent(live);
        foreach (var image in new ImageSource[] { live, slot })
        {
            foreach (var source in new RectF64[] { new(-30, 0, -10, 30), new(50, 5, 90, 25), new(0, -30, 40, -20), new(5, 70, 35, 90), new(-20, -20, 60, 50), new(60, 40, 70, 50) })
            {
                var picture = Record(recorder => recorder.DrawImage(image, new(20, 10, 180, 140), new() { Source = source }));
                AssertChangesAreEnough(picture, 12, i =>
                {
                    // All corners and sides, and the middle
                    var (x, y) = (i % 3 * 19, i / 3 % 3 * 14);
                    Write(live, new(x, y, x + 2, y + 2));
                });
            }
        }
    }

    [TestMethod]
    public void SlotLargerThanAnyTarget_ShowsAllChanges()
    {
        var slot = new ImageSlot(new(2_000_000_000, int.MaxValue));
        var content = CreateImage(new(1), new(128, 16));
        var picture = Record(recorder => recorder.DrawImage(slot, new(10, 20, 138, 36)));
        AssertChangesAreEnough(picture, 40, i => slot.SetContent(content, new(i % 7 * 20, i % 3 * 4, 128 - i, 16 - i % 5)));
    }

    [TestMethod]
    public void VeryNarrowSources_AreNotLost()
    {
        // Both ends are the same number when they are scaled to the content.
        var (start, content) = (1.9, CreateMarkedImage(new(25, 1), new(0, 0, 25, 1)));
        var slot = new ImageSlot(new(5, 1));
        var options = new ImageOptions { Source = new(start, 0, Math.BitIncrement(start), 1) };
        foreach (var valid in new Rect32[] { new(0, 0, 25, 1), new(5, 0, 15, 1) })
        {
            slot.SetContent(content, valid);
            AssertSame(Draw(recorder => recorder.FillRect(new(10, 10, 60, 60), Colors.Lime)), Draw(recorder => recorder.DrawImage(slot, new(10, 10, 60, 60), options)), $"{valid}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WindowThatDrawsOnlyChanges_AlwaysShowsTheWholeFrame(bool usesHistory)
    {
        // Slots in slots and in pictures, with everything that can happen to them. Sometimes there is a cycle, or somebody else has seen a content that the
        // window has not.
        var (partialPixels, frameCount) = (0L, 0L);
        for (var run = 0; run < 25; run++)
        {
            var random = new Random(run);
            var slots = Enumerable.Range(0, 5).Select(_ => new ImageSlot(new(random.Next(1, 60), random.Next(1, 60)))).ToArray();
            var lives = Enumerable.Range(0, 3).Select(_ => new WritableBitmap(CreateImage(random, new(random.Next(1, 50), random.Next(1, 50))))).ToArray();
            var bitmaps = Enumerable.Range(0, 7).Select(i => CreateImage(random, CreateSize(i), i % 2 == 0 ? BitmapAlpha.Opaque : BitmapAlpha.Straight)).ToArray();
            Size32 CreateSize(int i) => i switch { 5 => new(random.Next(1, 40), random.Next(300, 1000)), 6 => new(random.Next(300, 1000), random.Next(1, 40)), _ => new(random.Next(1, 90), random.Next(1, 90)) };
            var inner = Record(recorder => DrawSlots(recorder, random, slots, 3));
            var picture = Record(recorder =>
            {
                recorder.FillEllipse(new(20, 20, 180, 130), Colors.Teal);
                recorder.Draw(inner, Matrix3x2F64.CreateRotation(random.NextDouble() * 0.5) * Matrix3x2F64.CreateScale(random.NextDouble() + 0.3));
                DrawSlots(recorder, random, slots, 4);
                using (recorder.Layer(new() { Opacity = 0.7, Blur = run % 3 == 0 ? 3 : 0 }))
                {
                    DrawSlots(recorder, random, slots, 2);
                }
            });

            var (history, renderer) = (new RedrawHistory(), new BitmapRenderer());
            var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            for (var frame = 0; frame < 60; frame++)
            {
                var actions = "";
                for (var i = random.Next(3); i > 0; i--)
                {
                    actions += Change(random, slots, lives, bitmaps, picture);
                }
                history.Update(picture, s_options);
                var expected = Array.Empty<byte>();
                Render(picture, out expected);
                if (usesHistory && random.Next(2) == 0)
                {
                    // Too late for this frame, but not for the next one
                    actions += "; late " + ChangeSlot(random, slots, lives, bitmaps);
                }
                var area = history.GetArea(s_size, 1);
                renderer.Render(target, picture, s_options with { Area = area, History = usesHistory ? history : null });
                history.EndFrame(default);
                AssertSame(expected, target.ToBitmap().Pixels.ToArray(), $"Run {run}, frame {frame}, {area}: {actions}");
                if (frame > 0)
                {
                    frameCount++;
                    area = area.Intersect(new(Point32.Zero, s_size));
                    for (var i = 0; i < area.Count && !area.IsEmpty; i++)
                    {
                        partialPixels += (long)area[i].Width * area[i].Height;
                    }
                }
            }
        }
        Assert.IsLessThan(0.5, partialPixels / (double)(frameCount * s_size.Width * s_size.Height)); // Or the test shows nothing
    }

    [TestMethod]
    public void History_IsOnlyForItsPicture()
    {
        var slot = new ImageSlot(new(10, 10));
        var (first, second) = (CreateImage(new(1), new(10, 10), BitmapAlpha.Opaque), CreateImage(new(2), new(10, 10), BitmapAlpha.Opaque));
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(0, 0, 50, 50));
        var (picture, other) = (Record(recorder => recorder.DrawImage(slot, new(0, 0, 50, 50))), Record(recorder => recorder.DrawImage(slot, new(0, 0, 50, 50))));
        var history = new RedrawHistory();
        var options = s_options with { History = history };
        byte[] Show(Picture? shown)
        {
            var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            _ = shown is null ? _renderer.Render(target, recorder, options) : _renderer.Render(target, shown, options);
            return target.ToBitmap().Pixels.ToArray();
        }

        slot.SetContent(second);
        var shownSecond = Show(picture);
        slot.SetContent(first);
        var shownFirst = Show(picture);
        Assert.IsFalse(shownFirst.AsSpan().SequenceEqual(shownSecond));

        history.Update(picture, options);
        slot.SetContent(second);
        AssertSame(shownFirst, Show(picture));
        AssertSame(shownSecond, Show(other));
        AssertSame(shownSecond, Show(null));
        history.Update(recorder, options);
        slot.SetContent(first);
        AssertSame(shownSecond, Show(null));
        AssertSame(shownFirst, Show(picture));

        // Other options draw everything. The images are read again, too.
        history.Update(recorder, options with { Background = Colors.Black });
        slot.SetContent(second);
        AssertSame(shownFirst, Show(null));
        history.EndFrame(default);

        // A bitmap of a picture also shows what the last update has read.
        var bitmap = picture.ToBitmap(new(50, 50));
        history.Update(picture, options);
        slot.SetContent(first);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(picture.ToBitmap(new(50, 50), options).Pixels));
        Assert.IsFalse(bitmap.Pixels.SequenceEqual(other.ToBitmap(new(50, 50), options).Pixels));
        Assert.IsFalse(bitmap.Pixels.SequenceEqual(recorder.ToBitmap(new(50, 50), options).Pixels));
        slot.SetContent(second);
        history.Update(recorder, options);
        slot.SetContent(first);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(recorder.ToBitmap(new(50, 50), options).Pixels));

        // The options are compared with the history, but the picture looks the same with it.
        Assert.AreNotEqual(options, s_options);
        Assert.AreEqual(options, s_options with { History = history });
        Assert.IsTrue(options.HasSameLook(s_options));
    }

    [TestMethod]
    public void History_ReadsAllSlotsOfAPicture()
    {
        // Slots in what is new, in what is compared as a whole, and in what nobody can see
        var slot = new ImageSlot(new(10, 10));
        var (first, second) = (CreateImage(new(1), new(10, 10), BitmapAlpha.Opaque), CreateImage(new(2), new(10, 10), BitmapAlpha.Opaque));
        var destination = new RectF64(20, 20, 60, 60);
        var child = Record(recorder => recorder.DrawImage(slot, destination));
        var deep = child;
        for (var i = 0; i < 200; i++)
        {
            var next = deep;
            deep = Record(recorder => recorder.Draw(next));
        }
        var pictures = new (string Name, Picture Picture)[]
        {
            ("Picture", Record(recorder => recorder.Draw(child))),
            ("Picture in a picture", Record(recorder => recorder.Draw(Record(recorder => recorder.Draw(child))))),
            ("Many levels", deep),
            ("Layer", Record(recorder => DrawInLayer(recorder, new() { Opacity = 0.5 }))),
            ("Blur", Record(recorder => DrawInLayer(recorder, new() { Blur = 3 }))),
            ("Mode", Record(recorder => DrawInLayer(recorder, new() { BlendMode = BlendMode.Multiply }))),
            ("Outside", Record(recorder => recorder.Draw(child, Matrix3x2F64.CreateTranslation(-5000, 0)))),
            ("Pattern", Record(recorder => recorder.FillEllipse(destination, new ImagePattern(slot)))),
        };
        foreach (var (name, picture) in pictures)
        {
            foreach (var before in new[] { Picture.Empty, pictures[0].Picture, pictures[3].Picture, pictures[4].Picture })
            {
                var history = new RedrawHistory();
                slot.SetContent(second);
                history.Update(before, s_options);
                history.GetArea(s_size, 1);
                history.EndFrame(default);
                slot.SetContent(first);
                Render(picture, out var expected);
                history.Update(picture, s_options);
                history.GetArea(s_size, 1);
                slot.SetContent(second);
                var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
                _renderer.Render(target, picture, s_options with { History = history });
                AssertSame(expected, target.ToBitmap().Pixels.ToArray(), name);
                history.EndFrame(default);

                // The next frame draws it, and the one after it has nothing to do.
                Render(picture, out var next);
                history.Update(picture, s_options);
                _renderer.Render(target, picture, s_options with { History = history, Area = history.GetArea(s_size, 1) });
                history.EndFrame(default);
                AssertSame(next, target.ToBitmap().Pixels.ToArray(), name);
                history.Update(picture, s_options);
                Assert.IsTrue(name == "Many levels" || history.GetArea(s_size, 1).IsEmpty, name);
                history.EndFrame(default);
            }
        }

        void DrawInLayer(PictureRecorder recorder, LayerOptions options)
        {
            using (recorder.Layer(options))
            {
                recorder.DrawImage(slot, destination);
            }
        }
    }

    [TestMethod]
    public void AFrame_NeverShowsTwoContents()
    {
        // Another thread changes the content all the time. Both places have to show the same one, in each frame.
        var images = new[] { Colors.Red, Colors.Lime, Colors.Blue }.Select(static color => Bitmap.Create(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (ColorRgba8)color, static (pixels, color) => MemoryMarshal.Write(pixels, color))).ToArray();
        var slot = new ImageSlot(new(1, 1));
        slot.SetContent(images[0]);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(slot, new(0, 0, 20, 20));
            recorder.FillRect(new(20, 0, 40, 20), new ImagePattern(slot));
        });
        using var isDone = new CancellationTokenSource();
        var writer = Task.Factory.StartNew(() =>
        {
            for (var i = 0; !isDone.IsCancellationRequested; i++)
            {
                slot.SetContent(images[i % 3]);
            }
        }, TaskCreationOptions.LongRunning);
        try
        {
            var (history, target, seen) = (new RedrawHistory(), new WritableBitmap(new(40, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new HashSet<uint>());
            var start = Stopwatch.GetTimestamp();

            // On a busy computer, the other thread can begin after thousands of frames.
            for (var frame = 0; frame < 3000 || seen.Count == 1 && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(30); frame++)
            {
                history.Update(picture, s_options);
                _renderer.Render(target, picture, s_options with { History = history, Area = history.GetArea(target.Size, 1) });
                history.EndFrame(default);
                using var reader = target.LockRead();
                var pixels = MemoryMarshal.Cast<byte, uint>(reader.Pixels);
                Assert.IsLessThan(0, pixels.IndexOfAnyExcept(pixels[0]), $"Frame {frame}");
                seen.Add(pixels[0]);
            }
            Assert.IsGreaterThan(1, seen.Count);
        }
        finally
        {
            isDone.Cancel();
            writer.Wait();
        }
    }

    [TestMethod]
    public void OldContents_CanBeCollected()
    {
        var slot = new ImageSlot(new(10, 10));
        var outer = new ImageSlot(new(10, 10));
        outer.SetContent(slot);
        var picture = Record(recorder => recorder.DrawImage(outer, new(0, 0, 50, 50)));
        var history = new RedrawHistory();
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var contents = Enumerable.Range(0, 3).Select(i => Show(i)).ToArray();
        slot.SetContent(null);
        AssertCollected(contents[..^1]);
        Assert.IsTrue(contents[^1].IsAlive); // The history still has what its last frame shows
        Update();
        AssertCollected(contents);
        GC.KeepAlive(history);
        GC.KeepAlive(_renderer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Show(int i)
        {
            var bitmap = CreateImage(new(i), new(10, 10));
            slot.SetContent(bitmap);
            Update();
            _renderer.Render(target, picture, s_options);
            return new(bitmap);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Update()
        {
            history.Update(picture, s_options);
            _renderer.Render(target, picture, s_options with { History = history, Area = history.GetArea(s_size, 1) });
            history.EndFrame(default);
        }

        static void AssertCollected(WeakReference[] references)
        {
            for (var i = 0; i < 10 && references.Any(static reference => reference.IsAlive); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.IsFalse(references.Any(static reference => reference.IsAlive));
        }
    }

    [TestMethod]
    public void AfterAnError_NothingStaysAlive()
    {
        var slot = new ImageSlot(new(10, 10));
        var picture = Record(recorder => recorder.DrawImage(slot, new(0, 0, 50, 50)));
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var contents = new[] { Fail(() => Render(picture, out _)), Fail(() => _renderer.Render(target, picture, s_options)) };
        for (var i = 0; i < 10 && contents.Any(static content => content.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(contents.Any(static content => content.IsAlive));
        Assert.IsTrue(Render(picture, out _).IsComplete);
        GC.KeepAlive(_renderer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Fail(Action render)
        {
            var live = new WritableBitmap(CreateImage(new(1), new(10, 10)));
            slot.SetContent(live);
            using (live.LockWrite())
            {
                Assert.ThrowsExactly<InvalidOperationException>(render);
            }
            slot.SetContent(null);
            return new(live);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnimationOfTwoBitmaps_AllocatesNothing(bool usesHistory)
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var frames = Enumerable.Range(0, 2).Select(i => new WritableBitmap(CreateImage(new(i), new(60, 40)))).ToArray();
        var (slot, outer) = (new ImageSlot(new(120, 80)), new ImageSlot(new(30, 20)));
        outer.SetContent(slot);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(slot, new(10, 10, 130, 90));
            recorder.DrawImage(outer, new(5, 5, 90, 80), Matrix3x2F64.CreateRotation(0.2));
        });
        var (history, target) = (new RedrawHistory(), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        Play(200);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Play(200);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Play(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var frame = frames[i % 2];
                using (var writer = frame.LockWrite(new(5, 5, 20, 20)))
                {
                    writer.GetRow(5)[0] = (byte)i;
                }
                slot.SetContent(frame, new(0, 0, 60, 1 + i % 40));
                history.Update(picture, s_options);
                renderer.Render(target, picture, s_options with { Area = history.GetArea(s_size, 1), History = usesHistory ? history : null });
                history.EndFrame(default);
            }
        }
    }

    [TestMethod]
    public void ASlotThatCannotBeRead_LeavesNothingBehind()
    {
        // The third slot throws, after the first two were read. The next call has to read them again, and must not take half of an answer.
        var broken = new CountedSlot(null);
        var middle = new CountedSlot(broken);
        var outer = new CountedSlot(middle);
        var good = new ImageSlot(new(20, 10));
        good.SetContent(CreateImage(new(1), new(20, 10)));
        var inner = new PictureImage(Record(recorder =>
        {
            recorder.DrawImage(good, new(0, 0, 10, 10));
            recorder.DrawImage(outer, new(0, 0, 10, 10));
        }), new(0, 0, 10, 10), new(10, 10));
        var image = new PictureImage(Record(recorder => recorder.DrawImage(inner, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(10, 10));
        var pictures = new[] { Record(recorder => recorder.DrawImage(outer, new(0, 0, 50, 50))), Record(recorder => recorder.DrawImage(image, new(0, 0, 50, 50))) };
        var slots = new FrameSlots();
        var history = new RedrawHistory();
        for (var i = 0; i < 3; i++)
        {
            Check(() => slots.Get(outer));
            Check(() => slots.GetInfo(image));
            Assert.IsNotNull(slots.Get(good).Image);
            foreach (var picture in pictures)
            {
                Check(() => Render(picture, out _));
                Check(() => history.Update(picture, s_options));
            }
        }
        Assert.IsTrue(Render(Record(recorder => recorder.DrawImage(good, new(0, 0, 50, 50))), out _).IsComplete);

        void Check(Action read)
        {
            Assert.ThrowsExactly<InvalidOperationException>(read);
            Assert.AreEqual((0, 0), (broken.Readers, middle.Readers));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AfterAFailedUpdate_AHistoryKeepsNothing(bool isFirst)
    {
        // This thread writes the bitmap, so its pixels cannot be read. The film was read before it.
        var (film, bitmap, history) = (new Film(new(20, 10)), new WritableBitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RedrawHistory());
        film.Show(CreateBitmap(Colors.Teal));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(film, new(10, 10, 90, 60));
            recorder.DrawImage(bitmap, new(100, 10, 190, 140));
        });
        if (!isFirst)
        {
            history.Update(picture, s_options);
            history.EndFrame(default);
            Assert.AreEqual(1, film.Readers);
            bitmap.LockWrite().Dispose(); // Without a change, its pixels are not read
        }
        using (bitmap.LockWrite())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => history.Update(picture, s_options));
        }
        Assert.AreEqual(0, film.Readers);

        history.Update(picture, s_options);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
        Assert.AreEqual(1, film.Readers);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FramesThatTakeTurns_AreFreeWhenNobodyReadsThem(bool usesHistory)
    {
        // Another thread can replace the frame at any time. A buffer is only written again when no table of a frame has it.
        var film = new Film(new(20, 10));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(film, new(10, 10, 90, 60));
            recorder.FillEllipse(new(100, 10, 190, 140), new ImagePattern(film) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        });
        var bitmaps = new[] { Colors.Teal, Colors.Red, Colors.Gold }.Select(static color => CreateBitmap(color)).ToArray();
        var expected = bitmaps.Select(bitmap => Draw(recorder =>
        {
            recorder.DrawImage(bitmap, new(10, 10, 90, 60));
            recorder.FillEllipse(new(100, 10, 190, 140), new ImagePattern(bitmap) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        })).ToArray();
        var (history, target) = (new RedrawHistory(), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        Play(100, isChecked: true);
        var frames = film.FrameCount;
        Assert.IsLessThanOrEqualTo(3, frames); // The one of the history, the one of the next frame, and one to write
        var before = GC.GetAllocatedBytesForCurrentThread();
        Play(100, isChecked: false);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(frames, film.FrameCount);

        // The history still has the last frame that it has read, until it reads again.
        Assert.AreEqual(usesHistory ? 1 : 0, film.Readers);
        history.Update(Record(static _ => { }), s_options);
        Assert.AreEqual(0, film.Readers);
        history.EndFrame(default);

        void Play(int count, bool isChecked)
        {
            for (var i = 0; i < count; i++)
            {
                var shown = i % 3;
                film.Show(bitmaps[shown]);
                var options = s_options;
                if (usesHistory)
                {
                    history.Update(picture, s_options);
                    film.Show(bitmaps[(shown + 1) % 3]); // Too late for this frame
                    options = s_options with { History = history, Area = history.GetArea(s_size, 1) };
                }
                _renderer.Render(target, picture, options);
                if (usesHistory)
                {
                    history.EndFrame(default);
                }
                if (isChecked)
                {
                    AssertSame(expected[shown], target.ToBitmap().Pixels.ToArray(), $"Frame {i}");
                }
            }
        }
    }

    // Draws only what has changed after each change, and compares it with the whole frame.
    private void AssertChangesAreEnough(Picture picture, int count, Action<int> change)
    {
        var (history, target) = (new RedrawHistory(), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        for (var i = 0; i < count; i++)
        {
            change(i);
            history.Update(picture, s_options);
            var area = history.GetArea(s_size, 1);
            _renderer.Render(target, picture, s_options with { Area = area, History = history });
            history.EndFrame(default);
            Render(picture, out var expected);
            AssertSame(expected, target.ToBitmap().Pixels.ToArray(), $"Change {i}, {area}");
        }
    }

    private static void DrawSlots(PictureRecorder recorder, Random random, ImageSlot[] slots, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var slot = slots[random.Next(slots.Length)];
            var destination = RectF64.FromSize(random.NextDouble() * 150, random.NextDouble() * 100, 5 + random.NextDouble() * 60, 5 + random.NextDouble() * 60);
            var matrix = random.Next(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.NextDouble() * 0.3);
            var filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length);
            switch (random.Next(7))
            {
                case 0:
                    recorder.FillEllipse(destination, new ImagePattern(slot) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Filter = filter }, matrix);
                    break;
                case 1:
                    recorder.DrawImage(slot, destination, new() { NineSliceCenter = new(slot.Size.Width * 0.3, slot.Size.Height * 0.3, slot.Size.Width * 0.6, slot.Size.Height * 0.6), Filter = filter }, matrix);
                    break;
                case 2:
                    recorder.DrawImage(slot, destination, new() { Source = new(slot.Size.Width * 0.2, slot.Size.Height * 0.1, slot.Size.Width * 0.8, slot.Size.Height), Filter = filter }, matrix);
                    break;
                case 3:
                    // Partly or completely outside of the slot
                    var (x, y) = (random.NextDouble() * 2 - 0.8, random.NextDouble() * 2 - 0.8);
                    recorder.DrawImage(slot, destination, new() { Source = new(slot.Size.Width * x, slot.Size.Height * y, slot.Size.Width * (x + 0.6), slot.Size.Height * (y + 0.9)), Filter = filter }, matrix);
                    break;
                default:
                    recorder.DrawImage(slot, destination, new() { Filter = filter }, matrix);
                    break;
            }
        }
    }

    private string Change(Random random, ImageSlot[] slots, WritableBitmap[] lives, Bitmap[] bitmaps, Picture picture)
    {
        switch (random.Next(10))
        {
            case 0:
                // Another window
                Render(picture, out _);
                return "; seen";
            case < 4:
                var live = lives[random.Next(lives.Length)];
                var area = CreateArea(random, live.Size);
                Write(live, area);
                return $"; write {area}";
            default:
                return "; " + ChangeSlot(random, slots, lives, bitmaps);
        }
    }

    private static string ChangeSlot(Random random, ImageSlot[] slots, WritableBitmap[] lives, Bitmap[] bitmaps)
    {
        var index = random.Next(slots.Length);
        ImageSource? content = random.Next(12) switch
        {
            0 => null,
            < 3 => slots[random.Next(slots.Length)], // Sometimes itself
            < 5 => lives[random.Next(lives.Length)],
            < 9 => slots[index].GetContent(out _),
            _ => bitmaps[random.Next(bitmaps.Length)],
        };
        if (content is null || random.Next(3) == 0)
        {
            slots[index].SetContent(content);
            return $"slot {index} = {content}";
        }
        var valid = random.Next(3) == 0 ? CreateArea(random, content.Size) : new(0, 0, content.Size.Width, random.Next(content.Size.Height + 1));
        slots[index].SetContent(content, valid);
        return $"slot {index} = {valid} of {content}";
    }

    private static Rect32 CreateArea(Random random, Size32 size)
    {
        var (left, top) = (random.Next(size.Width), random.Next(size.Height));
        return new(left, top, random.Next(left + 1, size.Width + 1), random.Next(top + 1, size.Height + 1));
    }

    private static Bitmap CreateImage(Random random, Size32 size, BitmapAlpha alpha = BitmapAlpha.Straight) => TestImages.CreateSmooth(random, size, BitmapFormat.Rgba8Srgb, alpha);

    // An opaque image that is green in an area, and red around it.
    private static Bitmap CreateMarkedImage(Size32 size, Rect32 area) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (size, area), static (pixels, state) =>
    {
        var colors = MemoryMarshal.Cast<byte, uint>(pixels);
        for (var i = 0; i < colors.Length; i++)
        {
            var (x, y) = (i % state.size.Width, i / state.size.Width);
            colors[i] = x >= state.area.Left && x < state.area.Right && y >= state.area.Top && y < state.area.Bottom ? 0xFF00FF00 : 0xFF0000FF;
        }
    });

    private static void Write(WritableBitmap bitmap, Rect32 area)
    {
        using var writer = bitmap.LockWrite(area);
        for (var y = 0; y < area.Height; y++)
        {
            foreach (ref var value in writer.GetRow(y))
            {
                value ^= 0x55;
            }
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private byte[] Draw(Action<PictureRecorder> draw)
    {
        Assert.IsTrue(Render(Record(draw), out var pixels).IsComplete);
        return pixels;
    }

    private RenderResult Render(Picture picture, out byte[] pixels)
    {
        pixels = new byte[s_size.Width * s_size.Height * 4];
        return _renderer.Render(new BitmapSpan(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels, s_size.Width * 4), picture, s_options);
    }

    private static void AssertSame(byte[] expected, byte[] actual, string message = "")
    {
        var first = MemoryMarshal.Cast<byte, uint>(expected);
        var second = MemoryMarshal.Cast<byte, uint>(actual);
        var length = first.CommonPrefixLength(second);
        Assert.IsTrue(length == first.Length && length == second.Length, $"{message}: pixel {length % s_size.Width}, {length / s_size.Width}{(length < first.Length ? $" is {second[length]:X8} instead of {first[length]:X8}" : "")}");
    }

    // A slot that counts who reads its content, which is another one. Without a content, it cannot be read.
    private sealed class CountedSlot(CountedSlot? content) : ImageSource
    {
        public override Size32 Size => new(10, 10);

        /// <summary>Gets how many tables of a frame have it as a content.</summary>
        public int Readers { get; private set; }

        internal override bool IsOpaque => false;

        internal override ImageColors Colors => ImageColors.Srgb;

        internal override bool IsSlot => true;

        internal override SlotState ReadSlot()
        {
            if (content is null)
            {
                throw new InvalidOperationException("This slot cannot be read.");
            }
            content.Readers++;
            return new(content, new(Point32.Zero, Size), 1);
        }

        internal override void EndRead() => Readers--;
    }

    private static Bitmap CreateBitmap(Color color)
        => Bitmap.Create(new(20, 10), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (ColorRgba8)color, static (pixels, color) => MemoryMarshal.Cast<byte, ColorRgba8>(pixels).Fill(color));

    // An image whose frames are written into buffers that take turns, as those of a video.
    private sealed class Film(Size32 size) : ImageSource
    {
        private readonly List<Frame> _frames = [];
        private Frame? _shown;
        private long _revision;
        private bool _isSeen;

        public override Size32 Size => size;

        public int FrameCount => _frames.Count;

        /// <summary>Gets how many tables of a frame have one of the buffers.</summary>
        public int Readers => _frames.Sum(static frame => frame.Readers);

        internal override bool IsOpaque => true;

        internal override ImageColors Colors => ImageColors.Srgb;

        internal override bool IsSlot => true;

        public void Show(Bitmap pixels)
        {
            var next = FindFree();
            if (next is null)
            {
                _frames.Add(next = new(size));
            }
            next.Write(pixels);
            _revision += _isSeen || _revision == 0 ? 1 : 0;
            (_shown, _isSeen) = (next, false);
        }

        private Frame? FindFree()
        {
            foreach (var frame in _frames)
            {
                if (frame != _shown && frame.Readers == 0)
                {
                    return frame;
                }
            }
            return null;
        }

        internal override SlotState ReadSlot()
        {
            _isSeen = true;
            _shown!.Readers++;
            return new(_shown, new(Point32.Zero, size), _revision);
        }

        private sealed class Frame(Size32 size) : ImageSource
        {
            private Bitmap? _pixels;
            private long _revision;

            public int Readers { get; set; }

            public override Size32 Size => size;

            internal override bool IsOpaque => true;

            internal override ImageColors Colors => ImageColors.Srgb;

            internal override Bitmap? FallbackBitmap => _pixels;

            public void Write(Bitmap pixels) => (_pixels, _revision) = (pixels, _revision + 1);

            internal override Rect32 GetChangesSince(ref long revision)
            {
                var hasChanged = revision != _revision;
                revision = _revision;
                return hasChanged ? new(Point32.Zero, size) : Rect32.Empty;
            }

            internal override void EndRead()
            {
                if (--Readers < 0)
                {
                    throw new InvalidOperationException("Nobody reads this frame.");
                }
            }
        }
    }
}
