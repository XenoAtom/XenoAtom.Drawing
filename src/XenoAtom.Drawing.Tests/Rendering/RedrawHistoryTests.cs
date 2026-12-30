using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests which pixels <see cref="RedrawHistory"/> wants to be drawn again.</summary>
[TestClass]
public sealed class RedrawHistoryTests
{
    private static readonly Size32 s_size = new(2000, 1000);
    private static readonly GeometryPath s_star = new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80), new(60, 0), new(60, 80)]).Build();

    private static Matrix3x2F64 Move(double x, double y) => Matrix3x2F64.CreateTranslation(x, y);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWindowWithSeveralImages_AlwaysShowsTheLastFrame(bool asksForChanges)
    {
        // Each pixel of an image has the number of the change that it shows.
        var random = new Random(3);
        for (var run = 0; run < 60; run++)
        {
            var history = new RedrawHistory();
            var size = new Size32(random.Next(1, 24), random.Next(1, 24));
            var content = new int[32, 32];
            var images = new (int[,] Pixels, Size32 Size, int LastFrame)[random.Next(1, run % 3 == 0 ? 12 : 5)];
            Array.Fill(images, (new int[32, 32], default, -1));
            var (shown, partial, front) = (0, 0, -1);
            for (var frame = 1; frame <= 1000; frame++)
            {
                if (random.Next(40) == 0)
                {
                    size = new(random.Next(1, 24), random.Next(1, 24));
                }
                for (var changes = random.Next(4); changes > 0; changes--)
                {
                    Change(frame);
                }

                if (asksForChanges)
                {
                    if (!history.HasChanges(size))
                    {
                        Assert.AreEqual(size, images[front].Size);
                        Check(images[front].Pixels, $"Run {run}, frame {frame} without a change");
                        continue;
                    }
                    if (random.Next(6) == 0)
                    {
                        continue; // The window is hidden
                    }
                }

                // Often the images come one after the other, but not always.
                var index = random.Next(5) == 0 ? random.Next(images.Length) : frame % images.Length;
                ref var image = ref images[index];
                var age = image.LastFrame < 0 || image.Size != size || random.Next(50) == 0 ? 0 : shown - image.LastFrame + 1;
                var area = history.GetArea(size, age);
                if (random.Next(6) == 0)
                {
                    // Nobody sees this frame, and maybe the program never draws it.
                    if (random.Next(2) == 0)
                    {
                        Draw(image.Pixels, area);
                        image.LastFrame = -1;
                    }
                    continue;
                }
                Draw(image.Pixels, area);
                partial += area.IsEverything ? 0 : 1;
                if (random.Next(4) == 0)
                {
                    // Too late for this frame, but not for the next one
                    Change(frame);
                    if (asksForChanges)
                    {
                        history.HasChanges(random.Next(40) == 0 ? new(random.Next(24), random.Next(24)) : size);
                    }
                }
                else
                {
                    Check(image.Pixels, $"Run {run}, frame {frame}, age {age}, area {area}");
                }
                history.EndFrame(default);
                shown++;
                (image.Size, image.LastFrame, front) = (size, shown, index);
            }
            Assert.IsGreaterThan(images.Length > RedrawHistory.MaxAge ? 0 : 20, partial, $"Run {run}, {images.Length} images");

            void Check(int[,] pixels, string message)
            {
                for (var y = 0; y < size.Height; y++)
                {
                    for (var x = 0; x < size.Width; x++)
                    {
                        if (content[x, y] != pixels[x, y])
                        {
                            Assert.Fail($"{message}, pixel {x}, {y}: {pixels[x, y]} instead of {content[x, y]}");
                        }
                    }
                }
            }

            void Change(int number)
            {
                var (x, y) = (random.Next(32), random.Next(32));
                var rect = new Rect32(x, y, Math.Min(32, x + random.Next(6)), Math.Min(32, y + random.Next(6)));
                history.Add(rect);
                for (var i = rect.Top; i < rect.Bottom; i++)
                {
                    for (var j = rect.Left; j < rect.Right; j++)
                    {
                        content[j, i] = number;
                    }
                }
            }

            void Draw(int[,] pixels, PixelArea area)
            {
                for (var i = 0; i < area.Count; i++)
                {
                    var rect = Rect32.Intersect(area[i], new(0, 0, size.Width, size.Height));
                    Assert.IsTrue(area.IsEverything || rect == area[i], "The area is outside of the target.");
                    for (var y = rect.Top; y < rect.Bottom; y++)
                    {
                        for (var x = rect.Left; x < rect.Right; x++)
                        {
                            pixels[x, y] = content[x, y];
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void WithoutAKnownImage_EverythingIsDrawn()
    {
        var history = new RedrawHistory();
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
        history.EndFrame(default);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);
        foreach (var age in (int[])[0, -1, int.MinValue, 3, RedrawHistory.MaxAge + 1, int.MaxValue])
        {
            Assert.IsTrue(history.GetArea(s_size, age).IsEverything, $"{age}");
        }

        // The frame before had everything, also for an image that did not see it.
        Assert.IsTrue(history.GetArea(s_size, 2).IsEverything);
        for (var i = 0; i < 20; i++)
        {
            history.EndFrame(default);
        }
        Assert.IsTrue(history.GetArea(s_size, RedrawHistory.MaxAge).IsEmpty);
        Assert.IsTrue(history.GetArea(s_size, RedrawHistory.MaxAge + 1).IsEverything);
        Assert.IsTrue(history.GetArea(new(2000, 1001), 1).IsEverything);
        history.EndFrame(default);
        history.Add(new Rect32(-5, -5, 5000, 5000));
        Assert.IsTrue(history.GetArea(new(2000, 1001), 1).IsEverything, "All pixels of the target are everything.");
        history.EndFrame(default);
        history.Add(new Rect32(2000, 0, 5000, 5000));
        Assert.IsTrue(history.GetArea(new(2000, 1001), 1).IsEmpty, "This is outside.");
    }

    [TestMethod]
    public void HasChanges_LeavesTheAreaAsItIs()
    {
        // Both histories get the same frames, and only one is asked before.
        var random = new Random(5);
        var (asked, other, size) = (new RedrawHistory(), new RedrawHistory(), s_size);
        for (var frame = 0; frame < 2000; frame++)
        {
            size = random.Next(100) == 0 ? new(random.Next(500, 2000), 1000) : size;
            AddChanges();
            var hasChanges = asked.HasChanges(size);
            if (random.Next(2) == 0)
            {
                Assert.AreEqual(hasChanges, asked.HasChanges(size), "Only EndFrame says that the window has the changes.");
            }
            var age = random.Next(6);
            var area = other.GetArea(size, age);
            Assert.AreEqual(area, asked.GetArea(size, age));
            Assert.AreEqual(other.GetArea(size, 1).IsEmpty, !hasChanges);
            if (random.Next(5) == 0)
            {
                continue; // This frame is not shown
            }
            if (random.Next(4) == 0)
            {
                AddChanges(); // They are too late for this frame
            }
            asked.EndFrame(default);
            other.EndFrame(default);
        }

        void AddChanges()
        {
            for (var count = random.Next(3); count > 0; count--)
            {
                PixelArea area = random.Next(100) == 0 ? PixelArea.Everything : Rect32.FromSize(random.Next(2100), random.Next(1100), random.Next(300), random.Next(300));
                asked.Add(area);
                other.Add(area);
            }
        }
    }

    [TestMethod]
    public void HasChanges_KnowsWhatAHiddenWindowHasMissed()
    {
        var history = new RedrawHistory();
        Assert.IsTrue(history.HasChanges(s_size));
        history.EndFrame(default);
        Assert.IsFalse(history.HasChanges(s_size));
        Assert.IsFalse(history.HasChanges(s_size));

        // Nothing is drawn, although each frame changes something.
        for (var i = 0; i < 3; i++)
        {
            history.Add(new Rect32(i * 100, 0, i * 100 + 10, 10));
            Assert.IsTrue(history.HasChanges(s_size));
            Assert.IsTrue(history.HasChanges(s_size));
        }
        Assert.IsTrue(history.HasChanges(s_size), "This frame changes nothing, but the window lacks the others.");
        Assert.IsTrue(Contains(history.GetArea(s_size, 1), new(0, 0, 10, 10)) && Contains(history.GetArea(s_size, 1), new(100, 0, 110, 10)) && Contains(history.GetArea(s_size, 1), new(200, 0, 210, 10)));
        history.EndFrame(default);
        Assert.IsFalse(history.HasChanges(s_size));
    }

    [TestMethod]
    public void HasChanges_AfterGetArea_LeavesNewChangesToTheNextFrame()
    {
        var recorder = new PictureRecorder();
        AssertNextFrame(history => history.Add(new Rect32(500, 500, 510, 510)), s_size);
        AssertNextFrame(history => UpdateTo(history, 700), s_size);
        AssertNextFrame(history => history.Invalidate(), s_size);
        AssertNextFrame(_ => { }, new(s_size.Width - 1, s_size.Height));

        void AssertNextFrame(Action<RedrawHistory> change, Size32 nextSize)
        {
            var expected = GetNextArea(false);
            Assert.IsFalse(expected.IsEmpty);
            Assert.AreEqual(expected, GetNextArea(true));

            // The area of the frame after the one in which the change comes too late.
            PixelArea GetNextArea(bool asksForChanges)
            {
                var history = new RedrawHistory();
                UpdateTo(history, 0);
                Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
                history.EndFrame(default);

                UpdateTo(history, 100);
                Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty);
                change(history);
                if (asksForChanges)
                {
                    Assert.IsTrue(history.HasChanges(nextSize));
                    Assert.IsTrue(history.HasChanges(nextSize));
                }
                history.EndFrame(default);
                if (asksForChanges)
                {
                    Assert.IsTrue(history.HasChanges(nextSize));
                }
                var area = history.GetArea(nextSize, 1);
                history.EndFrame(default);
                Assert.IsFalse(history.HasChanges(nextSize));
                return area;
            }
        }

        void UpdateTo(RedrawHistory history, double x)
        {
            recorder.Clear();
            recorder.FillRect(new RectF64(x, 10, x + 20, 20), Colors.Red);
            history.Update(recorder, default);
        }
    }

    [TestMethod]
    public void HasChanges_KnowsThatAWholeFrameHadAnotherSize()
    {
        var history = new RedrawHistory();
        history.GetArea(s_size, 1);
        history.EndFrame(default);
        history.Add(new Rect32(0, 0, 10, 10));
        Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty);

        // This frame is dropped. The window has another size now, and the program draws all of it, without an area.
        Assert.IsTrue(history.HasChanges(new(s_size.Width - 1, s_size.Height)));
        history.EndFrame(default);

        Assert.IsTrue(history.HasChanges(s_size));
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
    }

    [TestMethod]
    public void HasChanges_IsEnoughForAProgramThatDrawsWholeFrames()
    {
        var (history, recorder) = (new RedrawHistory(), new PictureRecorder());
        Assert.IsTrue(DrawFrame(10, s_size, isShown: false));
        Assert.IsTrue(DrawFrame(10, s_size), "The first frame was not shown.");
        Assert.IsFalse(DrawFrame(10, s_size));
        Assert.IsTrue(DrawFrame(11, s_size));
        Assert.IsFalse(DrawFrame(11, s_size));
        Assert.IsTrue(DrawFrame(11, new(s_size.Width + 1, s_size.Height)));
        Assert.IsFalse(DrawFrame(11, new(s_size.Width + 1, s_size.Height)));
        Assert.IsFalse(DrawFrame(11, new(0, 5)), "There is nothing to draw into.");
        Assert.IsTrue(DrawFrame(11, s_size));
        history.Add(new Rect32(s_size.Width, 0, s_size.Width + 5, 5));
        Assert.IsFalse(DrawFrame(11, s_size), "This is outside.");
        history.Invalidate();
        Assert.IsTrue(DrawFrame(11, s_size));
        Assert.IsFalse(DrawFrame(11, s_size));

        bool DrawFrame(double x, Size32 size, bool isShown = true)
        {
            recorder.Clear();
            recorder.FillRect(new RectF64(x, 10, 20, 20), Colors.Red);
            history.Update(recorder, default);
            if (!history.HasChanges(size))
            {
                return false;
            }
            if (isShown)
            {
                history.EndFrame(default);
            }
            return true;
        }
    }

    [TestMethod]
    public void Invalidate_DrawsEachImageOnceMore()
    {
        var history = new RedrawHistory();
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(10, 10, 20, 20), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 4; i++)
        {
            history.Update(picture, default);
            history.GetArea(s_size, 1);
            history.EndFrame(default);
        }
        Check(1, 0);

        history.Invalidate();
        Check(0, 3);
        Check(0, 3); // The frame was not shown, so nothing has it yet
        history.EndFrame(default);

        // The last image has it, and the other two get it with their next turn
        Check(1, 2);
        history.EndFrame(default);
        Check(2, 1);

        // What comes after the area was asked for is for the next frame
        history.Invalidate();
        history.EndFrame(default);
        Check(0, 3);

        void Check(int emptyCount, int everythingCount)
        {
            history.Update(picture, default);
            for (var age = 1; age <= emptyCount + everythingCount; age++)
            {
                var area = history.GetArea(s_size, age);
                Assert.IsTrue(age <= emptyCount ? area.IsEmpty : area.IsEverything, $"{age}: {area}");
            }
        }
    }

    [TestMethod]
    [DataRow(RenderLimitKinds.Shapes)]
    [DataRow(RenderLimitKinds.Memory)]
    [DataRow(RenderLimitKinds.Paths | RenderLimitKinds.Memory)]
    public void AFrameThatLacksSomething_IsDrawnAgain(RenderLimitKinds limits)
    {
        var (history, hasMemory) = (new RedrawHistory(), (limits & RenderLimitKinds.Memory) == 0);
        var (complete, incomplete) = (new RenderResult { ReducedBy = limits & ~RenderLimitKinds.Memory }, new RenderResult { OmittedBy = limits });
        Rect32 change = new(10, 10, 20, 20);
        DrawFrame(complete);
        DrawFrame(complete, change);
        Assert.IsFalse(history.HasChanges(s_size), "A lower quality is no reason to draw it again.");

        // Something else can have left room for what is missing, or the memory can be there now.
        DrawFrame(incomplete, change);
        Assert.AreEqual(!hasMemory, history.HasChanges(s_size));
        history.Add(new Rect32(s_size.Width, 0, s_size.Width + 5, 5));
        Assert.AreEqual(!hasMemory, history.HasChanges(s_size), "This change is outside.");
        DrawFrame(incomplete, change, isEverything: true);
        DrawFrame(incomplete, change, isEverything: true);

        // A frame that is dropped changes nothing.
        history.Add(change);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
        DrawFrame(complete, change, isEverything: true);
        Assert.IsFalse(history.HasChanges(s_size));

        // An image that was not shown for two frames needs the complete one between them.
        history.Add(change);
        Assert.IsFalse(history.GetArea(s_size, 1).IsEverything);
        Assert.IsTrue(history.GetArea(s_size, 2).IsEverything);
        DrawFrame(complete, change);

        // Without a change, an image with an older frame only gets what it lacks. The next change still draws everything.
        DrawFrame(new() { OmittedBy = RenderLimitKinds.Shapes }, change);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);
        Assert.AreEqual(new PixelArea(change), history.GetArea(s_size, 2));
        history.EndFrame(complete);
        DrawFrame(complete, change, isEverything: true);
        DrawFrame(complete, change);

        void DrawFrame(RenderResult result, Rect32 change = default, bool isEverything = false)
        {
            history.Add(change);
            if (change != default)
            {
                Assert.AreEqual(isEverything ? PixelArea.Everything : new PixelArea(change), history.GetArea(s_size, 1));
            }
            Assert.IsTrue(history.HasChanges(s_size));
            history.EndFrame(result);
        }
    }

    [TestMethod]
    public void AFrameWithLessQualityForLackOfMemory_IsDrawnAgainWithTheNextChange()
    {
        var history = new RedrawHistory();
        Rect32 change = new(10, 10, 20, 20);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
        for (var i = 0; i < 2; i++)
        {
            history.EndFrame(new() { ReducedBy = RenderLimitKinds.Memory });
            Assert.IsFalse(history.HasChanges(s_size), "A lower quality is no reason to draw it again.");
            history.Add(change);
            Assert.IsTrue(history.GetArea(s_size, 1).IsEverything, "The memory can be there now, and a part of an image would look different from the rest.");
        }
        history.EndFrame(default);
        history.Add(change);
        Assert.AreEqual(new PixelArea(change), history.GetArea(s_size, 1));
    }

    [TestMethod]
    public void AShapeWithoutAPlace_ComesBackWhenOthersLeaveIt()
    {
        // The last shape has no place because of many others beside it. When they leave, nothing changes at its own place.
        const int count = 400;
        var renderer = new BitmapRenderer(CellLimits.Default with { Items = count });
        var target = new WritableBitmap(new(64, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.Black };
        var (history, recorder) = (new RedrawHistory(), new PictureRecorder());
        Assert.AreEqual((RenderLimitKinds.Shapes, false), DrawFrame(count));
        Assert.AreEqual((RenderLimitKinds.None, true), DrawFrame(1));

        (RenderLimitKinds OmittedBy, bool HasLast) DrawFrame(int others)
        {
            recorder.Clear();
            for (var i = 0; i < others; i++)
            {
                recorder.FillEllipse(new(0, 0, 6, 6), Colors.Red.WithAlpha(0.5));
            }
            recorder.FillEllipse(new(8, 8, 16, 16), Colors.White); // In the same cell, so no part of the frame has less of them
            history.Update(recorder, options);
            var result = renderer.Render(target, recorder, options with { Area = history.GetArea(target.Size, 1) });
            history.EndFrame(result);
            using var pixels = target.LockRead();
            return (result.OmittedBy, pixels.GetRow(12)[12 * 4] == byte.MaxValue);
        }
    }

    [TestMethod]
    public void TheSameContent_ChangesNothing()
    {
        var path = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(50, 0)).LineTo(new(0, 50)).Close().Build();
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        var bitmap = new Bitmap(new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[8]);
        var pattern = new ImagePattern(bitmap) { Source = new RectF64(0, 0, 1, 1), TileX = ImageTile.Repeat };
        var recorder = new PictureRecorder();
        Record();
        var kept = recorder.Finish();
        CheckNothing(Record);
        CheckNothing(() =>
        {
            recorder.Draw(kept);
            recorder.Draw(kept, Move(100, 100));
        });

        // A finished picture and a recorder with the same content are the same too.
        var history = new RedrawHistory();
        Record();
        history.Update(recorder, default);
        recorder.Clear();
        history.GetArea(s_size, 0);
        history.EndFrame(default);
        Record();
        history.Update(recorder.Finish(), default);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);

        void Record()
        {
            recorder.FillRect(new(0, 0, 100, 100), Colors.Red);
            recorder.FillRoundedRect(new(new(0, 0, 100, 100), new SizeF64(5, 6)), gradient);
            recorder.FillRoundedRect(new(new(0, 0, 100, 100), new SizeF64(1, 2), new SizeF64(3, 4), new SizeF64(5, 6), new SizeF64(7, 8)), Colors.Red, Move(3, 4));
            recorder.StrokeEllipse(new(10, 10, 60, 50), new Stroke(3) { Dashes = [1, 2] }, Colors.Teal);
            recorder.StrokeLine(new(0, 0), new(100, 50), new Stroke(2), Colors.Gold);
            recorder.Fill(path, FillRule.EvenOdd, pattern);
            recorder.Fill(new PathBuilder().AddPath(path), Colors.Gold, Move(50, 50));
            using (recorder.Clip(new PathBuilder().AddPath(s_star)))
            using (recorder.Clip(path, Move(4, 4)))
            using (recorder.ClipOut(new RectF64(10, 10, 20, 20)))
            {
                recorder.DrawImage(bitmap, new(0, 0, 200, 100));
                recorder.DrawImage(bitmap, new(0, 0, 200, 100), new() { NineSliceCenter = new(1, 0, 2, 1), Opacity = 0.5f });
                recorder.DrawImage(bitmap, new(0, 0, 200, 100), new() { NineSliceCenter = new(1, 0, 2, 1), TintColor = Colors.Red });
                recorder.DrawImage(bitmap, new(0, 0, 200, 100), new() { Source = new(1, 0, 2, 1), ReadsBesideSource = true, TintColor = Colors.Teal });
                using (recorder.Layer(new LayerOptions { Opacity = 0.5f, BlendMode = BlendMode.Multiply }))
                {
                    recorder.FillRect(new(0, 0, 50, 50), Colors.Red);
                    recorder.FillEllipse(new(0, 0, 50, 50), Colors.Blue);
                }
            }
        }

        void CheckNothing(Action record)
        {
            var history = new RedrawHistory();
            for (var i = 0; i < 4; i++)
            {
                recorder.Clear();
                record();
                history.Update(recorder, default);
                var area = history.GetArea(s_size, 1);
                Assert.IsTrue(i == 0 ? area.IsEverything : area.IsEmpty, $"Frame {i}: {area}");
                history.EndFrame(default);
            }
            recorder.Clear();
        }
    }

    [TestMethod]
    public void Glyphs_AreComparedByWhatTheyDraw()
    {
        var font = new Testing.InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 700)).Build()).Add(2, new PathBuilder().AddRect(new(0, 0, 400, 700)).Build());
        var other = new Testing.InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 700)).Build());
        uint[] glyphs = [1, 2, 1];
        PointF64[] positions = [new(100, 50), new(110, 50), new(120, 50)];
        var first = Record(new(font, 20, glyphs, positions));

        // Another object, or none
        Assert.IsTrue(GetArea(first, Record(new(font, 20, glyphs, positions)), default).IsEmpty);
        Assert.IsTrue(GetArea(first, Record(new(font, 20, glyphs, positions, new GlyphRotation[3])), default).IsEmpty);

        CheckChange(new(font, 20, [1, 1, 1], positions));
        CheckChange(new(font, 20, glyphs, [positions[0], new(110.5, 50), positions[2]]));
        CheckChange(new(font, 20, glyphs, positions, [default, default, new(0.1)]));
        CheckChange(new(font, 20.5, glyphs, positions));
        CheckChange(new(other, 20, glyphs, positions));
        CheckChange(new(font, 20, glyphs[..2], positions.AsSpan(0, 2)));
        CheckChange(new GlyphSpan(font, 20, glyphs, positions) { IsVertical = true });

        // Too many to compare all of them: the last ones count as changed.
        var many = new uint[600_000];
        var places = new PointF64[many.Length];
        Array.Fill(many, 1u);
        Array.Fill(places, new(10, 20));
        var area = GetArea(RecordTwo(), RecordTwo(), default);
        Assert.IsFalse(area.IsEmpty || area.IsEverything);
        Assert.AreEqual(1, area.Count);
        Assert.IsGreaterThan(400, area[0].Left);

        void CheckChange(GlyphSpan span)
        {
            var area = GetArea(first, Record(span), default);
            Assert.AreEqual(1, area.Count);
            Assert.IsTrue(new Rect32(70, 20, 160, 80).Contains(area[0]), $"{area}");
        }

        static Picture Record(GlyphSpan span)
        {
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(span, Colors.Red);
            return recorder.Finish();
        }

        Picture RecordTwo()
        {
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(new GlyphSpan(font, 20, many, places), Colors.Red);
            recorder.DrawGlyphs(new GlyphSpan(font, 20, many, places), Colors.Red, Move(500, 0));
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void PathsWithTheSamePoints_AreTheSame()
    {
        // As a canvas does it, which makes its paths again for each frame. It does not matter which of them are copies, and which are new objects.
        var recorder = new PictureRecorder();
        foreach (var isStroke in (bool[])[false, true])
        {
            for (var kinds = 0; kinds < 4; kinds++)
            {
                Assert.IsTrue(GetArea(200, kinds, isStroke, -1).IsEmpty);

                // One point that moves, also if it is in the middle and the bounds stay the same
                foreach (var point in (int[])[0, 100, 150, 199])
                {
                    var area = GetArea(200, kinds, isStroke, point);
                    Assert.AreEqual(1, area.Count, $"{kinds}, {point}: {area}");
                    Assert.IsTrue(area[0].Contains(new Rect32(100, 100, 299, 150)) && new Rect32(90, 90, 310, 160).Contains(area[0]), $"{kinds}, {point}: {area}");
                }
            }
        }

        // There is a limit, so that a comparison never takes long. The paths beyond it count as changed.
        Assert.IsTrue(GetArea(1 << 19, 0, false, -1).IsEmpty);
        Assert.IsFalse(GetArea((1 << 20) + 1, 0, false, -1).IsEmpty);

        // The first bit of the kinds is for the first frame, and the second one for the second frame: a copy, or an object.
        PixelArea GetArea(int count, int kinds, bool isStroke, int movedPoint)
        {
            var history = new RedrawHistory();
            Update(CreateZigzag(count, -1), (kinds & 1) != 0);
            history.GetArea(s_size, 0);
            history.EndFrame(default);
            Update(CreateZigzag(count, movedPoint), (kinds & 2) != 0);
            return history.GetArea(s_size, 1);

            void Update(PathBuilder path, bool isObject)
            {
                recorder.Clear();
                recorder.FillRect(new(0, 0, 400, 400), Colors.White);
                switch (isStroke, isObject)
                {
                    case (false, false):
                        recorder.Fill(path, Colors.Red);
                        break;
                    case (false, true):
                        recorder.Fill(path.Build(), Colors.Red);
                        break;
                    case (true, false):
                        recorder.Stroke(path, new Stroke(1) { Join = LineJoin.Bevel }, Colors.Red);
                        break;
                    default:
                        recorder.Stroke(path.Build(), new Stroke(1) { Join = LineJoin.Bevel }, Colors.Red);
                        break;
                }
                history.Update(recorder, default);
            }
        }

        // From 100 to 299, and between 100 and 150
        static PathBuilder CreateZigzag(int count, int movedPoint)
        {
            var path = new PathBuilder();
            for (var i = 0; i < count; i++)
            {
                var point = new PointF64(100 + i % 200, i == movedPoint ? 125 : i % 2 == 0 ? 100 : 150);
                _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
            }
            return path;
        }
    }

    [TestMethod]
    public void OneChange_IsAroundItsObject()
    {
        // Each case has one object between others, before and after.
        RectF64 rect = new(500, 300, 600, 400);
        Check("color", new(498, 298, 602, 402), r => r.FillRect(rect, Colors.Red), r => r.FillRect(rect, Colors.Blue));
        Check("opacity", new(498, 298, 602, 402), r => r.FillRect(rect, Colors.Red), r => r.FillRect(rect, Colors.Red.WithAlpha(0.5f)));
        Check("added", new(498, 298, 602, 402), _ => { }, r => r.FillEllipse(rect, Colors.Red));
        Check("removed", new(498, 298, 602, 402), r => r.FillEllipse(rect, Colors.Red), _ => { });
        Check("moved", new(498, 298, 612, 402), r => r.FillEllipse(rect, Colors.Red), r => r.FillEllipse(rect, Colors.Red, Move(10, 0)));
        Check("other kind", new(498, 298, 602, 402), r => r.FillRect(rect, Colors.Red), r => r.FillEllipse(rect, Colors.Red));
        Check("rule", new(498, 298, 602, 382), r => r.Fill(s_star, FillRule.EvenOdd, Colors.Red, Move(500, 300)), r => r.Fill(s_star, FillRule.NonZero, Colors.Red, Move(500, 300)));
        Check("clip", new(500, 300, 550, 400), r => Clip(r, new(500, 300, 540, 400)), r => Clip(r, new(500, 300, 550, 400)));
        Check("order", new(498, 298, 602, 402), r => { r.FillRect(rect, Colors.Red); r.FillEllipse(rect, Colors.Blue); }, r => { r.FillEllipse(rect, Colors.Blue); r.FillRect(rect, Colors.Red); });

        // The options of an image
        var bitmap = new Bitmap(new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[8]);
        ImageOptions[] images = [default, new() { TintColor = Colors.Red }, new() { TintColor = Colors.Blue }, new() { TintColor = Colors.Blue, ReadsBesideSource = true }, new() { Filter = ImageFilter.Pixelated }];
        for (var i = 1; i < images.Length; i++)
        {
            Check($"image {i}", new(498, 298, 602, 402), r => r.DrawImage(bitmap, rect, images[i - 1]), r => r.DrawImage(bitmap, rect, images[i]));
        }

        // A stroke reaches beyond its path, and its matrix makes it wider.
        Check("stroke", new(488, 288, 612, 412), r => r.StrokeRect(rect, new Stroke(20), Colors.Red), r => r.StrokeRect(rect, new Stroke(20), Colors.Blue));
        Check("wide stroke", new(488, 288, 612, 412), r => r.StrokeLine(new(50, 30), new(60, 40), new Stroke(2), Colors.Red, Matrix3x2F64.CreateScale(10)), _ => { });

        // A kept picture, and what is in it
        Check("picture", new(498, 298, 602, 402), r => r.Draw(GetPicture(Colors.Red), Move(480, 280)), r => r.Draw(GetPicture(Colors.Blue), Move(480, 280)));
        Check("picture that moves", new(458, 258, 1472, 872), r => r.Draw(GetPicture(Colors.Red), Move(460, 260)), r => r.Draw(GetPicture(Colors.Red), Move(470, 270)));
        Check("layer", new(498, 298, 602, 402), r => Layer(r, 0.5f, Colors.Red), r => Layer(r, 0.5f, Colors.Blue));
        Check("opacity of a layer", new(448, 248, 652, 452), r => Layer(r, 0.5f, Colors.Red), r => Layer(r, 0.6f, Colors.Red));

        // The matrix of a layer moves what is in it. Only a change in it is searched, and at its place.
        foreach (var opacity in (float[])[1, 0.5f])
        {
            Check("layer that moves", new(448, 248, 662, 452), r => Layer(r, opacity, Colors.Red, 0), r => Layer(r, opacity, Colors.Red, 10));
            Check("change in a layer with a matrix", new(518, 298, 622, 402), r => Layer(r, opacity, Colors.Red, 20), r => Layer(r, opacity, Colors.Blue, 20));
        }

        // A renderer can mix a shape without a layer if it is alone. So a second one changes its pixels too, but a third one does not.
        Check("second shape with a mode", new(498, 298, 722, 402), r => Blended(r, 1), r => Blended(r, 2));
        Check("third shape with a mode", new(748, 298, 772, 322), r => Blended(r, 2), r => Blended(r, 3));

        void Blended(PictureRecorder recorder, int count)
        {
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
            {
                recorder.FillRect(rect, Colors.Red);
                for (var i = 1; i < count; i++)
                {
                    recorder.FillEllipse(new(650 + i * 50, 300, 670 + i * 50, 320), Colors.Blue);
                }
            }
        }

        void Clip(PictureRecorder recorder, RectF64 clip)
        {
            using (recorder.Clip(clip))
            {
                recorder.FillRect(rect, Colors.Red);
            }
        }

        static Picture GetPicture(Color color)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 1000, 600), Colors.White);
            recorder.FillRect(new(20, 20, 120, 120), color);
            recorder.FillRect(new(900, 20, 1000, 600), Colors.Gold);
            return recorder.Finish();
        }

        void Layer(PictureRecorder recorder, float opacity, Color color, double x = 0)
        {
            using (recorder.Layer(new LayerOptions { Opacity = opacity }, Move(x, 0)))
            {
                recorder.FillRect(new(450, 250, 650, 450), Colors.White);
                recorder.FillRect(rect, color);
                recorder.FillEllipse(new(450, 250, 650, 450), Colors.Gold);
            }
        }

        // The area has all of the expected pixels, and not many more.
        static void Check(string name, Rect32 expected, Action<PictureRecorder> before, Action<PictureRecorder> after)
        {
            var area = GetArea(Record(before), Record(after), default);
            Assert.AreEqual(1, area.Count, $"{name}: {area}");
            Assert.IsTrue(area[0].Contains(expected) && expected.Inflate(2).Contains(area[0]), $"{name}: {area} instead of {expected}");

            Picture Record(Action<PictureRecorder> record)
            {
                var recorder = new PictureRecorder();
                recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
                for (var i = 0; i < 20; i++)
                {
                    recorder.FillEllipse(new(i * 100, 0, i * 100 + 50, 1000), Colors.Teal);
                }
                record(recorder);
                for (var i = 0; i < 20; i++)
                {
                    recorder.FillEllipse(new(0, i * 50, 2000, i * 50 + 20), Colors.Red.WithAlpha(0.1f));
                }
                return recorder.Finish();
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(0.5)]
    public void ALayerThatMoves_CostsOnlyItsOwnPixels(double opacity)
    {
        // Each of its shapes has another place, and there are too many to compare. But they are in one command, whose matrix is all that changes.
        var recorder = new PictureRecorder();
        var area = GetArea(Record(100), Record(1500), default);
        Assert.AreEqual(2, area.Count, $"{area}");
        Assert.IsTrue(new Rect32(98, 98, 402, 402).Contains(area[0]) && area[0].Contains(new Rect32(100, 100, 400, 400)), $"{area}");
        Assert.IsTrue(new Rect32(1498, 98, 1802, 402).Contains(area[1]) && area[1].Contains(new Rect32(1500, 100, 1800, 400)), $"{area}");

        Picture Record(double x)
        {
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            using (recorder.Layer(new LayerOptions { Opacity = opacity }, Move(x, 100)))
            {
                for (var i = 0; i < 900; i++)
                {
                    recorder.FillRect(RectF64.FromSize(i % 30 * 10, i / 30 * 10, 10, 10), i % 7 < 3 ? Colors.Teal : Colors.Gold);
                }
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void ChangesFarFromEachOther_StayApart()
    {
        var recorder = new PictureRecorder();
        var area = GetArea(Record(0, 0), Record(1, 1), default);
        Assert.AreEqual(2, area.Count);
        Assert.IsTrue(new Rect32(5, 5, 25, 45).Contains(area[0]), $"{area}");
        Assert.IsTrue(new Rect32(1895, 965, 2000, 1000).Contains(area[1]), $"{area}");

        Picture Record(int caret, int clock)
        {
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            if (caret != 0)
            {
                recorder.FillRect(new(10, 10, 12, 40), Colors.Black);
            }
            for (var i = 0; i < 300; i++)
            {
                recorder.FillRect(new(0, i * 3, 2000, i * 3 + 1), Colors.Teal);
            }
            recorder.FillRect(new(1900, 970, 1990, 990), clock == 0 ? Colors.Red : Colors.Blue);
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void WiderLayer_DoesNotChangeItsSlantedShadow()
    {
        var before = Record(false);
        var after = Record(true);
        foreach (var area in new[] { GetArea(before, after, default), GetArea(after, before, default) })
        {
            // The shadow ends at its own bounds, so there is nothing beside them that a wider layer could show.
            Assert.AreEqual(1, area.Count);
            Assert.IsTrue(new Rect32(18, 98, 32, 112).Contains(area[0]), $"{area}");
        }

        static Picture Record(bool wider)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(0.75f))
            {
                recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.Black, Blur = 0.02 }, new Matrix3x2F64(1, 0, 50, 1, 100, 50.4));
                recorder.FillRect(new(100, 100, 110, 110), Colors.Teal);
                if (wider)
                {
                    recorder.FillRect(new(20, 100, 30, 110), Colors.Red);
                }
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(30)]
    public void MovingACardWithAShadow_OnlyChangesTheCard(int degrees)
    {
        var card = new PictureRecorder();
        var rect = new RectF64(0, 0, 90, 50);
        card.DrawShadow(rect, new Shadow { Color = Colors.Black, Blur = 8 });
        card.FillRect(rect, Colors.White);
        var picture = card.Finish();
        var before = Record(200);
        var after = Record(220);
        foreach (var area in new[] { GetArea(before, after, default), GetArea(Picture.Empty, after, default), GetArea(before, Picture.Empty, default) })
        {
            Assert.AreEqual(1, area.Count);
            Assert.IsTrue(new Rect32(140, 160, 340, 325).Contains(area[0]), $"{area}");
        }

        Picture Record(int x)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(picture, Matrix3x2F64.CreateRotation(degrees * Math.PI / 180) * Move(x, 200));
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AnEmptyClipOut_HasNoShapeToCompare()
    {
        Assert.IsTrue(GetArea(Record(null), Record(null), default).IsEmpty);

        // The first numbers of the picture are not the ones of the clip. Only the rectangle moves, and an area has a margin.
        var area = GetArea(Record(100), Record(300), default);
        Assert.IsFalse(area.IsEmpty);
        for (var i = 0; i < area.Count; i++)
        {
            Assert.IsGreaterThan(490, area[i].Top, $"{area}");
        }

        static Picture Record(int? x)
        {
            var recorder = new PictureRecorder();
            if (x is { } left)
            {
                recorder.FillRect(new(left, 500, left + 50, 550), Colors.Teal);
            }
            using (recorder.ClipOut(RectF64.Empty))
            {
                recorder.Fill(s_star, Colors.Red);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void AnOpenLayerInAnEmptyClip_HasNoShapeToCompare()
    {
        var (recorder, history) = (new PictureRecorder(), new RedrawHistory());
        for (var frame = 0; frame < 2; frame++)
        {
            recorder.Clear();
            recorder.Clip(new PathBuilder().Build());
            recorder.Layer(0.5f);
            recorder.FillRect(new(10, 10, 20, 20), Colors.Red);
            history.Update(recorder, default);
            Assert.AreEqual(frame > 0, history.GetArea(s_size, 1).IsEmpty);
            history.EndFrame(default);
        }
    }

    [TestMethod]
    public void AModeThatReachesOut_ChangesEverythingInItsClip()
    {
        var recorder = new PictureRecorder();
        Assert.IsTrue(GetArea(Record(Colors.Red, false), Record(Colors.Red, false), default).IsEmpty);

        // Another shape in the layer changes only its pixels, but another opacity changes all that the layer hides.
        var area = GetArea(Record(Colors.Red, false), Record(Colors.Blue, false), default);
        Assert.IsTrue(new Rect32(95, 95, 155, 155).Contains(area[0]), $"{area}");
        Assert.IsTrue(GetArea(Record(Colors.Red, false), Record(Colors.Red, false, 0.5f), default).IsEverything);
        area = GetArea(Record(Colors.Red, true), Record(Colors.Red, true, 0.5f), default);
        Assert.AreEqual(1, area.Count);
        Assert.AreEqual(new Rect32(50, 50, 400, 300), area[0]);

        // Without any mode, the renderer can take another way for all pixels.
        Assert.IsTrue(GetArea(Record(Colors.Red, true), Record(null, true), default).IsEverything);

        Picture Record(Color? color, bool hasClip, float opacity = 1)
        {
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            using (recorder.Clip(hasClip ? new RectF64(50, 50, 400, 300) : new RectF64(-1e9, -1e9, 1e9, 1e9)))
            {
                if (color is { } value)
                {
                    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.SourceIn, Opacity = opacity }))
                    {
                        recorder.FillRect(new(100, 100, 150, 150), value);
                        recorder.FillRect(new(200, 100, 250, 150), Colors.Gold);
                    }
                }
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void ChangingOnlyTheBlurOverride_RedrawsTheEffect()
    {
        var recorder = new PictureRecorder();
        var rect = new RectF64(100, 100, 200, 200);
        foreach (var effect in (Action<BlurQuality>[])[
            quality => DrawLayer(new() { Blur = 16, BlurQuality = quality }),
            quality => recorder.DrawBackdrop(rect, new Backdrop { Blur = 16, BlurQuality = quality }),
            quality => DrawLayer(new() { Filter = new BlurFilter(16) { Quality = quality } }),
            quality => DrawLayer(new() { BackdropFilter = new BlurFilter(16) { Quality = quality }, BackdropArea = rect }),
            quality => DrawLayer(new() { Filter = new DropShadowFilter(new(4, 5), 16, Colors.Black) { Quality = quality } }),
        ])
        {
            var before = Record(BlurQuality.Exact);
            var after = Record(BlurQuality.Fast);
            Assert.IsFalse(GetArea(before, after, default).IsEmpty);

            Picture Record(BlurQuality quality)
            {
                recorder.FillRect(new(0, 0, 150, 150), Colors.Blue);
                effect(quality);
                return recorder.Finish();
            }
        }

        void DrawLayer(LayerOptions options)
        {
            using var layer = recorder.Layer(options);
            recorder.FillEllipse(rect, Colors.Red);
        }
    }

    [TestMethod]
    public void OtherOptions_ChangeEverything()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
        var picture = recorder.Finish();
        RenderOptions options = new() { Transform = Matrix3x2F64.CreateScale(2), Background = Colors.White };
        Assert.IsTrue(GetArea(picture, picture, options).IsEmpty);
        foreach (var other in (RenderOptions[])[options with { Transform = Matrix3x2F64.CreateScale(2.01) }, options with { Background = Colors.Black }, options with { Background = null },
                     options with { BlendSpace = BlendSpace.EncodedSrgb }, options with { TextWeightCorrection = 0.5 }, options with { IsSmallTextFitted = false },
                     options with { SubpixelOrder = SubpixelOrder.Rgb }, options with { BlurQuality = BlurQuality.Fast }, options with { IsPrecise = true }])
        {
            Assert.IsTrue(GetArea(picture, picture, options, other).IsEverything);
        }

        // A matrix that draws nothing
        Assert.IsTrue(GetArea(picture, picture, options with { Transform = Matrix3x2F64.CreateScale(double.NaN) }).IsEverything);
    }

    [TestMethod]
    public void MatricesThatAreNotFinite_DrawEverything()
    {
        var bitmap = new WritableBitmap(new(10, 10), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Blur = 3 }))
        {
            recorder.DrawImage(bitmap, new(0, 0, 10, 10));
        }
        recorder.FillRect(new(20, 0, 40, 10), new ImagePattern(bitmap));
        var picture = recorder.Finish();
        foreach (var value in (double[])[double.NaN, double.PositiveInfinity, double.MaxValue, 0])
        {
            var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(value) };
            var history = new RedrawHistory();
            history.Update(picture, options);
            Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
            history.EndFrame(default);
            using (bitmap.LockWrite())
            {
            }
            history.Update(picture, options);
            Assert.IsTrue(double.IsFinite(value) || history.GetArea(s_size, 1).IsEverything);
        }
    }

    [TestMethod]
    public void OnlyTheWrittenPixels_OfABitmapChange()
    {
        var bitmap = new WritableBitmap(new(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new(0, 0, 100, 100));
        var inner = recorder.Finish();
        recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
        recorder.Draw(inner, Matrix3x2F64.CreateScale(4) * Move(100, 200));
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(1000, 0, 1100, 1000), Colors.White);
            recorder.DrawImage(bitmap, new(1000, 0, 1025, 25));
        }
        recorder.FillEllipse(new(1500, 500, 1600, 600), new ImagePattern(bitmap));
        var picture = recorder.Finish();

        // The first frame draws everything, also with another matrix. After it, the pixels of the bitmap are known.
        var history = new RedrawHistory();
        foreach (var options in (RenderOptions[])[new() { Transform = Move(1, 0) }, default])
        {
            history.Update(picture, options);
            Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
            history.EndFrame(default);
            history.Update(picture, options);
            Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);
        }

        using (bitmap.LockWrite(new(50, 50, 60, 52)))
        {
        }
        history.Update(picture, default);
        var area = history.GetArea(s_size, 1);
        history.EndFrame(default);
        Assert.IsTrue(Contains(area, new(300, 400, 340, 408)), $"{area}");
        Assert.IsTrue(Contains(area, new(1012, 12, 1016, 14)), $"{area}");
        Assert.IsTrue(Contains(area, new(1500, 500, 1600, 600)), $"{area}");
        Assert.IsFalse(Contains(area, new(100, 200, 101, 201)), $"{area}");
        Assert.IsFalse(Contains(area, new(1050, 500, 1051, 501)), $"{area}");
        history.Update(picture, default);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);

        // This thread cannot read what it writes. Afterwards nobody knows what has changed.
        using (bitmap.LockWrite())
        {
        }
        using (bitmap.LockRead())
        {
            Assert.Throws<InvalidOperationException>(() => history.Update(picture, default));
        }
        Assert.IsTrue(history.GetArea(s_size, 1).IsEverything);
    }

    [TestMethod]
    public void AKeptPictureWithABitmap_CanHaveAnotherPlaceInTheList()
    {
        var bitmap = new WritableBitmap(new(10, 10), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var pattern = new ImagePattern(bitmap);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new(100, 100, 110, 110));
        var kept = recorder.Finish();
        var history = new RedrawHistory();
        for (var i = 0; i < 20; i++)
        {
            // The objects before it are others in each frame.
            for (var k = 0; k < i * 7 % 5; k++)
            {
                recorder.FillEllipse(new(500, 500, 510, 510), pattern);
            }
            recorder.Draw(kept);
            using (bitmap.LockWrite(new(2, 2, 4, 4)))
            {
            }
            history.Update(recorder, default);
            recorder.Clear();
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            Assert.IsTrue(area.IsEverything == (i == 0) && Contains(area, new(102, 102, 104, 104)), $"Frame {i}: {area}");
        }
    }

    [TestMethod]
    public void MoreChangesThanTheHistoryOfABitmap_ChangeAllOfIt()
    {
        var bitmap = new WritableBitmap(new(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new(0, 0, 100, 100));
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        history.Update(picture, default);
        history.Update(picture, default);
        history.GetArea(s_size, 1);
        history.EndFrame(default);
        for (var i = 0; i < 40; i++)
        {
            using (bitmap.LockWrite(new(0, 0, 1, 1)))
            {
            }
            _ = bitmap.Revision;
        }
        history.Update(picture, default);
        Assert.IsTrue(Contains(history.GetArea(s_size, 1), new(0, 0, 100, 100)));
    }

    [TestMethod]
    public void ManyChanges_AreEverything()
    {
        var recorder = new PictureRecorder();
        var area = GetArea(Record(0), Record(1), default);
        Assert.IsTrue(area.IsEverything);

        // In a picture of its own, it is all of this picture.
        area = GetArea(Draw(Record(0)), Draw(Record(1)), default);
        Assert.AreEqual(1, area.Count);
        Assert.IsTrue(area[0].Contains(new Rect32(100, 0, 199, 301)) && new Rect32(95, 0, 210, 310).Contains(area[0]), $"{area}");

        Picture Record(double x)
        {
            for (var i = 0; i < 3000; i++)
            {
                recorder.FillRect(new(x + i % 99, i * 0.1, x + i % 99 + 1, i * 0.1 + 1), Colors.Red);
            }
            return recorder.Finish();
        }

        Picture Draw(Picture picture)
        {
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            recorder.Draw(picture, Move(100, 0));
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void PicturesThatDrawEachOther_EndInTime()
    {
        // 2^63 rectangles, which differ or have an image that can change
        var bitmap = new WritableBitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var (first, second, live) = (Create(r => r.FillRect(new(0, 0, 1, 1), Colors.Red)), Create(r => r.FillRect(new(0, 0, 1, 1), Colors.Blue)), Create(r => r.DrawImage(bitmap, new(0, 0, 1, 1))));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.IsTrue(GetArea(first, second, default).IsEverything);
        Assert.IsTrue(GetArea(live, live, default).IsEverything);
        var area = GetArea(CreateLayers(Colors.Red), CreateLayers(Colors.Blue), default);
        Assert.IsTrue(area is { IsEverything: false, Count: 1 } && area[0].Contains(new Rect32(0, 0, 10, 10)), $"{area}");
        Assert.IsLessThan(20, watch.Elapsed.TotalSeconds);

        static Picture Create(Action<PictureRecorder> record)
        {
            var recorder = new PictureRecorder();
            record(recorder);
            var picture = recorder.Finish();
            for (var i = 1; i < Picture.MaxDepth; i++)
            {
                recorder.Draw(picture);
                recorder.Draw(picture, Move(1, 1));
                picture = recorder.Finish();
            }
            return picture;
        }

        static Picture CreateLayers(Color color)
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < 10_000; i++)
            {
                recorder.Layer(0.99f);
                recorder.FillRect(new(0, 0, 10, 10), color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void ARecorder_CanBeUsedAgainAfterTheCall()
    {
        var recorder = new PictureRecorder();
        var history = new RedrawHistory();
        for (var i = 0; i < 10; i++)
        {
            recorder.Clear();
            Record(i);
            history.Update(recorder, default);

            // The next pictures in the same memory
            recorder.Clear();
            for (var j = 0; j < 50; j++)
            {
                recorder.FillEllipse(new(j, j, j + 500, j + 500), Colors.Red, Move(j, 0));
            }
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            if (i > 0)
            {
                Assert.AreEqual(1, area.Count, $"{area}");
                Assert.IsTrue(area[0].Contains(new Rect32(i * 10 - 10, 100, i * 10 + 2, 130)) && area[0].Width < 24, $"{area}");
            }
        }

        void Record(int caret)
        {
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            using (recorder.Layer(0.9f))
            using (recorder.Clip(new RectF64(0, 0, 1000, 1000)))
            {
                recorder.FillRect(new(caret * 10, 100, caret * 10 + 2, 130), Colors.Black);
                recorder.FillRect(new(0, 500, 1000, 700), Colors.Gold, Move(1, 0));
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Frames_AllocateNothing(bool isRecorder)
    {
        var bitmap = new WritableBitmap(new(10, 10), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 100; i++)
        {
            recorder.StrokeRect(new(i, i, i + 50, i + 50), new Stroke(1), Colors.Red, Move(i, 0));
        }
        var control = recorder.Finish();
        Picture[] pictures = [Record(0).Finish(), Record(1).Finish()];
        var history = new RedrawHistory();
        for (var i = 0; i < 2; i++)
        {
            Frame(i);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 2; i < 40; i++)
        {
            Frame(i);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame(int i)
        {
            using (bitmap.LockWrite(new(i % 8, 0, 9, 9)))
            {
            }
            if (isRecorder)
            {
                history.Update(Record(i % 2), default);
            }
            else
            {
                history.Update(pictures[i % 2], default);
            }
            history.GetArea(s_size, 1 + i % 3);
            history.EndFrame(default);
        }

        PictureRecorder Record(int state)
        {
            recorder.Clear();
            recorder.FillRect(new(0, 0, 2000, 1000), Colors.White);
            recorder.Draw(control);
            recorder.DrawImage(bitmap, new(0, 0, 100, 100));
            using (recorder.Layer(0.5f))
            using (recorder.Clip(new RectF64(0, 0, 100, 100)))
            {
                recorder.FillRect(new(0, 0, 200, 200), state == 0 ? Colors.Red : Colors.Blue);
                recorder.Draw(control, Move(50, state));
            }
            return recorder;
        }
    }

    [TestMethod]
    public void TheHistory_LetsGoOfOldObjects()
    {
        var recorder = new PictureRecorder();
        var history = new RedrawHistory();
        var paths = new[] { Add(false), Add(true), Add(false), Add(true) };
        recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
        history.Update(recorder, default);
        recorder.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.AreEqual(0, paths.Count(path => path.IsAlive));
        GC.KeepAlive(history);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Add(bool isFinished)
        {
            var path = new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80)]).Build();
            recorder.Fill(path, Colors.Red);
            recorder.Fill(s_star, Colors.Red);
            recorder.Fill(path, Colors.Blue);
            if (isFinished)
            {
                history.Update(recorder.Finish(), default);
            }
            else
            {
                history.Update(recorder, default);
                recorder.Clear();
            }
            return new(path);
        }
    }

    [TestMethod]
    public void Null_Throws()
    {
        var history = new RedrawHistory();
        Assert.Throws<ArgumentNullException>(() => history.Update((Picture)null!, default));
        Assert.Throws<ArgumentNullException>(() => history.Update((PictureRecorder)null!, default));
    }

    private static bool Contains(PixelArea area, Rect32 rect)
    {
        for (var i = 0; i < area.Count; i++)
        {
            if (area[i].Contains(rect))
            {
                return true;
            }
        }
        return false;
    }

    // What has to be drawn when a window shows the first picture, and then the second one.
    private static PixelArea GetArea(Picture before, Picture after, in RenderOptions options) => GetArea(before, after, options, options);

    private static PixelArea GetArea(Picture before, Picture after, in RenderOptions options, in RenderOptions optionsAfter)
    {
        var history = new RedrawHistory();
        history.Update(before, options);
        history.GetArea(s_size, 0);
        history.EndFrame(default);
        history.Update(after, optionsAfter);
        return history.GetArea(s_size, 1);
    }
}
