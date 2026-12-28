using System.Numerics;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Shows whether the blend unit keeps the last fraction of a step of white under an almost opaque source.</summary>
internal static class BlendStudy
{
    private const int Size = 8;

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        var adapter = GpuChoice.GetAdapter(manager);
        using var device = adapter.CreateDevice();
        Console.WriteLine($"{adapter.DeviceName}, {adapter.DriverName} {adapter.DriverInfo}");
        using var vertex = device.CreateShader(new ShaderDescription(ShaderStages.Vertex, Probes.CompiledShaders.Shaders.Blend_vert));
        using var fragment = device.CreateShader(new ShaderDescription(ShaderStages.Fragment, Probes.CompiledShaders.Shaders.Blend_frag));
        using var commands = device.CreateCommandBuffer();
        Console.WriteLine("Format, steps per unit of light, residual in steps. Each cell gives red over black, red over white and how many covered pixels kept some white.");
        Console.WriteLine("format                     steps rest   full                       half of a 2x2 group        split on a diagonal");
        foreach (var format in new[] { PixelFormat.R8_G8_B8_A8_UNorm, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, PixelFormat.R10_G10_B10_A2_UNorm, PixelFormat.R16_G16_B16_A16_Float })
        {
            var steps = format == PixelFormat.R10_G10_B10_A2_UNorm ? 1023 : 255;
            var description = TextureDescription.Texture2D(Size, Size, 1, 1, format, TextureUsage.RenderTarget);
            using var target = device.CreateTexture(description);
            using var staging = device.CreateTexture(description with { Usage = TextureUsage.Staging });
            using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, target));
            using var pipeline = device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
                BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone,
                PrimitiveTopology.TriangleList, new ShaderSetDescription([], [vertex, fragment]), [], framebuffer.OutputDescription)
            {
                PushConstantRanges = [new(ShaderStages.Fragment, 0, 16)],
            });
            foreach (var residual in new[] { 0.25f, 0.45f, 0.55f, 0.9f })
            {
                // Three eighths of a step should round down alone and up with even the smallest share of white.
                var source = new Vector4(0.375f / steps, 0, 0, 1 - residual / steps);
                Console.Write(FormattableString.Invariant($"{format,-26} {steps,4} {residual:F2}"));
                for (uint mode = 0; mode < 3; mode++)
                {
                    var black = Draw(mode, source, RgbaFloat.Black);
                    var white = Draw(mode, source, RgbaFloat.White);
                    var kept = white.Where((value, i) => value > black[i]).Count();
                    var cell = FormattableString.Invariant($"{black.Min():G5} {white.Min():G5}..{white.Max():G5} {kept}/{white.Length}");
                    Console.Write($"   {cell,-24}");
                }
                Console.WriteLine();
            }

            // In the middle group, the left column alone is covered in mode 1. The diagonal cuts the group in mode 2.
            unsafe float[] Draw(uint mode, Vector4 source, RgbaFloat background)
            {
                commands.Begin();
                commands.SetFramebuffer(framebuffer);
                commands.SetFullViewports();
                commands.SetFullScissorRects();
                commands.ClearColorTarget(0, background);
                commands.SetPipeline(pipeline);
                commands.PushConstant(ShaderStages.Fragment, source);
                commands.Draw(mode == 2 ? 6u : 3u, 1, mode * 3, 0);
                commands.CopyTexture(target, staging);
                commands.End();
                device.Submit(commands).Wait();

                var mapped = device.Map(staging, MapMode.Read);
                try
                {
                    var result = new float[mode == 1 ? 2 : 4];
                    for (int i = 0; i < result.Length; i++)
                    {
                        var x = 4 + (mode == 1 ? 0 : i % 2);
                        var y = 4 + (mode == 1 ? i : i / 2);
                        var row = (byte*)mapped.Data + y * mapped.RowPitch;
                        result[i] = format switch
                        {
                            PixelFormat.R16_G16_B16_A16_Float => (float)((Half*)row)[4 * x] * steps,
                            PixelFormat.R10_G10_B10_A2_UNorm => ((uint*)row)[x] & 1023,
                            _ => row[4 * x],
                        };
                    }
                    return result;
                }
                finally
                {
                    device.Unmap(staging);
                }
            }
        }
    }
}
