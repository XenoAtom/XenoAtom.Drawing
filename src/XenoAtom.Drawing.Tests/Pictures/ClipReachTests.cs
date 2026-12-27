using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class ClipReachTests
{
    [TestMethod]
    public void Transform_IsAroundEachPixelThatTouchesAShapeAndItsClip()
    {
        // A shape and its clip are rectangles in a picture, which is in up to two others. Only the last one knows the size of a pixel.
        var random = new RandomNumbers(5);
        int count = 0, outside = 0;
        for (var i = 0; i < 20_000; i++)
        {
            RectF64 shape = Next(random), clip = Next(random), common = RectF64.Intersect(shape, clip);
            Matrix3x2F64 first = NextMatrix(random), second = i % 2 == 0 ? Matrix3x2F64.Identity : NextMatrix(random), last = NextMatrix(random);
            if (common.IsEmpty)
            {
                continue;
            }
            var bounds = second.TransformBounds(first.TransformBounds(common));
            var pixels = last.TransformBounds(ClipReach.OfClip.Transform(first).Transform(second).AddTo(bounds, last));
            var matrix = first * second * last;
            Assert.IsTrue(matrix.TryInvert(out var inverse));
            if (first.IsAxisAligned && second.IsAxisAligned && last.IsAxisAligned)
            {
                pixels = pixels.Inflate(0.7072); // Here the pixels that the bounds touch are enough, so their middle can be outside
            }

            // Middles of pixels that are half of a diagonal away from a corner of each side of both.
            foreach (var (one, other) in (ReadOnlySpan<(RectF64, RectF64)>)[(shape, clip), (clip, shape)])
            {
                for (var corner = 0; corner < 4; corner++)
                {
                    var point = matrix.Transform(new PointF64(corner % 2 == 0 ? one.Left : one.Right, corner < 2 ? one.Top : one.Bottom));
                    var (y, x) = Math.SinCos(random.Next(0, Math.Tau));
                    var middle = new PointF64(point.X + x * 0.7071, point.Y + y * 0.7071);
                    if (Touches(other, middle))
                    {
                        count++;
                        outside += last.TransformBounds(bounds).Contains(middle) ? 0 : 1;
                        Assert.IsTrue(pixels.Contains(middle), $"{i}: {middle} is not in {pixels}, with the bounds {last.TransformBounds(bounds)}");
                    }
                }
            }

            // Whether a circle in pixels touches the rectangle: some of its points are in there.
            bool Touches(RectF64 rect, PointF64 middle)
            {
                for (var j = 0; j < 64; j++)
                {
                    var (y, x) = Math.SinCos(j * Math.Tau / 64);
                    if (rect.Contains(inverse.Transform(new PointF64(middle.X + x * 0.7071, middle.Y + y * 0.7071))))
                    {
                        return true;
                    }
                }
                return false;
            }
        }
        Assert.IsGreaterThan(5000, count);
        Assert.IsGreaterThan(500, outside, "The bounds alone would be enough");

        static RectF64 Next(RandomNumbers random)
        {
            double left = random.Next(-9, 5), top = random.Next(-9, 5);
            return new(left, top, left + random.Next(0.1, 8), top + random.Next(0.1, 8));
        }

        static Matrix3x2F64 NextMatrix(RandomNumbers random)
            => new Matrix3x2F64(1, 0, random.NextInt(3) switch { 0 => 0, 1 => random.Next(-2, 2), _ => random.Next(-40, 40) }, 1, 0, 0)
                * Matrix3x2F64.CreateScale(Math.Pow(10, random.Next(-3, 3))) * Matrix3x2F64.CreateRotation(random.NextInt(3) * random.Next(0, Math.PI));
    }

    [TestMethod]
    public void WithoutAClipOrATurnedEdge_TheBoundsStay()
    {
        var bounds = new RectF64(1, 2, 3, 4);
        var turn = Matrix3x2F64.CreateRotation(1);
        var turnAndScale = new Matrix3x2F64(0, 3, -0.5, 0, 7, 8);
        Assert.AreEqual(bounds, default(ClipReach).Transform(turn).AddTo(bounds, turn));
        Assert.AreEqual(bounds, ClipReach.OfClip.Transform(turnAndScale).AddTo(bounds, turnAndScale));
        Assert.AreEqual(bounds, ClipReach.Union(default, ClipReach.OfClip).AddTo(bounds, Matrix3x2F64.Identity));
        Assert.AreNotEqual(bounds, ClipReach.OfClip.AddTo(bounds, turn));
        Assert.AreNotEqual(bounds, ClipReach.OfClip.Transform(turn).AddTo(bounds, Matrix3x2F64.Identity));
        Assert.AreEqual(default, ClipReach.OfClip.AddTo(default, turn));
    }

    [TestMethod]
    public void ExtremeMatrices_KeepFiniteBounds()
    {
        var bounds = new RectF64(1, 2, 3, 4);
        foreach (var matrix in (ReadOnlySpan<Matrix3x2F64>)
            [new(1, 1, 1, 1, 0, 0), new(3.5e-309, 3.5e-309, -3.5e-309, 3.5e-309, 0, 0), new(1, 0, 1e300, 1, 0, 0), new(double.NaN, 1, 1, 0, 0, 0), new(0, 0, 0, 0, 0, 0)])
        {
            Assert.IsTrue(ClipReach.OfClip.AddTo(bounds, matrix) is { IsFinite: true } result && result.Contains(bounds), $"{matrix}");
            Assert.IsTrue(ClipReach.OfClip.Transform(matrix).AddTo(bounds, Matrix3x2F64.CreateRotation(1)) is { IsFinite: true } nested && nested.Contains(bounds), $"{matrix}, in another picture");
        }
    }

    [TestMethod]
    public void APicture_HasTheReachOfItsClips()
    {
        var recorder = new PictureRecorder();
        Assert.AreEqual(default, Record(r => r.FillRect(new(0, 0, 9, 9), Colors.Red)).ClipReach);
        var clipped = Record(Clipped);
        Assert.AreEqual(ClipReach.OfClip, clipped.ClipReach);
        Assert.AreEqual(ClipReach.OfClip, Record(r => r.Draw(clipped, Matrix3x2F64.CreateScale(3, 5))).ClipReach);

        var turn = Matrix3x2F64.CreateRotation(Math.PI / 4);
        AssertAreNear(new(1, 1, 1, 1), Record(r => r.Draw(clipped, turn)).ClipReach);

        // A layer, one that gives its opacity to its only shape, and one in a group
        AssertAreNear(new(1, 1, 1, 1), Record(r => InLayer(r, 1)).ClipReach);
        AssertAreNear(new(1, 1, 1, 1), Record(r => InLayer(r, 0.5)).ClipReach);
        AssertAreNear(new(1, 1, 1, 1), Record(r =>
        {
            using var group = r.Layer(0.5);
            r.FillRect(new(50, 0, 60, 9), Colors.Red);
            InLayer(r, 1);
        }).ClipReach);

        // The next picture starts again, and an open layer counts
        Assert.AreEqual(default, Record(r => r.FillRect(new(0, 0, 9, 9), Colors.Red)).ClipReach);

        void InLayer(PictureRecorder r, double opacity)
        {
            using var layer = r.Layer(new LayerOptions { Opacity = opacity }, turn);
            Clipped(r);
        }

        Picture Record(Action<PictureRecorder> draw)
        {
            draw(recorder);
            return recorder.Finish();
        }

        static void Clipped(PictureRecorder r)
        {
            using var clip = r.Clip(new RectF64(1, 1, 5, 5));
            r.FillRect(new(0, 0, 9, 9), Colors.Red);
        }

        static void AssertAreNear(ClipReach expected, ClipReach actual)
        {
            Assert.AreEqual(expected.XX, actual.XX, 1e-5f);
            Assert.AreEqual(expected.XY, actual.XY, 1e-5f);
            Assert.AreEqual(expected.YX, actual.YX, 1e-5f);
            Assert.AreEqual(expected.YY, actual.YY, 1e-5f);
        }
    }

    /// <summary>From some size on, a renderer halves a whole filter and reads farther. The room beside a clip counts for this size.</summary>
    [TestMethod]
    public void AFilterOfALayer_HasTheReachForItsContentInPixels()
    {
        var turn = Matrix3x2F64.CreateRotation(Math.PI / 4);
        var filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = new BlurFilter(31) };
        var (recorder, count) = (new PictureRecorder(), 0);
        for (var size = 850.0; size < 1025; size += 0.25) // The blur needs room too
        {
            using (recorder.Layer(new LayerOptions { Filter = filter }))
            using (recorder.Clip(new RectF64(0, 0, size, size)))
            {
                recorder.FillRect(new(-10, -10, 2000, 2000), Colors.Red);
            }
            var content = recorder.Finish().Content;
            ref readonly var layer = ref content.GetLayer(content.Commands[0]);
            var pixels = layer.GetContentInPixels(turn);
            var expected = GetReach(pixels);
            Assert.IsGreaterThan(turn.TransformBounds(layer.Bounds).Width + 2, pixels.Width);
            Assert.AreEqual(expected, content.GetReach(layer, turn));
            count += GetReach(turn.TransformBounds(layer.Bounds)) == expected ? 0 : 1;
        }
        Assert.IsGreaterThan(3, count);

        // The blur is as large in all directions, so a turn changes nothing of it
        Size32 GetReach(RectF64 pixels) => FilterPlan.GetReach(filter.Graph, filter.Graph.Numbers, Matrix3x2F64.Identity, pixels, default, PictureEffects.None);
    }
}
