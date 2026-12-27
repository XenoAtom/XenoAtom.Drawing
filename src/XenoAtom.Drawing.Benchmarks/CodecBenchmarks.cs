using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using SkiaSharp;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>
/// Files of 2048 × 1365 pixels, beside SkiaSharp, which has libpng, libjpeg-turbo and libwebp inside. Both decode to red, green, blue and alpha with
/// 8 bits, and encode with the same settings.
/// </summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[MemoryDiagnoser(displayGenColumns: false)]
[WideVectors]
public class CodecBenchmarks
{
    private static readonly Size32 s_size = new(2048, 1365);

    private readonly SKImageInfo _info = new(s_size.Width, s_size.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
    private Bitmap _photo = null!;
    private Bitmap _window = null!;
    private SKBitmap _skiaPhoto = null!;
    private SKBitmap _skiaWindow = null!;
    private readonly WritableBitmap _target = new(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private byte[] _jpeg = null!;
    private byte[] _photoPng = null!;
    private byte[] _windowPng = null!;
    private byte[] _webP = null!;
    private byte[] _photoWebP = null!;
    private byte[] _windowWebP = null!;

    [GlobalSetup]
    public void Setup()
    {
        _photo = BenchmarkImages.CreatePhoto(s_size);
        _window = BenchmarkImages.CreateWindow(s_size);
        _jpeg = _photo.Encode(JpegEncodeOptions.Default);
        _photoPng = _photo.Encode(PngEncodeOptions.Default);
        _windowPng = _window.Encode(PngEncodeOptions.Default);
        _skiaPhoto = ToSkia(_photo);
        _skiaWindow = ToSkia(_window);
        _webP = EncodeWebP(_skiaPhoto, new(SKWebpEncoderCompression.Lossy, 80));
        _photoWebP = EncodeWebP(_skiaPhoto, new(SKWebpEncoderCompression.Lossless, 75));
        _windowWebP = EncodeWebP(_skiaWindow, new(SKWebpEncoderCompression.Lossless, 75));
        Console.WriteLine($"// WebP {_webP.Length:N0}, and without loss {_photoWebP.Length:N0} and {_windowWebP.Length:N0}.");
        Console.WriteLine($"// JPEG {_jpeg.Length:N0} bytes, PNG {_photoPng.Length:N0} and {_windowPng.Length:N0}. "
            + $"SkiaSharp writes {EncodeJpeg(_skiaPhoto):N0}, {EncodePng(_skiaPhoto):N0} and {EncodePng(_skiaWindow):N0}.");
    }

    [Benchmark, BenchmarkCategory("Decode JPEG")]
    public Bitmap DecodeJpeg() => Bitmap.Decode(_jpeg);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode JPEG")]
    public void DecodeJpeg_Skia() => DecodeWithSkia(_jpeg);

    [Benchmark, BenchmarkCategory("Decode JPEG")]
    public Bitmap DecodeJpeg_Quarter() => Bitmap.Decode(_jpeg, new BitmapDecodeOptions { MinSize = new(s_size.Width / 4, 0) });

    [Benchmark, BenchmarkCategory("Decode JPEG")]
    public void DecodeJpeg_InParts() => DecodeInParts(BitmapCodecs.Jpeg, _jpeg);

    [Benchmark, BenchmarkCategory("Decode PNG, photo")]
    public Bitmap DecodePhotoPng() => Bitmap.Decode(_photoPng);

    [Benchmark, BenchmarkCategory("Decode PNG, photo")]
    public void DecodePhotoPng_InParts() => DecodeInParts(BitmapCodecs.Png, _photoPng);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode PNG, photo")]
    public void DecodePhotoPng_Skia() => DecodeWithSkia(_photoPng);

    [Benchmark, BenchmarkCategory("Decode PNG, window")]
    public Bitmap DecodeWindowPng() => Bitmap.Decode(_windowPng);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode PNG, window")]
    public void DecodeWindowPng_Skia() => DecodeWithSkia(_windowPng);

    [Benchmark, BenchmarkCategory("Decode WebP")]
    public Bitmap DecodeWebP() => Bitmap.Decode(_webP);

    [Benchmark, BenchmarkCategory("Decode WebP")]
    public void DecodeWebP_InParts() => DecodeInParts(BitmapCodecs.WebP, _webP);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode WebP")]
    public void DecodeWebP_Skia() => DecodeWithSkia(_webP);

    [Benchmark, BenchmarkCategory("Decode WebP without loss, photo")]
    public Bitmap DecodePhotoWebP() => Bitmap.Decode(_photoWebP);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode WebP without loss, photo")]
    public void DecodePhotoWebP_Skia() => DecodeWithSkia(_photoWebP);

    [Benchmark, BenchmarkCategory("Decode WebP without loss, window")]
    public Bitmap DecodeWindowWebP() => Bitmap.Decode(_windowWebP);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode WebP without loss, window")]
    public void DecodeWindowWebP_Skia() => DecodeWithSkia(_windowWebP);

    [Benchmark, BenchmarkCategory("Encode JPEG")]
    public byte[] EncodeJpeg() => _photo.Encode(JpegEncodeOptions.Default);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode JPEG")]
    public long EncodeJpeg_Skia() => EncodeJpeg(_skiaPhoto);

    [Benchmark, BenchmarkCategory("Encode PNG, photo")]
    public byte[] EncodePhotoPng() => _photo.Encode(PngEncodeOptions.Default);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode PNG, photo")]
    public long EncodePhotoPng_Skia() => EncodePng(_skiaPhoto);

    [Benchmark, BenchmarkCategory("Encode PNG, window")]
    public byte[] EncodeWindowPng() => _window.Encode(PngEncodeOptions.Default);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode PNG, window")]
    public long EncodeWindowPng_Skia() => EncodePng(_skiaWindow);

    // As a file that arrives, where each part is shown at once
    private void DecodeInParts(IBitmapCodec codec, byte[] data)
    {
        using var decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
        const int partLength = 32 * 1024;
        for (var position = 0; position < data.Length; position += partLength)
        {
            var length = Math.Min(partLength, data.Length - position);
            decoder.Update(data.AsSpan(position, length), isFinalBlock: position + length == data.Length);
            decoder.Decode(0, _target);
        }
    }

    private void DecodeWithSkia(byte[] data)
    {
        using var stream = new SKMemoryStream(data);
        using var codec = SKCodec.Create(stream);
        using var bitmap = new SKBitmap(_info);
        if (codec.GetPixels(_info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            throw new InvalidOperationException("SkiaSharp cannot decode the file.");
        }
    }

    private static long EncodeJpeg(SKBitmap bitmap)
    {
        using var pixels = bitmap.PeekPixels();
        using var data = pixels.Encode(new SKJpegEncoderOptions(90, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore));
        return GetLength(data);
    }

    private static long EncodePng(SKBitmap bitmap)
    {
        using var pixels = bitmap.PeekPixels();
        using var data = pixels.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6));
        return GetLength(data);
    }

    private static byte[] EncodeWebP(SKBitmap bitmap, SKWebpEncoderOptions options)
    {
        using var pixels = bitmap.PeekPixels();
        using var data = pixels.Encode(options);
        return data?.ToArray() ?? throw new InvalidOperationException("SkiaSharp cannot encode the image.");
    }

    private static long GetLength(SKData? data) => data?.Size ?? throw new InvalidOperationException("SkiaSharp cannot encode the image.");

    private SKBitmap ToSkia(Bitmap bitmap)
    {
        var result = new SKBitmap(_info);
        bitmap.Pixels.CopyTo(result.GetPixelSpan());
        return result;
    }
}
