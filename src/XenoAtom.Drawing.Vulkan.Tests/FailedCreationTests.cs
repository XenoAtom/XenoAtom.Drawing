using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Lets the creation of each object on the GPU fail, one after the other: there is no memory for it, or the device is lost. Nothing may be left of
/// what was created before it, and the next frame has to be right.
/// </summary>
[TestClass]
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
    }

    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARendererThatFails_LeavesNothing(bool isLost)
    {
        using var creations = new Creations(isLost);
        var count = 0;
        while (creations.Fail(count, () => new VulkanRenderer(creations.Device).Dispose()))
        {
            Assert.AreEqual("", creations.TakeAlive(), $"Creation {count}");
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
    public void AFrameThatFails_LeavesNothing_AndTheNextOneIsRight(Content content, bool isLost)
    {
        using var creations = new Creations(isLost);
        using var texture = creations.Device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled));
        creations.Device.UpdateTexture(texture, new uint[16], 0, 0, 0, 4, 4, 1, 0, 0);
        creations.TakeAlive();
        var picture = CreatePicture(content, new TextureImage(texture, BitmapAlpha.Opaque));
        var expected = Draw(static (_, _) => { });

        var count = 0;
        var hasFailed = true;
        while (hasFailed)
        {
            var actual = Draw((renderer, draw) => hasFailed = creations.Fail(count, draw));
            CollectionAssert.AreEqual(expected, actual, $"Creation {count}");
            Assert.AreEqual("", creations.TakeAlive(), $"Creation {count}");
            count++;
        }
        Assert.IsGreaterThan(5, count);
        GpuDevice.CheckMessages();

        byte[] Draw(Action<VulkanRenderer, Action> before)
        {
            using var renderer = new VulkanRenderer(creations.Device, minEdgeCapacity: 256, minAtlasCapacity: 256);
            if (content == Content.Paths)
            {
                renderer.RenderToBitmap(CreatePicture(Content.Path, null), Width, Height, s_options); // Its edges move when the next frame needs more room
            }
            before(renderer, () => renderer.RenderToBitmap(picture, Width, Height, s_options));
            return renderer.RenderToBitmap(picture, Width, Height, s_options).Pixels.ToArray();
        }
    }

    [TestMethod]
    public void ATrimThatFails_LeavesNothing_AndTheNextFrameIsRight()
    {
        using var creations = new Creations(isLost: false);
        var picture = CreatePicture(Content.Paths, null);
        var count = 0;
        var hasFailed = true;
        while (hasFailed)
        {
            using (var renderer = new VulkanRenderer(creations.Device))
            {
                var expected = renderer.RenderToBitmap(picture, Width, Height, s_options);
                hasFailed = creations.Fail(count, renderer.Trim);
                CollectionAssert.AreEqual(expected.Pixels.ToArray(), renderer.RenderToBitmap(picture, Width, Height, s_options).Pixels.ToArray(), $"Creation {count}");
            }
            Assert.AreEqual("", creations.TakeAlive(), $"Creation {count}");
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
            default:
                AddLayer(new LayerOptions { IsSeamless = true });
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

    /// <summary>A device that knows what was created, and can fail.</summary>
    private sealed class Creations : IDisposable
    {
        private readonly List<GraphicsObject> _objects = []; // Another thread creates pipelines
        private readonly bool _isLost;
        private int _countUntilFailure = -1;

        public Creations(bool isLost)
        {
            _isLost = isLost;
            Device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { OnResourceCreated = OnCreated });
            TakeAlive(); // It has some samplers of its own
        }

        public GraphicsDevice Device { get; }

        /// <summary>Does something while one creation fails.</summary>
        /// <returns>Whether there were so many creations. The error does not always get to the caller, because a picture can be drawn without an image.</returns>
        public bool Fail(int index, Action action)
        {
            lock (_objects)
            {
                _countUntilFailure = index;
            }
            try
            {
                action();
            }
            catch (GraphicsException ex) when (ex.Data.Contains(this))
            {
            }
            lock (_objects)
            {
                var hasFailed = _countUntilFailure < 0;
                _countUntilFailure = -1;
                return hasFailed;
            }
        }

        /// <summary>Forgets all objects, and gets the kinds of those that are not disposed.</summary>
        public string TakeAlive()
        {
            lock (_objects)
            {
                var alive = string.Join(", ", _objects.Where(static item => !item.IsDisposed).Select(static item => item.GetType().Name));
                _objects.Clear();
                return alive;
            }
        }

        public void Dispose() => Device.Dispose();

        private void OnCreated(GraphicsObject item)
        {
            lock (_objects)
            {
                _objects.Add(item);
                if (_countUntilFailure < 0 || _countUntilFailure-- > 0)
                {
                    return;
                }
            }
            GraphicsException exception = _isLost ? new GraphicsDeviceLostException() : new GraphicsException("There is no memory.");
            exception.Data.Add(this, null);
            throw exception;
        }
    }
}
