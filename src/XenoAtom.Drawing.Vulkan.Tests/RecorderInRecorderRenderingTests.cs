using System.Numerics;
using System.Runtime.InteropServices;
using Gallery;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws recorders into others. <c>RecorderInRecorderTests</c> has each kind of content on its own.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class RecorderInRecorderRenderingTests
{
    private const RandomSceneParts Parts = RandomSceneParts.All | RandomSceneParts.TextLooks | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops | RandomSceneParts.LayerSpaces
        | RandomSceneParts.PictureImages | RandomSceneParts.Slots;

    [TestMethod]
    public void PagesAndScenes_AreAsIfTheyWereRecordedHere()
    {
        PictureRecorder expected = new(), actual = new(), other = new();
        foreach (var (name, create) in PageList.All)
        {
            using var page = create();
            Check(recorder => page.Draw(recorder, PageDrawer.Seconds), name);
        }
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            actual.Draw(canvas.Recorder);
            PictureEquality.AssertSame(canvas.Recorder.Finish(), actual.Finish(), scene.Name);
        }
        for (var seed = 0; seed < 300; seed++)
        {
            Check(new RandomScene(seed, new(128, 96), 12, Parts).Record, $"Seed {seed}");
        }

        void Check(Action<PictureRecorder> record, string name)
        {
            // The second one is behind the data of the first one.
            for (var i = 0; i < 2; i++)
            {
                record(expected);
                record(other);
                actual.Draw(other);
                other.Clear();
            }
            PictureEquality.AssertSame(expected.Finish(), actual.Finish(), name);
        }
    }

    [TestMethod]
    public void ALayoutThatIsFilledAgain_DoesNotChangeWhatIsRecorded()
    {
        var size = new Size32(128, 96);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var builder = new TextLayoutBuilder(FontCollection.Empty, 0);
        var style = new TextStyle(new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 16));
        var options = new TextLayoutOptions { MaxWidth = 120 };
        var layout = new ReusableTextLayout();
        PictureRecorder recorder = new(), expected = new(), next = new();
        for (var i = 0; i < 40; i++)
        {
            recorder.Clear();
            expected.Clear();
            next.Clear();
            builder.Clear().Append($"Clicked {i} times, office", style);
            builder.Build(options).Draw(expected, new PointF64(4, 4));
            builder.Build(options, layout);
            layout.Draw(recorder, new PointF64(4, 4));
            builder.Clear().Append($"{i} and other glyphs", style).Build(options, layout);
            layout.Draw(next, new PointF64(4, 4));

            // The renderer keeps images of the glyphs from one frame to the next.
            var pixels = Draw(expected.Finish());
            CollectionAssert.AreEqual(pixels, DrawRecorder(recorder), $"Text {i}");
            CollectionAssert.AreNotEqual(pixels, DrawRecorder(next), $"Text {i}");
            CollectionAssert.AreEqual(pixels, Draw(recorder.Finish()), $"Text {i} as a picture");
        }

        Vector4[] Draw(Picture picture) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default(RenderOptions)));

        Vector4[] DrawRecorder(PictureRecorder source) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, source, default(RenderOptions)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMatrix_GivesThePixelsOfAPicture(bool isTurned)
    {
        var size = new Size32(128, 96);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        PictureRecorder recorder = new(), other = new();
        for (var seed = 0; seed < 120; seed++)
        {
            var random = new Random(seed);
            var transform = Matrix3x2F64.CreateTranslation(random.Next(-20, 20), random.Next(-20, 20));
            if (isTurned)
            {
                transform = Matrix3x2F64.CreateRotation(random.NextDouble() * 0.5) * Matrix3x2F64.CreateScale(0.5 + random.NextDouble()) * transform;
            }
            new RandomScene(seed, size, 12, Parts).Record(other);
            var picture = Record(() => recorder.Draw(other, transform));
            var inner = other.Finish();
            var expected = Record(() => recorder.Draw(inner, transform));
            var name = $"Seed {seed}";
            Assert.AreEqual(expected.Bounds, picture.Bounds, name);
            Assert.AreEqual(expected.OuterBounds, picture.OuterBounds, name);
            Assert.AreEqual(expected.Effects, picture.Effects, name);
            Compare(expected.ToBitmap(size).Pixels, picture.ToBitmap(size).Pixels, name + ", CPU");
            Compare(Render(expected), Render(picture), name + ", Vulkan");

            Picture Record(Action draw)
            {
                recorder.FillRect(new(0, 0, 128, 60), Colors.Orange);
                using ((seed % 5) switch
                {
                    1 => recorder.Clip(new RoundedRectF64(new(10, 10, 110, 90), 9), Matrix3x2F64.CreateRotation(0.1)),
                    2 => recorder.Layer(new LayerOptions { Opacity = 0.7, Blur = seed % 2 }, Matrix3x2F64.CreateTranslation(5, 0)),
                    3 => recorder.Space(),
                    _ => default,
                })
                {
                    recorder.FillEllipse(new(20, 20, 90, 90), Colors.Teal);
                    draw();
                    recorder.FillRect(new(60, 60, 70, 70), Colors.Black);
                }
                return recorder.Finish();
            }
        }

        void Compare(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string name)
        {
            if (isTurned)
            {
                PictureReplayTests.CompareEdges(expected, actual, name); // The order of the products of matrices can change the last bits
            }
            else
            {
                Assert.IsTrue(expected.SequenceEqual(actual), name);
            }
        }

        byte[] Render(Picture picture)
        {
            renderer.ForgetTiles();
            Vector4[] pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default(RenderOptions)));
            if (!isTurned)
            {
                return MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
            }
            var bytes = new byte[pixels.Length * 4];
            Color.ToSrgb([.. pixels.Select(static pixel => Color.FromLinear(pixel.W > 0 ? (pixel / pixel.W) with { W = pixel.W } : pixel))], MemoryMarshal.Cast<byte, ColorRgba8>(bytes));
            return bytes;
        }
    }
}
