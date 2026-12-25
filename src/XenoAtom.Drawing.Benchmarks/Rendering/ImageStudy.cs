using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Compares the ways to bring images to the GPU with all their levels: the processor makes everything, the processor makes the first level and
/// the driver the other ones, or compute shaders make everything.
/// </summary>
internal static class ImageStudy
{
    private const int Repeats = 15;
    private const int WarmUp = 5;

    private static readonly (BitmapFormat Format, BitmapAlpha Alpha)[] s_formats =
    [
        (BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), (BitmapFormat.Bgra8Srgb, BitmapAlpha.Premultiplied),
        (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque), (BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight),
    ];

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{device.Adapter.DeviceName}, median in ms (10-90 %)");
        Console.WriteLine("| Images | Format | Way | Processor | Until done | Largest error | Mean error |");
        Console.WriteLine("|---|---|---|--:|--:|--:|--:|");
        foreach (var (count, size) in new[] { (1024, new Size32(64, 64)), (1, new Size32(2047, 1365)), (1, new Size32(4096, 4096)) })
        {
            foreach (var (format, alpha) in s_formats)
            {
                var bitmap = CreateBitmap(size, format, alpha);
                var isSmall = count > 1;
                var reference = size.Width == 4096 ? null : CreateReference(bitmap, isSmall ? 4 : GetLevelCount(size));
                foreach (var way in new Way[] { new ProcessorWay(device), new DriverWay(device), new ComputeWay(device) })
                {
                    using (way)
                    {
                        Measure(device, way, bitmap, count, reference);
                    }
                }
            }
        }
    }

    private static void Measure(GraphicsDevice device, Way way, Bitmap bitmap, int count, Vector4[][]? reference)
    {
        var levels = count > 1 ? 4 : GetLevelCount(bitmap.Size);
        var columns = (int)Math.Sqrt(count);
        var size = new Size32(bitmap.Width * columns, bitmap.Height * columns);
        var places = new Point32[count];
        for (var i = 0; i < count; i++)
        {
            places[i] = new(i % columns * bitmap.Width, i / columns * bitmap.Height);
        }

        way.Create(size, levels, ImageTexture.NeedsFloat(bitmap.Format));
        var (processor, total) = (new List<double>(), new List<double>());
        for (var i = 0; i < Repeats + WarmUp; i++)
        {
            var start = Stopwatch.GetTimestamp();
            way.Write(bitmap, places, levels);
            var written = Stopwatch.GetTimestamp();
            device.WaitForIdle();
            var end = Stopwatch.GetTimestamp();
            if (i >= WarmUp)
            {
                processor.Add((written - start) * 1000.0 / Stopwatch.Frequency);
                total.Add((end - start) * 1000.0 / Stopwatch.Frequency);
            }
        }
        var (largest, mean) = reference is null ? (double.NaN, double.NaN) : GetError(device, way.Texture, places[^1], reference);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {count} of {bitmap.Width} × {bitmap.Height} | {bitmap.Format}, {bitmap.Alpha} | {way.Name} | {Show(processor)} | {Show(total)} | {largest:F2} | {mean:F3} |"));

        static string Show(List<double> times)
        {
            times.Sort();
            return string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F2} ({times[times.Count / 10]:F2}-{times[times.Count * 9 / 10]:F2})");
        }
    }

    private static int GetLevelCount(Size32 size) => BitOperations.Log2((uint)Math.Max(size.Width, size.Height)) + 1;

    private static Bitmap CreateBitmap(Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        var photo = BenchmarkImages.CreatePhoto(size);
        if (alpha != BitmapAlpha.Opaque)
        {
            // Holes with soft borders, whose color must not be seen.
            photo = Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, photo, static (pixels, photo) =>
            {
                photo.Pixels.CopyTo(pixels);
                for (var i = 0; i < pixels.Length; i += 4)
                {
                    var (y, x) = Math.DivRem(i / 4, photo.Width);
                    pixels[i + 3] = (byte)Math.Clamp(128 + 400 * Math.Sin(x * 0.11) * Math.Cos(y * 0.07), 0, 255);
                }
            });
        }
        return photo.ConvertTo(format, alpha);
    }

    // All levels in linear light, with exact means and without rounding.
    private static Vector4[][] CreateReference(Bitmap bitmap, int levels)
    {
        var result = new Vector4[levels][];
        var (width, height) = (bitmap.Width, bitmap.Height);
        var colors = new Color[width * height];
        for (var y = 0; y < height; y++)
        {
            ColorKernels.Read(bitmap.GetRow(y), bitmap.Format, bitmap.Alpha, colors.AsSpan(y * width, width));
        }
        result[0] = colors.Select(color => color.ToPremultiplied().AsVector128().AsVector4()).ToArray();
        for (var level = 1; level < levels; level++)
        {
            var (source, sourceWidth, sourceHeight) = (result[level - 1], width, height);
            (width, height) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
            result[level] = new Vector4[width * height];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var sum = Vector4.Zero;
                    foreach (var (row, rowShare) in GetShares(y, sourceHeight))
                    {
                        foreach (var (column, columnShare) in GetShares(x, sourceWidth))
                        {
                            sum += source[row * sourceWidth + column] * (float)(rowShare * columnShare);
                        }
                    }
                    result[level][y * width + x] = sum;
                }
            }
        }
        return result;
    }

    private static (int Index, double Share)[] GetShares(int index, int size)
    {
        double count = size / 2;
        return size == 1 ? [(0, 1)]
            : (size & 1) == 0 ? [(2 * index, 0.5), (2 * index + 1, 0.5)]
            : [(2 * index, (count - index) / size), (2 * index + 1, count / size), (2 * index + 2, (index + 1.0) / size)];
    }

    // In steps of 255 of the encoded numbers, for all levels but the largest one.
    private static unsafe (double Largest, double Mean) GetError(GraphicsDevice device, Texture texture, Point32 place, Vector4[][] reference)
    {
        using var staging = device.CreateTexture(TextureDescription.Texture2D(texture.Width, texture.Height, texture.MipLevels, 1, texture.Format, TextureUsage.Staging));
        using var commands = device.CreateCommandBuffer();
        commands.Begin();
        commands.CopyTexture(texture, staging);
        commands.End();
        device.Submit(commands).Wait();

        var (largest, sum, count) = (0.0, 0.0, 0L);
        var isFloat = texture.Format == PixelFormat.R16_G16_B16_A16_Float;
        var isPart = place != Point32.Zero;
        for (var level = 1; level < reference.Length; level++)
        {
            var width = isPart ? 64 >> level : Math.Max(1, (int)texture.Width >> level);
            var mapped = device.Map(staging, MapMode.Read, (uint)level);
            for (var i = 0; i < reference[level].Length; i++)
            {
                var pixel = (byte*)mapped.Data + ((place.Y >> level) + i / width) * mapped.RowPitch + ((place.X >> level) + i % width) * (isFloat ? 8 : 4);
                var expected = reference[level][i];
                for (var channel = 0; channel < 4; channel++)
                {
                    var actual = isFloat ? Encode((double)((Half*)pixel)[channel], channel) : pixel[channel];
                    var error = Math.Abs(actual - Encode(expected[channel], channel));
                    largest = Math.Max(largest, error);
                    sum += error;
                    count++;
                }
            }
            device.Unmap(staging, (uint)level);
        }
        return (largest, sum / count);

        static double Encode(double value, int channel) => 255 * (channel == 3 ? value : value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055);
    }

    private abstract class Way(GraphicsDevice device) : IDisposable
    {
        protected GraphicsDevice Device { get; } = device;

        public abstract string Name { get; }

        public abstract Texture Texture { get; }

        public abstract void Create(Size32 size, int levels, bool isFloat);

        public abstract void Write(Bitmap bitmap, Point32[] places, int levels);

        public abstract void Dispose();

        // The pixels as the texture has them.
        protected static void Convert(Bitmap bitmap, Span<byte> pixels, bool isFloat)
        {
            var format = isFloat ? BitmapFormat.RgbaF16Linear : BitmapFormat.Rgba8Srgb;
            var stride = bitmap.Width * format.BytesPerPixel;
            if (bitmap.Format == format && bitmap.Alpha != BitmapAlpha.Straight)
            {
                bitmap.Pixels.CopyTo(pixels);
            }
            else if (bitmap.Format == BitmapFormat.Gray8Srgb)
            {
                PixelKernels.Gray8ToRgba8(bitmap.Pixels, pixels);
            }
            else if (bitmap.Format == BitmapFormat.Bgra8Srgb && bitmap.Alpha != BitmapAlpha.Straight)
            {
                PixelKernels.SwapRedBlue(bitmap.Pixels, pixels);
            }
            else
            {
                var colors = new Color[bitmap.Width];
                for (var y = 0; y < bitmap.Height; y++)
                {
                    ColorKernels.Read(bitmap.GetRow(y), bitmap.Format, bitmap.Alpha, colors);
                    ColorKernels.Write(colors, format, bitmap.Alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.Premultiplied, pixels.Slice(y * stride, stride));
                }
            }
        }
    }

    /// <summary>One thread makes all levels with the vectors of the library.</summary>
    private sealed class ProcessorWay(GraphicsDevice device) : Way(device)
    {
        private Texture? _texture;
        private bool _isFloat;

        public override string Name => "processor";

        public override Texture Texture => _texture!;

        public override void Create(Size32 size, int levels, bool isFloat)
        {
            _isFloat = isFloat;
            _texture = Device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, isFloat ? PixelFormat.R16_G16_B16_A16_Float : PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled));
        }

        public override void Write(Bitmap bitmap, Point32[] places, int levels)
        {
            var bytesPerPixel = _isFloat ? 8 : 4;
            foreach (var place in places)
            {
                var (width, height) = (bitmap.Width, bitmap.Height);
                var pixels = GC.AllocateUninitializedArray<byte>(width * height * bytesPerPixel);
                Convert(bitmap, pixels, _isFloat);
                for (var level = 0; ; level++)
                {
                    Device.UpdateTexture<byte>(_texture!, pixels, (uint)(place.X >> level), (uint)(place.Y >> level), 0, (uint)width, (uint)height, 1, (uint)level, 0);
                    if (level == levels - 1)
                    {
                        break;
                    }
                    var (nextWidth, nextHeight) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
                    var next = GC.AllocateUninitializedArray<byte>(nextWidth * nextHeight * bytesPerPixel);
                    Reduce(pixels, width, height, next, nextWidth, nextHeight, _isFloat ? BitmapFormat.RgbaF16Linear : BitmapFormat.Rgba8Srgb);
                    (pixels, width, height) = (next, nextWidth, nextHeight);
                }
            }
        }

        public override void Dispose() => _texture?.Dispose();

        // The colors are multiplied already, and the kernels must not divide them. So they are read and written as if they were not.
        private static void Reduce(byte[] pixels, int width, int height, byte[] next, int nextWidth, int nextHeight, BitmapFormat format)
        {
            var (stride, nextStride) = (width * format.BytesPerPixel, nextWidth * format.BytesPerPixel);
            var (row, sums, result) = (new Color[width], new Vector128<float>[width], new Color[nextWidth]);
            for (var y = 0; y < nextHeight; y++)
            {
                sums.AsSpan().Clear();
                foreach (var (index, share) in GetShares(y, height))
                {
                    ColorKernels.Read(pixels.AsSpan(index * stride, stride), format, BitmapAlpha.Straight, row);
                    var colors = MemoryMarshal.Cast<Color, Vector128<float>>(row);
                    var weight = Vector128.Create((float)share);
                    for (var x = 0; x < sums.Length; x++)
                    {
                        sums[x] += colors[x] * weight;
                    }
                }

                var target = MemoryMarshal.Cast<Color, Vector128<float>>(result);
                if (width == 1)
                {
                    target[0] = sums[0];
                }
                else if ((width & 1) == 0)
                {
                    for (var x = 0; x < target.Length; x++)
                    {
                        target[x] = (sums[2 * x] + sums[2 * x + 1]) * 0.5f;
                    }
                }
                else
                {
                    var scale = 1f / width;
                    for (var x = 0; x < target.Length; x++)
                    {
                        target[x] = (sums[2 * x] * (nextWidth - x) + sums[2 * x + 1] * nextWidth + sums[2 * x + 2] * (x + 1)) * scale;
                    }
                }
                ColorKernels.Write(result, format, BitmapAlpha.Straight, next.AsSpan(y * nextStride, nextStride));
            }
        }
    }

    /// <summary>The processor converts the first level, and the driver makes the other ones with its filter.</summary>
    private sealed class DriverWay(GraphicsDevice device) : Way(device)
    {
        private readonly CommandBuffer _commands = device.CreateCommandBuffer();
        private Texture? _texture;
        private bool _isFloat;

        public override string Name => "driver";

        public override Texture Texture => _texture!;

        public override void Create(Size32 size, int levels, bool isFloat)
        {
            _isFloat = isFloat;
            _texture = Device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, isFloat ? PixelFormat.R16_G16_B16_A16_Float : PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled | TextureUsage.GenerateMipmaps));
        }

        public override void Write(Bitmap bitmap, Point32[] places, int levels)
        {
            var pixels = GC.AllocateUninitializedArray<byte>(bitmap.Width * bitmap.Height * (_isFloat ? 8 : 4));
            foreach (var place in places)
            {
                Convert(bitmap, pixels, _isFloat);
                Device.UpdateTexture<byte>(_texture!, pixels, (uint)place.X, (uint)place.Y, 0, (uint)bitmap.Width, (uint)bitmap.Height, 1, 0, 0);
            }
            _commands.Begin();
            _commands.GenerateMipmaps(_texture!);
            _commands.End();
            Device.Submit(_commands);
        }

        public override void Dispose()
        {
            _commands.Dispose();
            _texture?.Dispose();
        }
    }

    /// <summary>What the renderer does.</summary>
    private sealed class ComputeWay(GraphicsDevice device) : Way(device)
    {
        private readonly ImageWriter _writer = new(device);
        private ImageTexture? _texture;

        public override string Name => "compute";

        public override Texture Texture => _texture!.Texture;

        public override void Create(Size32 size, int levels, bool isFloat) => _texture = new(Device, size, levels, isFloat);

        public override void Write(Bitmap bitmap, Point32[] places, int levels)
        {
            var area = new Rect32(Point32.Zero, bitmap.Size);
            using var batch = _writer.Begin(_texture!, checked((int)(places.Length * ImageWriter.GetLength(bitmap.Format, bitmap.Size))));
            foreach (var place in places)
            {
                batch.AddPixels(bitmap.Pixels, bitmap.Stride, bitmap.Format, bitmap.Alpha, area, place);
                batch.AddLevels(bitmap.Size, area, place, levels);
            }
            batch.Submit();
        }

        public override void Dispose()
        {
            _writer.Dispose();
            _texture?.Dispose();
        }
    }
}
