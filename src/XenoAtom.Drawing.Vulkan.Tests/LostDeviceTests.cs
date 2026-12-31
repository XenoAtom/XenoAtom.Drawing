using System.Numerics;
using System.Reflection;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests a GPU that is reset or removed. No driver can do this for a test, so the device only believes it, as after such an answer of the driver.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class LostDeviceTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly RenderOptions s_options = new() { Background = Colors.White };
    private static readonly FieldInfo s_isLost = typeof(GraphicsDevice).GetField("_isLost", BindingFlags.Instance | BindingFlags.NonPublic)!;

    public enum Moment
    {
        BeforeTheFrame,
        InTheFrame,
        BeforeTheSubmission,
        BeforeTheWait,
    }

    [TestMethod]
    [DataRow(Moment.BeforeTheFrame)]
    [DataRow(Moment.InTheFrame)]
    [DataRow(Moment.BeforeTheSubmission)]
    [DataRow(Moment.BeforeTheWait)]
    public void ALostDevice_GivesOneError_AndANewOneDrawsTheSame(Moment moment)
    {
        var picture = CreatePicture(1);
        var other = CreatePicture(2);

        // The first frame of a renderer begins to create pipelines on another thread, and the loss does not wait for them
        Bitmap expected;
        var isNext = false;
        GraphicsDevice device = null!;
        using (device = CreateDevice(_ => LoseIf(isNext)))
        using (var target = new GpuTarget(Width, Height, device: device))
        using (var renderer = new VulkanRenderer(device))
        {
            expected = renderer.RenderToBitmap(picture, new(Width, Height), s_options);
            Assert.ThrowsExactly<GraphicsDeviceLostException>(DrawFrame);

            // Every later frame says the same
            Assert.ThrowsExactly<GraphicsDeviceLostException>(() => renderer.RenderToBitmap(picture, new(Width, Height), s_options));
            Assert.ThrowsExactly<GraphicsDeviceLostException>(() => renderer.RenderToBitmap(other, new(Width, Height), s_options));

            void DrawFrame()
            {
                LoseIf(moment == Moment.BeforeTheFrame);
                target.Commands.Begin();
                isNext = moment == Moment.InTheFrame;
                renderer.Render(target.Commands, target.Framebuffer, other, s_options);
                isNext = false;
                target.Commands.End();
                LoseIf(moment == Moment.BeforeTheSubmission);
                var submission = device.Submit(target.Commands);
                LoseIf(moment == Moment.BeforeTheWait);
                submission.Wait();
            }
        }
        GpuDevice.CheckMessages();

        using (device = CreateDevice())
        using (var renderer = new VulkanRenderer(device))
        {
            CollectionAssert.AreEqual(expected.Pixels.ToArray(), renderer.RenderToBitmap(picture, new(Width, Height), s_options).Pixels.ToArray());
        }
        GpuDevice.CheckMessages();

        void LoseIf(bool condition)
        {
            if (condition)
            {
                s_isLost.SetValue(device, true);
            }
        }
    }

    [TestMethod]
    public void BothWindowsDrawAgainAfterLosingTheirSharedDevice()
    {
        var size = new Size32(Width, Height);
        var bounds = new Rect32(Point32.Zero, size);
        var drawing = new PictureRecorder();
        drawing.Draw(CreatePicture(3));
        drawing.FillRect(new(24, 24, 48, 48), Colors.Lime);
        var content = drawing.Finish();
        var image = new PictureImage(content, bounds, size);
        var first = new RedrawHistory();
        var second = new RedrawHistory();
        var before = DrawWindows(loseDevice: true);
        GpuDevice.CheckMessages();
        first.Invalidate();
        second.Invalidate();
        var after = DrawWindows(loseDevice: false);
        CollectionAssert.AreEqual(before.First, after.First);
        CollectionAssert.AreEqual(before.Second, after.Second);
        GpuDevice.CheckMessages();

        (Vector4[] First, Vector4[] Second) DrawWindows(bool loseDevice)
        {
            using var device = CreateDevice();
            using var renderer = new VulkanRenderer(device);
            using var left = new GpuTarget(Width, Height, device: device);
            using var right = new GpuTarget(Width, Height, device: device);
            using var surface = renderer.CreateSurface(size);
            Assert.IsTrue(surface.Render(content).IsComplete);
            using var texture = device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
            device.UpdateTexture(texture, new uint[] { 0xff0000ff }, 0, 0, 0, 1, 1, 1, 0, 0);
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, bounds);
            var page = recorder.Finish();
            recorder.Clear();
            recorder.DrawImage(surface.View, bounds);
            recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), new RectF64(0, 0, 12, 12));
            var canvas = recorder.Finish();

            var a = Draw(left, first, page);
            var b = Draw(right, second, canvas);
            Assert.AreEqual(new Vector4(1, 0, 0, 1), b[0]);
            var green = new Vector4(0, 1, 0, 1);
            Assert.AreEqual(green, a[32 * Width + 32]);
            Assert.AreEqual(green, b[32 * Width + 32]);
            if (loseDevice)
            {
                s_isLost.SetValue(device, true);
                Assert.ThrowsExactly<GraphicsDeviceLostException>(() => renderer.RenderToBitmap(page, size, s_options));
                Assert.ThrowsExactly<GraphicsDeviceLostException>(() => renderer.RenderToBitmap(canvas, size, s_options));
            }
            return (a, b);

            Vector4[] Draw(GpuTarget target, RedrawHistory history, Picture picture)
            {
                history.Update(picture, s_options);
                var area = history.GetArea(size, 1);
                Assert.IsTrue(area.IsEverything);
                var result = default(RenderResult);
                var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, s_options with { Area = area, History = history }));
                Assert.IsTrue(result.IsComplete);
                history.EndFrame(result);
                Assert.IsFalse(history.HasChanges(size));
                return pixels;
            }
        }
    }

    [TestMethod]
    public void ALostDevice_IsReportedByANewRenderer()
    {
        using var device = CreateDevice();
        s_isLost.SetValue(device, true);
        Assert.ThrowsExactly<GraphicsDeviceLostException>(() =>
        {
            using var renderer = new VulkanRenderer(device);
            renderer.RenderToBitmap(CreatePicture(3), new(Width, Height), s_options);
        });
    }

    private static GraphicsDevice CreateDevice(Action<GraphicsObject>? onResourceCreated = null) =>
        GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { OnResourceCreated = onResourceCreated });

    private static Picture CreatePicture(int seed)
    {
        var recorder = new PictureRecorder();
        new RandomScene(seed, new(Width, Height), 30, RandomSceneParts.All | RandomSceneParts.PictureImages).Record(recorder);
        return recorder.Finish();
    }
}
