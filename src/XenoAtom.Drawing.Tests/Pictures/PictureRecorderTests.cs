using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class PictureRecorderTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly GlyphRun s_glyphs = new(new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 1000)).Build()), 10, [1, 0, 1], [new(0, 20), new(5, 20), new(20, 20)]);
    private static readonly GeometryPath s_triangle = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).LineTo(new(0, 10)).Close().Build();

    [TestMethod]
    public void Finish_WithNothing_IsTheEmptyPicture()
    {
        var picture = new PictureRecorder().Finish();
        Assert.AreSame(Picture.Empty, picture);
        Assert.IsTrue(picture.IsEmpty);
        Assert.IsTrue(picture.Bounds.IsEmpty);
    }

    [TestMethod]
    public void RecordedBytes_CountOnlyTheUsedPartsOfTheLists()
    {
        var recorder = new PictureRecorder();
        var rect = Unsafe.SizeOf<PictureCommand>() + 4L * sizeof(double);
        Assert.AreEqual(0L, recorder.RecordedBytes);
        recorder.FillRect(s_rect, Colors.Red);
        Assert.AreEqual(rect, recorder.RecordedBytes);
        using (recorder.Layer(0.5))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
            Assert.IsGreaterThan(3 * rect, recorder.RecordedBytes);
        }
        Assert.AreEqual(3 * rect + Unsafe.SizeOf<PictureCommand>() + Unsafe.SizeOf<PictureLayer>(), recorder.RecordedBytes);
        var picture = recorder.Finish();
        Assert.AreEqual(0L, recorder.RecordedBytes);
        recorder.Draw(picture);
        Assert.AreEqual(Unsafe.SizeOf<PictureCommand>() + (long)IntPtr.Size, recorder.RecordedBytes);
        recorder.Clear();
        Assert.AreEqual(0L, recorder.RecordedBytes);
    }

    [TestMethod]
    public void RecordedBytes_CountCopiedPathsAndGlyphsAndForgetDiscardedLayers()
    {
        var recorder = new PictureRecorder();
        var path = new PathBuilder().MoveTo(new(1, 2)).LineTo(new(4, 5)).LineTo(new(5, 0)).Close();
        var command = Unsafe.SizeOf<PictureCommand>();
        recorder.Fill(path, Colors.Red);
        var first = recorder.RecordedBytes;
        Assert.IsGreaterThan(command + 3L * Unsafe.SizeOf<PointF64>(), first);
        recorder.Fill(path, Colors.Blue); // The same points are not copied again.
        Assert.AreEqual(first + command, recorder.RecordedBytes);
        using (recorder.Layer(0))
        {
            recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1, 0, 1], [new(0, 20), new(5, 20), new(20, 20)]), Colors.Red);
            recorder.ClearRect(s_rect);
        }
        Assert.AreEqual(first + command, recorder.RecordedBytes);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1, 0, 1], [new(0, 20), new(5, 20), new(20, 20)]), Colors.Red);
        Assert.IsGreaterThan(first + 2 * command + 3L * (sizeof(uint) + Unsafe.SizeOf<PointF64>()), recorder.RecordedBytes);
    }

    [TestMethod]
    public void ClearRect_RecordsAnEraseNotAReset()
    {
        var recorder = new PictureRecorder();
        recorder.ClearRect(default);
        recorder.ClearRect(s_rect, Matrix3x2F64.CreateScale(double.NaN));
        recorder.ClearRect(s_rect, Matrix3x2F64.CreateScale(0));
        recorder.ClearRect(new RectF64(0, 0, 1, double.PositiveInfinity));
        Assert.IsTrue(recorder.IsEmpty);
        Assert.AreEqual(0L, recorder.RecordedBytes);
        recorder.ClearRect(s_rect);
        Assert.IsFalse(recorder.IsEmpty);
        Assert.IsTrue(recorder.Bounds.IsEmpty); // An erase adds no ink.
        Assert.IsTrue(recorder.Content.Effects.HasFlag(PictureEffects.ReachesOut));
        var size = recorder.RecordedBytes;
        using (recorder.Clip(new RectF64(0, 0, 5, 5)))
        {
            var clipped = recorder.RecordedBytes;
            recorder.ClearRect(s_rect);
            Assert.AreEqual(clipped, recorder.RecordedBytes);
        }
        for (var i = 0; i < 10; i++)
        {
            recorder.Clear();
            recorder.ClearRect(s_rect);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        recorder.Clear();
        recorder.ClearRect(s_rect);
        var after = recorder.RecordedBytes;
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(size, after);
    }

    [TestMethod]
    public void Shapes_KeepTheirNumbers()
    {
        var uniform = new RoundedRectF64(s_rect, new SizeF64(5, 3));
        var general = new RoundedRectF64(s_rect, 1, 2, 3, 4);
        var stroke = new Stroke(3) { Cap = LineCap.Round };
        var transform = Matrix3x2F64.CreateScale(2);

        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        recorder.FillRoundedRect(uniform, Colors.Green, transform);
        recorder.FillRoundedRect(general, Colors.Blue, transform);
        recorder.FillEllipse(s_rect, Colors.Black.WithAlpha(0.5f));
        recorder.StrokeLine(new(1, 2), new(3, 4), stroke, Colors.Red);
        recorder.Fill(s_triangle, FillRule.EvenOdd, Colors.Red);
        recorder.DrawGlyphs(s_glyphs, Colors.Blue, transform);
        var content = recorder.Finish().Content;

        Check(content, 0, PictureCommandKind.Rect, Colors.Red, Matrix3x2F64.Identity);
        Assert.AreEqual(s_rect, content.GetRect(content.Commands[0].Shape));
        Check(content, 1, PictureCommandKind.UniformRoundedRect, Colors.Green, transform);
        Assert.AreEqual(uniform, content.GetRoundedRect(content.Commands[1].Kind, content.Commands[1].Shape));
        Check(content, 2, PictureCommandKind.RoundedRect, Colors.Blue, transform);
        Assert.AreEqual(general, content.GetRoundedRect(content.Commands[2].Kind, content.Commands[2].Shape));
        Check(content, 3, PictureCommandKind.Ellipse, Colors.Black.WithAlpha(0.5f), Matrix3x2F64.Identity);
        Assert.AreEqual(new RoundedRectF64(s_rect, new SizeF64(50, 25)), content.GetRoundedRect(content.Commands[3].Kind, content.Commands[3].Shape));
        Check(content, 4, PictureCommandKind.Line, Colors.Red, Matrix3x2F64.Identity);
        Assert.AreEqual((new PointF64(1, 2), new PointF64(3, 4)), content.GetLine(content.Commands[4].Shape));
        Assert.AreEqual(stroke, content.GetStroke(content.Commands[4].Stroke));
        Check(content, 5, PictureCommandKind.Path, Colors.Red, Matrix3x2F64.Identity);
        Assert.AreSame(s_triangle, content.Objects[content.Commands[5].Shape]);
        Assert.AreEqual(FillRule.EvenOdd, content.Commands[5].FillRule);
        Check(content, 6, PictureCommandKind.Glyphs, Colors.Blue, transform);
        Assert.AreSame(s_glyphs, content.Objects[content.Commands[6].Shape]);

        // A matrix that shapes share is there once, except when there is another one in between.
        Assert.AreEqual(1, content.Transforms.Length);

        static void Check(PictureContent content, int index, PictureCommandKind kind, Color color, Matrix3x2F64 transform)
        {
            var command = content.Commands[index];
            Assert.AreEqual(kind, command.Kind);
            Assert.AreEqual(color, command.Color);
            Assert.AreEqual(transform, content.GetTransform(command.Transform));
            Assert.AreEqual(0, command.Clip);
        }
    }

    [TestMethod]
    public void Recorder_IsATargetForText()
    {
        var transform = Matrix3x2F64.CreateScale(2);
        var (recorder, expected) = (new PictureRecorder(), new PictureRecorder());
        ITextTarget target = recorder;
        target.DrawGlyphs(s_glyphs, Colors.Blue, transform);
        target.FillRect(s_rect, Colors.Red, transform);
        expected.DrawGlyphs(s_glyphs, Colors.Blue, transform);
        expected.FillRect(s_rect, Colors.Red, transform);

        Assert.AreEqual(expected.Bounds, recorder.Bounds);
        CollectionAssert.AreEqual(expected.Content.Commands.ToArray(), recorder.Content.Commands.ToArray());
        CollectionAssert.AreEqual(expected.Content.Objects.ToArray(), recorder.Content.Objects.ToArray());
    }

    [TestMethod]
    public void TextTarget_DrawsAllWithItsPaint()
    {
        var transform = Matrix3x2F64.CreateScale(2);
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        var (recorder, expected) = (new PictureRecorder(), new PictureRecorder());
        var target = recorder.CreateTextTarget(gradient);
        for (var i = 0; i < 2; i++)
        {
            // It stays valid.
            recorder.Clear();
            target.DrawGlyphs(s_glyphs, Colors.Blue, transform);
            target.FillRect(s_rect, Colors.Transparent, transform);
        }
        expected.DrawGlyphs(s_glyphs, gradient, transform);
        expected.FillRect(s_rect, gradient, transform);
        CollectionAssert.AreEqual(expected.Content.Commands.ToArray(), recorder.Content.Commands.ToArray());
        CollectionAssert.AreEqual(expected.Content.Objects.ToArray(), recorder.Content.Objects.ToArray());
    }

    [TestMethod]
    public void OptionsOfGlyphs_AreInTheirCommand()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        GlyphOptions[] all = [default, new() { IsGray = true }, new() { IsExact = true }, new() { IsGray = true, IsExact = true }];
        foreach (var options in all)
        {
            recorder.DrawGlyphs(s_glyphs, Colors.Red, options, Matrix3x2F64.Identity);
            recorder.DrawGlyphs(s_glyphs, gradient, options, Matrix3x2F64.Identity);
        }
        recorder.DrawGlyphs(s_glyphs, Colors.Red);
        var commands = recorder.Content.Commands;
        for (var i = 0; i < all.Length; i++)
        {
            foreach (var command in (PictureCommand[])[commands[i * 2], commands[i * 2 + 1], commands[i * 2].MultiplyOpacity(0.5f), commands[i * 2].WithTransform(3)])
            {
                Assert.AreEqual((PictureCommandKind.Glyphs, all[i]), (command.Kind, command.GlyphOptions));
            }
            Assert.AreEqual(Colors.Red, commands[i * 2].Color);
            Assert.AreSame(gradient, recorder.Content.GetSource(commands[i * 2 + 1]));
            for (var j = 0; j < all.Length; j++)
            {
                Assert.AreEqual(i == j, commands[i * 2].HasSameValues(commands[j * 2]), "So a frame with other options is drawn again");
            }
        }
        Assert.IsTrue(commands[0].HasSameValues(commands[^1]));
    }

    [TestMethod]
    public void GlyphsOfASpan_AreCopied()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        var (transform, gray) = (Matrix3x2F64.CreateScale(2), new GlyphOptions { IsGray = true });
        uint[] glyphs = [1, 0, 1];
        PointF64[] positions = [new(0, 20), new(5, 20), new(10, 25)];
        GlyphRotation[] rotations = [default, new(1), default];
        GlyphRun[] expected =
        [
            new(s_glyphs.Source, 10, glyphs, positions),
            new(s_glyphs.Source, 11, glyphs, positions, rotations),
            new(s_glyphs.Source, 12, glyphs.AsSpan(1), positions.AsSpan(1)) { IsVertical = true },
        ];
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, glyphs, positions), Colors.Red);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 11, glyphs, positions, rotations), gradient, transform);
        using (recorder.Layer(0.5f))
        {
            recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 12, glyphs.AsSpan(1), positions.AsSpan(1)) { IsVertical = true }, Colors.Blue, gray, transform);
        }
        glyphs.AsSpan().Fill(77);
        positions.AsSpan().Fill(new(double.NaN, 0));
        rotations.AsSpan().Fill(new(2));

        var reference = new PictureRecorder();
        reference.DrawGlyphs(expected[0], Colors.Red);
        reference.DrawGlyphs(expected[1], gradient, transform);
        using (reference.Layer(0.5f))
        {
            reference.DrawGlyphs(expected[2], Colors.Blue, gray, transform);
        }
        Assert.AreEqual(reference.Bounds, recorder.Bounds);
        Check(recorder.Content, PictureCommandKind.GlyphsCopy);

        // A finished picture has runs, which a renderer knows again. The recorder begins with nothing, also in memory that it has used.
        var picture = recorder.Finish();
        Check(picture.Content, PictureCommandKind.Glyphs);
        Assert.AreEqual(reference.Finish().Bounds, picture.Bounds);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [0], [new(1, 1)]), Colors.Red);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1], [new(1, 1)]), Colors.Red);
        Assert.AreEqual(1, recorder.Content.Commands.Length);
        Check(picture.Content, PictureCommandKind.Glyphs);

        void Check(in PictureContent content, PictureCommandKind kind)
        {
            var layer = content.GetContent(content.GetLayer(content.Commands[2]));
            CheckRun(content, content.Commands[0], kind, 0, Colors.Red, default);
            CheckRun(content, content.Commands[1], kind, 1, null, default);
            CheckRun(layer, layer.Commands[0], kind, 2, Colors.Blue, gray);
            Assert.AreEqual(transform, content.Transforms[content.Commands[1].Transform - 1]);
            Assert.AreSame(gradient, content.GetSource(content.Commands[1]));
        }

        void CheckRun(in PictureContent content, in PictureCommand command, PictureCommandKind kind, int index, Color? color, GlyphOptions options)
        {
            var run = content.GetRun(command);
            var left = int.MaxValue;
            Assert.AreEqual((kind, options), (command.Kind, command.GlyphOptions));
            Assert.IsTrue(color is null || color == command.Color);
            var expectedRun = new PictureRun(expected[index]);
            Assert.IsTrue(expectedRun.HasSameContent(run, ref left), $"Glyphs {index}");
            Assert.AreEqual((expectedRun.Bounds, expectedRun.ReachOfGlyphs), (run.Bounds, run.ReachOfGlyphs));
        }
    }

    [TestMethod]
    public void GlyphsOfASpan_InALayerThatNobodySees_AreForgotten()
    {
        var recorder = new PictureRecorder();
        Draw(3);
        using (recorder.Layer(0))
        {
            Draw(5);
        }
        Draw(7);
        Assert.AreEqual(2, recorder.Content.Layers!.Runs!.Count);
        var picture = recorder.Finish();
        CollectionAssert.AreEqual((int[])[3, 7], picture.Content.Objects.ToArray().Select(static run => ((GlyphRun)run).Count).ToArray());
        CollectionAssert.AreEqual((int[])[0, 1], picture.Content.Commands.ToArray().Select(static command => command.Shape).ToArray());

        void Draw(int count) => recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [.. Enumerable.Repeat(1u, count)], new PointF64[count]), Colors.Red);
    }

    [TestMethod]
    public void ASpanWithoutInk_IsNotRecorded()
    {
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(default(GlyphSpan), Colors.Red);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 0, [1], [default]), Colors.Red);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1], [new(double.NaN, 0)]), Colors.Red);
        recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1], [default]), Colors.Transparent);
        using (recorder.Clip(new RectF64(500, 500, 600, 600)))
        {
            recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, [1], [default]), Colors.Red);
        }
        Assert.IsTrue(recorder.IsEmpty);
        Assert.AreEqual(0, recorder.Content.Layers!.Runs!.Count);
        Assert.AreSame(Picture.Empty, recorder.Finish());
    }

    [TestMethod]
    public void Paths_WithASimpleShape_BecomeThisShape()
    {
        var rect = new PathBuilder().AddRect(s_rect).Build();
        var ellipse = new PathBuilder().AddEllipse(s_rect).Build();
        var rounded = new PathBuilder().AddRoundedRect(new(s_rect, 8)).Build();
        var line = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build();
        var solid = new Stroke(2);
        var dashed = new Stroke(2) { Dashes = [3, 1] };

        CollectionAssert.AreEqual(
            new[] { PictureCommandKind.Rect, PictureCommandKind.Ellipse, PictureCommandKind.UniformRoundedRect },
            GetKinds(recorder =>
            {
                recorder.Fill(rect, Colors.Red);
                recorder.Fill(ellipse, Colors.Red);
                recorder.Fill(rounded, Colors.Red);
                recorder.Fill(line, Colors.Red); // It has no inside
            }));
        CollectionAssert.AreEqual(
            new[] { PictureCommandKind.Rect, PictureCommandKind.Ellipse, PictureCommandKind.UniformRoundedRect, PictureCommandKind.Line },
            GetKinds(recorder =>
            {
                recorder.Stroke(rect, solid, Colors.Red);
                recorder.Stroke(ellipse, solid, Colors.Red);
                recorder.Stroke(rounded, solid, Colors.Red);
                recorder.Stroke(line, solid, Colors.Red);
            }));

        // The path says where its dashes start.
        CollectionAssert.AreEqual(
            new[] { PictureCommandKind.Path, PictureCommandKind.Path, PictureCommandKind.Path, PictureCommandKind.Line },
            GetKinds(recorder =>
            {
                recorder.Stroke(rect, dashed, Colors.Red);
                recorder.Stroke(ellipse, dashed, Colors.Red);
                recorder.Stroke(rounded, dashed, Colors.Red);
                recorder.Stroke(line, dashed, Colors.Red);
            }));

        static PictureCommandKind[] GetKinds(Action<PictureRecorder> record)
        {
            var recorder = new PictureRecorder();
            record(recorder);
            var kinds = new List<PictureCommandKind>();
            foreach (var command in recorder.Finish().Content.Commands)
            {
                kinds.Add(command.Kind);
            }
            return [.. kinds];
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void NumbersThatAreNotFinite_DrawNothing(double bad)
    {
        var recorder = new PictureRecorder();
        var picture = CreatePicture(s_rect);
        for (var i = 0; i < 4; i++)
        {
            var rect = new RectF64(i == 0 ? bad : 10, i == 1 ? bad : 10, i == 2 ? bad : 20, i == 3 ? bad : 20);
            recorder.FillRect(rect, Colors.Red);
            recorder.FillEllipse(rect, Colors.Red);
            recorder.FillRoundedRect(new(rect, 3), Colors.Red);
            recorder.StrokeRect(rect, new(2), Colors.Red);
            recorder.StrokeEllipse(rect, new(2), Colors.Red);
            recorder.StrokeRoundedRect(new(rect, 3), new(2), Colors.Red);
            recorder.StrokeLine(rect.TopLeft, rect.BottomRight, new(2), Colors.Red);
            recorder.Fill(new PathBuilder().MoveTo(rect.TopLeft).LineTo(rect.BottomRight).LineTo(new(0, 50)).Build(), Colors.Red);
            recorder.Stroke(new PathBuilder().MoveTo(rect.TopLeft).LineTo(rect.BottomRight).LineTo(new(0, 50)).Build(), new(2), Colors.Red);
            using (recorder.Clip(rect))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
            using (recorder.Clip(new RoundedRectF64(rect, 3)))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }

            var color = Color.FromLinear(i == 0 ? (float)bad : 1, i == 1 ? (float)bad : 1, i == 2 ? (float)bad : 1, i == 3 ? (float)bad : 1);
            recorder.FillRect(s_rect, color);
        }
        for (var i = 0; i < 6; i++)
        {
            var transform = new Matrix3x2F64(i == 0 ? bad : 1, i == 1 ? bad : 0, i == 2 ? bad : 0, i == 3 ? bad : 1, i == 4 ? bad : 0, i == 5 ? bad : 0);
            recorder.FillRect(s_rect, Colors.Red, transform);
            recorder.Stroke(s_triangle, new(2), Colors.Red, transform);
            recorder.DrawGlyphs(s_glyphs, Colors.Red, transform);
            recorder.Draw(picture, transform);
            using (recorder.Clip(s_rect, transform))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
        }
        recorder.StrokeRect(s_rect, new(bad), Colors.Red);
        recorder.Stroke(s_triangle, new(bad), Colors.Red);
        recorder.DrawGlyphs(new(s_glyphs.Source, 10, [1, 1], [new(bad, 0), new(0, bad)]), Colors.Red);
        Assert.IsTrue(recorder.IsEmpty);
        Assert.IsTrue(recorder.Bounds.IsEmpty);
    }

    [TestMethod]
    public void WhatCannotBeSeen_IsNotRecorded()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 10, 20), Colors.Red);
        recorder.FillRect(new(20, 10, 10, 20), Colors.Red);
        recorder.FillRect(s_rect, Colors.Transparent);
        recorder.FillRect(s_rect, default);
        recorder.FillRect(s_rect, Colors.Red.WithAlpha(-1));
        recorder.StrokeRect(s_rect, default, Colors.Red);
        recorder.StrokeRect(s_rect, new(-1), Colors.Red);
        recorder.Fill(GeometryPath.Empty, Colors.Red);
        recorder.Stroke(GeometryPath.Empty, new(1), Colors.Red);
        recorder.DrawGlyphs(new(s_glyphs.Source, 10, [], []), Colors.Red);
        recorder.DrawGlyphs(new(s_glyphs.Source, 10, [0], [new(20, 30)]), Colors.Red);
        recorder.DrawGlyphs(s_glyphs, Colors.Transparent);
        recorder.Draw(Picture.Empty);
        using (recorder.Clip(new RectF64(200, 200, 300, 300)))
        {
            recorder.FillRect(s_rect, Colors.Red);
            using (recorder.Clip(s_rect))
            {
                recorder.FillRect(new(0, 0, 1000, 1000), Colors.Red);
            }
        }
        Assert.IsTrue(recorder.IsEmpty);
    }

    [TestMethod]
    public void Bounds_ContainWhatIsDrawn()
    {
        Check(new(10, 20, 110, 70), recorder => recorder.FillRect(s_rect, Colors.Red));
        Check(new(20, 40, 220, 140), recorder => recorder.FillRect(s_rect, Colors.Red, Matrix3x2F64.CreateScale(2)));
        Check(new(8, 18, 112, 72), recorder => recorder.StrokeRect(s_rect, new(4), Colors.Red));
        Check(new(-2, 4, 12, 8), recorder => recorder.StrokeLine(new(0, 6), new(10, 6), new(4), Colors.Red));

        // A miter of the triangle can be 4 times the width long.
        Check(new(-4, -4, 14, 14), recorder => recorder.Stroke(s_triangle, new(2), Colors.Red));
        Check(new(-1, -1, 11, 11), recorder => recorder.Stroke(s_triangle, new(2) { Join = LineJoin.Round }, Colors.Red));
        Check(new(0, 20, 50, 40), recorder => recorder.DrawGlyphs(s_glyphs, Colors.Red, Matrix3x2F64.CreateScale(2)));
        Check(new(50, 20, 110, 60), recorder =>
        {
            using (recorder.Clip(new RectF64(50, 0, 200, 60)))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
        });

        // Of several, also of one in another picture.
        Check(new(10, 20, 510, 570), recorder =>
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.Draw(CreatePicture(s_rect), Matrix3x2F64.CreateTranslation(400, 500));
        });

        static void Check(RectF64 expected, Action<PictureRecorder> record)
        {
            var recorder = new PictureRecorder();
            record(recorder);
            Assert.AreEqual(expected, recorder.Bounds);
            Assert.AreEqual(expected, recorder.Finish().Bounds);
        }
    }

    [TestMethod]
    [DataRow(20.5, true)]
    [DataRow(30.5, false)]
    public void GlyphsBesideAClip_AreOnlyRecordedIfTheyAreNear(double top, bool isRecorded)
    {
        // They end at 20, but a renderer moves them to whole pixels.
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(s_glyphs, Colors.Red);
        var glyphs = recorder.Finish();
        using (recorder.Clip(new RectF64(0, top, 100, 100)))
        {
            recorder.DrawGlyphs(s_glyphs, Colors.Red);
            recorder.Draw(glyphs);
        }
        Assert.AreEqual(isRecorded ? 2 : 0, recorder.Content.Commands.Length);
        Assert.IsTrue(recorder.Bounds.IsEmpty);

        var picture = recorder.Finish();
        Assert.IsTrue(picture.Bounds.IsEmpty);
        Assert.AreEqual(isRecorded ? new RectF64(0, top, 35, 30) : default, picture.OuterBounds);
        Assert.AreEqual(new RectF64(0, 10, 25, 20), glyphs.Bounds);
        Assert.AreEqual(new RectF64(-10, 0, 35, 30), glyphs.OuterBounds);
    }

    [TestMethod]
    public void GlyphsWithASquareOfTheirOwn_HaveRoomToo()
    {
        // An icon of 24 units, whose run has the size 1.
        var icons = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 24_000, 24_000)).Build());
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new(icons, 1, [1], [new(0, 24)]), Colors.Red);
        var picture = recorder.Finish();
        Assert.AreEqual(new RectF64(0, 0, 24, 24), picture.Bounds);
        Assert.AreEqual(new RectF64(-24, -24, 48, 48), picture.OuterBounds);
    }

    [TestMethod]
    public void AMiterWithoutALimit_HasFiniteBounds()
    {
        var recorder = new PictureRecorder();
        recorder.Stroke(s_triangle, new(2) { MiterLimit = double.PositiveInfinity }, Colors.Red);
        Assert.IsFalse(recorder.IsEmpty);
        Assert.IsTrue(recorder.Bounds.IsFinite);
    }

    [TestMethod]
    public void Clips_EndWithTheirScope()
    {
        var recorder = new PictureRecorder();
        var outer = recorder.Clip(new RectF64(0, 0, 100, 100));
        recorder.FillRect(s_rect, Colors.Red);
        var inner = recorder.Clip(new RoundedRectF64(new(0, 0, 50, 50), 5), Matrix3x2F64.CreateScale(2));
        recorder.FillRect(s_rect, Colors.Red);
        inner.Dispose();
        recorder.FillRect(s_rect, Colors.Red);

        // The inner one is over, so this must not end the one that has come after it.
        var second = recorder.Clip(new RectF64(0, 0, 60, 60));
        inner.Dispose();
        recorder.FillRect(s_rect, Colors.Red);

        // The end of the outer one ends the one in it.
        outer.Dispose();
        recorder.FillRect(s_rect, Colors.Red);
        second.Dispose();
        default(RecordingScope).Dispose();
        recorder.FillRect(s_rect, Colors.Red);

        var content = recorder.Finish().Content;
        int[] clips = [.. Array.ConvertAll(content.Commands.ToArray(), command => command.Clip)];
        CollectionAssert.AreEqual(new[] { 1, 2, 1, 3, 0, 0 }, clips);
        Assert.AreEqual(0, content.GetClip(1).Parent);
        Assert.AreEqual(1, content.GetClip(2).Parent);
        Assert.AreEqual(1, content.GetClip(3).Parent);
        Assert.AreEqual(PictureCommandKind.UniformRoundedRect, content.GetClip(2).ShapeKind);
        Assert.AreEqual(Matrix3x2F64.CreateScale(2), content.GetTransform(content.GetClip(2).Transform));
        Assert.AreEqual(new RectF64(0, 0, 100, 100), content.GetClip(2).Bounds);
    }

    [TestMethod]
    public void PathClips_KeepTheirPathAndRule()
    {
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(5, 20)).Build();
        recorder.Clip(path, FillRule.EvenOdd, Matrix3x2F64.CreateScale(2)).Dispose();
        recorder.ClipOut(path, (FillRule)16).Dispose();
        recorder.Clip(new PathBuilder().AddRect(new(1, 2, 3, 4)).Build()).Dispose();
        recorder.ClipOut(new PathBuilder().AddEllipse(new(1, 2, 3, 6)).Build()).Dispose();

        var content = recorder.Content;
        var clip = content.GetClip(1);
        Assert.AreEqual((PictureClipKind.Inside, PictureCommandKind.Path, FillRule.EvenOdd), (clip.Kind, clip.ShapeKind, clip.FillRule));
        Assert.AreSame(path, content.Objects[clip.Shape]);
        Assert.AreEqual(Matrix3x2F64.CreateScale(2), content.GetTransform(clip.Transform));
        Assert.AreEqual(new RectF64(0, 0, 20, 40), clip.Bounds);
        clip = content.GetClip(2);
        Assert.AreEqual((PictureClipKind.Outside, PictureCommandKind.Path, FillRule.NonZero), (clip.Kind, clip.ShapeKind, clip.FillRule));
        clip = content.GetClip(3);
        Assert.AreEqual((PictureClipKind.Inside, PictureCommandKind.Rect), (clip.Kind, clip.ShapeKind));
        Assert.AreEqual(new RectF64(1, 2, 3, 4), content.GetRect(clip.Shape));
        clip = content.GetClip(4);
        Assert.AreEqual((PictureClipKind.Outside, PictureCommandKind.UniformRoundedRect), (clip.Kind, clip.ShapeKind));
        Assert.AreEqual(new RoundedRectF64(new(1, 2, 3, 6), new SizeF64(1, 2)), content.GetRoundedRect(clip.ShapeKind, clip.Shape));
    }

    [TestMethod]
    public void ClipOut_HidesNothingIfItsShapeIsEmpty()
    {
        var recorder = new PictureRecorder();
        var broken = new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(double.NaN, 20)).Build();
        RecordingScope[] scopes = [recorder.ClipOut(default(RectF64)), recorder.ClipOut(broken), recorder.ClipOut(s_rect, Matrix3x2F64.CreateScale(double.NaN)), recorder.ClipOut(s_rect)];
        recorder.FillRect(s_rect, Colors.Red);
        Assert.AreEqual(s_rect, recorder.Bounds);
        for (var i = 1; i <= 3; i++)
        {
            Assert.AreEqual(PictureClipKind.None, recorder.Content.GetClip(i).Kind);
        }
        Assert.AreEqual(PictureClipKind.Outside, recorder.Content.GetClip(4).Kind);

        // Its bounds are the ones of the clip around it.
        scopes[0].Dispose();
        using (recorder.Clip(new RectF64(0, 0, 60, 60)))
        using (recorder.ClipOut(new RectF64(1000, 0, 2000, 10)))
        {
            Assert.AreEqual(new RectF64(0, 0, 60, 60), recorder.Content.GetClip(6).Bounds);
        }
        recorder.Clear();
        recorder.Clip(broken);
        recorder.FillRect(s_rect, Colors.Red);
        Assert.IsTrue(recorder.IsEmpty);
    }

    [TestMethod]
    public void AScope_OfAnEarlierPicture_EndsNothing()
    {
        var recorder = new PictureRecorder();
        var old = recorder.Clip(new RectF64(0, 0, 100, 100));
        recorder.Finish();

        using (recorder.Clip(new RectF64(0, 0, 50, 50)))
        {
            old.Dispose();
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.AreEqual(1, recorder.Finish().Content.Commands[0].Clip);
    }

    [TestMethod]
    public void Pictures_AreNotDeeperThanTheLimit()
    {
        var recorder = new PictureRecorder();
        var picture = CreatePicture(s_rect);
        for (var depth = 2; depth <= Picture.MaxDepth; depth++)
        {
            recorder.Draw(picture);
            recorder.Draw(Picture.Empty);
            picture = recorder.Finish();
            Assert.IsFalse(picture.IsEmpty);
            Assert.AreEqual(depth, picture.Depth);
        }
        recorder.Draw(picture);
        Assert.IsTrue(recorder.IsEmpty);
    }

    [TestMethod]
    public void APicture_DoesNotChangeWithItsRecorder()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red, Matrix3x2F64.CreateScale(2));
        var picture = recorder.Finish();
        recorder.FillEllipse(new(0, 0, 1, 1), Colors.Blue, Matrix3x2F64.CreateScale(3));

        var content = picture.Content;
        Assert.AreEqual(1, content.Commands.Length);
        Assert.AreEqual(s_rect, content.GetRect(0));
        Assert.AreEqual(Matrix3x2F64.CreateScale(2), content.GetTransform(1));
    }

    [TestMethod]
    public void Null_Throws()
    {
        var recorder = new PictureRecorder();
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Fill(null!, Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Stroke(null!, new(1), Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawGlyphs(null!, Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.DrawGlyphs(null!, Colors.Red, new() { IsGray = true }, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Clip(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.ClipOut(null!));
    }

    [TestMethod]
    public void Recording_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        var picture = CreatePicture(s_rect);
        for (var i = 0; i < 3; i++)
        {
            Record(recorder, picture);
            recorder.Clear();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Record(recorder, picture);
            recorder.Clear();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void RecordingSpans_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        uint[] glyphs = [1, 1, 0, 1];
        var (positions, rotations) = (new PointF64[4], new GlyphRotation[4]);
        Record(0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 1; i < 100; i++)
        {
            Record(i);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Record(int frame)
        {
            recorder.Clear();
            for (var i = 0; i < 100; i++)
            {
                positions[i % 4] = new(frame, i);
                rotations[1] = new(frame + 1);
                recorder.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, glyphs, positions, i % 2 == 0 ? rotations : []), Colors.Red);
            }
        }
    }

    [TestMethod]
    public void Finish_AllocatesTheArraysOfThePicture_AndNothingElse()
    {
        var recorder = new PictureRecorder();
        var nested = CreatePicture(s_rect);
        for (var i = 0; i < 3; i++)
        {
            Record(recorder, nested);
            recorder.Finish();
        }

        Record(recorder, nested);
        var content = recorder.Content;
        var expected = Array<PictureCommand>(content.Commands.Length) + Array<double>(content.Numbers.Length) + Array<Matrix3x2F64>(content.Transforms.Length)
                       + Array<PictureClip>(content.Clips.Length) + Array<Stroke>(content.Strokes.Length) + Array<object>(content.Objects.Length);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var picture = recorder.Finish();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsFalse(picture.IsEmpty);

        // The object itself has 176 bytes: 6 arrays, its layers, what it costs, two rectangles, the reach of its clips and its depth. 8 of them are a gap, because
        // the rectangles start at a multiple of 16.
        Assert.IsLessThanOrEqualTo(expected + 176, allocated);
        Assert.AreEqual(36, Unsafe.SizeOf<PictureCommand>());

        static long Array<T>(int length) => 24 + (((long)length * Unsafe.SizeOf<T>() + 7) & ~7);
    }

    private static void Record(PictureRecorder recorder, Picture picture)
    {
        var stroke = new Stroke(2);
        for (var i = 0; i < 50; i++)
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRoundedRect(new(s_rect, i), Colors.Red, Matrix3x2F64.CreateTranslation(i, i));
            recorder.Fill(s_triangle, Colors.Red);
            recorder.Stroke(s_triangle, stroke, Colors.Red);
            recorder.DrawGlyphs(s_glyphs, Colors.Red);
            using (recorder.Clip(new RoundedRectF64(s_rect, 1, 2, 3, 4)))
            {
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(0, i));
            }
        }
    }

    private static Picture CreatePicture(RectF64 rect)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(rect, Colors.Red);
        return recorder.Finish();
    }
}
