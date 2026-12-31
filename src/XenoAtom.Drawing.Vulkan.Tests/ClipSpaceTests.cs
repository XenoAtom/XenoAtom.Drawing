using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests a device with <see cref="GraphicsDeviceOptions.PreferStandardClipSpaceYDirection"/>, whose vertical axis goes up and not down.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class ClipSpaceTests
{
    private const int Width = 160;
    private const int Height = 120;

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, false, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, true, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, true, true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, true, true)]
    public void Picture_IsTheSame(PixelFormat format, bool hasModes, bool hasArea)
    {
        // With the modes, the renderer draws into a texture of its own first, and converts it afterwards.
        var picture = Record(hasModes);
        using var device = CreateDevice();
        var expected = Draw(GpuTarget.Device);
        var actual = Draw(device);
        Assert.AreNotEqual(expected[10 * Width + 10], expected[(Height - 11) * Width + 10]);
        CollectionAssert.AreEqual(expected, actual);

        uint[] Draw(GraphicsDevice device)
        {
            using var target = new GpuTarget(Width, Height, hasDepth: hasArea, format, device: device);
            using var renderer = new VulkanRenderer(device);
            RenderOptions options = new() { Background = Colors.White, Area = hasArea ? new Rect32(5, 5, 90, 100) : PixelArea.Everything };
            return target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, picture, options), RgbaFloat.Black);
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AfterAFrame_TheCallerHasTheViewportOfItsDevice(bool hasModes, bool hasArea)
    {
        // A triangle over the half of the target at one side, which is the top or the bottom one.
        using var device = CreateDevice();
        using var target = new GpuTarget(Width, Height, device: device);
        using var white = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        white.Draw(_ => { }, RgbaFloat.White);
        using var vertexShader = device.CreateShader(new ShaderDescription(ShaderStages.Vertex, CompiledShaders.Shaders.Convert_vert.Decompress()));
        using var fragmentShader = device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.Convert_frag.Decompress()));
        using var layout = device.CreateResourceLayout(new ResourceLayoutDescription(new ResourceLayoutElementDescription("Source", ResourceKind.TextureReadOnly, ShaderStages.Fragment)));
        using var pipeline = device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SingleOverrideBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone, PrimitiveTopology.TriangleStrip,
            new ShaderSetDescription([], [vertexShader, fragmentShader]), layout, target.Framebuffer.OutputDescription)
        {
            PushConstantRanges = [new(ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuConvertConstants>())],
        });

        var picture = Record(hasModes);
        RenderOptions options = new() { Background = Colors.Black, Area = hasArea ? new Rect32(5, 5, 90, 100) : PixelArea.Everything };
        var expected = target.Draw(DrawTriangle);
        var actual = target.Draw(commands =>
        {
            renderer.Render(commands, target.Framebuffer, picture, options);
            DrawTriangle(commands);
        });
        Assert.AreEqual(default, expected[Width / 2]);
        Assert.AreEqual(Vector4.One, expected[(Height - 1) * Width + Width / 2]);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i] == Vector4.One, actual[i] == Vector4.One, $"Pixel {i % Width}, {i / Width}");
        }

        void DrawTriangle(CommandBuffer commands)
        {
            commands.SetPipeline(pipeline);
            commands.PushConstant(ShaderStages.Fragment, new GpuConvertConstants(default, ColorConversion.None, hasBackground: 0));
            commands.SetGraphicsResources(0, white.Framebuffer.ColorTargets[0].Target);
            commands.Draw(3, 1, 0, 0);
        }
    }

    private static GraphicsDevice CreateDevice() => GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { PreferStandardClipSpaceYDirection = true });

    // Nothing in it is the same when it is upside down, and no pixel is white.
    private static Picture Record(bool hasModes)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), new LinearGradient(new(0, 0), new(30, Height), Colors.Navy, Colors.Orange));
        recorder.Fill(new PathBuilder().MoveTo(new(20, 10)).LineTo(new(140, 30)).LineTo(new(50, 60)).Close().Build(), Colors.Teal);
        recorder.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Fg", 14), Colors.Gold, Matrix3x2F64.CreateTranslation(12, 30));
        recorder.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Fg", 90), Colors.Gold, Matrix3x2F64.CreateTranslation(60, 90));
        using (recorder.Layer(0.5f))
        {
            recorder.FillEllipse(new(70, 5, 110, 25), Colors.Red);
            recorder.FillRect(new(80, 10, 150, 40), Colors.Green);
        }
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.Fill(new PathBuilder().MoveTo(new(10, 70)).LineTo(new(60, 110)).LineTo(new(10, 110)).Close().Build(), Colors.Purple);
        }
        using (recorder.Layer(new LayerOptions { Blur = 3 }))
        {
            recorder.FillRect(new(100, 90, 130, 95), Colors.Black);
        }
        if (hasModes)
        {
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Darken }))
            {
                recorder.FillEllipse(new(12, 12, 60, 50), Colors.Orange);
            }
            recorder.DrawBackdrop(new RectF64(30, 20, 80, 45), new Backdrop { Blur = 4 });
        }
        return recorder.Finish();
    }
}
