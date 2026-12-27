using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests clips by several shapes.</summary>
[TestClass]
public sealed class ClipShapeTests
{
    private const int Width = 120;
    private const int Height = 90;

    private static readonly GeometryPath s_triangle = new PathBuilder().AddPolygon(new(10, 10), new(70, 20), new(30, 70)).Build();
    private static readonly GeometryPath s_star = new PathBuilder().AddPolygon(new(60, 5), new(80, 80), new(20, 30), new(100, 30), new(40, 80)).Build();
    private static readonly GeometryPath s_box = new PathBuilder().AddRect(new(50, 40, 110, 75)).Build();

    [TestMethod]
    public void SeveralShapes_AreOneClip()
    {
        var matrix = Matrix3x2F64.CreateScale(0.5);
        var recorder = new PictureRecorder();
        using (recorder.Clip([new(s_triangle), new(s_star) { FillRule = FillRule.EvenOdd, Transform = matrix }, new(new PathBuilder().AddPath(s_box))], Matrix3x2F64.CreateTranslation(3, 4)))
        {
            recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
        }
        Check(recorder.Content, PictureCommandKind.PathCopy);
        Assert.AreEqual((new RectF64(13, 6.5, 113, 79), recorder.Bounds), (recorder.Content.Clips[0].Bounds, recorder.Content.Clips[0].Bounds));

        // A picture has an object for each path.
        Check(recorder.Finish().Content, PictureCommandKind.Path);

        void Check(in PictureContent content, PictureCommandKind kindOfBuilder)
        {
            Assert.AreEqual(1, content.Clips.Length);
            ref readonly var clip = ref content.Clips[0];
            Assert.AreEqual((PictureClipKind.Inside, PictureCommandKind.Paths, FillRule.NonZero, 0), (clip.Kind, clip.ShapeKind, clip.FillRule, clip.Transform));
            Assert.AreEqual(3, content.GetPathCount(clip));
            Assert.AreEqual((int)kindOfBuilder, content.Numbers[clip.Shape + 10]);
            GeometryPath[] paths = [s_triangle, s_star, s_box];
            for (var i = 0; i < 3; i++)
            {
                var (path, fillRule, transform) = content.GetPath(clip.Shape, i);
                CollectionAssert.AreEqual(paths[i].Points.ToArray(), path.Points.ToArray());
                Assert.AreEqual((i == 1 ? FillRule.EvenOdd : FillRule.NonZero, (i == 1 ? matrix : Matrix3x2F64.Identity) * Matrix3x2F64.CreateTranslation(3, 4)), (fillRule, transform));
            }
        }
    }

    [TestMethod]
    public void OneShapeThatCovers_IsAnOrdinaryClip()
    {
        // The others are outside of the clip around them, have no area, or a matrix that makes a line of everything.
        ClipShape[] others =
        [
            new(GeometryPath.Empty), new(new PathBuilder()), new(s_triangle) { Transform = Matrix3x2F64.CreateScale(0, 1) }, new(s_triangle) { Transform = default },
            new(s_triangle) { Transform = Matrix3x2F64.CreateTranslation(double.NaN, 0) }, new(s_triangle) { Transform = Matrix3x2F64.CreateScale(double.PositiveInfinity) },
            new(s_box) { Transform = Matrix3x2F64.CreateTranslation(500, 0) }, new(new PathBuilder().MoveTo(new(double.NaN, 0)).LineTo(new(9, 9)).LineTo(new(9, 0))),
        ];
        var expected = Record(recorder => recorder.Clip(s_star, FillRule.EvenOdd, Matrix3x2F64.CreateScale(0.5)));
        for (var place = 0; place <= others.Length; place++)
        {
            foreach (var single in new ClipShape[] { new(s_star), new(new PathBuilder().AddPath(s_star)) })
            {
                ClipShape[] shapes = [.. others[..place], single with { FillRule = FillRule.EvenOdd, Transform = Matrix3x2F64.CreateScale(0.5) }, .. others[place..]];
                var actual = Record(recorder => recorder.Clip(shapes));
                Assert.IsTrue(actual.Content.Clips[1].ShapeKind.IsPath());
                Assert.IsTrue(new PictureComparer().Compare(expected.Content, actual.Content, Matrix3x2F64.Identity).IsEmpty);
                Assert.AreEqual((expected.Content.Numbers.Length, expected.Content.Transforms.Length), (actual.Content.Numbers.Length, actual.Content.Transforms.Length));
            }
        }

        // A simple one is a formula, and not a path.
        Assert.AreEqual(PictureCommandKind.Rect, Record(recorder => recorder.Clip([new(s_box)])).Content.Clips[1].ShapeKind);

        // Without any, nothing can be seen.
        foreach (var shapes in new[] { [], others })
        {
            Assert.IsTrue(Record(recorder => recorder.Clip(shapes)).IsEmpty);
        }

        static PictureRecorder Record(Func<PictureRecorder, RecordingScope> clip)
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(new RectF64(0, 0, Width, Height)))
            using (clip(recorder))
            {
                recorder.FillRect(new(0, 0, 1000, 1000), Colors.Teal);
            }
            return recorder;
        }
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        var recorder = new PictureRecorder();
        Assert.ThrowsExactly<ArgumentException>(() => recorder.Clip([new(s_star), default]));
        Assert.ThrowsExactly<ArgumentException>(() => recorder.Clip([default], Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClipShape(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClipShape((PathBuilder)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Clip(null!)); // Null alone means a GeometryPath
        recorder.FillRect(new(0, 0, 9, 9), Colors.Red);
        Assert.AreEqual((0, 0), (recorder.Content.Clips.Length, recorder.Content.Commands[0].Clip));
    }

    [TestMethod]
    public void Shapes_AreEqualWithAllTheirValues()
    {
        var builder = new PathBuilder();
        ClipShape[] shapes = [new(s_star), new(s_box), new(builder), new(new PathBuilder()), new(s_star) { FillRule = FillRule.EvenOdd }, new(s_star) { Transform = Matrix3x2F64.CreateScale(2) }, default];
        ClipShape[] same = [new(s_star), new(s_box), new(builder), shapes[3], new(s_star) { FillRule = FillRule.EvenOdd }, new(s_star) { Transform = Matrix3x2F64.CreateScale(2) }, default];
        for (var i = 0; i < shapes.Length; i++)
        {
            for (var j = 0; j < shapes.Length; j++)
            {
                Assert.AreEqual(i == j, shapes[i] == same[j]);
                Assert.AreEqual(i != j, shapes[i] != same[j]);
                Assert.AreEqual(i == j, shapes[i].Equals((object)same[j]));
            }
            Assert.AreEqual(shapes[i].GetHashCode(), same[i].GetHashCode());
        }
        Assert.IsTrue(new ClipShape(s_star).Transform.IsIdentity);
        Assert.IsFalse(shapes[0].Equals("no shape"));
    }

    [TestMethod]
    public void ACopy_StaysWhenItsBuilderChanges()
    {
        var (recorder, builder) = (new PictureRecorder(), new PathBuilder().AddPath(s_star));
        var scope = recorder.Clip([new(builder), new(s_triangle)]);
        builder.Clear();
        recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
        scope.Dispose();
        var expected = Draw(new(s_star), new(s_triangle)).ToBitmap(new(Width, Height)).Pixels.ToArray();
        CollectionAssert.AreEqual(expected, recorder.ToBitmap(new(Width, Height)).Pixels.ToArray());
        CollectionAssert.AreEqual(expected, recorder.Finish().ToBitmap(new(Width, Height)).Pixels.ToArray());
    }

    [TestMethod]
    public void Clips_StayInLayers()
    {
        // In a layer that is drawn, in one that needs no layer, in one that is forgotten, and in one that is still open
        foreach (var opacity in new[] { 0.5, 1.0, 0.0 })
        {
            var recorder = new PictureRecorder();
            var outer = recorder.Clip([new(s_box), new(new PathBuilder().AddPath(s_star))]);
            var layer = recorder.Layer(opacity);
            var inner = recorder.Clip([new(new PathBuilder().AddPath(s_triangle)), new(s_star)]);
            recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
            recorder.FillRect(new(0, 0, 60, Height), Colors.Red);
            var open = recorder.ToBitmap(new(Width, Height)).Pixels.ToArray();
            inner.Dispose();
            layer.Dispose();
            outer.Dispose();
            CollectionAssert.AreEqual(open, recorder.ToBitmap(new(Width, Height)).Pixels.ToArray());
            CollectionAssert.AreEqual(open, recorder.Finish().ToBitmap(new(Width, Height)).Pixels.ToArray());
            Assert.AreEqual(opacity > 0, open.Any(static value => value != 0));
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void AShapeThatIsAloneInItsLayer_TakesItsClipAlong(int outerShapes)
    {
        // It needs no layer. So the matrix of the layer becomes a part of the one of each shape of the clip.
        var (matrix, moved) = (new Matrix3x2F64(0, 0.5, -0.5, 0, 100, 5), Matrix3x2F64.CreateTranslation(3, 4)); // Their products are exact
        PictureRecorder expected = new(), actual = new();
        using (ClipOutside(expected))
        using (expected.Clip(GetShapes(), moved * matrix))
        {
            expected.FillRect(new(0, 0, Width, Height), Colors.Teal.WithAlpha(0.5), matrix);
        }
        using (ClipOutside(actual))
        using (actual.Layer(new LayerOptions { Opacity = 0.5 }, matrix))
        using (actual.Clip(GetShapes(), moved))
        {
            actual.FillRect(new(0, 0, Width, Height), Colors.Teal);
            CheckPixels(); // While the layer is open, a copy of it ends
        }
        CheckPixels();
        Assert.AreEqual(PictureCommandKind.Rect, actual.Content.Commands[0].Kind);
        Assert.IsTrue(new PictureComparer().Compare(expected.Content, actual.Content, Matrix3x2F64.Identity).IsEmpty);

        void CheckPixels()
        {
            var pixels = actual.ToBitmap(new(Width, Height)).Pixels;
            Assert.IsTrue(expected.ToBitmap(new(Width, Height)).Pixels.SequenceEqual(pixels));
            Assert.IsTrue(pixels.ContainsAnyExcept((byte)0));
        }

        // The clip around the layer stays where it is.
        RecordingScope ClipOutside(PictureRecorder recorder) => outerShapes switch
        {
            0 => default,
            1 => recorder.Clip(s_star, matrix),
            _ => recorder.Clip([new(s_star) { Transform = matrix }, new(new PathBuilder().AddPath(s_triangle))], moved),
        };

        static ClipShape[] GetShapes() => [new(s_triangle) { Transform = Matrix3x2F64.CreateScale(1.5) }, new(s_star), new(new PathBuilder().AddPath(s_box)) { FillRule = FillRule.EvenOdd }];
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShapesWhoseBoundsOverflow_CoverNothing(bool sharp)
    {
        var path = new PathBuilder().AddRect(new(0, 0, 1e308, 8)).Build();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 10), Colors.Teal);
        using (recorder.Clip(new RectF64(0, 0, 8, 8)))
        using (recorder.Clip([new(path), new(path)]))
        {
            recorder.FillRect(new(0, 0, 8, 8), Colors.Red);
        }
        var batch = new TileBatch();
        var view = new Rect32(0, 0, 16, 16);
        // An unrelated shape of the batch must not become the clip.
        batch.Add(recorder.Content, recorder.Content.Commands[0], Matrix3x2F64.Identity, view);
        var index = batch.Add(recorder.Content, recorder.Content.Clips[^1], Matrix3x2F64.CreateScale(2), view);
        if (sharp)
        {
            batch.MakeSharp(index);
        }
        batch.Run();
        var result = batch.GetResult(index);
        Assert.AreEqual((0, 0), (result.Tiles.Length, result.Spans.Length));
    }

    [TestMethod]
    public void ManyParts_CountAgainstTheLimitOfComparison()
    {
        // The inner clip changes from one command to the next, so the two recorders compare the outer clip each time.
        var shapes = Enumerable.Repeat(new ClipShape(s_triangle), 4096).ToArray();
        Assert.IsTrue(new PictureComparer().Compare(Record(2).Content, Record(2).Content, Matrix3x2F64.Identity).IsEmpty);
        Assert.IsFalse(new PictureComparer().Compare(Record(300).Content, Record(300).Content, Matrix3x2F64.Identity).IsEmpty);

        PictureRecorder Record(int count)
        {
            var recorder = new PictureRecorder();
            using var outer = recorder.Clip(shapes);
            for (var i = 0; i < count; i++)
            {
                using var inner = recorder.Clip(new RectF64(15, 15, 40 + i % 8, 60));
                recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
            }
            return recorder;
        }
    }

    [TestMethod]
    public void AChange_IsFound()
    {
        var first = Draw(new(s_star), new(s_triangle));
        Assert.IsTrue(IsSame(Draw(new(s_star), new(s_triangle))));
        Assert.IsTrue(IsSame(Draw(new(new PathBuilder().AddPath(s_star)), new(s_triangle))));
        Assert.IsTrue(IsSame(Draw(new(new PathBuilder().AddPath(s_star)), new(s_triangle)).Finish()));
        Assert.IsFalse(IsSame(Draw(new(s_star), new(s_box))));
        Assert.IsFalse(IsSame(Draw(new(s_star), new(s_triangle), new(s_box))));
        Assert.IsFalse(IsSame(Draw(new(s_star) { FillRule = FillRule.EvenOdd }, new(s_triangle))));
        Assert.IsFalse(IsSame(Draw(new(s_star), new(s_triangle) { FillRule = FillRule.EvenOdd })));
        Assert.IsFalse(IsSame(Draw(new(s_star), new(s_triangle) { Transform = Matrix3x2F64.CreateTranslation(1, 0) })));
        Assert.IsFalse(IsSame(Draw(new ClipShape(s_star))));

        bool IsSame(object other)
            => new PictureComparer().Compare(first.Content, other is Picture picture ? picture.Content : ((PictureRecorder)other).Content, Matrix3x2F64.Identity).IsEmpty;
    }

    [TestMethod]
    public void AFrameWithNewShapes_AllocatesNothing() => NewThread.Run(() =>
    {
        var (recorder, renderer, history, builder, other) = (new PictureRecorder(), new BitmapRenderer { MaxThreads = 1 }, new RedrawHistory(), new PathBuilder(), new PathBuilder());
        var target = new WritableBitmap(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(0), () => DrawFrames(1)));

        void DrawFrames(int first)
        {
            for (var frame = first; frame < 40; frame += 2)
            {
                recorder.Clear();
                builder.Clear().AddPath(s_star, Matrix3x2F64.CreateRotation(frame * 0.05, new(60, 45)));
                other.Clear().AddPath(s_triangle, Matrix3x2F64.CreateTranslation(frame * 0.7, 0));
                using (recorder.Clip([new(builder), new(other), new(s_box)]))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
                }
                history.Update(recorder, default);
                renderer.Render(target, recorder, new RenderOptions { Area = history.GetArea(target.Size, 1), Background = Colors.White });
                history.EndFrame(default);
            }
        }
    });

    [TestMethod]
    public void ClipShape_ExposesBuilderOrPath()
    {
        var builder = new PathBuilder().AddRect(new(1, 2, 10, 20));
        var fromBuilder = new ClipShape(builder);
        Assert.AreSame(builder, fromBuilder.Builder);
        Assert.IsNull(fromBuilder.Path);

        var path = builder.Build();
        var fromPath = new ClipShape(path);
        Assert.AreSame(path, fromPath.Path);
        Assert.IsNull(fromPath.Builder);

        Assert.IsNull(default(ClipShape).Builder);
        Assert.IsNull(default(ClipShape).Path);
    }

    private static PictureRecorder Draw(params ClipShape[] shapes)
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(shapes))
        {
            recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
        }
        return recorder;
    }
}
