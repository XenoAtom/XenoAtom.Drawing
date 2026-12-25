using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using SkiaSharp;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Conversions of colors for 2048 × 1365 pixels, beside SkiaSharp.</summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[MemoryDiagnoser(displayGenColumns: false)]
[WideVectors]
public class BitmapColorBenchmarks
{
    private static readonly Size32 s_size = new(2048, 1365);

    private readonly SKImageInfo _srgb = new(s_size.Width, s_size.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
    private readonly SKImageInfo _linear = new(s_size.Width, s_size.Height, SKColorType.RgbaF16, SKAlphaType.Unpremul, SKColorSpace.CreateSrgbLinear());
    private Bitmap _photo = null!;
    private Bitmap _photoLinear = null!;
    private SKBitmap _skiaPhoto = null!;
    private SKBitmap _skiaPhotoLinear = null!;
    private SKBitmap _skiaResult = null!;
    private SKBitmap _skiaResultLinear = null!;
    private byte[] _jpeg = null!;

    [GlobalSetup]
    public void Setup()
    {
        _photo = BenchmarkImages.CreatePhoto(s_size).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        _photoLinear = _photo.ConvertTo(BitmapFormat.RgbaF16Linear);
        _skiaPhoto = ToSkia(_photo, _srgb);
        _skiaPhotoLinear = ToSkia(_photoLinear, _linear);
        _skiaResult = new(_srgb);
        _skiaResultLinear = new(_linear);

        // SkiaSharp writes the profile of the color space into the file.
        using var displayP3 = ToSkia(_photo, _srgb.WithAlphaType(SKAlphaType.Opaque).WithColorSpace(SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3)));
        using var pixels = displayP3.PeekPixels();
        using var data = pixels.Encode(new SKJpegEncoderOptions(90, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore));
        _jpeg = data!.ToArray();
        var profile = BitmapInfo.Read(_jpeg).Profile;
        Console.WriteLine($"// The JPEG has the profile \"{profile}\".");
        if (!profile.IsSupported || profile.IsSrgb)
        {
            throw new InvalidOperationException("The file has no colors to convert.");
        }
    }

    [Benchmark, BenchmarkCategory("JPEG, Display P3")]
    public Bitmap DecodeJpeg() => Bitmap.Decode(_jpeg);

    [Benchmark(Baseline = true), BenchmarkCategory("JPEG, Display P3")]
    public void DecodeJpeg_Skia()
    {
        using var stream = new SKMemoryStream(_jpeg);
        using var codec = SKCodec.Create(stream);
        using var bitmap = new SKBitmap(_srgb);
        Check(codec.GetPixels(_srgb, bitmap.GetPixels()) == SKCodecResult.Success);
    }

    [Benchmark, BenchmarkCategory("To linear light")]
    public Bitmap ToLinear() => _photo.ConvertTo(BitmapFormat.RgbaF16Linear);

    [Benchmark(Baseline = true), BenchmarkCategory("To linear light")]
    public void ToLinear_Skia() => Convert(_skiaPhoto, _skiaResultLinear);

    [Benchmark, BenchmarkCategory("To sRGB")]
    public Bitmap ToSrgb() => _photoLinear.ConvertTo(BitmapFormat.Rgba8Srgb);

    [Benchmark(Baseline = true), BenchmarkCategory("To sRGB")]
    public void ToSrgb_Skia() => Convert(_skiaPhotoLinear, _skiaResult);

    [Benchmark, BenchmarkCategory("Red and blue")]
    public Bitmap SwapRedBlue() => _photo.ConvertTo(BitmapFormat.Bgra8Srgb);

    private static void Convert(SKBitmap from, SKBitmap to)
    {
        using var source = from.PeekPixels();
        using var target = to.PeekPixels();
        Check(source.ReadPixels(target));
    }

    private static void Check(bool isDone)
    {
        if (!isDone)
        {
            throw new InvalidOperationException("SkiaSharp cannot convert the image.");
        }
    }

    private static SKBitmap ToSkia(Bitmap bitmap, SKImageInfo info)
    {
        var result = new SKBitmap(info);
        bitmap.Pixels.CopyTo(result.GetPixelSpan());
        return result;
    }
}
