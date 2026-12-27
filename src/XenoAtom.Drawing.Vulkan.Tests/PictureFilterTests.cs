using System.Diagnostics;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A picture that a step of a filter draws, against the same picture in the layer.</summary>
[TestClass]
public sealed class PictureFilterTests
{
    private const int Width = 128;
    private const int Height = 96;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_region = new(20, 12, 100, 80);

    private const RandomSceneParts Parts = RandomSceneParts.All | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops;

    /// <summary>The steps after it cannot know where their input comes from. So all of them give the same pixels.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void APictureOfAStep_LooksLikeTheContentOfTheLayer(PainterKind kind, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Func<LayerFilter, LayerFilter>[] filters =
        [
            static input => new CropFilter(s_region) { Input = input },
            static input => new OffsetFilter(new(9, -5)) { Input = input },
            static input => new OffsetFilter(new(-3.25, 4.5)) { Input = input, Region = s_region },
            static input => new BlurFilter(4) { Input = input },
            static input => new BlurFilter(5) { Input = new CropFilter(s_region) { Input = input }, Edges = ImageTile.Mirror },
            static input => new DropShadowFilter(new(6, 5), 3, Colors.Black) { Input = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(0.8f)) { Input = input } },
            static input => new MergeFilter(input, new OffsetFilter(new(20, 10)) { Input = input }),
            static input => new BlendFilter(BlendMode.Multiply, new FloodFilter(Colors.Gold) { Region = s_region }) { Input = input },
            static input => new TileFilter { Input = new CropFilter(new RectF64(30, 20, 70, 50)) { Input = input } },
        ];
        Matrix3x2F64[] transforms = [Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1.5), Matrix3x2F64.CreateRotation(0.1)];
        for (var i = 0; i < 4 * filters.Length; i++)
        {
            var (picture, filter) = (CreateScene(i), filters[i % filters.Length]);
            var options = new RenderOptions { Background = Colors.SeaGreen, BlendSpace = space, Transform = transforms[i % transforms.Length] };
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter(LayerFilter.Source) });
                recorder.Draw(picture);
            }, options);
            var result = painter.Result;
            var actual = painter.Draw(recorder => recorder.Layer(new LayerOptions { Filter = filter(new PictureFilter(picture)) }).Dispose(), options);
            Check(expected, actual, $"Scene {i}, {filter(LayerFilter.Source)}");
            Assert.AreEqual(result, painter.Result, $"Scene {i}");
        }
    }

    /// <summary>Behind an element, it is the picture itself, which ends at the area. What is below stays.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APictureInABackdrop_EndsAtItsArea(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        for (var i = 0; i < 12; i++)
        {
            var picture = CreateScene(i);
            var options = new RenderOptions { Background = Colors.SeaGreen };
            var expected = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(s_region);
                using var layer = recorder.Layer(new LayerOptions { IsCutOnce = true });
                recorder.Draw(picture);
            }, options);
            var backdrop = new LayerOptions { BackdropFilter = new MergeFilter(LayerFilter.Source, new PictureFilter(picture)), BackdropArea = s_region };
            Check(expected, painter.Draw(recorder => recorder.Layer(backdrop).Dispose(), options), $"Scene {i}");
            Check(expected, painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(backdrop with { Filter = new OffsetFilter(new(0, 0)), IsCutOnce = true });
                recorder.FillRect(new(-10, -10, -5, -5), Colors.Red);
            }, options), $"Scene {i}, with a filter");
        }
    }

    /// <summary>A backdrop in the picture mixes pixels that the region of a step then cuts from the result.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void ABackdropInThePicture_SeesBeyondARegion(PainterKind kind, bool isBackdrop)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (all, recorder) = (new RectF64(0, 0, Width, Height), new PictureRecorder());
        for (var i = 0; i < Width; i += 8)
        {
            recorder.FillRect(new(i, 0, i + 4, Height), Colors.Red);
        }
        recorder.FillRect(new(0, 0, Width, s_region.Top), Colors.Blue);
        recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(5), BackdropArea = all }).Dispose();
        var picture = recorder.Finish();
        var options = new RenderOptions { Background = Colors.SeaGreen };
        var expected = Draw(new PictureFilter(picture), default);
        foreach (var filter in (LayerFilter[])[new PictureFilter(picture) { Region = s_region }, new CropFilter(s_region) { Input = new OffsetFilter(new(0, 0)) { Input = new PictureFilter(picture) } }])
        {
            CheckRegion(Draw(filter, default), $"{filter}");
            CheckRegion(Draw(filter, new Rect32(30, 14, 50, 40)), $"{filter}, a part");
        }

        Vector4[] Draw(LayerFilter filter, Rect32 area)
        {
            recorder.Clear();
            recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = all } : new LayerOptions { Filter = filter }).Dispose();
            return area.IsEmpty ? painter.Draw(recorder, options) : painter.DrawOver(recorder, options with { Area = new(area) });
        }

        void CheckRegion(Vector4[] actual, string message)
        {
            for (var y = (int)s_region.Top; y < (int)s_region.Bottom; y++)
            {
                var row = new Range(y * Width + (int)s_region.Left, y * Width + (int)s_region.Right);
                Check(expected[row], actual[row], $"{message}, row {y}", tolerance: 1f / 512);
            }
        }
    }

    /// <summary>A part of a frame must not depend on what is beside it, also if the picture has a backdrop that reads that.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APartOfAFrame_HasTheSamePixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (random, recorder) = (new RandomNumbers(7), new PictureRecorder());
        for (var i = 0; i < 40; i++)
        {
            var steps = new PictureFilter(CreateScene(i));
            LayerFilter filter = (i % 4) switch
            {
                0 => steps,
                1 => new BlurFilter(4) { Input = new CropFilter(s_region) { Input = steps } },
                2 => new MergeFilter(new OffsetFilter(new(-20, 11)) { Input = steps }, LayerFilter.Source),
                _ => new DropShadowFilter(new(7, 8), 2, Colors.Black) { Input = steps },
            };
            recorder.Clear();
            using (recorder.Layer(i % 3 == 0 ? new LayerOptions { BackdropFilter = filter, BackdropArea = s_region } : new LayerOptions { Filter = filter }))
            {
                recorder.FillEllipse(new(50, 30, 90, 60), Colors.Orange);
            }
            var options = new RenderOptions { Background = Colors.SeaGreen, Transform = i % 5 == 4 ? Matrix3x2F64.CreateRotation(0.1) : Matrix3x2F64.Identity };
            var expected = painter.Draw(recorder, options);
            for (var j = 0; j < 6; j++)
            {
                var area = Rect32.FromSize((int)random.Next(0, Width - 8), (int)random.Next(0, Height - 8), (int)random.Next(1, 60), (int)random.Next(1, 50));

                // A blurred content adds up its numbers from another pixel, so the last bit of a page can differ
                Check(expected, painter.DrawOver(recorder, options with { Area = new(area) }), $"Scene {i}, {area}, {filter}", tolerance: 1f / 1024);
            }
        }
    }

    /// <summary>Each picture draws the one before it ten times. A frame ends all the same, and says that something is missing.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PicturesInEachOther_AreCounted(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 60, 60), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 12; i++)
        {
            var step = picture;
            recorder.Layer(new LayerOptions { Filter = new MergeFilter([.. Enumerable.Range(0, 10).Select(index => new OffsetFilter(new(index, 0)) { Input = new PictureFilter(step) })]) }).Dispose();
            picture = recorder.Finish();
        }
        var watch = Stopwatch.StartNew();
        recorder.Draw(picture);
        painter.Draw(recorder);
        Assert.AreNotEqual(RenderLimitKinds.None, painter.Result.OmittedBy);
        Assert.IsLessThan(20, watch.Elapsed.TotalSeconds);
    }

    /// <summary>The pages and the lists for its picture are the ones of the last frame.</summary>
    [TestMethod]
    public void SteadyFrames_AllocateNothing()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer { MaxThreads = 1 };
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(10, 10, 60, 60), Colors.Red);
        recorder.FillRect(new(40, 30, 90, 70), Colors.Blue.WithAlpha(0.5f));
        var blur = new BlurFilter(3) { Input = new PictureFilter(recorder.Finish()) };
        var options = new LayerOptions { Filter = new BlendFilter(BlendMode.DestinationIn, LayerFilter.Source) { Input = blur }, BackdropFilter = new MergeFilter(LayerFilter.Source, blur), BackdropArea = s_region };
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));
        GpuDevice.CheckMessages();

        void DrawFrames()
        {
            for (var frame = 0; frame < 30; frame++)
            {
                recorder.Clear();
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
                using (recorder.Layer(options, [new(blur, 3 + frame % 5)]))
                {
                    recorder.FillRect(new(frame, 0, 100, 80), Colors.Gold);
                }
                target.Commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(target.Commands, target.Framebuffer, recorder, default);
                target.Commands.End();
                GpuTarget.Device.Submit(target.Commands).Wait();
                bitmapRenderer.Render(bitmap, recorder, default);
            }
        }
    }

    private static Picture CreateScene(int seed)
    {
        var recorder = new PictureRecorder();
        for (; ; seed += 1000)
        {
            new RandomScene(seed, s_size, 8, Parts).Record(recorder);
            var picture = recorder.Finish();
            if (!picture.Bounds.IsEmpty)
            {
                return picture;
            }
        }
    }

    private static void Check(Vector4[] expected, Vector4[] actual, string message, float tolerance = 0.002f)
    {
        var worst = Enumerable.Range(0, expected.Length).MaxBy(i => Vector4.Distance(expected[i], actual[i]));
        Assert.IsLessThan(tolerance, Vector4.Distance(expected[worst], actual[worst]), $"{message}, pixel {worst % Width}, {worst / Width}: {actual[worst]} instead of {expected[worst]}");
    }
}
