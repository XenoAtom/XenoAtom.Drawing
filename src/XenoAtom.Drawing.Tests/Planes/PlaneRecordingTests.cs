// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Planes;

/// <summary>Tests for <see cref="PlaneOptions"/>, <see cref="PictureRecorder.Plane(in Matrix4x4F64, in PlaneOptions)"/>, bounds, <see cref="RedrawHistory"/>, and image discovery inside planes.</summary>
[TestClass]
public sealed class PlaneRecordingTests
{
    [TestMethod]
    public void PlaneOptions_ValidatesScale()
    {
        Assert.AreEqual(default, new PlaneOptions());
        var valid = new PlaneOptions { IsBackHidden = true, Scale = 2.5 };
        Assert.IsTrue(valid.IsBackHidden);
        Assert.AreEqual(2.5, valid.Scale);
        Assert.AreEqual(valid, new PlaneOptions { IsBackHidden = true, Scale = 2.5 });
        Assert.AreNotEqual(valid, new PlaneOptions { IsBackHidden = false, Scale = 2.5 });

        foreach (var bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PlaneOptions { Scale = bad });
        }
    }

    [TestMethod]
    public void FlatPlaneWithoutPerspective_RecordsSharpLayerUnlessScaleIsSet()
    {
        var recorder = new PictureRecorder();

        // Non-perspective 3D translation without Scale: recorded as a sharp layer (no HasPlanes effect).
        using (recorder.Plane(Matrix4x4F64.CreateTranslation(12, 8, 50)))
        {
            recorder.FillRect(new RectF64(0, 0, 20, 10), Drawing.Colors.Blue);
        }
        var flat = recorder.Finish();
        Assert.AreEqual(PictureEffects.None, flat.Effects & PictureEffects.HasPlanes);
        Assert.AreEqual(new RectF64(12, 8, 32, 18), flat.Bounds);

        // Non-perspective flip with IsBackHidden keeps a Plane command so facing is evaluated with any enclosing reflection,
        // while still rendering sharp with no page when front-facing.
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(Math.PI), new PlaneOptions { IsBackHidden = true }))
        {
            recorder.FillRect(new RectF64(-10, -10, 10, 10), Drawing.Colors.Red);
        }
        var flipped = recorder.Finish();
        Assert.AreEqual(PictureEffects.HasPlanes, flipped.Effects & PictureEffects.HasPlanes);
        Assert.AreEqual(new RectF64(-10, -10, 10, 10), flipped.Bounds);

        // With explicit Scale, even a non-perspective plane keeps a plane page so animations stay consistent.
        using (recorder.Plane(Matrix4x4F64.CreateTranslation(12, 8, 0), new PlaneOptions { Scale = 1.0 }))
        {
            recorder.FillRect(new RectF64(0, 0, 20, 10), Drawing.Colors.Blue);
        }
        var paged = recorder.Finish();
        Assert.AreEqual(PictureEffects.HasPlanes, paged.Effects & PictureEffects.HasPlanes);
    }

    [TestMethod]
    public void PlaneBounds_HandleProjectedCorners_CrossingW_Clip_AndOpenScope()
    {
        var recorder = new PictureRecorder();

        // Standard tilted plane: finite projected bounds.
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(500) * Matrix4x4F64.CreateTranslation(100, 100, 0);
        using (recorder.Plane(m))
        {
            recorder.FillRect(new RectF64(-50, -40, 50, 40), Drawing.Colors.Blue);
            Assert.IsFalse(recorder.Bounds.IsEmpty);
            Assert.IsTrue(recorder.Bounds.IsFinite);
        }
        var picture = recorder.Finish();
        Assert.IsFalse(picture.IsEmpty);
        Assert.IsTrue(picture.Bounds.IsFinite);
        Assert.IsGreaterThan(40.0, picture.Bounds.Left);
        Assert.IsLessThan(160.0, picture.Bounds.Right);

        // Plane crossing w = 0: finite huge bounds (never infinite), intersected with enclosing clip.
        var crossingW = Matrix4x4F64.CreateTranslation(-40, -32, 0)
            * Matrix4x4F64.CreateRotationY(-1.2)
            * Matrix4x4F64.CreateTranslation(0, 0, 20)
            * Matrix4x4F64.CreatePerspective(30, new(32, 32))
            * Matrix4x4F64.CreateTranslation(32, 32, 0);

        using (recorder.Plane(crossingW))
        {
            recorder.FillRect(new RectF64(0, 0, 80, 64), Drawing.Colors.Red);
        }
        var unclippedCrossing = recorder.Finish();
        Assert.IsTrue(unclippedCrossing.Bounds.IsFinite);
        Assert.IsFalse(unclippedCrossing.Bounds.IsEmpty);

        var clipRect = new RectF64(0, 0, 64, 64);
        using (recorder.Clip(clipRect))
        using (recorder.Plane(crossingW))
        {
            recorder.FillRect(new RectF64(0, 0, 80, 64), Drawing.Colors.Red);
        }
        var clippedCrossing = recorder.Finish();
        Assert.AreEqual(clipRect, clippedCrossing.Bounds);

        // Completely behind viewer, empty, or non-finite transform records nothing.
        var behind = Matrix4x4F64.CreateTranslation(0, 0, 200) * Matrix4x4F64.CreatePerspective(100);
        using (recorder.Plane(behind))
        {
            recorder.FillRect(new RectF64(0, 0, 50, 50), Drawing.Colors.Green);
        }
        Assert.IsTrue(recorder.Finish().IsEmpty);

        using (recorder.Plane(new Matrix4x4F64(double.NaN, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)))
        {
            recorder.FillRect(new RectF64(0, 0, 50, 50), Drawing.Colors.Green);
        }
        Assert.IsTrue(recorder.Finish().IsEmpty);
    }

    [TestMethod]
    public void UndrawnLayerContainingPlane_RemovesPlaneDataCleanly()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(0)) // Zero opacity -> layer and its inner plane are discarded via RemoveData
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(400)))
        {
            recorder.FillRect(new RectF64(0, 0, 40, 40), Drawing.Colors.Red);
        }
        Assert.AreEqual(0L, recorder.RecordedBytes);
        Assert.IsTrue(recorder.Finish().IsEmpty);

        // Recording a real plane after a discarded one still gets valid indices.
        using (recorder.Plane(Matrix4x4F64.CreateTranslation(10, 10, 0), new PlaneOptions { Scale = 1.0 }))
        {
            recorder.FillRect(new RectF64(0, 0, 20, 20), Drawing.Colors.Blue);
        }
        var pic = recorder.Finish();
        Assert.IsFalse(pic.IsEmpty);
        Assert.AreEqual(new RectF64(10, 10, 30, 30), pic.Bounds);
    }

    [TestMethod]
    public void RedrawHistory_TracksUnchangedMovedModifiedFarOriginAndLowScaleTurnedClip()
    {
        var history = new RedrawHistory();
        var size = new Size32(200, 200);
        var m1 = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(60, 60, 0);
        var m2 = Matrix4x4F64.CreateRotationY(0.6) * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(140, 140, 0);

        var pic1 = RecordPlane(m1, Drawing.Colors.Red);
        var pic1Same = RecordPlane(m1, Drawing.Colors.Red);
        var pic1ChangedColor = RecordPlane(m1, Drawing.Colors.Green);
        var pic2Moved = RecordPlane(m2, Drawing.Colors.Red);

        history.Update(pic1, default);
        Assert.IsFalse(history.GetArea(size, age: 0).IsEmpty);
        history.EndFrame();

        // Identical plane -> empty dirty area.
        history.Update(pic1Same, default);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty);
        history.EndFrame();

        // Changed content inside plane -> dirties the plane's projected bounds (not the whole view).
        history.Update(pic1ChangedColor, default);
        var colorArea = history.GetArea(size, age: 1);
        Assert.IsFalse(colorArea.IsEmpty);
        Assert.IsFalse(colorArea.IsEverything);
        history.EndFrame();

        // Moved plane -> dirties both old (around 60,60) and new (around 140,140) projected bounds.
        history.Update(pic2Moved, default);
        var movedArea = history.GetArea(size, age: 1);
        var bounds = Rect32.Empty;
        for (var i = 0; i < movedArea.Count; i++) bounds = Rect32.Union(bounds, movedArea[i]);
        Assert.IsTrue(bounds.Contains(new Point32(60, 60)));
        Assert.IsTrue(bounds.Contains(new Point32(140, 140)));
        history.EndFrame();

        // Change far from local origin (> 2^29 units away) must still dirty the target.
        var farHistory = new RedrawHistory();
        var farMatrix = Matrix4x4F64.CreateTranslation(-900_000_000, 0, 0);
        var farBefore = RecordFar(farMatrix, Drawing.Colors.Red);
        var farAfter = RecordFar(farMatrix, Drawing.Colors.Blue);
        farHistory.Update(farBefore, default);
        farHistory.GetArea(size, age: 0);
        farHistory.EndFrame();
        farHistory.Update(farAfter, default);
        var farDirty = farHistory.GetArea(size, age: 1);
        Assert.IsFalse(farDirty.IsEmpty, "Changes far from plane local origin must not be missed.");
        farHistory.EndFrame();

        // Explicit Scale = 0.05 with a turned clip (via a slanted layer inside the plane): 1 page pixel is 20 local units,
        // so removing the plane dirties the full expanded bounds (well past a fixed 2-unit inflation).
        var lowScaleHistory = new RedrawHistory();
        var rec = new PictureRecorder();
        using (rec.Plane(Matrix4x4F64.CreateTranslation(100, 100, 0), new PlaneOptions { Scale = 0.05 }))
        using (rec.Layer(default, new Matrix3x2F64(1, 0, 1.5, 1, 0, 0)))
        using (rec.Clip(new RectF64(-10, -10, 10, 10)))
        {
            rec.FillRect(new RectF64(-10, -10, 10, 10), Drawing.Colors.Orange);
        }
        var lowScalePic = rec.Finish();
        var emptyPic = rec.Finish();
        lowScaleHistory.Update(lowScalePic, default);
        lowScaleHistory.GetArea(size, age: 0);
        lowScaleHistory.EndFrame();
        lowScaleHistory.Update(emptyPic, default);
        var removedArea = lowScaleHistory.GetArea(size, age: 1);
        var removedBounds = Rect32.Empty;
        for (var i = 0; i < removedArea.Count; i++) removedBounds = Rect32.Union(removedBounds, removedArea[i]);
        // Layer bounds are [-25..25] -> [75..125]; with Scale = 0.05 and slanted ClipReach, bounds expand by > 30 units on each side.
        Assert.IsLessThan(50, removedBounds.Left);
        Assert.IsGreaterThan(150, removedBounds.Right);
        lowScaleHistory.EndFrame();

        static Picture RecordPlane(in Matrix4x4F64 m, Color color)
        {
            var r = new PictureRecorder();
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), color);
            }
            return r.Finish();
        }

        static Picture RecordFar(in Matrix4x4F64 m, Color color)
        {
            var r = new PictureRecorder();
            using (r.Plane(m, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(new RectF64(0, 0, 10, 10), Drawing.Colors.Green);
                r.FillRect(new RectF64(900_000_000, 0, 900_000_050, 50), color);
            }
            return r.Finish();
        }
    }

    [TestMethod]
    public void VisibleImagesAndLiveImages_UseFullTargetForPlaneScale_AndFindPictureImageBehindBackdrop()
    {
        var bmp = new WritableBitmap(new Size32(32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var m = Matrix4x4F64.CreateRotationY(0.55) * Matrix4x4F64.CreatePerspective(220) * Matrix4x4F64.CreateTranslation(100, 100, 0);

        // Unclipped vs clipped plane: VisibleImages must plan the plane against the full target, giving the exact same image size.
        var unclippedRec = new PictureRecorder();
        using (unclippedRec.Plane(m))
        {
            unclippedRec.DrawImage(bmp, new RectF64(-40, -30, 40, 30));
        }
        var unclippedPic = unclippedRec.Finish();

        var clippedRec = new PictureRecorder();
        using (clippedRec.Clip(new RectF64(110, 80, 150, 120)))
        using (clippedRec.Plane(m))
        {
            clippedRec.DrawImage(bmp, new RectF64(-40, -30, 40, 30));
        }
        var clippedPic = clippedRec.Finish();

        var visUnclipped = new VisibleImages();
        visUnclipped.Update(unclippedPic, default, new Rect32(0, 0, 200, 200));
        var visClipped = new VisibleImages();
        visClipped.Update(clippedPic, default, new Rect32(0, 0, 200, 200));

        Assert.AreEqual(1, visUnclipped.Items.Length);
        Assert.AreEqual(1, visClipped.Items.Length);
        Assert.AreEqual(visUnclipped.Items[0].Size, visClipped.Items[0].Size);

        // LiveImageFinder visits the WritableBitmap inside the plane.
        var liveCount = 0;
        var finder = new LiveImageFinder();
        finder.Find(unclippedPic.Content, new CountingVisitor(() => liveCount++));
        Assert.AreEqual(1, liveCount);

        // Partial frame (x=65..70) touching a blurred backdrop inside a plane must still schedule a PictureImage at x=40..60 on the same plane.
        var innerPicRec = new PictureRecorder();
        innerPicRec.FillRect(new RectF64(0, 0, 20, 20), Drawing.Colors.Red);
        var picImg = new PictureImage(innerPicRec.Finish(), new RectF64(0, 0, 20, 20), new Size32(20, 20));

        var planeWithBackdropRec = new PictureRecorder();
        using (planeWithBackdropRec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            planeWithBackdropRec.DrawImage(picImg, new RectF64(40, 10, 60, 30));
            planeWithBackdropRec.DrawBackdrop(new RectF64(60, 10, 100, 30), new Backdrop { Blur = 10 });
        }
        var planeWithBackdrop = planeWithBackdropRec.Finish();

        var liveImages = new LiveImages();
        liveImages.Update(planeWithBackdrop.Content, new Rect32(0, 0, 100, 40), new PixelArea(new Rect32(65, 10, 70, 30)), default, FrameExtent.Small);
        Assert.AreEqual(1, liveImages.Steps.Length, "Partial frame must schedule PictureImage needed by backdrop inside the plane.");
        Assert.AreSame(picImg, liveImages.Steps[0].Image);
    }

    [TestMethod]
    public void Space_RecordsExplicitPlanesAndImplicitRuns_WithoutCopyingCommands()
    {
        var recorder = new PictureRecorder();
        var m = Matrix4x4F64.CreateTranslation(0, 0, 10);

        // Clip { shape, Plane, shape } produces 3 children: implicit run, explicit plane, implicit run.
        using (recorder.Space())
        {
            using (recorder.Clip(new RectF64(0, 0, 100, 100)))
            {
                recorder.FillRect(new RectF64(0, 0, 40, 40), Drawing.Colors.Red);
                using (recorder.Plane(m))
                {
                    recorder.FillRect(new RectF64(10, 10, 50, 50), Drawing.Colors.Blue);
                }
                recorder.FillRect(new RectF64(20, 20, 60, 60), Drawing.Colors.Green);
                Assert.IsFalse(recorder.Bounds.IsEmpty);
            }
        }
        var pic = recorder.Finish();
        Assert.AreEqual(PictureEffects.HasPlanes, pic.Effects & PictureEffects.HasPlanes);
        Assert.AreEqual(1, pic.Content.Commands.Length);
        Assert.AreEqual(PictureCommandKind.Space, pic.Content.Commands[0].Kind);

        ref readonly var space = ref pic.Content.GetSpace(pic.Content.Commands[0]);
        var children = pic.Content.GetSpaceChildren(space);
        Assert.AreEqual(3, children.Length);
        Assert.IsFalse(children[0].IsExplicitPlane);
        Assert.AreEqual(1, children[0].CommandCount);
        Assert.IsTrue(children[1].IsExplicitPlane);
        Assert.AreEqual(1, children[1].CommandCount);
        Assert.IsFalse(children[2].IsExplicitPlane);
        Assert.AreEqual(1, children[2].CommandCount);

        // Nested Space() and Layer() directly inside Space() flatten into the implicit z = 0 run.
        using (recorder.Space())
        {
            using (recorder.Space())
            using (recorder.Plane(m))
            {
                recorder.FillRect(new RectF64(0, 0, 20, 20), Drawing.Colors.Red);
            }
            using (recorder.Layer(0.5))
            {
                recorder.FillRect(new RectF64(10, 10, 30, 30), Drawing.Colors.Blue);
            }
        }
        var nested = recorder.Finish();
        ref readonly var nestedSpace = ref nested.Content.GetSpace(nested.Content.Commands[0]);
        var nestedChildren = nested.Content.GetSpaceChildren(nestedSpace);
        Assert.AreEqual(1, nestedChildren.Length);
        Assert.IsFalse(nestedChildren[0].IsExplicitPlane);
        Assert.AreEqual(2, nestedChildren[0].CommandCount);

        // Undrawn Layer(0) containing Space() removes all space data cleanly.
        using (recorder.Layer(0))
        using (recorder.Space())
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(300)))
        {
            recorder.FillRect(new RectF64(0, 0, 30, 30), Drawing.Colors.Coral);
        }
        Assert.AreEqual(0L, recorder.RecordedBytes);
        Assert.IsTrue(recorder.Finish().IsEmpty);
    }

    [TestMethod]
    public void RedrawHistory_Space_DirtiesOnlyChangedPlaneWhenStructureMatches_AndWholeSpaceOtherwise()
    {
        var history = new RedrawHistory();
        var size = new Size32(300, 200);
        var mLeft = Matrix4x4F64.CreateRotationY(0.3) * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(60, 100, 0);
        var mRight = Matrix4x4F64.CreateRotationY(-0.3) * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(230, 100, 0);
        var mRightMoved = Matrix4x4F64.CreateRotationY(-0.5) * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(230, 100, 0);

        var pic1 = RecordTwoCards(mLeft, Drawing.Colors.Red, mRight, Drawing.Colors.Blue);
        var pic1Same = RecordTwoCards(mLeft, Drawing.Colors.Red, mRight, Drawing.Colors.Blue);
        var pic1ColorChange = RecordTwoCards(mLeft, Drawing.Colors.Green, mRight, Drawing.Colors.Blue);
        var pic2MovedRight = RecordTwoCards(mLeft, Drawing.Colors.Green, mRightMoved, Drawing.Colors.Blue);

        history.Update(pic1, default);
        Assert.IsFalse(history.GetArea(size, age: 0).IsEmpty);
        history.EndFrame();

        // Identical space -> empty dirty area.
        history.Update(pic1Same, default);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty, "Identical space must produce empty dirty area.");
        history.EndFrame();

        // Same structure, only left card color changed -> dirties only the left card, not the distant right card.
        history.Update(pic1ColorChange, default);
        var colorArea = history.GetArea(size, age: 1);
        Assert.IsFalse(colorArea.IsEmpty);
        Assert.IsTrue(AreaContains(colorArea, new Point32(60, 100)), "Left card must be dirtied.");
        Assert.IsFalse(AreaContains(colorArea, new Point32(230, 100)), "Unchanged right card must not be dirtied when structure matches.");
        history.EndFrame();

        // Right card turned -> structural/geometric change dirties the WHOLE space (including left card, because cuts/order can connect all cards).
        history.Update(pic2MovedRight, default);
        var movedArea = history.GetArea(size, age: 1);
        Assert.IsTrue(AreaContains(movedArea, new Point32(60, 100)), "Whole space (including left card) must be dirtied when a card turns.");
        Assert.IsTrue(AreaContains(movedArea, new Point32(230, 100)), "Moved right card must be dirtied.");
        history.EndFrame();

        static Picture RecordTwoCards(in Matrix4x4F64 mA, Color cA, in Matrix4x4F64 mB, Color cB)
        {
            var r = new PictureRecorder();
            using (r.Space())
            {
                using (r.Plane(mA)) r.FillRect(new RectF64(-25, -25, 25, 25), cA);
                using (r.Plane(mB)) r.FillRect(new RectF64(-25, -25, 25, 25), cB);
            }
            return r.Finish();
        }

        static bool AreaContains(in PixelArea area, Point32 p)
        {
            for (var i = 0; i < area.Count; i++)
            {
                if (p.X >= area[i].Left && p.X < area[i].Right && p.Y >= area[i].Top && p.Y < area[i].Bottom)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [TestMethod]
    public void RecordingSpaceWith400ClipsAnd400Runs_AllocatesNothingInSteadyState()
    {
        var recorder = new PictureRecorder();
        var planeTransform = Matrix4x4F64.CreateTranslation(2, 2, 0);

        void RecordSpace()
        {
            recorder.Clear();
            using (recorder.Space())
            {
                // Enclosing clip + per-run nested clips ensure each run compacts multiple clips (including parent outside run range).
                using (recorder.Clip(new RectF64(0, 0, 200, 200)))
                {
                    for (var i = 0; i < 400; i++)
                    {
                        var x = (i % 20) * 10;
                        var y = (i / 20) * 10;
                        using (recorder.Clip(new RectF64(x + 1, y + 1, x + 7, y + 7)))
                        {
                            recorder.FillRect(new RectF64(x, y, x + 10, y + 10), Drawing.Colors.SteelBlue);
                        }
                        using (recorder.Plane(planeTransform))
                        {
                            recorder.FillRect(new RectF64(0, 0, 1, 1), Drawing.Colors.Coral);
                        }
                    }
                }
            }
        }

        // Warm up the recorder's internal lists.
        RecordSpace();
        RecordSpace();

        var bytes = Testing.AllocatedBytes.Count(fillPools: RecordSpace, action: RecordSpace);
        Assert.AreEqual(0L, bytes, $"Re-recording a 400-clip / 400-run space allocated {bytes} B.");
    }

    private sealed class CountingVisitor(Action onVisit) : ILiveImageVisitor
    {
        public void Visit(ImageSource image, bool needsAllPixels) => onVisit();
    }
}
