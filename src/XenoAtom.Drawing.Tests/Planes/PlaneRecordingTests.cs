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

        // Non-perspective back-facing flip with IsBackHidden is discarded at record time.
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(Math.PI), new PlaneOptions { IsBackHidden = true }))
        {
            recorder.FillRect(new RectF64(-10, -10, 10, 10), Drawing.Colors.Red);
        }
        var hidden = recorder.Finish();
        Assert.IsTrue(hidden.IsEmpty);
        Assert.AreEqual(PictureEffects.None, hidden.Effects & PictureEffects.HasPlanes);

        // Non-perspective scaleX(-1) with IsBackHidden is front-facing in CSS and stays a sharp layer (no HasPlanes).
        using (recorder.Plane(Matrix4x4F64.CreateScale(-1, 1, 1), new PlaneOptions { IsBackHidden = true }))
        {
            recorder.FillRect(new RectF64(-10, -10, 10, 10), Drawing.Colors.Green);
        }
        var mirrored = recorder.Finish();
        Assert.AreEqual(PictureEffects.None, mirrored.Effects & PictureEffects.HasPlanes);
        Assert.AreEqual(new RectF64(-10, -10, 10, 10), mirrored.Bounds);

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
    public void AWriteBesideTheSourceCanChangeASmallPlane()
    {
        const double scale = 1.0 / 64;
        var image = new WritableBitmap(new(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var recorder = new PictureRecorder();
        using (recorder.Plane(Matrix4x4F64.CreateScale(scale, scale, 1), new PlaneOptions { Scale = scale }))
        {
            recorder.DrawImage(image, new RectF64(0, 0, 128, 128), new ImageOptions
            {
                Source = new RectF64(32, 0, 160, 128),
                ReadsBesideSource = true,
            });
        }
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        var size = new Size32(16, 16);
        history.Update(picture, default);
        history.GetArea(size, 0);
        history.EndFrame(default);
        var before = picture.ToBitmap(size);

        // The first texel of mip level 6 includes the changed columns, outside the source rectangle.
        using (var write = image.LockWrite(new Rect32(0, 0, 8, 128)))
        {
            for (var y = 0; y < 128; y++)
            {
                write.GetRow(y).Fill(255);
            }
        }
        var after = picture.ToBitmap(size);
        Assert.AreNotEqual(before.Pixels[3], after.Pixels[3], "First pixel of the plane");
        history.Update(picture, default);
        var damage = history.GetArea(size, 1);
        Assert.IsTrue(damage.Count > 0 && damage[0].Contains(new Rect32(0, 0, 2, 2)), $"Damage {damage}");
        Assert.IsFalse(damage.IsEverything);
        history.EndFrame(default);
        history.Update(picture, default);
        Assert.IsTrue(history.GetArea(size, 1).IsEmpty);
    }

    [TestMethod]
    public void ATinyClipOnAnEnlargedPlaneStillShowsAChange()
    {
        const double scale = 1e9;
        var area = new RectF64(0, 0, 8e-9, 8e-9);
        var recorder = new PictureRecorder();
        var before = Record(Drawing.Colors.Red);
        var after = Record(Drawing.Colors.Blue);
        var size = new Size32(16, 16);
        Assert.IsFalse(before.ToBitmap(new(16, 16)).Pixels.SequenceEqual(after.ToBitmap(new(16, 16)).Pixels));
        var history = new RedrawHistory();
        history.Update(before, default);
        history.GetArea(size, 0);
        history.EndFrame(default);
        history.Update(after, default);
        var damage = history.GetArea(size, 1);
        Assert.IsTrue(damage.Count > 0 && damage[0].Contains(new Rect32(0, 0, 8, 8)), $"Damage {damage}");
        Assert.IsFalse(damage.IsEverything);

        Picture Record(Color color)
        {
            using (recorder.Plane(Matrix4x4F64.CreateScale(scale, scale, 1), new PlaneOptions { Scale = scale }))
            using (recorder.Clip(area))
            {
                recorder.FillRect(area, color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(0.5)]
    [DataRow(1.0)]
    [DataRow(2.0)]
    public void AChangeOnOneCardLeavesTheOtherCardAlone(double scale)
    {
        var recorder = new PictureRecorder();
        var size = new Size32(240, 80);
        var history = new RedrawHistory();
        history.Update(Record(Drawing.Colors.Red), default);
        history.GetArea(size, 0);
        history.EndFrame(default);
        history.Update(Record(Drawing.Colors.Blue), default);
        var changed = history.GetArea(size, 1);
        Assert.AreEqual(1, changed.Count);
        var end = 10 + (int)(30 * scale);
        Assert.IsTrue(changed[0].Contains(new Rect32(10, 10, end, end)));
        Assert.IsFalse(changed[0].IntersectsWith(new Rect32(140, 10, 200, 70)));

        Picture Record(Color dot)
        {
            foreach (var x in (int[])[10, 140])
            {
                var place = Matrix4x4F64.CreateScale(scale, scale, 1) * Matrix4x4F64.CreateTranslation(x, 10, 0);
                using var card = recorder.Plane(place, new PlaneOptions { Scale = scale });
                // Both cards get a new picture. Only the first one has a new color.
                var child = new PictureRecorder();
                child.FillRect(new(0, 0, 30, 30), Drawing.Colors.White);
                child.FillRect(new(5, 5, 6, 6), x == 10 ? dot : Drawing.Colors.Black);
                recorder.Draw(child.Finish());
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void ALiveImageOutsideThePlaneDoesNotDoubleItsVisits()
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), new(0, 0, 8, 8));
        using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
        {
            for (var i = 0; i < 1024; i++)
            {
                recorder.FillRect(new(0, 0, 16, 16), Drawing.Colors.White);
            }
        }
        var card = recorder.Finish();
        // One walk fits the million-command budget. Two per card would exceed it.
        for (var i = 0; i < 512; i++)
        {
            recorder.Draw(card);
        }
        var picture = recorder.Finish();
        var history = new RedrawHistory();
        var size = new Size32(32, 32);
        history.Update(picture, default);
        history.GetArea(size, 0);
        history.EndFrame(default);
        history.Update(picture, default);
        Assert.IsTrue(history.GetArea(size, 1).IsEmpty);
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
        history.EndFrame(default);

        // Identical plane -> empty dirty area.
        history.Update(pic1Same, default);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty);
        history.EndFrame(default);

        // Changed content inside plane -> dirties the plane's projected bounds (not the whole view).
        history.Update(pic1ChangedColor, default);
        var colorArea = history.GetArea(size, age: 1);
        Assert.IsFalse(colorArea.IsEmpty);
        Assert.IsFalse(colorArea.IsEverything);
        history.EndFrame(default);

        // Moved plane -> dirties both old (around 60,60) and new (around 140,140) projected bounds.
        history.Update(pic2Moved, default);
        var movedArea = history.GetArea(size, age: 1);
        var bounds = Rect32.Empty;
        for (var i = 0; i < movedArea.Count; i++) bounds = Rect32.Union(bounds, movedArea[i]);
        Assert.IsTrue(bounds.Contains(new Point32(60, 60)));
        Assert.IsTrue(bounds.Contains(new Point32(140, 140)));
        history.EndFrame(default);

        // Change far from local origin (> 2^29 units away) must still dirty the target.
        var farHistory = new RedrawHistory();
        var farMatrix = Matrix4x4F64.CreateTranslation(-900_000_000, 0, 0);
        var farBefore = RecordFar(farMatrix, Drawing.Colors.Red);
        var farAfter = RecordFar(farMatrix, Drawing.Colors.Blue);
        farHistory.Update(farBefore, default);
        farHistory.GetArea(size, age: 0);
        farHistory.EndFrame(default);
        farHistory.Update(farAfter, default);
        var farDirty = farHistory.GetArea(size, age: 1);
        Assert.IsFalse(farDirty.IsEmpty, "Changes far from plane local origin must not be missed.");
        farHistory.EndFrame(default);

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
        lowScaleHistory.EndFrame(default);
        lowScaleHistory.Update(emptyPic, default);
        var removedArea = lowScaleHistory.GetArea(size, age: 1);
        var removedBounds = Rect32.Empty;
        for (var i = 0; i < removedArea.Count; i++) removedBounds = Rect32.Union(removedBounds, removedArea[i]);
        // Layer bounds are [-25..25] -> [75..125]; with Scale = 0.05 and slanted ClipReach, bounds expand by > 30 units on each side.
        Assert.IsLessThan(50, removedBounds.Left);
        Assert.IsGreaterThan(150, removedBounds.Right);
        lowScaleHistory.EndFrame(default);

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
        visUnclipped.Update(unclippedPic, new Rect32(0, 0, 200, 200));
        var visClipped = new VisibleImages();
        visClipped.Update(clippedPic, new Rect32(0, 0, 200, 200));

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
        history.EndFrame(default);

        // Identical space -> empty dirty area.
        history.Update(pic1Same, default);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty, "Identical space must produce empty dirty area.");
        history.EndFrame(default);

        // Same structure, only left card color changed -> dirties only the left card, not the distant right card.
        history.Update(pic1ColorChange, default);
        var colorArea = history.GetArea(size, age: 1);
        Assert.IsFalse(colorArea.IsEmpty);
        Assert.IsTrue(AreaContains(colorArea, new Point32(60, 100)), "Left card must be dirtied.");
        Assert.IsFalse(AreaContains(colorArea, new Point32(230, 100)), "Unchanged right card must not be dirtied when structure matches.");
        history.EndFrame(default);

        // Right card turned -> structural/geometric change dirties the WHOLE space (including left card, because cuts/order can connect all cards).
        history.Update(pic2MovedRight, default);
        var movedArea = history.GetArea(size, age: 1);
        Assert.IsTrue(AreaContains(movedArea, new Point32(60, 100)), "Whole space (including left card) must be dirtied when a card turns.");
        Assert.IsTrue(AreaContains(movedArea, new Point32(230, 100)), "Moved right card must be dirtied.");
        history.EndFrame(default);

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

    [TestMethod]
    public void GainMapImageInPlaneAndSpace_SetsHasLiveImages_VisibleFinder_AndDependsOnHeadroom()
    {
        var baseBmp = new Bitmap(new Size32(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[8 * 8 * 4]);
        var mapBmp = new Bitmap(new Size32(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var gainMap = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var turned = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(32, 32, 0);

        Picture RecordInPlane()
        {
            var r = new PictureRecorder();
            using (r.Plane(turned))
            {
                r.DrawImage(gainMap, new RectF64(-16, -16, 16, 16));
            }
            return r.Finish();
        }

        Picture RecordInSpace(bool inExplicitPlane)
        {
            var r = new PictureRecorder();
            using (r.Space())
            {
                if (inExplicitPlane)
                {
                    using (r.Plane(turned))
                    {
                        r.DrawImage(gainMap, new RectF64(-16, -16, 16, 16));
                    }
                }
                else
                {
                    r.DrawImage(gainMap, new RectF64(10, 10, 42, 42));
                }
            }
            return r.Finish();
        }

        Picture[] pics = [RecordInPlane(), RecordInSpace(inExplicitPlane: true), RecordInSpace(inExplicitPlane: false)];
        var slots = new FrameSlots();
        var graph = new PictureImageGraph(slots);
        foreach (var pic in pics)
        {
            Assert.IsTrue(pic.HasImages);
            Assert.IsTrue(pic.HasLiveImages);

            // VisibleImageFinder must discover the GainMapImage inside the Plane or Space.
            var foundVisible = false;
            var visits = VisibleImageFinder.MaxVisits;
            var view = new RectF64(0, 0, 64, 64);
            VisibleImageFinder.TryFind(pic.Content, Matrix3x2F64.Identity, view, view, new VisibleVisitor(img => foundVisible |= ReferenceEquals(img, gainMap)), findsAll: false, ref visits);
            Assert.IsTrue(foundVisible, "VisibleImageFinder failed to find GainMapImage inside Plane/Space.");

            // PictureImageGraph must report DependsOnHeadroom = true when a PictureImage wraps the picture.
            var picImage = new PictureImage(pic, view, new Size32(64, 64));
            var info = graph.Get(picImage);
            Assert.IsTrue(info.DependsOnHeadroom, "PictureImageGraph.Get must set DependsOnHeadroom for GainMapImage inside Plane/Space.");
        }
    }

    [TestMethod]
    public void RedrawHistory_SpaceNestedInsidePlane_DetectsContentChanges()
    {
        var history = new RedrawHistory();
        var size = new Size32(128, 128);
        var outerPlane = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(64, 64, 0);
        var innerPlane = Matrix4x4F64.CreateRotationX(0.3) * Matrix4x4F64.CreatePerspective(240);

        Picture Make(Color flatColor, Color innerPlaneColor)
        {
            var r = new PictureRecorder();
            using (r.Plane(outerPlane))
            using (r.Space())
            {
                using (r.Clip(new RectF64(-20, -20, 20, 20)))
                {
                    r.FillRect(new RectF64(-24, -24, 24, 24), flatColor);
                }
                using (r.Plane(innerPlane))
                {
                    r.FillRect(new RectF64(-15, -15, 15, 15), innerPlaneColor);
                }
            }
            return r.Finish();
        }

        var p1 = Make(Drawing.Colors.Red, Drawing.Colors.Blue);
        var p1Same = Make(Drawing.Colors.Red, Drawing.Colors.Blue);
        var p2FlatChanged = Make(Drawing.Colors.Green, Drawing.Colors.Blue);
        var p3PlaneChanged = Make(Drawing.Colors.Green, Drawing.Colors.Gold);

        history.Update(p1, default);
        Assert.IsFalse(history.GetArea(size, age: 0).IsEmpty);
        history.EndFrame(default);

        history.Update(p1Same, default);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty, "Identical nested Space inside Plane must produce empty redraw area.");
        history.EndFrame(default);

        history.Update(p2FlatChanged, default);
        Assert.IsFalse(history.GetArea(size, age: 1).IsEmpty, "Flat run change inside nested Space inside Plane must dirty the plane.");
        history.EndFrame(default);

        history.Update(p3PlaneChanged, default);
        Assert.IsFalse(history.GetArea(size, age: 1).IsEmpty, "Inner plane change inside nested Space inside Plane must dirty the plane.");
        history.EndFrame(default);
    }

    private sealed class VisibleVisitor(Action<ImageSource> onVisit) : IVisibleImageVisitor
    {
        public void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix) => onVisit(image);
    }

    private sealed class CountingVisitor(Action onVisit) : ILiveImageVisitor
    {
        public void Visit(ImageSource image, bool needsAllPixels) => onVisit();
    }
}
