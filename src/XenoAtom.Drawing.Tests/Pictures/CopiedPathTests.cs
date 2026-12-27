using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests the paths that a recorder copies from a <see cref="PathBuilder"/>. Everything must be as with a <see cref="GeometryPath"/>.</summary>
[TestClass]
public sealed class CopiedPathTests
{
    private const int Width = 120;
    private const int Height = 90;

    private static readonly Matrix3x2F64 s_turned = Matrix3x2F64.CreateRotation(0.3) * Matrix3x2F64.CreateTranslation(20, -10);

    [TestMethod]
    public void Copies_DrawThePixelsOfTheirObjects()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 400; i++)
        {
            var (path, paint, rule, matrix) = (CreatePath(random, i), CreatePaint(random), (FillRule)random.NextInt(2), i % 2 == 0 ? Matrix3x2F64.Identity : s_turned);
            var stroke = new Stroke(random.Next(0.2, 9)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3), Dashes = i % 5 == 0 ? [5, 3] : [] };
            var other = CreatePath(random, random.NextInt(1000));
            Check(i, recorder => recorder.Fill(path, rule, paint, matrix), recorder => recorder.Fill(ToBuilder(path), rule, paint, matrix));
            Check(i, recorder => recorder.Stroke(path, stroke, paint, matrix), recorder => recorder.Stroke(ToBuilder(path), stroke, paint, matrix));
            Check(i, recorder => ClipAndLayer(recorder, isCopied: false), recorder => ClipAndLayer(recorder, isCopied: true));

            void ClipAndLayer(PictureRecorder recorder, bool isCopied)
            {
                using (isCopied ? recorder.Clip(ToBuilder(path), rule, matrix) : recorder.Clip(path, rule, matrix))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Gold);
                    Fill(path); // It fills its own clip, so its edges are exact
                    using (isCopied ? recorder.ClipOut(ToBuilder(other), rule, matrix) : recorder.ClipOut(other, rule, matrix))
                    using (recorder.Layer(new LayerOptions { Opacity = 0.7 }, matrix))
                    {
                        Fill(path);
                        Fill(other);
                    }

                    // This one needs no layer, so the copies of the shape and of its clip move out of it.
                    using (recorder.Layer(new LayerOptions { Opacity = 0.6 }, matrix))
                    using (isCopied ? recorder.Clip(ToBuilder(other), rule, s_turned) : recorder.Clip(other, rule, s_turned))
                    {
                        Fill(path);
                    }
                }

                void Fill(GeometryPath filled)
                {
                    if (isCopied)
                    {
                        recorder.Fill(ToBuilder(filled), rule, paint, matrix);
                    }
                    else
                    {
                        recorder.Fill(filled, rule, paint, matrix);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ShortOverloads_AreTheLongOnes()
    {
        var (path, stroke) = (CreatePath(new(3), 1), new Stroke(3));
        Check(0, recorder => recorder.Fill(path, Colors.Red), recorder => recorder.Fill(ToBuilder(path), Colors.Red));
        Check(1, recorder => recorder.Fill(path, Colors.Red, s_turned), recorder => recorder.Fill(ToBuilder(path), Colors.Red, s_turned));
        Check(2, recorder => recorder.Fill(path, FillRule.EvenOdd, Colors.Red), recorder => recorder.Fill(ToBuilder(path), FillRule.EvenOdd, Colors.Red));
        Check(3, recorder => recorder.Stroke(path, stroke, Colors.Red), recorder => recorder.Stroke(ToBuilder(path), stroke, Colors.Red));
        CheckClip(4, recorder => recorder.Clip(path), recorder => recorder.Clip(ToBuilder(path)));
        CheckClip(5, recorder => recorder.Clip(path, s_turned), recorder => recorder.Clip(ToBuilder(path), s_turned));
        CheckClip(6, recorder => recorder.Clip(path, FillRule.EvenOdd), recorder => recorder.Clip(ToBuilder(path), FillRule.EvenOdd));
        CheckClip(7, recorder => recorder.ClipOut(path), recorder => recorder.ClipOut(ToBuilder(path)));
        CheckClip(8, recorder => recorder.ClipOut(path, s_turned), recorder => recorder.ClipOut(ToBuilder(path), s_turned));
        CheckClip(9, recorder => recorder.ClipOut(path, FillRule.EvenOdd), recorder => recorder.ClipOut(ToBuilder(path), FillRule.EvenOdd));

        static void CheckClip(int index, Func<PictureRecorder, RecordingScope> clipObject, Func<PictureRecorder, RecordingScope> clipCopy)
        {
            Check(index, recorder => Draw(recorder, clipObject), recorder => Draw(recorder, clipCopy));

            static void Draw(PictureRecorder recorder, Func<PictureRecorder, RecordingScope> clip)
            {
                using (clip(recorder))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
                }
            }
        }
    }

    [TestMethod]
    public void PathTransform_IsTheOneOfThePath()
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < 200; i++)
        {
            var path = CreatePath(random, i);
            var pathTransform = i % 3 == 0
                ? Matrix3x2F64.CreateScale(random.Next(0.2, 2), random.Next(-2, 2)) * Matrix3x2F64.CreateTranslation(random.Next(0, 50), random.Next(0, 50))
                : new Matrix3x2F64(random.Next(-1, 1), random.Next(-1, 1), random.Next(-1, 1), random.Next(-1, 1), random.Next(0, 90), random.Next(0, 70));
            var (stroke, paint) = (new Stroke(random.Next(0.5, 6)) { Dashes = i % 4 == 0 ? [4, 2] : [] }, CreatePaint(random));
            var expected = path.Transform(pathTransform);
            Check(i, recorder => recorder.Stroke(expected, stroke, paint, s_turned), recorder => recorder.Stroke(path, pathTransform, stroke, paint, s_turned));
            Check(i, recorder => recorder.Stroke(expected, stroke, paint, s_turned), recorder => recorder.Stroke(ToBuilder(path), pathTransform, stroke, paint, s_turned));
            Check(i, recorder => recorder.Stroke(expected, stroke, paint), recorder => recorder.Stroke(path, pathTransform, stroke, paint));
            Check(i, recorder => recorder.Stroke(expected, stroke, paint), recorder => recorder.Stroke(ToBuilder(path), pathTransform, stroke, paint));
        }

        // Without a transform, the object stays, so a renderer finds its tiles again.
        var kept = CreatePath(random, 1);
        var recorder = new PictureRecorder();
        recorder.Stroke(kept, Matrix3x2F64.Identity, new Stroke(1), Colors.Red);
        Assert.AreSame(kept, recorder.Content.Objects[0]);

        // And a copy has the same bits as without it, also of a zero with a sign.
        var zeros = new PathBuilder().MoveTo(new(-0.0, 20)).LineTo(new(40, -0.0)).LineTo(new(70, 60)).Build();
        Check(200, recorder => recorder.Stroke(ToBuilder(zeros), new Stroke(3), Colors.Red), recorder => recorder.Stroke(ToBuilder(zeros), Matrix3x2F64.Identity, new Stroke(3), Colors.Red));
    }

    [TestMethod]
    public void APathInItsOwnClip_NeedsNoClip_WhereverItsPointsAre()
    {
        // So many edges in a tile that it has the coverage of its pixels, which has no samples that could show that the edges are the same ones.
        var builder = new PathBuilder();
        for (var i = 0; i < 196; i++)
        {
            builder.AddRect(RectF64.FromSize(i % 14 * 1.1 + 0.2, i / 14 * 1.1 + 0.2, 0.5, 0.5));
        }
        var (path, same) = (builder.Build(), builder.Build());
        CollectionAssert.AreEqual(Draw(recorder => recorder.Fill(path, Colors.Red)), Draw(recorder => FillClipped(recorder, 0, 0, false, isOut: false)));
        CollectionAssert.AreEqual(new byte[Width * Height * 4], Draw(recorder => FillClipped(recorder, 0, 0, false, isOut: true)));
        for (var i = 0; i < 36; i++)
        {
            var (clipKind, fillKind, isBetween, isOut) = (i % 3, i / 3 % 3, i / 9 % 2 == 1, i >= 18);
            CollectionAssert.AreEqual(Draw(recorder => FillClipped(recorder, 0, 0, isBetween, isOut)), Draw(recorder => FillClipped(recorder, clipKind, fillKind, isBetween, isOut)), $"{i}");
        }

        void FillClipped(PictureRecorder recorder, int clipKind, int fillKind, bool isBetween, bool isOut)
        {
            using var clip = clipKind switch
            {
                0 => isOut ? recorder.ClipOut(path) : recorder.Clip(path),
                1 => isOut ? recorder.ClipOut(same) : recorder.Clip(same),
                _ => isOut ? recorder.ClipOut(builder) : recorder.Clip(builder),
            };
            if (isBetween)
            {
                recorder.Fill(new PathBuilder().AddPolygon(new(1, 1), new(1, 14), new(14, 1)), Colors.Teal);
            }
            if (fillKind == 2)
            {
                recorder.Fill(builder, Colors.Red);
            }
            else
            {
                recorder.Fill(fillKind == 0 ? path : same, Colors.Red);
            }
        }

        static byte[] Draw(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            return recorder.ToBitmap(new(Width, Height)).Pixels.ToArray();
        }
    }

    [TestMethod]
    public void AnEnormousPath_KeepsTheSmallPartOfItself()
    {
        // The square is a trillionth of the triangle that goes on from it, and has an odd number of turns together with it, wherever it is.
        var builder = new PathBuilder().MoveTo(new(2, 2));
        for (var i = 0; i < 4; i++)
        {
            builder.LineTo(new(2.5, 2)).LineTo(new(2.5, 2.5)).LineTo(new(2, 2.5)).LineTo(new(2, 2));
        }
        var path = builder.LineTo(new(9e11, 2)).LineTo(new(2, 9e11)).Close().Build();
        Check(0, recorder => recorder.Fill(path, FillRule.EvenOdd, Colors.Red), recorder => recorder.Fill(ToBuilder(path), FillRule.EvenOdd, Colors.Red));
        var recorder = new PictureRecorder();
        recorder.Fill(path, FillRule.EvenOdd, Colors.Red);
        var bitmap = recorder.ToBitmap(new(Width, Height));
        for (var x = 0; x < 6; x++)
        {
            Assert.AreEqual(x < 2 ? 0 : 255, bitmap.GetRow(2)[x * 4 + 3], $"{x}");
        }
    }

    [TestMethod]
    public void AClipByNothing_HasNoPath()
    {
        var recorder = new PictureRecorder();
        foreach (var path in new[] { GeometryPath.Empty, new PathBuilder().MoveTo(new(3, 3)).LineTo(new(9, 3)).LineTo(new(5, 3)).Build(), new PathBuilder().AddPolygon(new(0, 0), new(9, 0), new(double.NaN, 9)).Build() })
        {
            foreach (var isCopied in new[] { false, true })
            {
                using (isCopied ? recorder.Clip(ToBuilder(path)) : recorder.Clip(path))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Red);
                }
                using (isCopied ? recorder.ClipOut(ToBuilder(path)) : recorder.ClipOut(path))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Red);
                }
            }
        }
        var content = recorder.Finish().Content;
        Assert.AreEqual(6, content.Commands.Length);
        Assert.AreEqual(0, content.Objects.Length);
        foreach (ref readonly var clip in content.Clips)
        {
            Assert.IsFalse(clip.ShapeKind.IsPath());
        }
    }

    [TestMethod]
    [DataRow(0.0, 0.0, 0.0, 1.0)]
    [DataRow(1.0, 2.0, 2.0, 4.0)]
    [DataRow(double.NaN, 0.0, 0.0, 1.0)]
    [DataRow(double.PositiveInfinity, 0.0, 0.0, 1.0)]
    [DataRow(1e300, 1e300, -1e300, 1e300)]
    public void PathTransform_WithoutAnInverse_DrawsNothing(double m11, double m12, double m21, double m22)
    {
        var (recorder, path, transform) = (new PictureRecorder(), CreatePath(new(1), 1), new Matrix3x2F64(m11, m12, m21, m22, 0, 0));
        var (isInverted, points) = (transform.TryInvert(out _), path.Transform(transform));
        recorder.Stroke(path, transform, new Stroke(1), Colors.Red);
        recorder.Stroke(ToBuilder(path), transform, new Stroke(1), Colors.Red);
        Assert.IsTrue(recorder.IsEmpty || (isInverted && points.IsFinite), $"{transform}");
        Assert.IsTrue(recorder.Bounds.IsFinite);
    }

    [TestMethod]
    public void ABuilder_CanChangeAfterTheCall()
    {
        var (recorder, builder) = (new PictureRecorder(), new PathBuilder());
        var paths = Enumerable.Range(0, 20).Select(i => CreatePath(new(i), 1)).ToArray();
        foreach (var path in paths)
        {
            recorder.Fill(builder.Clear().AddPath(path), Colors.Red);
        }
        builder.Clear();
        var picture = recorder.Finish();
        recorder.Fill(builder.AddPath(paths[0], s_turned), Colors.Blue);

        // A finished picture has an object for each path, and nothing of its recorder.
        var content = picture.Content;
        Assert.IsNull(content.Paths);
        Assert.AreEqual(paths.Length, content.Commands.Length);
        for (var i = 0; i < paths.Length; i++)
        {
            Assert.AreEqual(paths[i], (GeometryPath)content.Objects[content.Commands[i].Shape], GeometryPath.ContentComparer);
        }
    }

    [TestMethod]
    public void TheSamePath_BecomesOneObject()
    {
        var (recorder, path) = (new PictureRecorder(), CreatePath(new(1), 1));
        using (recorder.Clip(ToBuilder(path)))
        {
            recorder.Fill(ToBuilder(path), Colors.Red);
            using (recorder.Layer(0.5))
            {
                recorder.Stroke(ToBuilder(path), new Stroke(2), Colors.Blue);
                recorder.Fill(path, Colors.Red);
            }
        }
        recorder.Fill(ToBuilder(CreatePath(new(2), 1)), Colors.Red);
        recorder.Fill(ToBuilder(path), Colors.Red);
        var paths = recorder.Finish().Content.Objects.ToArray().OfType<GeometryPath>().ToArray();
        Assert.HasCount(4, paths);
        Assert.AreEqual(3, paths.Count(other => GeometryPath.ContentComparer.Equals(path, other)));
    }

    [TestMethod]
    public void PathsOfALayerThatIsNotDrawn_AreForgotten()
    {
        var (recorder, paths) = (new PictureRecorder(), Enumerable.Range(0, 3).Select(i => CreatePath(new(i), 1)).ToArray());
        recorder.Fill(ToBuilder(paths[0]), Colors.Red);
        using (recorder.Layer(0))
        using (recorder.Clip(ToBuilder(paths[1])))
        {
            recorder.Fill(ToBuilder(paths[0]), Colors.Red);
            recorder.Fill(ToBuilder(paths[1]), Colors.Red);
        }
        Assert.AreEqual(1, recorder.Content.Paths!.Count);
        recorder.Fill(ToBuilder(paths[2]), Colors.Red);
        var content = recorder.Finish().Content;
        Assert.AreEqual(2, content.Commands.Length);
        Assert.AreEqual(paths[0], content.GetPath(content.Commands[0].Kind, content.Commands[0].Shape).Object, GeometryPath.ContentComparer);
        Assert.AreEqual(paths[2], content.GetPath(content.Commands[1].Kind, content.Commands[1].Shape).Object, GeometryPath.ContentComparer);
    }

    [TestMethod]
    public void AnOpenLayer_IsDrawnWithItsCopies()
    {
        var (recorder, path) = (new PictureRecorder(), CreatePath(new(1), 1));
        recorder.Fill(ToBuilder(path), Colors.Red);
        var clip = recorder.Clip(ToBuilder(path), s_turned);
        var layer = recorder.Layer(0.5);
        recorder.Fill(ToBuilder(path), Colors.Teal);
        recorder.Fill(ToBuilder(path), Colors.Blue, s_turned);
        var open = recorder.ToBitmap(new(Width, Height)).Pixels.ToArray();
        layer.Dispose();
        clip.Dispose();
        CollectionAssert.AreEqual(recorder.ToBitmap(new(Width, Height)).Pixels.ToArray(), open);
        CollectionAssert.AreEqual(recorder.Finish().ToBitmap(new(Width, Height)).Pixels.ToArray(), open);
    }

    [TestMethod]
    public void Null_Throws()
    {
        var recorder = new PictureRecorder();
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Fill((PathBuilder)null!, Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Stroke((PathBuilder)null!, new(1), Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Stroke((PathBuilder)null!, s_turned, new(1), Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Clip((PathBuilder)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.ClipOut((PathBuilder)null!));

        // Null alone means a GeometryPath, as before there were builders.
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Stroke(null!, s_turned, new(1), Colors.Red));
    }

    [TestMethod]
    public void AFrameWithNewPaths_AllocatesNothing() => NewThread.Run(() =>
    {
        var (recorder, renderer, history, builder) = (new PictureRecorder(), new BitmapRenderer { MaxThreads = 1 }, new RedrawHistory(), new PathBuilder());
        var (target, kept) = (new WritableBitmap(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear), CreatePath(new(5), 1));
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(0), () => DrawFrames(1)));

        void DrawFrames(int first)
        {
            for (var frame = first; frame < 40; frame += 2)
            {
                recorder.Clear();
                using (recorder.Clip(AddWave(frame, 10)))
                using (recorder.ClipOut(AddWave(frame, 3)))
                {
                    recorder.Fill(AddWave(frame, 30), Colors.Teal);
                    recorder.Stroke(builder, new Stroke(2), Colors.Black);
                    using (recorder.Layer(0.5))
                    {
                        recorder.Stroke(AddWave(-frame, 50), new Stroke(3) { Join = LineJoin.Round }, Colors.Red);
                        recorder.Stroke(kept, Matrix3x2F64.CreateScale(1 + frame * 0.01, 1), new Stroke(1), Colors.Blue);
                    }
                }
                history.Update(recorder, default);
                var area = history.GetArea(target.Size, 1);
                renderer.Render(target, recorder, new RenderOptions { Area = area, Background = Colors.White });
                history.EndFrame(default);
            }
        }

        PathBuilder AddWave(int frame, int height)
        {
            builder.Clear().MoveTo(new(0, Height));
            for (var x = 0; x <= Width; x += 6)
            {
                builder.LineTo(new(x, Height / 2 + height * Math.Sin((x + frame) * 0.1)));
            }
            return builder.LineTo(new(Width, Height)).Close();
        }
    });

    // Draws the same thing with objects and with copies, from the recorder and from its picture. Not one bit is different, and a comparison finds no change.
    private static void Check(int index, Action<PictureRecorder> drawObjects, Action<PictureRecorder> drawCopies)
    {
        var (objects, copies) = (new PictureRecorder(), new PictureRecorder());
        drawObjects(objects);
        drawCopies(copies);
        Assert.AreEqual(objects.Bounds, copies.Bounds, $"{index}");
        CheckContent(objects.Content, copies.Content);
        var expected = objects.ToBitmap(new(Width, Height)).Pixels.ToArray();
        CollectionAssert.AreEqual(expected, copies.ToBitmap(new(Width, Height)).Pixels.ToArray(), $"{index}");
        var picture = copies.Finish();
        CheckContent(objects.Content, picture.Content);
        CollectionAssert.AreEqual(expected, picture.ToBitmap(new(Width, Height)).Pixels.ToArray(), $"{index}");

        void CheckContent(in PictureContent first, in PictureContent second)
            => Assert.IsTrue(new PictureComparer().Compare(first, second, Matrix3x2F64.Identity).IsEmpty, $"{index}");
    }

    private static PathBuilder ToBuilder(GeometryPath path) => new PathBuilder().AddPath(path);

    // Simple shapes, polygons, curves, open contours, and paths that draw nothing.
    private static GeometryPath CreatePath(RandomNumbers random, int index)
    {
        var builder = new PathBuilder();
        var rect = new RectF64(random.Next(0, 50), random.Next(0, 40), random.Next(60, 110), random.Next(50, 80));
        switch (index % 12)
        {
            case 0:
                return builder.AddRect(rect).Build();
            case 2:
                return builder.AddRoundedRect(new(rect, random.Next(1, 20))).Build();
            case 4:
                return builder.AddEllipse(rect).Build();
            case 6:
                return builder.MoveTo(rect.TopLeft).LineTo(rect.BottomRight).Build();
            case 8:
                return builder.MoveTo(rect.TopLeft).LineTo(rect.TopRight).LineTo(rect.BottomLeft).Close().Build(); // Convex
            case 10:
                return index % 24 == 10 ? GeometryPath.Empty : builder.MoveTo(Next()).LineTo(new(double.NaN, 1)).LineTo(Next()).Build();
        }
        for (var contour = random.NextInt(3); contour >= 0; contour--)
        {
            builder.MoveTo(Next());
            for (var i = random.NextInt(8); i >= 0; i--)
            {
                _ = random.NextInt(3) switch { 0 => builder.LineTo(Next()), 1 => builder.QuadraticTo(Next(), Next()), _ => builder.CubicTo(Next(), Next(), Next()) };
            }
            _ = random.NextInt(2) == 0 ? builder.Close() : builder;
        }
        return builder.Build();

        PointF64 Next() => new(random.Next(-20, Width + 20), random.Next(-20, Height + 20));
    }

    private static Paint CreatePaint(RandomNumbers random)
        => random.NextInt(3) == 0 ? new LinearGradient(new(0, 0), new(Width, Height), Colors.Red, Colors.Blue) : Colors.Teal.WithAlpha(random.Next(0.2, 1));
}
