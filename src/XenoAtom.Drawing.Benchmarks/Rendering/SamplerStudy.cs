using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Compares textureLod with the weighted sum of texelFetch on the same view, independently of the renderer.</summary>
internal static class SamplerStudy
{
    private const int Shares = 256;
    private const int Rows = 8;

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        var adapter = GpuChoice.GetAdapter(manager);
        using var device = adapter.CreateDevice();
        Console.WriteLine($"{adapter.DeviceName}, {adapter.DriverName} {adapter.DriverInfo}");
        using var layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("Source", ResourceKind.TextureReadOnly, ShaderStages.Compute),
            new ResourceLayoutElementDescription("Linear", ResourceKind.Sampler, ShaderStages.Compute),
            new ResourceLayoutElementDescription("Results", ResourceKind.TextureReadWrite, ShaderStages.Compute)));
        using var shader = device.CreateShader(new ShaderDescription(ShaderStages.Compute, Probes.CompiledShaders.Shaders.Sampler_comp));
        using var pipeline = device.CreateComputePipeline(new ComputePipelineDescription(shader, layout));

        // Two columns. The second row varies the contrast in both directions. At vertical share zero
        // only the first two texels contribute. The last three blocks reproduce reported pixels.
        int[] peaks = [16, 32, 48, 64, 96, 128, 160, 192, 224, 248, 255];
        var blocks = new List<(int A, int B, int C, int D)>();
        foreach (var peak in peaks)
        {
            for (var dark = 0; dark < Math.Min(peak, 32); dark++)
            {
                blocks.Add((dark, peak, dark / 2, peak / 2));
            }
        }
        var examples = blocks.Count;
        blocks.AddRange([(19, 248, 17, 242), (32, 233, 254, 122), (0, 255, 0, 0)]);
        var ramp = blocks.Count;
        blocks.Add((0, 255, 0, 255));
        var height = BitOperations.RoundUpToPowerOf2((uint)blocks.Count * 2);
        var bytes = new ColorRgba8[2 * height];
        for (var i = 0; i < blocks.Count; i++)
        {
            var (a, b, c, d) = blocks[i];
            (bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]) = (Gray(a), Gray(b), Gray(c), Gray(d));
        }

        var output = TextureDescription.Texture2D(Shares, (uint)blocks.Count * Rows, 1, 1, PixelFormat.R32_G32_B32_A32_Float, TextureUsage.Storage);
        using var results = device.CreateTexture(output);
        using var staging = device.CreateTexture(output with { Usage = TextureUsage.Staging });
        using var commands = device.CreateCommandBuffer();
        foreach (var format in new[] { PixelFormat.R8_G8_B8_A8_UNorm_SRgb, PixelFormat.R8_G8_B8_A8_UNorm, PixelFormat.R16_G16_B16_A16_Float })
        {
            using var source = device.CreateTexture(TextureDescription.Texture2D(2, height, 1, 1, format, TextureUsage.Sampled));
            if (format == PixelFormat.R16_G16_B16_A16_Float)
            {
                // Picture images use half floats. Use the same linear ramp as the UNORM view.
                var halves = Array.ConvertAll(bytes, static pixel =>
                {
                    var value = (Half)(pixel.R / 255f);
                    return (value, value, value, (Half)1);
                });
                device.UpdateTexture(source, halves, 0, 0, 0, 2, height, 1, 0, 0);
            }
            else
            {
                device.UpdateTexture(source, bytes, 0, 0, 0, 2, height, 1, 0, 0);
            }
            commands.Begin();
            commands.SetPipeline(pipeline);
            commands.SetComputeResources(0, source, device.LinearSampler, results);
            commands.Dispatch(Shares / 64, output.Height, 1);
            commands.CopyTexture(results, staging);
            commands.End();
            device.Submit(commands).Wait();

            Console.WriteLine(format);
            var mapped = device.Map(staging, MapMode.Read);
            try
            {
                Report(mapped);
            }
            finally
            {
                device.Unmap(staging);
            }
        }

        static ColorRgba8 Gray(int value) => new((byte)value, (byte)value, (byte)value);

        unsafe void Report(MappedResource mapped)
        {
            var grid = ReadRow(ramp, 0).ToArray();
            var distinct = grid.Select(sample => sample.X).Distinct().Count();
            var deviation = grid.Max(sample => Math.Abs(sample.X - sample.Y));
            Console.WriteLine(FormattableString.Invariant($"Black to white: {distinct}/{Shares} distinct shares, largest error {deviation:G8}"));
            Console.WriteLine("Signed errors in light at the largest absolute error in each range of x. Shares in 256ths.");
            Console.WriteLine("taps peak    x=0     1..3    4..15   16..63   64..191  192..255  max abs   /peak   at dark x y");
            var largest = 0.0;
            var fraction = 0.0;
            foreach (var taps in new[] { 2, 4 })
            {
                var index = 0;
                foreach (var peak in peaks)
                {
                    var errors = new double[6];
                    var worst = -1.0;
                    var where = "";
                    var light = 0.0;
                    for (var dark = 0; dark < Math.Min(peak, 32); dark++, index++)
                    {
                        for (var row = taps == 2 ? 0 : 1; row < (taps == 2 ? 1 : Rows); row++)
                        {
                            var samples = ReadRow(index, row);
                            for (var x = 0; x < Shares; x++)
                            {
                                var sample = samples[x];
                                var error = (double)sample.X - sample.Y;
                                light = sample.Z;
                                if (!double.IsFinite(error) || !(light > 0))
                                {
                                    throw new InvalidOperationException($"Invalid sample {sample}");
                                }
                                var bin = x switch { 0 => 0, < 4 => 1, < 16 => 2, < 64 => 3, < 192 => 4, _ => 5 };
                                if (Math.Abs(error) > Math.Abs(errors[bin]))
                                {
                                    errors[bin] = error;
                                }
                                if (Math.Abs(error) > worst)
                                {
                                    worst = Math.Abs(error);
                                    where = FormattableString.Invariant($"{dark,2} {x,3} {sample.W,3}");
                                }
                            }
                        }
                    }
                    largest = Math.Max(largest, worst);
                    fraction = Math.Max(fraction, worst / light);
                    var bins = string.Join(" ", errors.Select(e => e.ToString("0.000000;-0.000000", CultureInfo.InvariantCulture).PadLeft(9)));
                    Console.WriteLine(FormattableString.Invariant($"{taps,3} {peak,4} {bins} {worst:F7} {worst / light:F6} {where}"));
                }
            }
            Console.WriteLine(FormattableString.Invariant($"Sweep max absolute error {largest:G8}, max fraction of brightest {fraction:G8}"));
            foreach (var (block, x, row) in new[] { (examples, 1, 4), (examples + 1, 64, 2), (examples + 2, 2, 6) })
            {
                var sample = ReadRow(block, row)[x];
                var (a, b, c, d) = blocks[block];
                Console.WriteLine(FormattableString.Invariant($"[{a},{b},{c},{d}] x={x} y={sample.W} filtered={sample.X:G9} reference={sample.Y:G9} brightest={sample.Z:G9}"));
            }

            ReadOnlySpan<Vector4> ReadRow(int block, int row)
                => new((byte*)mapped.Data + (block * Rows + row) * mapped.RowPitch, Shares);
        }
    }
}
