using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Compares the ways to get the coverage of paths: the edges of a tile in the shader, or its bytes from the processor. Both are measured with
/// new data in each frame, and with data that is already on the GPU. The bytes that are already there are also what an atlas would give.
/// </summary>
internal static class CoverageStudy
{
    private const uint Width = 3072;
    private const uint Height = 2048;

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(FormattableString.Invariant($"{device.Adapter.DeviceName}, {Width} x {Height}, median in ms"));
        Console.WriteLine("| Paths | Way | Data | Instances | Data (KB) | Build | Record | GPU | Until done | 10-90 % |");
        Console.WriteLine("|---|---|---|--:|--:|--:|--:|--:|--:|---|");
        foreach (var size in new[] { 24, 48, 192, 768 })
        {
            foreach (var isBytes in new[] { false, true })
            {
                foreach (var isStatic in new[] { false, true })
                {
                    Measure(device, size, isBytes, isStatic);
                }
            }
        }
    }

    private static void Measure(GraphicsDevice device, int size, bool isBytes, bool isStatic)
    {
        using var texture = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var commands = device.CreateCommandBuffer();
        using var queries = device.CreateTimestampQueryPool(2);
        using var vertexShader = device.CreateShader(new ShaderDescription(ShaderStages.Vertex, CompiledShaders.Shaders.Shape_vert.Decompress()));
        using var fragmentShader = device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.Shape_frag.Decompress()));
        using var layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex | ShaderStages.Fragment),
            new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("Atlas", ResourceKind.TextureReadOnly, ShaderStages.Fragment)));
        using var atlas = device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled)); // Not used
        using var pipeline = device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone,
            PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], [vertexShader, fragmentShader]), layout, framebuffer.OutputDescription)
        {
            PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        });

        var recorder = new PictureRecorder();
        for (var y = 0; y + size <= Height; y += size)
        {
            for (var x = 0; x + size <= Width; x += size)
            {
                recorder.Fill(CreateStar(size - 2, x + 1.3, y + 1.7), Colors.Teal);
            }
        }

        var cache = new TileCache(new TileBatch(isBytes ? 0 : TileBuilder.MaxEdgesPerTile));
        var frame = new FrameBuilder(cache);
        var view = new Rect32(0, 0, (int)Width, (int)Height);
        frame.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: false);
        using var instances = CreateBuffer(frame.Instances.AsSpan());
        using var draws = CreateBuffer(frame.Draws.AsSpan());
        using var clips = CreateBuffer(frame.Clips.AsSpan());
        using var shapes = CreateBuffer<GpuShape>([default]); // None here
        using var edges = CreateBuffer(cache.NewEdges);

        // The bytes are slow to make.
        var (frames, warmUp) = isBytes && !isStatic ? (25, 10) : (200, 60);
        var times = new List<(double Build, double Record, double Gpu, double Total)>();
        for (var i = 0; i < frames; i++)
        {
            var start = Stopwatch.GetTimestamp();
            if (!isStatic)
            {
                cache.Clear();
                frame.Build(recorder.Content, Matrix3x2F64.CreateScale(0.95 + i % 97 * 0.0005), view, hasDepth: false);
            }
            var built = Stopwatch.GetTimestamp();
            commands.Begin();
            commands.WriteTimestamp(queries, 0, GraphicsPipelineStage.TopOfPipe);
            commands.SetFramebuffer(framebuffer);
            commands.SetFullViewports();
            commands.ClearColorTarget(0, RgbaFloat.White);
            commands.SetPipeline(pipeline);
            commands.PushConstant(ShaderStages.Vertex, new GpuConstants(2f / Width, 2f / Height, 0, 0));
            if (isStatic)
            {
                commands.SetGraphicsResources(0, instances, draws, clips, shapes, edges, atlas);
            }
            else
            {
                commands.SetGraphicsResources(0, commands.WriteTransient(frame.Instances.AsSpan()), commands.WriteTransient(frame.Draws.AsSpan()),
                    commands.WriteTransient(frame.Clips.AsSpan()), shapes, commands.WriteTransient(cache.NewEdges), atlas);
            }
            commands.Draw(4, (uint)frame.Instances.Count, 0, 0);
            commands.WriteTimestamp(queries, 1, GraphicsPipelineStage.BottomOfPipe);
            commands.End();
            var token = device.Submit(commands);
            var recorded = Stopwatch.GetTimestamp();
            token.Wait();
            var end = Stopwatch.GetTimestamp();
            if (i >= warmUp)
            {
                var gpu = queries.TryGetTimestamp(0, out var first) && queries.TryGetTimestamp(1, out var last) ? (last - first).TotalMilliseconds : double.NaN;
                times.Add((ToMilliseconds(built - start), ToMilliseconds(recorded - built), gpu, ToMilliseconds(end - start)));
            }
        }

        double Median(Func<(double Build, double Record, double Gpu, double Total), double> get, double share = 0.5) => times.Select(get).Order().ElementAt((int)(times.Count * share));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {recorder.Content.Commands.Length} of {size} px | {(isBytes ? "bytes" : "edges")} | {(isStatic ? "kept" : "new")} | {frame.Instances.Count} | {cache.NewEdges.Length * 8 / 1024} | {Median(t => t.Build):F2} | {Median(t => t.Record):F2} | {Median(t => t.Gpu):F2} | {Median(t => t.Total):F2} | {Median(t => t.Total, 0.1):F2}-{Median(t => t.Total, 0.9):F2} |"));

        DeviceBuffer CreateBuffer<T>(ReadOnlySpan<T> values) where T : unmanaged
        {
            var buffer = device.CreateBuffer(new BufferDescription((uint)(Unsafe.SizeOf<T>() * values.Length), BufferUsage.StructuredBufferReadOnly));
            device.UpdateBuffer(buffer, 0, values);
            return buffer;
        }
    }

    private static double ToMilliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private static GeometryPath CreateStar(double size, double x, double y)
    {
        var points = new PointF64[48];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 24);
            var radius = i % 2 == 0 ? size / 2 : size / 3;
            points[i] = new(x + size / 2 + radius * cos, y + size / 2 + radius * sin);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }
}
