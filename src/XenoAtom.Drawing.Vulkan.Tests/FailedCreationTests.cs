using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Lets the creation of each object on the GPU fail, one after the other: there is no memory for it, or the device is lost. Nothing may be left of
/// what was created before it, and the next frame has to be right.
/// </summary>
[TestClass]
[TestCategory("Part1")]
public sealed class FailedCreationTests
{
    private const int Width = 64;
    private const int Height = 48;

    /// <summary>What a picture needs from the GPU.</summary>
    public enum Content
    {
        Path,
        Paths,
        Images,
        Layers,
        Modes,
        Seamless,
        SmallPictureImages,
        LargePictureImage,
    }

    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARendererThatFails_LeavesNothing(bool isLost)
    {
        using var device = new TrackedDevice(isLost);
        var count = 0;
        while (device.Fail(count, () => new VulkanRenderer(device.Device).Dispose()))
        {
            Assert.AreEqual("", device.TakeAlive(), $"Creation {count}");
            count++;
        }
        Assert.IsGreaterThan(30, count);
        GpuDevice.CheckMessages();
    }

    // Each creation needs a new renderer with its pipelines, so there is a picture for each kind of object, and none with all of them.
    [TestMethod]
    [DataRow(Content.Paths, true)]
    [DataRow(Content.Images, false)]
    [DataRow(Content.Layers, false)]
    [DataRow(Content.Modes, true)]
    [DataRow(Content.Seamless, false)]
    [DataRow(Content.SmallPictureImages, false)]
    [DataRow(Content.SmallPictureImages, true)]
    [DataRow(Content.LargePictureImage, false)]
    [DataRow(Content.LargePictureImage, true)]
    public void AFrameThatFails_LeavesNothing_AndTheNextOneIsRight(Content content, bool isLost)
    {
        using var device = new TrackedDevice(isLost);
        using var texture = device.Device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled));
        device.Device.UpdateTexture(texture, new uint[16], 0, 0, 0, 4, 4, 1, 0, 0);
        device.TakeAlive();
        var picture = CreatePicture(content, new TextureImage(texture, BitmapAlpha.Opaque));
        var expected = Draw(static (_, _) => { });

        var count = 0;
        var hasFailed = true;
        while (hasFailed)
        {
            var actual = Draw((renderer, draw) => hasFailed = device.Fail(count, draw));
            CollectionAssert.AreEqual(expected, actual, $"Creation {count}");
            Assert.AreEqual("", device.TakeAlive(), $"Creation {count}");
            count++;
        }
        Assert.IsGreaterThan(5, count);
        GpuDevice.CheckMessages();

        byte[] Draw(Action<VulkanRenderer, Action> before)
        {
            using var renderer = new VulkanRenderer(device.Device, minEdgeCapacity: 256, minAtlasCapacity: 256);
            if (content == Content.Paths)
            {
                renderer.RenderToBitmap(CreatePicture(Content.Path, null), new(Width, Height), s_options); // Its edges move when the next frame needs more room
            }
            before(renderer, () => renderer.RenderToBitmap(picture, new(Width, Height), s_options));
            return renderer.RenderToBitmap(picture, new(Width, Height), s_options).Pixels.ToArray();
        }
    }

    [TestMethod]
    public void ATrimThatFails_LeavesNothing_AndTheNextFrameIsRight()
    {
        using var device = new TrackedDevice();
        var picture = CreatePicture(Content.Paths, null);
        var count = 0;
        var hasFailed = true;
        while (hasFailed)
        {
            using (var renderer = new VulkanRenderer(device.Device))
            {
                var expected = renderer.RenderToBitmap(picture, new(Width, Height), s_options);
                hasFailed = device.Fail(count, renderer.Trim);
                CollectionAssert.AreEqual(expected.Pixels.ToArray(), renderer.RenderToBitmap(picture, new(Width, Height), s_options).Pixels.ToArray(), $"Creation {count}");
            }
            Assert.AreEqual("", device.TakeAlive(), $"Creation {count}");
            count++;
        }
        Assert.AreEqual(3, count); // The buffer of the edges, the atlas, and nothing else
        GpuDevice.CheckMessages();
    }

    private static Picture CreatePicture(Content content, TextureImage? texture)
    {
        var recorder = new PictureRecorder();
        switch (content)
        {
            case Content.Path:
                recorder.Fill(CreatePath(3), Colors.Teal);
                break;
            case Content.Paths:
                recorder.Fill(CreatePath(3), Colors.Teal);
                recorder.Fill(CreatePath(199), Colors.Red);
                break;
            case Content.Images:
                recorder.DrawImage(TestImages.CreateSmooth(new Random(1), new(9, 7), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), new RectF64(5, 5, 25, 25));
                recorder.DrawImage(texture!, new RectF64(30, 5, 50, 25));
                break;
            case Content.Layers:
                AddLayer(new LayerOptions { Blur = 3 });
                recorder.DrawBackdrop(new RoundedRectF64(new(20, 10, 50, 40), 5), new Backdrop { Blur = 4 });
                break;
            case Content.Modes:
                AddLayer(new LayerOptions { BlendMode = BlendMode.Plus });
                AddLayer(new LayerOptions { BlendMode = BlendMode.Overlay });
                break;
            case Content.Seamless:
                AddLayer(new LayerOptions { IsSeamless = true });
                break;
            case Content.SmallPictureImages:
                // Two of the same picture, and one that is drawn with the commands of the frame
                var path = CreatePicture(Content.Path, null);
                recorder.DrawImage(new PictureImage(path, new(0, 0, Width, Height), new(40, 30)), new RectF64(0, 0, 30, 20));
                recorder.DrawImage(new PictureImage(path, new(0, 0, Width, Height), new(50, 40)), new RectF64(30, 0, 60, 20));
                recorder.DrawImage(new PictureImage(CreatePicture(Content.Images, texture), new(0, 0, Width, Height), new(50, 40)), new RectF64(30, 20, 60, 40));
                break;
            default:
                recorder.DrawImage(new PictureImage(CreatePicture(Content.Modes, null), new(0, 0, Width, Height), new(300, 200)), new RectF64(0, 20, 30, 40));
                break;
        }
        return recorder.Finish();

        void AddLayer(in LayerOptions options)
        {
            using var layer = recorder.Layer(options);
            recorder.FillEllipse(new(10, 10, 40, 40), Colors.Gold);
            recorder.FillEllipse(new(20, 15, 60, 40), Colors.Blue);
        }
    }

    // A star with an odd number of points, whose lines go through the middle.
    private static GeometryPath CreatePath(int points) => new PathBuilder().AddPolygon([.. Enumerable.Range(0, points).Select(i =>
    {
        var (sin, cos) = Math.SinCos(Math.PI * (points - 1) * i / points);
        return new PointF64(Width / 2 + 30 * cos, Height / 2 + 22 * sin);
    })]).Build();
}
