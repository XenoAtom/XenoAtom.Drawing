using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using SkiaSharp;
using XenoAtom.Drawing.Tests.Codecs;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>
/// Animations of 640 × 360 pixels, whose 10 frames are all shown once: a view that moves over a photo, where each frame is new, and a window of which
/// a small area changes. SkiaSharp reads animated GIF files, but no animated PNG files.
/// </summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[MemoryDiagnoser(displayGenColumns: false)]
[WideVectors]
public class AnimationBenchmarks
{
    private const int FrameCount = 10;
    private static readonly Size32 s_size = new(640, 360);

    // The area of the window that changes
    private static readonly Rect32 s_changes = new(300, 100, 540, 220);

    private readonly SKImageInfo _info = new(s_size.Width, s_size.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
    private readonly SKBitmap _skiaTarget;
    private readonly WritableBitmap _target = new(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private byte[] _photoGif = null!;
    private byte[] _windowGif = null!;
    private byte[] _photoPng = null!;
    private byte[] _windowPng = null!;

    public AnimationBenchmarks() => _skiaTarget = new(_info);

    [GlobalSetup]
    public void Setup()
    {
        var photo = BenchmarkImages.CreatePhoto(new(s_size.Width + 8 * FrameCount, s_size.Height + 4 * FrameCount));
        var window = BenchmarkImages.CreateWindow(new(s_size.Width, s_size.Height + 40 * FrameCount));
        var photos = Enumerable.Range(0, FrameCount).Select(i => Cut(photo, new(new Point32(8 * i, 4 * i), s_size))).ToArray();
        var windows = Enumerable.Range(0, FrameCount).Select(i => i == 0 ? Cut(window, new(Point32.Zero, s_size)) : Cut(window, new(new Point32(s_changes.Left, s_changes.Top + 40 * i), s_changes.Size))).ToArray();
        _photoGif = CreateGif(photos);
        _windowGif = CreateGif(windows);
        _photoPng = CreatePng(photos);
        _windowPng = CreatePng(windows);
        Console.WriteLine($"// GIF {_photoGif.Length:N0} and {_windowGif.Length:N0} bytes, PNG {_photoPng.Length:N0} and {_windowPng.Length:N0}.");
    }

    [Benchmark, BenchmarkCategory("GIF, photo")]
    public void PlayPhotoGif() => Play(BitmapCodecs.Gif, _photoGif);

    [Benchmark(Baseline = true), BenchmarkCategory("GIF, photo")]
    public void PlayPhotoGif_Skia() => PlayWithSkia(_photoGif);

    [Benchmark, BenchmarkCategory("GIF, window")]
    public void PlayWindowGif() => Play(BitmapCodecs.Gif, _windowGif);

    [Benchmark(Baseline = true), BenchmarkCategory("GIF, window")]
    public void PlayWindowGif_Skia() => PlayWithSkia(_windowGif);

    [Benchmark, BenchmarkCategory("PNG, photo")]
    public void PlayPhotoPng() => Play(BitmapCodecs.Png, _photoPng);

    [Benchmark, BenchmarkCategory("PNG, window")]
    public void PlayWindowPng() => Play(BitmapCodecs.Png, _windowPng);

    private void Play(IBitmapCodec codec, byte[] data)
    {
        using var decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(data, isFinalBlock: true);
        for (var i = 0; i < FrameCount; i++)
        {
            if (!decoder.Decode(i, _target).IsFinal)
            {
                throw new InvalidOperationException("A frame is missing.");
            }
        }
    }

    // Each frame is drawn over the one before it, which is still in the target.
    private void PlayWithSkia(byte[] data)
    {
        using var stream = new SKMemoryStream(data);
        using var codec = SKCodec.Create(stream);
        for (var i = 0; i < FrameCount; i++)
        {
            if (codec.GetPixels(_info, _skiaTarget.GetPixels(), new SKCodecOptions(i, i - 1)) != SKCodecResult.Success)
            {
                throw new InvalidOperationException("SkiaSharp cannot decode a frame.");
            }
        }
    }

    private static Bitmap Cut(Bitmap bitmap, Rect32 area) => Bitmap.Create(area.Size, bitmap.Format, bitmap.Alpha, 0, (pixels, _) =>
    {
        for (var y = 0; y < area.Height; y++)
        {
            bitmap.GetRow(area.Top + y).Slice(area.Left * 4, area.Width * 4).CopyTo(pixels[(y * area.Width * 4)..]);
        }
    });

    // The first frame is whole. A smaller one is in the area that changes.
    private static Rect32 GetArea(Bitmap frame) => frame.Size == s_size ? new(Point32.Zero, s_size) : s_changes;

    // Six steps of each color, with a pattern that hides them. Every other frame leaves out the pixels that are the same as before, as programs do that
    // make files smaller.
    private static byte[] CreateGif(Bitmap[] frames)
    {
        ReadOnlySpan<byte> pattern = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
        var palette = new byte[256 * 3];
        for (var i = 0; i < 216; i++)
        {
            (palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2]) = ((byte)(i / 36 * 51), (byte)(i / 6 % 6 * 51), (byte)(i % 6 * 51));
        }
        const byte transparent = 255;
        var builder = new GifBuilder(s_size.Width, s_size.Height, palette).AddLoops(0);
        byte[]? last = null;
        foreach (var frame in frames)
        {
            var pixels = new byte[frame.Width * frame.Height];
            for (var i = 0; i < pixels.Length; i++)
            {
                var color = frame.Pixels.Slice(i * 4, 3);
                var threshold = pattern[i / frame.Width % 4 * 4 + i % frame.Width % 4];
                pixels[i] = (byte)(Reduce(color[0], threshold) * 36 + Reduce(color[1], threshold) * 6 + Reduce(color[2], threshold));
            }
            var stored = pixels.ToArray();
            if (last?.Length == pixels.Length)
            {
                for (var i = 0; i < stored.Length; i++)
                {
                    stored[i] = stored[i] == last[i] ? transparent : stored[i];
                }
            }
            builder.AddControl(1, 4, transparent).AddFrame(GetArea(frame), stored);
            last = pixels;
        }
        return builder.ToArray();

        static int Reduce(byte value, byte threshold) => (value * 16 + threshold * 51 + 25) / (51 * 16);
    }

    // The pixels are those of a file that the library writes for each frame.
    private static byte[] CreatePng(Bitmap[] frames)
    {
        var builder = new ApngBuilder(s_size, colorType: 2).AddAnimation(frames.Length);
        for (var i = 0; i < frames.Length; i++)
        {
            var file = frames[i].Encode(PngEncodeOptions.Default);
            if (file[25] != 2)
            {
                throw new InvalidOperationException("The frame has another kind of pixels.");
            }
            builder.AddControl(GetArea(frames[i]));
            for (var position = 8; position < file.Length;)
            {
                var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(position));
                if (file.AsSpan(position + 4, 4).SequenceEqual("IDAT"u8))
                {
                    var content = file.AsSpan(position + 8, length);
                    if (i == 0)
                    {
                        builder.AddChunk("IDAT", content);
                    }
                    else
                    {
                        var number = BinaryPrimitives.ReverseEndianness(builder.Number++);
                        builder.AddChunk("fdAT", [.. MemoryMarshal.AsBytes(new ReadOnlySpan<int>(in number)), .. content]);
                    }
                }
                position += 12 + length;
            }
        }
        return builder.ToArray();
    }
}
