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
    public void PlaneBounds_HandleProjectedCorners_CrossingW_Clip_AndOpenScope()
    {
        var recorder = new PictureRecorder();

        // Standard tilted plane: finite projected bounds.
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(500) * Matrix4x4F64.CreateTranslation(100, 100, 0);
        using (recorder.Plane(m))
        {
            recorder.FillRect(new RectF64(-50, -40, 50, 40), Drawing.Colors.Blue);
            // Open plane bounds are available before scope ends.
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
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.4)))
        {
            recorder.FillRect(new RectF64(0, 0, 40, 40), Drawing.Colors.Red);
        }
        Assert.AreEqual(0L, recorder.RecordedBytes);
        Assert.IsTrue(recorder.Finish().IsEmpty);

        // Recording a real plane after a discarded one still gets valid indices.
        using (recorder.Plane(Matrix4x4F64.CreateTranslation(10, 10, 0)))
        {
            recorder.FillRect(new RectF64(0, 0, 20, 20), Drawing.Colors.Blue);
        }
        var pic = recorder.Finish();
        Assert.IsFalse(pic.IsEmpty);
        Assert.AreEqual(new RectF64(10, 10, 30, 30), pic.Bounds);
    }

    [TestMethod]
    public void RedrawHistory_TracksUnchangedMovedAndModifiedPlanes()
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
        var firstArea = history.GetArea(size, age: 0);
        Assert.IsFalse(firstArea.IsEmpty);
        history.EndFrame();

        // Identical plane -> empty dirty area.
        history.Update(pic1Same, default);
        var sameArea = history.GetArea(size, age: 1);
        Assert.IsTrue(sameArea.IsEmpty);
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

        static Picture RecordPlane(in Matrix4x4F64 m, Color color)
        {
            var r = new PictureRecorder();
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), color);
            }
            return r.Finish();
        }
    }

    [TestMethod]
    public void VisibleImagesAndLiveImages_FindImagesInsidePlaneAtPageScale()
    {
        var bmp = new WritableBitmap(new Size32(32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        var m = Matrix4x4F64.CreateScale(2, 2, 1) * Matrix4x4F64.CreateTranslation(20, 20, 0);
        using (recorder.Plane(m))
        {
            recorder.DrawImage(bmp, new RectF64(0, 0, 32, 32));
        }
        var pic = recorder.Finish();
        Assert.IsTrue(pic.HasImages);
        Assert.IsTrue(pic.HasLiveImages);

        // VisibleImages discovers the image inside the plane with the plane's 2x page scale (64x64).
        var visible = new VisibleImages();
        visible.Update(pic, default, new Rect32(0, 0, 200, 200));
        Assert.AreEqual(1, visible.Items.Length);
        Assert.AreSame(bmp, visible.Items[0].Image);
        Assert.AreEqual(new SizeF64(64, 64), visible.Items[0].Size);

        // LiveImageFinder visits the WritableBitmap inside the plane.
        var liveCount = 0;
        var finder = new LiveImageFinder();
        finder.Find(pic.Content, new CountingVisitor(() => liveCount++));
        Assert.AreEqual(1, liveCount);
    }

    private sealed class CountingVisitor(Action onVisit) : ILiveImageVisitor
    {
        public void Visit(ImageSource image, bool needsAllPixels) => onVisit();
    }
}
