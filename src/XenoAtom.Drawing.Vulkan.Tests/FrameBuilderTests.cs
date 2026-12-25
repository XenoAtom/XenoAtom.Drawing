using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the lists for the shaders. No GPU is needed.</summary>
[TestClass]
public sealed class FrameBuilderTests
{
    private static readonly Rect32 s_view = new(0, 0, 500, 400);

    private static readonly GeometryPath[] s_paths = [.. Enumerable.Range(0, 60).Select(CreatePath)];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Threads_ChangeNothing(bool hasDepth)
    {
        var (cache, otherCache) = (new TileCache(new()), new TileCache(new(TileBuilder.MaxEdgesPerTile, helperCount: 4, costPerHelper: 1)));
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(otherCache));
        var random = new RandomNumbers(1);
        for (var frame = 0; frame < 100; frame++)
        {
            var picture = CreatePicture(random, frame);
            Build(builder, cache, picture, hasDepth);
            Build(otherBuilder, otherCache, picture, hasDepth);
            CheckSame(cache.NewEdges, otherCache.NewEdges);
            CheckSame(builder, otherBuilder);
            cache.OnUploaded();
            otherCache.OnUploaded();
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TilesThatAreNew_ComeInTheSameOrder(bool hasDepth)
    {
        // The second frame has all tiles, the first one puts them between the other instances.
        var cache = new TileCache(new());
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(cache));
        var random = new RandomNumbers(2);
        for (var frame = 0; frame < 50; frame++)
        {
            var picture = CreatePicture(random, frame);
            Build(builder, cache, picture, hasDepth);
            Build(otherBuilder, cache, picture, hasDepth);

            // Only the rectangles that are opaque have another order, which their depth makes right.
            builder.Solids.AsSpan().Sort((a, b) => (a.Draw, a.Place).CompareTo((b.Draw, b.Place)));
            otherBuilder.Solids.AsSpan().Sort((a, b) => (a.Draw, a.Place).CompareTo((b.Draw, b.Place)));
            CheckSame(builder, otherBuilder);
            cache.OnUploaded();
        }
    }

    [TestMethod]
    public void SmallBuffers_AreNeverTooFull()
    {
        const int size = 1 << 14;
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache, size);
        var random = new RandomNumbers(3);
        for (var frame = 0; frame < 100; frame++)
        {
            Build(builder, cache, CreatePicture(random, frame, count: random.NextInt(500)), hasDepth: frame % 2 == 0);
            Assert.IsLessThanOrEqualTo(size, builder.Instances.Count * Unsafe.SizeOf<GpuInstance>());
            Assert.IsLessThanOrEqualTo(size, builder.Solids.Count * Unsafe.SizeOf<GpuInstance>());
            Assert.IsLessThanOrEqualTo(size, builder.Draws.Count * Unsafe.SizeOf<GpuDraw>());
            Assert.IsLessThanOrEqualTo(size, builder.Clips.Count * Unsafe.SizeOf<GpuClip>());
            Assert.IsLessThanOrEqualTo(size, builder.Shapes.Count * Unsafe.SizeOf<GpuShape>());
            Assert.IsLessThanOrEqualTo(size, builder.Paints.Paints.Count * Unsafe.SizeOf<GpuPaint>());
            Assert.IsLessThanOrEqualTo(size, cache.NewEdges.Length * Unsafe.SizeOf<TileEdge>());
            cache.OnUploaded();
        }

        // What did not fit is there as soon as there is enough place.
        var recorder = new PictureRecorder();
        for (var i = 0; i < s_paths.Length; i++)
        {
            recorder.Fill(s_paths[i], Colors.White, Matrix3x2F64.CreateTranslation(0.5, 0.5));
        }
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
        cache.OnUploaded();
        var instances = 0;
        for (var i = 0; i < s_paths.Length; i++)
        {
            recorder.Clear();
            recorder.Fill(s_paths[i], Colors.White, Matrix3x2F64.CreateTranslation(0.5, 0.5));
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
            cache.OnUploaded();
            Assert.AreNotEqual(0, builder.Instances.Count);
            instances += builder.Instances.Count;
        }
        Assert.IsGreaterThan(size / Unsafe.SizeOf<GpuInstance>(), instances);
    }

    private static void Build(FrameBuilder builder, TileCache cache, Picture picture, bool hasDepth)
    {
        if (cache.BeginFrame() || cache.EdgeCount > 20_000)
        {
            cache.Compact(int.MaxValue);
        }
        builder.Build(picture.Content, Matrix3x2F64.Identity, s_view, hasDepth);
    }

    private static void CheckSame(FrameBuilder expected, FrameBuilder actual)
    {
        CheckSame<GpuInstance>(expected.Instances.AsSpan(), actual.Instances.AsSpan());
        CheckSame<GpuInstance>(expected.Solids.AsSpan(), actual.Solids.AsSpan());
        CheckSame<GpuDraw>(expected.Draws.AsSpan(), actual.Draws.AsSpan());
        CheckSame<GpuClip>(expected.Clips.AsSpan(), actual.Clips.AsSpan());
        CheckSame<GpuShape>(expected.Shapes.AsSpan(), actual.Shapes.AsSpan());
        CheckSame<GpuPaint>(expected.Paints.Paints.AsSpan(), actual.Paints.Paints.AsSpan());
    }

    private static void CheckSame<T>(ReadOnlySpan<T> expected, ReadOnlySpan<T> actual) where T : unmanaged
    {
        Assert.AreEqual(expected.Length, actual.Length);
        Assert.AreEqual(-1, FindDifference(MemoryMarshal.AsBytes(expected), MemoryMarshal.AsBytes(actual)));

        static int FindDifference(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
        {
            var same = expected.CommonPrefixLength(actual);
            return same == expected.Length ? -1 : same;
        }
    }

    // Paths that come back and new ones, between formula shapes, some of them in a clip.
    private static Picture CreatePicture(RandomNumbers random, int frame, int count = 60)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < count; i++)
        {
            Paint paint = Color.FromLinear(0.1f, 0.2f, 0.3f, random.NextInt(2) == 0 ? 1 : 0.5f);
            if (random.NextInt(3) == 0)
            {
                paint = new LinearGradient(new(0, 0), new(random.Next(10, 100), 50), Colors.Red, Colors.Blue.WithAlpha(random.NextInt(2) == 0 ? 1 : 0.3f));
            }
            var path = s_paths[random.NextInt(s_paths.Length)];
            var matrix = Matrix3x2F64.CreateScale(random.NextInt(2) == 0 ? 1 : 1 + frame * 0.01) * Matrix3x2F64.CreateTranslation(random.NextInt(400), random.NextInt(300));
            using var clip = random.NextInt(4) switch
            {
                0 => recorder.Clip(new RectF64(100, 50, 300, 250)),
                1 => recorder.Clip(new RoundedRectF64(new RectF64(100, 50, 300.5, 250), 30)),
                _ => default,
            };
            switch (random.NextInt(5))
            {
                case 0:
                    recorder.FillRoundedRect(new(new RectF64(10, 10, 80, 60), 9), paint, matrix);
                    break;
                case 1:
                    recorder.StrokeRect(new(10, 10, 80, 60), new Stroke(3) { Dashes = [10, 5] }, paint, matrix);
                    break;
                case 2:
                    recorder.Stroke(path, new Stroke(3), paint, matrix);
                    break;
                default:
                    recorder.Fill(path, paint, matrix);
                    break;
            }
        }
        return recorder.Finish();
    }

    private static GeometryPath CreatePath(int seed)
    {
        var random = new RandomNumbers(seed);
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = 0; i < 5; i++)
        {
            builder.QuadraticTo(Next(), Next());
        }
        return builder.Close().Build();

        PointF64 Next() => new(random.Next(0, 100), random.Next(0, 100));
    }
}
