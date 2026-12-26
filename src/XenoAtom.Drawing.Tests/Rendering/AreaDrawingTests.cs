using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests <see cref="RenderOptions.Area"/> without a GPU: its pixels have the bytes of a complete frame, and all others stay.</summary>
[TestClass]
public sealed class AreaDrawingTests
{
    private static readonly Size32 s_size = new(300, 200);

    private readonly BitmapRenderer _renderer = new();
    private readonly PictureRecorder _recorder = new();

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, BlendSpace.EncodedSrgb)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, BlendSpace.Linear)]
    public void Area_IsAsInACompleteFrame(BitmapFormat format, BitmapAlpha alpha, BlendSpace blendSpace)
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < 30; i++)
        {
            LayerDrawingTests.DrawRandomLayers(_recorder, new(i), 40, maxBlur: i / 3 % 2 == 0 ? 0 : 30);
            var options = CreateOptions(i) with { BlendSpace = blendSpace };
            Check(_renderer, new(s_size, format, alpha), options, CreateArea(random, s_size), $"Picture {i}");
        }
    }

    [TestMethod]
    public void AreaInParts_IsAsInACompleteFrame()
    {
        // With so few items or edges, a part of the area is divided again. The borders of these parts are somewhere else than the ones of the target.
        var random = new RandomNumbers(8);
        for (var i = 0; i < 12; i++)
        {
            LayerDrawingTests.DrawRandomLayers(_recorder, new(100 + i), 60);
            var options = CreateOptions(i);
            var limits = CellLimits.Default with { Divisions = int.MaxValue };
            limits = i % 2 == 0 ? limits with { Items = LayerDrawingTests.GetMostItemsOfACell(_recorder, options.Transform) } : limits with { Edges = 200 };
            Check(new(limits), new(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), options, CreateArea(random, s_size), $"Picture {i}, {limits}");
        }
    }

    [TestMethod]
    public void AreaOfAVeryWideTarget_IsAsInACompleteFrame()
    {
        // A target that is wider than a million pixels is always drawn in parts. The area is in two of them, and a blur reads both.
        const int width = (1 << 20) + 501;
        _recorder.FillRect(new(-10, 3.5, width + 10, 12), Colors.Teal);
        _recorder.StrokeLine(new(0, 0), new(width, 20), new Stroke(3), Colors.Gold);
        _recorder.DrawBackdrop(new RectF64(width / 2 - 80, 0, width / 2 + 70, 20), new Backdrop { Blur = 9 });
        var area = new PixelArea(new Rect32(width / 2 - 100, 2, width / 2 + 90, 17)).Union(new Rect32(width - 7, 5, width + 50, 13)).Union(new Rect32(3, 0, 5, 20));
        Assert.AreEqual(3, area.Count);
        Check(_renderer, new(new(width, 20), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), new() { Background = Colors.White }, area, "Wide");
    }

    [TestMethod]
    public void WritableBitmap_ChangesOnlyInTheArea()
    {
        LayerDrawingTests.DrawRandomLayers(_recorder, new(3), 40);
        var options = new RenderOptions { Background = Colors.White };
        var expected = _recorder.Finish().ToBitmap(s_size.Width, s_size.Height, options);
        LayerDrawingTests.DrawRandomLayers(_recorder, new(3), 40);
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var (first, second) = (new Rect32(5, 6, 40, 50), new Rect32(250, 170, 299, 181));
        foreach (var (area, changes) in ((PixelArea, Rect32)[])[(first, first), (new PixelArea(first).Union(second), new(5, 6, 299, 181)), (new Rect32(280, -5, 400, 10), new(280, 0, 300, 10))])
        {
            var before = target.ToBitmap();
            var revision = target.Revision;
            _renderer.Render(target, _recorder, options with { Area = area });
            using var reader = target.LockRead();
            Assert.AreEqual(changes, reader.GetChangesSince(revision));
            for (var y = 0; y < s_size.Height; y++)
            {
                for (var x = 0; x < s_size.Width; x++)
                {
                    var pixels = (Contains(area, x, y) ? expected : before).Pixels;
                    Assert.AreEqual(GetPixel(pixels, s_size.Width, x, y), GetPixel(reader.Pixels, s_size.Width, x, y), $"Area {area}, pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void NewBitmap_IsTransparentBesideTheArea()
    {
        _recorder.FillRect(new(0, 0, 40, 40), Colors.Red);
        var picture = _recorder.Finish();
        foreach (var background in (Color?[])[Colors.White, null])
        {
            var bitmap = picture.ToBitmap(40, 40, new() { Background = background, Area = new Rect32(10, 12, 20, 33) });
            Assert.AreEqual(BitmapAlpha.Straight, bitmap.Alpha);
            for (var y = 0; y < 40; y++)
            {
                for (var x = 0; x < 40; x++)
                {
                    Assert.AreEqual(x is >= 10 and < 20 && y is >= 12 and < 33 ? new ColorRgba8(255, 0, 0) : default, GetPixel(bitmap.Pixels, 40, x, y), $"Pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void EmptyArea_ChangesNothing()
    {
        _recorder.FillRect(new(0, 0, 100, 100), Colors.Red);
        var target = new WritableBitmap(new(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var revision = target.Revision;
        foreach (var area in (PixelArea[])[PixelArea.Empty, new Rect32(100, 0, 110, 10), new Rect32(-10, -10, 0, 0), new Rect32(int.MinValue, 0, 0, int.MaxValue)])
        {
            var options = new RenderOptions { Background = Colors.White, Area = area };
            _renderer.Render(target, _recorder, options);
            Assert.AreEqual(revision, target.Revision, $"{area}");
            var pixels = new byte[40000];
            _renderer.Render(new BitmapSpan(pixels, new(100, 100), 400, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), _recorder, options);
            Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept((byte)0), $"{area}");
        }
    }

    [TestMethod]
    public void AreaWithoutABackground_IsRefused()
    {
        _recorder.FillRect(new(0, 0, 100, 100), Colors.Red);
        var target = new WritableBitmap(new(100, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        foreach (var area in (PixelArea[])[PixelArea.Empty, new Rect32(0, 0, 10, 10), new Rect32(0, 0, 100, 100)])
        {
            var options = new RenderOptions { Area = area };
            var pixels = new byte[40000];
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => _renderer.Render(target, _recorder, options)).ParamName);
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(
                () => _renderer.Render(new BitmapSpan(pixels, new(100, 100), 400, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), _recorder, options)).ParamName);
            Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept((byte)0), $"{area}");
        }
        Assert.IsFalse(target.ToBitmap().Pixels.ContainsAnyExcept((byte)0));
    }

    [TestMethod]
    public void NextFrames_AllocateNothing()
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        LayerDrawingTests.DrawRandomLayers(_recorder, new(5), 200);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.Teal };
        _renderer.Render(target, picture, options);
        options = options with { Area = new PixelArea(new Rect32(5, 6, 40, 50)).Union(new Rect32(250, 170, 299, 181)) };
        _renderer.Render(target, picture, options);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5; i++)
        {
            _renderer.Render(target, picture, options);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static RenderOptions CreateOptions(int index) => (index % 3) switch
    {
        0 => new() { Background = Colors.White },
        1 => new() { Background = Colors.Gold.WithAlpha(0.5f), Transform = Matrix3x2F64.CreateScale(1.25) },
        _ => new() { Background = default(Color), Transform = Matrix3x2F64.CreateRotation(0.1) },
    };

    private static PixelArea CreateArea(RandomNumbers random, Size32 size)
    {
        var area = PixelArea.Empty;
        for (var i = 1 + random.NextInt(5); i > 0; i--)
        {
            var length = random.NextInt(3) == 0 ? 120 : 30;
            area = area.Union(Rect32.FromSize(random.NextInt(size.Width + 10) - 10, random.NextInt(size.Height + 10) - 10, 1 + random.NextInt(length), 1 + random.NextInt(length)));
        }
        return area;
    }

    private static bool Contains(in PixelArea area, int x, int y)
    {
        for (var i = 0; i < area.Count; i++)
        {
            if (area[i].Contains(new Point32(x, y)))
            {
                return true;
            }
        }
        return false;
    }

    private static ColorRgba8 GetPixel(ReadOnlySpan<byte> pixels, int width, int x, int y) => MemoryMarshal.Cast<byte, ColorRgba8>(pixels)[y * width + x];

    // Draws the recorder into all pixels, and into an area of others that contain anything.
    private void Check(BitmapRenderer renderer, Target target, RenderOptions options, PixelArea area, string message)
    {
        var (size, format, alpha) = target;
        var stride = size.Width * format.BytesPerPixel;
        var before = new byte[stride * size.Height];
        new Random(1).NextBytes(before);
        var (expected, actual) = (before.ToArray(), before.ToArray());
        _renderer.Render(new BitmapSpan(expected, size, stride, format, alpha), _recorder, options);
        renderer.Render(new BitmapSpan(actual, size, stride, format, alpha), _recorder, options with { Area = area });
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                if (!Contains(area, x, y))
                {
                    GetBytes(before, x, y).CopyTo(GetBytes(expected, x, y));
                }
            }
            if (!expected.AsSpan(y * stride, stride).SequenceEqual(actual.AsSpan(y * stride, stride)))
            {
                var x = expected.AsSpan(y * stride, stride).CommonPrefixLength(actual.AsSpan(y * stride, stride)) / format.BytesPerPixel;
                Assert.Fail($"{message}, area {area}, pixel {x}, {y}, in the area: {Contains(area, x, y)}: {Convert.ToHexString(GetBytes(actual, x, y))} and not {Convert.ToHexString(GetBytes(expected, x, y))}");
            }
        }

        Span<byte> GetBytes(byte[] pixels, int x, int y) => pixels.AsSpan(y * stride + x * format.BytesPerPixel, format.BytesPerPixel);
    }

    private readonly record struct Target(Size32 Size, BitmapFormat Format, BitmapAlpha Alpha);
}
