using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors;

[TestClass]
public sealed class PictureMarkTests
{
    private static readonly RectF64 s_box = new(0, 0, 30, 30);

    [TestMethod]
    public void ScopesCloseEverythingInsideThem()
    {
        var recorder = new PictureRecorder();
        var outer = recorder.Mark(int.MinValue);
        var clip = recorder.Clip(s_box);
        var inner = recorder.Mark(int.MaxValue);
        recorder.SharpEdges();
        recorder.Mark(0);
        recorder.FillRect(s_box, Colors.Red);
        outer.Dispose();
        var next = recorder.Mark(1);
        outer.Dispose();
        clip.Dispose();
        inner.Dispose();
        recorder.FillEllipse(s_box, Colors.Blue);
        next.Dispose();
        recorder.FillRect(s_box, Colors.Red);
        Check(recorder.Finish(), "Mark(-2147483648) ClipRect Mark(2147483647) SharpEdges Mark(0) FillRect EndMark(0) EndSharpEdges "
            + "EndMark(2147483647) EndClip EndMark(-2147483648) Mark(1) FillEllipse EndMark(1) FillRect");
    }

    [TestMethod]
    public void EndingAClipOrLayerEndsItsMarks()
    {
        var recorder = new PictureRecorder();
        recorder.Mark(9);
        using (recorder.Layer(0.5))
        {
            recorder.Mark(8);
            using (recorder.Clip(s_box))
            {
                recorder.Mark(7);
                recorder.FillRect(s_box, Colors.Red);
            }
            recorder.FillEllipse(s_box, Colors.Gold);
        }
        recorder.FillRect(s_box, Colors.Blue);
        Check(recorder.Finish(), "Mark(9) Layer Mark(8) ClipRect Mark(7) FillRect EndMark(7) EndClip FillEllipse EndMark(8) EndLayer FillRect EndMark(9)");
    }

    [TestMethod]
    public void MarksMoveWithAFoldedLayerAndItsClips()
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(s_box))
        using (recorder.Mark(1))
        {
            recorder.FillRect(s_box, Colors.Gold);
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, Matrix3x2F64.CreateTranslation(2, 1)))
            using (recorder.Mark(2))
            using (recorder.Clip(new RoundedRectF64(s_box, 3)))
            using (recorder.Mark(2))
            {
                recorder.FillEllipse(s_box, Colors.Blue);
            }
            using (recorder.Layer(0.5))
            using (recorder.ClipOut(default(RectF64)))
            using (recorder.Mark(-1))
            {
                recorder.FillRect(s_box, Colors.Gold);
            }
        }
        var picture = recorder.Finish();
        Check(picture, "ClipRect Mark(1) FillRect Mark(2) ClipRoundedRect Mark(2) FillEllipse EndMark(2) EndClip EndMark(2) Mark(-1) FillRect EndMark(-1) EndMark(1) EndClip");
        Assert.AreEqual(3, picture.Content.Commands.Length);
        Assert.AreEqual(0.5f, picture.Content.Commands[1].Opacity);
    }

    [TestMethod]
    public void SeveralFoldsKeepTheClipOfEachBoundaryInsideARetainedLayer()
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(s_box))
        using (recorder.Layer(0.75))
        {
            recorder.FillRect(s_box, Colors.Red);
            using (recorder.Clip(new RoundedRectF64(s_box, 2)))
            using (recorder.Layer(1))
            using (recorder.Mark(1))
            using (recorder.ClipOut(new RectF64(0, 0, 4, 4)))
            using (recorder.Layer(1))
            using (recorder.Mark(2))
            using (recorder.Clip(s_box))
            using (recorder.Mark(3))
            {
                recorder.FillEllipse(s_box, Colors.Gold);
            }
        }
        Check(recorder.Finish(), "ClipRect Layer FillRect ClipRoundedRect Mark(1) ClipRect Mark(2) ClipRect Mark(3) FillEllipse "
            + "EndMark(3) EndClip EndMark(2) EndClip EndMark(1) EndClip EndLayer EndClip");
    }

    [TestMethod]
    public void DiscardingContentRemovesItsMarks()
    {
        var recorder = new PictureRecorder();
        using (recorder.Mark(0))
        {
            recorder.Mark(2).Dispose();
            recorder.FillRect(s_box, Colors.Transparent);
        }
        Assert.IsTrue(recorder.IsEmpty);
        Assert.AreSame(Picture.Empty, recorder.Finish());
        using (recorder.Mark(1))
        {
            recorder.FillRect(s_box, Colors.Blue);
            using (recorder.Layer(0))
            using (recorder.Mark(2))
            using (recorder.SharpEdges())
            using (recorder.Mark(3))
            {
                recorder.FillRect(s_box, Colors.Red);
            }
            using (recorder.SharpEdges())
            using (recorder.Mark(10))
            {
                recorder.FillEllipse(s_box, Colors.Teal);
            }
            using (recorder.Mark(4))
            using (recorder.Plane(Matrix4x4F64.CreateScale(0, 0, 0), new PlaneOptions { Scale = 1 }))
            using (recorder.Mark(5))
            {
                recorder.FillRect(s_box, Colors.Blue);
            }
            using (recorder.Mark(6))
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Clear }))
            using (recorder.Mark(7))
            {
                recorder.FillRect(s_box, Colors.Black);
            }
        }
        Check(recorder.Finish(), "Mark(1) FillRect SharpEdges Mark(10) FillEllipse EndMark(10) EndSharpEdges Mark(6) Layer EndLayer EndMark(6) EndMark(1)");
    }

    [TestMethod]
    public void RepeatedPicturesHaveTheirOwnMarkStreams()
    {
        var recorder = new PictureRecorder();
        using (recorder.Mark(7))
        {
            recorder.FillRect(s_box, Colors.Red);
        }
        var child = recorder.Finish();
        using (recorder.Mark(8))
        {
            recorder.Draw(child);
            recorder.Draw(child, Matrix3x2F64.CreateTranslation(5, 6));
        }
        var picture = recorder.Finish();
        Check(picture, "Mark(8) Picture Picture EndMark(8)");
        var reader = picture.Read();
        while (reader.MoveNext())
        {
            if (reader.Kind == PictureItemKind.Picture)
            {
                Assert.AreSame(child, reader.Picture);
                Check(reader.Picture, "Mark(7) FillRect EndMark(7)");
            }
        }
    }

    [TestMethod]
    public void DeepMarksMoveWithOneDraw()
    {
        const int depth = 10_000;
        var recorder = new PictureRecorder();
        for (var i = 0; i < depth; i++)
        {
            recorder.Layer(1);
            recorder.Mark(i);
        }
        recorder.FillRect(s_box, Colors.Red);
        var r = recorder.Finish().Read();
        for (var i = 0; i < depth; i++)
        {
            Assert.IsTrue(r.MoveNext());
            Assert.AreEqual((PictureItemKind.Mark, i), (r.Kind, r.MarkId));
        }
        Assert.IsTrue(r.MoveNext());
        Assert.AreEqual(PictureItemKind.FillRect, r.Kind);
        for (var i = depth - 1; i >= 0; i--)
        {
            Assert.IsTrue(r.MoveNext());
            Assert.AreEqual((PictureItemKind.EndMark, i), (r.Kind, r.MarkId));
        }
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    public void DeepEmptyMarksLeaveOnlyTheEarlierDraw()
    {
        const int depth = 10_000;
        var recorder = new PictureRecorder();
        recorder.FillRect(s_box, Colors.Red);
        var discarded = new LayerOptions
        {
            BackdropFilter = new FloodFilter(Colors.Green), BackdropArea = s_box,
            Filter = new CropFilter(new RectF64(100, 100, 110, 110)),
        };
        for (var i = 0; i < depth; i++)
        {
            recorder.Mark(i);
        }
        for (var i = 0; i < depth; i++)
        {
            recorder.Layer(discarded).Dispose();
        }
        Check(recorder.Finish(), "FillRect");
    }

    [TestMethod]
    public void BackdropsAndFilterBoundsDoNotMoveMarkersAcrossDraws()
    {
        var recorder = new PictureRecorder();
        var glass = new LayerOptions { BackdropFilter = new FloodFilter(Colors.Green), BackdropArea = s_box };
        using (recorder.Mark(1))
        using (recorder.Layer(glass))
        using (recorder.Mark(2))
        {
            recorder.FillRect(s_box, Colors.Black);
        }
        using (recorder.Mark(3))
        using (recorder.Layer(glass with { IsCutOnce = true }))
        using (recorder.Mark(4))
        {
            recorder.FillEllipse(s_box, Colors.Teal);
        }
        using (recorder.Mark(5))
        {
            recorder.Layer(glass with { Filter = new CropFilter(new RectF64(100, 100, 110, 110)) }).Dispose();
        }
        Check(recorder.Finish(), "Mark(1) Layer EndLayer Mark(2) FillRect EndMark(2) EndMark(1) Mark(3) Layer Mark(4) FillEllipse EndMark(4) EndLayer EndMark(3)");
    }

    [TestMethod]
    public void ClearAndFinishForgetOldScopesAndKeepCopiesIndependent()
    {
        var recorder = new PictureRecorder();
        var first = recorder.Mark(1);
        recorder.FillRect(s_box, Colors.Blue);
        Assert.IsTrue(recorder.RecordedBytes > 0);
        var picture = recorder.Finish();
        Assert.AreEqual(0L, recorder.RecordedBytes);
        var second = recorder.Mark(2);
        recorder.Clear();
        Assert.AreEqual(0L, recorder.RecordedBytes);
        recorder.Mark(3);
        first.Dispose();
        second.Dispose();
        recorder.FillRect(s_box, Colors.Red);
        Check(recorder.Finish(), "Mark(3) FillRect EndMark(3)");
        Check(picture, "Mark(1) FillRect EndMark(1)");
        recorder.FillRect(s_box, Colors.Red);
        Check(recorder.Finish(), "FillRect");
    }

    [TestMethod]
    public void RunsAndPathsStayWholeAndMarksChangeNoPixels()
    {
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddPolygon(new(0, 0), new(9, 0), new(4, 9));
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 700)).Build());
        var first = Record(null);
        var second = Record(23);
        var third = Record(42);
        Check(second, "Mark(23) Fill Glyphs EndMark(23)");
        Assert.AreEqual(first.Bounds, second.Bounds);
        Assert.AreEqual(first.Content.Commands.Length, second.Content.Commands.Length);
        Assert.IsTrue(first.ToBitmap(new(32, 32)).Pixels.SequenceEqual(second.ToBitmap(new(32, 32)).Pixels));
        var history = new RedrawHistory();
        var size = new Size32(32, 32);
        history.Update(first, default);
        history.GetArea(size, 0);
        history.EndFrame(default);
        foreach (var picture in new[] { second, third, first })
        {
            history.Update(picture, default);
            Assert.IsTrue(history.GetArea(size, 1).IsEmpty);
            history.EndFrame(default);
        }

        Picture Record(int? id)
        {
            using var mark = id.HasValue ? recorder.Mark(id.Value) : default;
            recorder.Fill(path, Colors.Teal);
            recorder.DrawGlyphs(new GlyphSpan(font, 12, [1, 1], [new(10, 12), new(18, 12)]), Colors.Red);
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void RecordingAndReadingAllocateNothingAfterWarmup()
    {
        var recorder = new PictureRecorder();
        Frame();
        var picture = recorder.Finish();
        var expected = Read();
        Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var total = 0;
        for (var i = 0; i < 100; i++)
        {
            Frame();
            total += Read();
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, bytes);
        Assert.AreEqual(100 * expected, total);
        Assert.AreEqual(2 * 64 * 32, expected);

        void Frame()
        {
            recorder.Clear();
            for (var i = 0; i < 64; i++)
            {
                using var layer = recorder.Layer(0.5);
                using var clip = recorder.Clip(s_box);
                for (var j = 0; j < 32; j++)
                {
                    recorder.Mark(j);
                }
                recorder.FillEllipse(s_box, Colors.Blue);
                recorder.FillRect(s_box, Colors.Gold);
            }
        }

        int Read()
        {
            var r = picture.Read();
            var count = 0;
            while (r.MoveNext())
            {
                if (r.CanSkip)
                {
                    count++;
                }
            }
            return count;
        }
    }

    [TestMethod]
    public void MarksAroundInAndInsidePlanesOfSpace_AndDiscardedEmptySpace()
    {
        var recorder = new PictureRecorder();
        var planeTransform = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(20, 20, 0);

        // 1. Empty / non-finite spaces discard their internal marks and any enclosing mark with no other content.
        using (recorder.Mark(1))
        {
            recorder.FillRect(s_box, Colors.Blue);
            using (recorder.Mark(2))
            using (recorder.Space())
            using (recorder.Mark(3))
            {
                recorder.FillRect(s_box, Colors.Transparent);
            }
            using (recorder.Mark(4))
            using (recorder.Space(new Matrix3x2F64(double.NaN, 0, 0, 1, 0, 0)))
            using (recorder.Mark(5))
            {
                recorder.FillRect(s_box, Colors.Red);
            }
            recorder.FillEllipse(s_box, Colors.Gold);
        }
        Check(recorder.Finish(), "Mark(1) FillRect FillEllipse EndMark(1)");

        // 2. Non-empty space keeps marks around the space (layer 0), inside the space (space layer), and inside its planes (plane layer).
        using (recorder.Mark(10))
        using (recorder.Space())
        {
            using (recorder.Mark(20))
            {
                recorder.FillRect(s_box, Colors.SteelBlue);
            }
            using (recorder.Mark(30))
            using (recorder.Plane(planeTransform))
            using (recorder.Mark(40))
            {
                recorder.FillRect(new RectF64(-10, -10, 10, 10), Colors.Crimson);
            }
        }
        var spacePic = recorder.Finish();
        ref readonly var space = ref spacePic.Content.GetSpace(spacePic.Content.Commands[0]);
        var spaceLayerNum = space.LayerIndex + 1;
        var spaceContent = spacePic.Content.GetContent(spacePic.Content.GetSpaceLayer(space));
        var planeLayerNum = spaceContent.GetPlane(spaceContent.Commands[1]).LayerIndex + 1;

        var marks = spacePic.Marks;
        Assert.AreEqual(8, marks.Length);
        Assert.AreEqual(new PictureMark(10, 0, 0, 0, false), marks[0]);
        Assert.AreEqual(new PictureMark(20, spaceLayerNum, 0, 0, false), marks[1]);
        Assert.AreEqual(new PictureMark(20, spaceLayerNum, 1, 0, true), marks[2]);
        Assert.AreEqual(new PictureMark(30, spaceLayerNum, 1, 0, false), marks[3]);
        Assert.AreEqual(new PictureMark(40, planeLayerNum, 0, 0, false), marks[4]);
        Assert.AreEqual(new PictureMark(40, planeLayerNum, 1, 0, true), marks[5]);
        Assert.AreEqual(new PictureMark(30, spaceLayerNum, 2, 0, true), marks[6]);
        Assert.AreEqual(new PictureMark(10, 0, 1, 0, true), marks[7]);

        Check(spacePic, "Mark(10) Space Mark(20) FillRect EndMark(20) Mark(30) Plane Mark(40) FillRect EndMark(40) "
            + "EndPlane EndMark(30) EndSpace EndMark(10)");
    }

    [TestMethod]
    public void MarksDirectlyInSpaceClipsAndFoldedLayers_StandOutsideSpaceClips()
    {
        var recorder = new PictureRecorder();
        var planeTransform = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(20, 20, 0);

        using (recorder.Clip(s_box))
        using (recorder.Mark(1))
        using (recorder.Space())
        {
            // Mark inside a clip of the space wrapping a flat run and a plane together:
            // must stand outside the space's clips (Clip == 0) while marks inside the plane keep plane-local clips.
            using (recorder.Clip(new RectF64(2, 2, 28, 28)))
            using (recorder.Mark(2))
            {
                recorder.FillRect(s_box, Colors.SteelBlue);
                using (recorder.Plane(planeTransform))
                using (recorder.Clip(new RectF64(-8, -8, 8, 8)))
                using (recorder.Mark(3))
                {
                    recorder.FillRect(new RectF64(-10, -10, 10, 10), Colors.Crimson);
                }
            }

            // Folded layer with a clip of its own inside the space: its mark also moves into the space with Clip == 0.
            using (recorder.Clip(new RectF64(4, 4, 26, 26)))
            using (recorder.Layer(0.5))
            using (recorder.Clip(new RoundedRectF64(s_box, 3)))
            using (recorder.Mark(4))
            {
                recorder.FillEllipse(s_box, Colors.Gold);
            }
        }

        var pic = recorder.Finish();
        ref readonly var space = ref pic.Content.GetSpace(pic.Content.Commands[0]);
        var spaceLayerNum = space.LayerIndex + 1;
        var spaceContent = pic.Content.GetContent(pic.Content.GetSpaceLayer(space));
        var planeLayerNum = spaceContent.GetPlane(spaceContent.Commands[1]).LayerIndex + 1;

        var marks = pic.Marks;
        Assert.AreEqual(8, marks.Length);
        // Mark(1) outside the space keeps the picture's outer clip (1).
        Assert.AreEqual(new PictureMark(1, 0, 0, 1, false), marks[0]);
        // Mark(2) inside a clip of the space spans run command 0 and plane command 1, with Clip == 0.
        Assert.AreEqual(new PictureMark(2, spaceLayerNum, 0, 0, false), marks[1]);
        // Mark(3) inside a clip inside the plane keeps the plane's own clip (1).
        Assert.AreEqual(new PictureMark(3, planeLayerNum, 0, 1, false), marks[2]);
        Assert.AreEqual(new PictureMark(3, planeLayerNum, 1, 1, true), marks[3]);
        Assert.AreEqual(new PictureMark(2, spaceLayerNum, 2, 0, true), marks[4]);
        // Mark(4) inside a folded layer with clips inside the space stands at spaceLayerNum with Clip == 0.
        Assert.AreEqual(new PictureMark(4, spaceLayerNum, 2, 0, false), marks[5]);
        Assert.AreEqual(new PictureMark(4, spaceLayerNum, 3, 0, true), marks[6]);
        Assert.AreEqual(new PictureMark(1, 0, 1, 1, true), marks[7]);
        Check(pic, "ClipRect Mark(1) Space Mark(2) ClipRect FillRect EndClip ClipRect Plane ClipRect Mark(3) FillRect EndMark(3) "
            + "EndClip EndPlane EndClip EndMark(2) Mark(4) ClipRect ClipRoundedRect FillEllipse EndClip EndClip EndMark(4) EndSpace EndMark(1) EndClip");
    }

    [TestMethod]
    public void ARunWithoutBoundsDoesNotHideTheFollowingMarks()
    {
        var recorder = new PictureRecorder();
        using (recorder.Mark(1))
        using (recorder.Space())
        using (recorder.Mark(7)) // Starts in the discarded run but still covers the plane.
        {
            using (recorder.Mark(6))
            {
                recorder.ClearRect(s_box);
            }
            using (recorder.SharpEdges())
            using (recorder.Mark(2))
            {
                recorder.ClearRect(s_box);
            }
            using (recorder.Mark(3))
            using (recorder.Plane(Matrix4x4F64.Identity))
            using (recorder.Mark(4))
            {
                recorder.FillRect(s_box, Colors.Red);
            }
        }
        using (recorder.Mark(5))
        {
            recorder.FillRect(s_box, Colors.Blue);
        }
        Check(recorder.Finish(), "Mark(1) Space Mark(7) Mark(3) Plane Mark(4) FillRect EndMark(4) EndPlane EndMark(3) EndMark(7) EndSpace EndMark(1) "
            + "Mark(5) FillRect EndMark(5)");
    }

    private static void Check(Picture picture, string expected)
    {
        var r = picture.Read();
        var items = new List<string>();
        while (r.MoveNext())
        {
            var isMark = r.Kind is PictureItemKind.Mark or PictureItemKind.EndMark;
            Assert.AreEqual(isMark, r.CanSkip);
            items.Add(isMark ? FormattableString.Invariant($"{r.Kind}({r.MarkId})") : r.Kind.ToString());
        }
        Assert.AreEqual(expected, string.Join(" ", items));
    }
}
