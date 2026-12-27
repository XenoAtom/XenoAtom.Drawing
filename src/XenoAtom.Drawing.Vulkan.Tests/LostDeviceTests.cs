using System.Reflection;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests a GPU that is reset or removed. No driver can do this for a test, so the device only believes it, as after such an answer of the driver.</summary>
[TestClass]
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
