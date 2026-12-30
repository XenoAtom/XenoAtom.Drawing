// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests <see cref="PictureRecorder.HasSameContent"/>.</summary>
[TestClass]
public sealed class RecorderComparisonTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly Matrix3x2F64 s_move = Matrix3x2F64.CreateTranslation(3, 5);
    private static readonly Bitmap s_image = TestImages.CreateRandom(new(1), new(9, 9), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private static readonly Bitmap s_sameImage = TestImages.CreateRandom(new(1), new(9, 9), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private static readonly InventedFont s_font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 1000)).Build());
    private static readonly BlurFilter s_blur = new(3);
    private static readonly Matrix4x4F64 s_tilt = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(400);
    private static readonly Picture s_picture = Record(static r => r.FillRect(s_rect, Colors.Red)).Finish();
    private static readonly Picture s_samePicture = Record(static r => r.FillRect(s_rect, Colors.Red)).Finish();

    [TestMethod]
    public void EachPart_IsTheSameOnlyAsItself()
    {
        // The recorders have held something else, which must not matter.
        PictureRecorder first = new(), second = new();
        foreach (var (_, part) in RecorderInRecorderTests.s_parts)
        {
            part(first, s_move);
        }

        foreach (var (name, part) in RecorderInRecorderTests.s_parts)
        {
            first.Clear();
            part(first, s_move);
            foreach (var (otherName, other) in RecorderInRecorderTests.s_parts)
            {
                second.Clear();
                other(second, s_move);
                Assert.AreEqual(name == otherName, first.HasSameContent(second), $"{name} and {otherName}");
                Assert.AreEqual(name == otherName, second.HasSameContent(first), $"{otherName} and {name}");
            }
        }
    }

    [TestMethod]
    public void EachPart_WithAnotherMatrix_IsAnother()
    {
        PictureRecorder first = new(), second = new();
        foreach (var (name, part) in RecorderInRecorderTests.s_parts)
        {
            first.Clear();
            second.Clear();
            part(first, Matrix3x2F64.Identity);
            part(second, s_move);
            Assert.AreEqual(name == "nothing", first.HasSameContent(second), name);
        }
    }

    [TestMethod]
    public void WhatIsOpen_CountsAsEnded()
    {
        PictureRecorder open = new(), ended = new();
        foreach (var (scopeName, begin) in RecorderInRecorderTests.s_scopes)
        {
            foreach (var (name, part) in RecorderInRecorderTests.s_parts)
            {
                open.Clear();
                ended.Clear();
                var scope = begin(open);
                part(open, Matrix3x2F64.Identity);
                using (begin(ended))
                {
                    part(ended, Matrix3x2F64.Identity);
                }

                Assert.IsTrue(open.HasSameContent(ended) && ended.HasSameContent(open), $"{name} in {scopeName}");

                // It is still open, so what comes now is in it.
                open.FillEllipse(s_rect, Colors.Gold);
                scope.Dispose();
                Assert.AreEqual(scopeName == "a layer that is not drawn", open.HasSameContent(ended), $"{name} in {scopeName}, with more");
            }
        }
    }

    [TestMethod]
    public void ACopyInAnEmptyRecorder_IsTheSame()
    {
        var recorder = Record(static r =>
        {
            r.FillRect(s_rect, Colors.Red, s_move);
            using (r.Clip(s_rect))
            {
                r.DrawGlyphs(new GlyphSpan(s_font, 10, [1, 1], [new(0, 20), new(8, 20)]), Colors.Black);
                r.StrokeRect(s_rect, new Stroke(2), Colors.Blue);
            }
        });
        Assert.IsTrue(recorder.HasSameContent(Record(r => r.Draw(recorder))));
    }

    // Each pair differs in one thing.
    private static IEnumerable<(string Name, Action<PictureRecorder> First, Action<PictureRecorder> Second)> Pairs()
    {
        yield return ("a number", r => r.FillRect(s_rect, Colors.Red), r => r.FillRect(new(10, 20, Math.BitIncrement(110.0), 70), Colors.Red));
        yield return ("a color", r => r.FillRect(s_rect, Colors.Red), r => r.FillRect(s_rect, Colors.Blue));
        yield return ("an opacity", r => r.FillRect(s_rect, Colors.Red), r => r.FillRect(s_rect, Colors.Red.WithAlpha(0.99)));
        yield return ("a kind", r => r.FillRect(s_rect, Colors.Red), r => r.FillEllipse(s_rect, Colors.Red));
        yield return ("a width", r => r.StrokeRect(s_rect, new Stroke(2), Colors.Red), r => r.StrokeRect(s_rect.Inflate(0.5), new Stroke(1), Colors.Red));
        yield return ("dashes", r => r.StrokeRect(s_rect, new Stroke(2) { Dashes = [4, 2] }, Colors.Red), r => r.StrokeRect(s_rect, new Stroke(2) { Dashes = [4, 3] }, Colors.Red));
        yield return ("an image", r => r.DrawImage(s_image, s_rect), r => r.DrawImage(s_sameImage, s_rect));
        yield return ("the pixels of an image", r => r.DrawImage(s_image, s_rect), r => r.DrawImage(s_image, s_rect, new ImageOptions { Source = new(0, 0, 9, 8) }));
        yield return ("a pattern", r => r.FillRect(s_rect, new ImagePattern(s_image)), r => r.FillRect(s_rect, new ImagePattern(s_image)));
        yield return ("a picture", r => r.Draw(s_picture), r => r.Draw(s_samePicture));
        yield return ("a limit of a picture", r => r.Draw(s_picture, 5000), r => r.Draw(s_picture, 5001));
        yield return ("a glyph", r => DrawGlyphs(r, 1, 8, 10), r => DrawGlyphs(r, 0, 8, 10));
        yield return ("the place of a glyph", r => DrawGlyphs(r, 1, 8, 10), r => DrawGlyphs(r, 1, 7.5, 10));
        yield return ("a point of a path", r => r.Fill(CreatePath(50), Colors.Red), r => r.Fill(CreatePath(51), Colors.Red));
        yield return ("a fill rule", r => r.Fill(CreatePath(50), FillRule.NonZero, Colors.Red), r => r.Fill(CreatePath(50), FillRule.EvenOdd, Colors.Red));
        yield return ("a clip", r => FillIn(r, r.Clip(s_rect)), r => FillIn(r, r.Clip(new RectF64(10, 20, 100, 70))));
        yield return ("the side of a clip", r => FillIn(r, r.Clip(s_rect)), r => FillIn(r, r.ClipOut(s_rect)));
        yield return ("the opacity of a layer", r => FillIn(r, r.Layer(0.5)), r => FillIn(r, r.Layer(0.6)));
        yield return ("the color of a shape in a layer", r => FillIn(r, r.Layer(0.5)), r => FillIn(r, r.Layer(0.5), Colors.Blue));
        yield return ("a mode", r => FillIn(r, r.Layer(new LayerOptions { BlendMode = BlendMode.Multiply })), r => FillIn(r, r.Layer(new LayerOptions { BlendMode = BlendMode.Screen })));
        yield return ("a number of a filter", r => FillIn(r, BeginFilter(r, 4)), r => FillIn(r, BeginFilter(r, 5)));
        yield return ("a tilt", r => FillIn(r, r.Plane(s_tilt)), r => FillIn(r, r.Plane(s_tilt * s_tilt)));
        yield return ("the id of a mark", r => FillIn(r, r.Mark(1)), r => FillIn(r, r.Mark(2)));
        yield return ("a mark", r => FillIn(r, r.Mark(1)), r => FillIn(r, default));
    }

    [TestMethod]
    public void OneDifference_IsFound()
    {
        foreach (var (name, first, second) in Pairs())
        {
            Assert.IsFalse(Record(first).HasSameContent(Record(second)), name);
        }
    }

    [TestMethod]
    public void AnImageWhosePixelsChange_IsTheSame()
    {
        var live = new WritableBitmap(s_image);
        var before = Record(r => r.DrawImage(live, s_rect));
        live.Write(new(0, 0, 1, 1), [255, 0, 0, 255], 4);
        Assert.IsTrue(before.HasSameContent(Record(r => r.DrawImage(live, s_rect))));
    }

    [TestMethod]
    public void ItselfAndNothing()
    {
        var recorder = Record(static r => r.FillRect(s_rect, Colors.Red));
        Assert.IsTrue(recorder.HasSameContent(recorder));
        Assert.IsFalse(recorder.HasSameContent(new()));
        Assert.IsTrue(new PictureRecorder().HasSameContent(new()));
        Assert.Throws<ArgumentNullException>(() => recorder.HasSameContent(null!));

        // Neither has changed.
        Assert.IsFalse(recorder.IsEmpty);
        Assert.AreEqual(s_rect, recorder.Finish().Bounds);
    }

    // They are compared as bytes. A gap between two fields would have any value.
    [TestMethod]
    public void WhatIsComparedAsBytes_HasNoGaps()
    {
        Assert.AreEqual((5 * sizeof(int)) + (4 * sizeof(float)), Unsafe.SizeOf<PictureCommand>());
        Assert.AreEqual(2 * sizeof(double), Unsafe.SizeOf<PointF64>());
        Assert.AreEqual(2 * sizeof(double), Unsafe.SizeOf<GlyphRotation>());
        Assert.AreEqual(6 * sizeof(double), Unsafe.SizeOf<Matrix3x2F64>());
    }

    [TestMethod, DoNotParallelize]
    public void Comparing_AllocatesNothing()
    {
        PictureRecorder first = new(), second = new();
        foreach (var (_, part) in RecorderInRecorderTests.s_parts)
        {
            part(first, s_move);
            part(second, s_move);
        }

        var isSame = first.HasSameContent(second);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            isSame &= first.HasSameContent(second);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsTrue(isSame);
    }

    private static PictureRecorder Record(Action<PictureRecorder> record)
    {
        var recorder = new PictureRecorder();
        record(recorder);
        return recorder;
    }

    private static void DrawGlyphs(PictureRecorder recorder, uint last, double x, double size)
        => recorder.DrawGlyphs(new GlyphSpan(s_font, size, [1, last, 1], [new(0, 20), new(x, 20), new(30, 20)]), Colors.Black);

    private static PathBuilder CreatePath(double x) => new PathBuilder().MoveTo(new(0, 0)).LineTo(new(100, 0)).LineTo(new(x, 60)).LineTo(new(0, 100)).Close();

    private static RecordingScope BeginFilter(PictureRecorder recorder, double deviation) => recorder.Layer(new LayerOptions { Filter = s_blur }, [new FilterChange(s_blur, deviation)]);

    private static void FillIn(PictureRecorder recorder, RecordingScope scope, Color? color = null)
    {
        using (scope)
        {
            recorder.FillRect(new(0, 0, 200, 200), color ?? Colors.Red);
            recorder.FillEllipse(s_rect, Colors.Gold);
        }
    }
}
