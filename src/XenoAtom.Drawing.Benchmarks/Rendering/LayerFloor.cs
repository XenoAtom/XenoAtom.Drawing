using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// The least that transparent layers can cost on a GPU: a pixel gets the color of its draw and is blended, without any code for shapes. What the
/// renderer needs beyond it comes from its shaders.
/// </summary>
internal sealed class LayerFloor : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Texture _texture;
    private readonly Texture _noAtlas;
    private readonly Framebuffer _framebuffer;
    private readonly Shader[] _shaders;
    private readonly ResourceLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DeviceBuffer _instances;
    private readonly DeviceBuffer _draws;
    private readonly DeviceBuffer _clips;
    private readonly DeviceBuffer _nothing;
    private readonly CommandBuffer _commands;
    private readonly TimestampQueryPool _queries;

    public LayerFloor(GraphicsDevice device, Color color, int maxLayers)
    {
        _device = device;
        _texture = device.CreateTexture(TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        _noAtlas = device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled));
        _framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, _texture));
        _shaders =
        [
            device.CreateShader(new ShaderDescription(ShaderStages.Vertex, CompiledShaders.Shaders.Solid_vert)),
            device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.Solid_frag)),
        ];
        _layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex | ShaderStages.Fragment),
            new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("Atlas", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("PaintBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("StopBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment)));
        _pipeline = device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone,
            PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], _shaders, [new(0, false)]), _layout, _framebuffer.OutputDescription)
        {
            PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        });

        var recorder = new PictureRecorder();
        for (var i = 0; i < maxLayers; i++)
        {
            recorder.FillRect(new(0, 0, Scene.Width, Scene.Height), color);
        }
        var frame = new FrameBuilder(new TileCache(new TileBatch(TileBuilder.MaxEdgesPerTile)));
        frame.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scene.Width, Scene.Height), hasDepth: false);
        _instances = CreateBuffer(frame.Instances.AsSpan());
        _draws = CreateBuffer(frame.Draws.AsSpan());
        _clips = CreateBuffer(frame.Clips.AsSpan());
        _nothing = CreateBuffer<GpuShape>([default]);
        _commands = device.CreateCommandBuffer();
        _queries = device.CreateTimestampQueryPool(2);

        DeviceBuffer CreateBuffer<T>(ReadOnlySpan<T> values) where T : unmanaged
        {
            var buffer = device.CreateBuffer(new BufferDescription((uint)(Unsafe.SizeOf<T>() * values.Length), BufferUsage.StructuredBufferReadOnly));
            device.UpdateBuffer(buffer, 0, values);
            return buffer;
        }
    }

    /// <summary>Draws layers over the whole target, and gets how long the GPU worked, in milliseconds.</summary>
    public double MeasureGpuTime(int layers)
    {
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        _commands.WriteTimestamp(_queries, 0, GraphicsPipelineStage.TopOfPipe);
        _commands.SetFramebuffer(_framebuffer);
        _commands.SetFullViewports();
        _commands.SetFullScissorRects();
        _commands.ClearColorTarget(0, RgbaFloat.White);
        if (layers > 0)
        {
            _commands.SetPipeline(_pipeline);
            _commands.PushConstant(ShaderStages.Vertex, new GpuConstants(2f / Scene.Width, 2f / Scene.Height, 0, layers - 1));
            _commands.SetGraphicsResources(0, _instances, _draws, _clips, _nothing, _nothing, _noAtlas, _nothing, _nothing);
            _commands.Draw(4, (uint)layers, 0, 0);
        }
        _commands.WriteTimestamp(_queries, 1, GraphicsPipelineStage.BottomOfPipe);
        _commands.End();
        _device.Submit(_commands).Wait();
        return _queries.TryGetTimestamp(0, out var start) && _queries.TryGetTimestamp(1, out var end) ? (end - start).TotalMilliseconds : double.NaN;
    }

    public void Dispose()
    {
        _device.WaitForIdle();
        _commands.Dispose();
        _queries.Dispose();
        _instances.Dispose();
        _draws.Dispose();
        _clips.Dispose();
        _nothing.Dispose();
        _pipeline.Dispose();
        _layout.Dispose();
        foreach (var shader in _shaders)
        {
            shader.Dispose();
        }
        _framebuffer.Dispose();
        _noAtlas.Dispose();
        _texture.Dispose();
    }
}
