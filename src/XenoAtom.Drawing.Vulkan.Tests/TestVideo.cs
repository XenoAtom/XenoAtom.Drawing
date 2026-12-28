using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A frame of a video in memory, and the same one in textures.</summary>
internal sealed class TestVideo : IDisposable
{
    private readonly VideoFormat _format;
    private readonly byte[] _y;
    private readonly byte[] _u;
    private readonly byte[] _v = [];
    private readonly byte[] _alpha = [];
    private readonly (int Y, int Chroma) _strides;
    private readonly bool _hasPairs;
    private readonly List<IDisposable> _objects = [];

    /// <summary>Creates a frame.</summary>
    /// <param name="size">The size of the planes.</param>
    /// <param name="format">The format.</param>
    /// <param name="hasPairs">Whether both color differences are in one plane.</param>
    /// <param name="hasAlpha">Whether there is an alpha.</param>
    /// <param name="getSample">Gets a sample of the brightness (0), of a color difference (1 or 2) or of the alpha (3).</param>
    /// <param name="padding">How many bytes are between two rows.</param>
    public TestVideo(Size32 size, in VideoFormat format, bool hasPairs, bool hasAlpha, Func<int, int, int, int> getSample, int padding = 0)
    {
        (PlaneSize, ChromaSize, _format, _hasPairs) = (size, format.GetChromaSize(size), format, hasPairs);
        var (bytes, shift) = (format.BitDepth == 8 ? 1 : 2, format.UsesUpperBits && format.BitDepth > 8 ? 16 - format.BitDepth : 0);
        _strides = (size.Width * bytes + padding, ChromaSize.Width * bytes * (hasPairs ? 2 : 1) + padding);
        _y = Create(size, _strides.Y, 0);
        _u = hasPairs ? Create(ChromaSize, _strides.Chroma, 1, 2) : Create(ChromaSize, _strides.Chroma, 1);
        _v = hasPairs ? [] : Create(ChromaSize, _strides.Chroma, 2);
        _alpha = hasAlpha ? Create(size, _strides.Y, 3) : [];

        byte[] Create(Size32 size, int stride, params ReadOnlySpan<int> planes)
        {
            var result = new byte[stride * size.Height];
            result.AsSpan().Fill(0xCD);
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    for (var i = 0; i < planes.Length; i++)
                    {
                        var place = result.AsSpan(y * stride + (x * planes.Length + i) * bytes);
                        var sample = getSample(planes[i], x, y);
                        if (bytes == 1)
                        {
                            place[0] = (byte)sample;
                        }
                        else
                        {
                            MemoryMarshal.Write(place, (ushort)(sample << shift));
                        }
                    }
                }
            }
            return result;
        }
    }

    public Size32 PlaneSize { get; }

    public Size32 ChromaSize { get; }

    /// <summary>Gets the frame in memory.</summary>
    public VideoPlanes Planes => _hasPairs
        ? new(_y, _strides.Y, _u, _strides.Chroma) { Alpha = _alpha, StrideAlpha = _strides.Y }
        : new(_y, _strides.Y, _u, _strides.Chroma, _v, _strides.Chroma) { Alpha = _alpha, StrideAlpha = _strides.Y };

    /// <summary>Gets a frame whose samples are random. Every eighth one is the smallest or the largest.</summary>
    public static TestVideo CreateRandom(Random random, Size32 size, in VideoFormat format, bool hasPairs, bool hasAlpha)
    {
        var largest = (1 << format.BitDepth) - 1;
        return new(size, format, hasPairs, hasAlpha, (_, _, _) => random.Next(16) switch { 0 => 0, 1 => largest, _ => random.Next(largest + 1) }, random.Next(5));
    }

    /// <summary>Creates the textures of the frame, which live as long as this object.</summary>
    /// <param name="device">The device.</param>
    /// <param name="extraSize">How much larger than the planes they are.</param>
    /// <param name="usage">What else they can do.</param>
    public VideoTextures CreateTextures(GraphicsDevice device, int extraSize = 0, TextureUsage usage = 0)
    {
        var has16Bits = _format.BitDepth > 8;
        var (one, two) = has16Bits ? (PixelFormat.R16_UNorm, PixelFormat.R16_G16_UNorm) : (PixelFormat.R8_UNorm, PixelFormat.R8_G8_UNorm);
        var y = Create(_y, _strides.Y, PlaneSize, one);
        var alpha = _alpha.Length > 0 ? Create(_alpha, _strides.Y, PlaneSize, one) : null;
        return _hasPairs
            ? new(y, Create(_u, _strides.Chroma, ChromaSize, two)) { Alpha = alpha }
            : new(y, Create(_u, _strides.Chroma, ChromaSize, one), Create(_v, _strides.Chroma, ChromaSize, one)) { Alpha = alpha };

        TextureView Create(byte[] plane, int stride, Size32 size, PixelFormat format)
        {
            var texture = device.CreateTexture(TextureDescription.Texture2D((uint)(size.Width + extraSize), (uint)(size.Height + extraSize), 1, 1, format, TextureUsage.Sampled | usage));
            _objects.Add(texture);
            var rowLength = size.Width * (has16Bits ? 2 : 1) * (format == two ? 2 : 1);
            var pixels = RemovePadding(plane, stride, rowLength);
            device.UpdateTexture(texture, pixels, 0, 0, 0, (uint)size.Width, (uint)size.Height, 1, 0, 0);
            var view = device.CreateTextureView(texture);
            _objects.Add(view);
            return view;
        }
    }

    /// <summary>Creates one texture with both planes, as a hardware decoder does. The frame is in its last layer.</summary>
    /// <param name="device">The device, which has the format.</param>
    /// <param name="format">NV12 for 8 bits, or P010 for the upper 10 bits of 16.</param>
    /// <param name="layers">How many frames the texture has.</param>
    public VideoTextures CreatePlanarTexture(GraphicsDevice device, PixelFormat format, uint layers)
    {
        var (width, height) = ((uint)PlaneSize.Width, (uint)PlaneSize.Height);
        var texture = device.CreateTexture(TextureDescription.Texture2D(width, height, 1, layers, format, TextureUsage.Sampled));
        _objects.Add(texture);
        var rowLength = PlaneSize.Width * (format == PixelFormat.P010 ? 2 : 1);
        byte[] pixels = [.. RemovePadding(_y, _strides.Y, rowLength), .. RemovePadding(_u, _strides.Chroma, rowLength)];
        for (var layer = 0u; layer < layers; layer++)
        {
            device.UpdateTexture(texture, layer == layers - 1 ? pixels : new byte[pixels.Length], 0, 0, 0, width, height, 1, 0, layer);
        }
        return new(Create(0), Create(1));

        TextureView Create(int plane)
        {
            var view = device.CreatePlaneView(texture, plane, layers - 1);
            _objects.Add(view);
            return view;
        }
    }

    private static byte[] RemovePadding(byte[] plane, int stride, int rowLength)
    {
        var result = new byte[plane.Length / stride * rowLength];
        for (var i = 0; i < plane.Length / stride; i++)
        {
            plane.AsSpan(i * stride, rowLength).CopyTo(result.AsSpan(i * rowLength));
        }
        return result;
    }

    public void Dispose()
    {
        for (var i = _objects.Count - 1; i >= 0; i--)
        {
            _objects[i].Dispose();
        }
        _objects.Clear();
    }
}
