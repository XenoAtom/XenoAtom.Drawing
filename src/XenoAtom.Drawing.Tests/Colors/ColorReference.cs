using System.Buffers.Binary;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>The formulas of colors, written once more with <see cref="double"/> and for one pixel at a time.</summary>
internal static class ColorReference
{
    public static double Decode(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    public static double Encode(double value) => value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;

    public static double GetLuminance(double red, double green, double blue) => 0.2126390058715 * red + 0.7151686787677 * green + 0.0721923153607 * blue;

    /// <summary>Gets linear light with the primaries of sRGB from the one with those of Display P3. The numbers are the ones of CSS Color 4.</summary>
    public static double[] FromDisplayP3(double red, double green, double blue) =>
    [
        1.2249401762805598 * red - 0.2249401762805598 * green,
        -0.0420569547096881 * red + 1.0420569547096881 * green,
        -0.0196375545903344 * red - 0.0786360455506319 * green + 1.0982736001409663 * blue,
    ];

    /// <summary>Gets linear light with the primaries of Display P3 from the one with those of sRGB.</summary>
    public static (double Red, double Green, double Blue) ToDisplayP3(double red, double green, double blue) => (
        0.8224619687143623 * red + 0.1775380312856377 * green,
        0.0331941988509616 * red + 0.9668058011490384 * green,
        0.0170826307211200 * red + 0.0723974406639634 * green + 0.9105199286149166 * blue);

    /// <summary>Gets the linear light of a pixel, not multiplied by its alpha.</summary>
    public static double[] Read(Bitmap bitmap, int x, int y)
    {
        var size = bitmap.Format.BytesPerPixel;
        var pixel = bitmap.GetRow(y).Slice(x * size, size);
        var divisor = bitmap.Alpha == BitmapAlpha.PremultipliedEncoded && size == 4 ? pixel[3] : 255.0;
        double[] color;
        switch (bitmap.Format)
        {
            case BitmapFormat.Rgba8Srgb:
                color = [Light(pixel[0]), Light(pixel[1]), Light(pixel[2]), pixel[3] / 255.0];
                break;
            case BitmapFormat.Rgba8DisplayP3:
                color = [.. FromDisplayP3(Light(pixel[0]), Light(pixel[1]), Light(pixel[2])), pixel[3] / 255.0];
                break;
            case BitmapFormat.Bgra8Srgb:
                color = [Light(pixel[2]), Light(pixel[1]), Light(pixel[0]), pixel[3] / 255.0];
                break;
            case BitmapFormat.Gray8Srgb:
                var gray = Decode(pixel[0] / 255.0);
                color = [gray, gray, gray, 1];
                break;
            case BitmapFormat.Rgb10Srgb:
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(pixel);
                color = [Decode((bits & 1023) / 1023.0), Decode((bits >> 10 & 1023) / 1023.0), Decode((bits >> 20 & 1023) / 1023.0), 1];
                break;
            default:
                color = [ReadHalf(pixel), ReadHalf(pixel[2..]), ReadHalf(pixel[4..]), ReadHalf(pixel[6..])];
                break;
        }
        if (IsMultipliedLight(bitmap))
        {
            var alpha = color[3];
            color = alpha == 0 ? [0, 0, 0, 0] : [color[0] / alpha, color[1] / alpha, color[2] / alpha, alpha];
        }
        return color;

        double Light(byte number) => divisor == 0 ? 0 : Decode(Math.Min(number / divisor, 1));

        static double ReadHalf(ReadOnlySpan<byte> data) => (double)BinaryPrimitives.ReadHalfLittleEndian(data);
    }

    private static bool IsMultipliedLight(Bitmap bitmap)
        => bitmap.Alpha == BitmapAlpha.PremultipliedLinear || bitmap.Alpha == BitmapAlpha.PremultipliedEncoded && bitmap.Format.IsLinear;

    /// <summary>Checks that a pixel is the nearest one to a color in linear light. In the middle between two, both are fine.</summary>
    /// <param name="color">Red, green, blue and alpha, not multiplied by it.</param>
    /// <param name="bitmap">The bitmap with the pixel.</param>
    /// <param name="x">The column of the pixel.</param>
    /// <param name="y">The row of the pixel.</param>
    /// <param name="message">What to say when it is another one.</param>
    /// <param name="tolerance">How far the result may be beside the middle between two numbers. 1 is the distance of two numbers.</param>
    /// <param name="share">For half floats, how many times the tolerance of the largest component is also the one of the others.</param>
    public static void AssertNearest(ReadOnlySpan<double> color, Bitmap bitmap, int x, int y, string message, double tolerance = 0.005, double share = 0)
    {
        var (red, green, blue, alpha) = (color[0], color[1], color[2], bitmap.Alpha == BitmapAlpha.Opaque ? 1 : color[3]);
        if (IsMultipliedLight(bitmap))
        {
            (red, green, blue) = (red * alpha, green * alpha, blue * alpha);
        }
        var size = bitmap.Format.BytesPerPixel;
        var pixel = bitmap.GetRow(y).Slice(x * size, size);
        switch (bitmap.Format)
        {
            case BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3:
                var (first, third) = bitmap.Format == BitmapFormat.Bgra8Srgb ? (2, 0) : (0, 2);
                if (bitmap.Format == BitmapFormat.Rgba8DisplayP3)
                {
                    (red, green, blue) = ToDisplayP3(red, green, blue);
                }
                var factor = bitmap.Alpha == BitmapAlpha.PremultipliedEncoded ? alpha : 1;
                Check(Math.Clamp(Encode(red), 0, 1) * factor, pixel[first], 255);
                Check(Math.Clamp(Encode(green), 0, 1) * factor, pixel[1], 255);
                Check(Math.Clamp(Encode(blue), 0, 1) * factor, pixel[third], 255);
                Check(alpha, pixel[3], 255);
                break;
            case BitmapFormat.Gray8Srgb:
                Check(Encode(GetLuminance(red, green, blue)), pixel[0], 255);
                break;
            case BitmapFormat.Rgb10Srgb:
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(pixel);
                Check(Encode(red), bits & 1023, 1023);
                Check(Encode(green), bits >> 10 & 1023, 1023);
                Check(Encode(blue), bits >> 20 & 1023, 1023);
                Assert.AreEqual(3u, bits >> 30, message);
                break;
            default:
                // In a change of primaries a small component can be the difference of two large ones. The alpha is independent.
                var largest = Math.Max(Math.Max(Math.Abs(red), Math.Abs(green)), Math.Abs(blue));
                var error = Math.ScaleB(largest, -23) + share * tolerance * GetDistance(largest);
                CheckHalf(red, pixel, error);
                CheckHalf(green, pixel[2..], error);
                CheckHalf(blue, pixel[4..], error);
                CheckHalf(alpha, pixel[6..], 0);
                break;
        }

        void Check(double expected, double stored, double max)
        {
            expected = Math.Clamp(expected, 0, 1) * max;
            Assert.IsLessThanOrEqualTo(0.5 + tolerance, Math.Abs(expected - stored), $"{message}: {stored} instead of {expected} at {x}, {y}");
        }

        void CheckHalf(double expected, ReadOnlySpan<byte> data, double error)
        {
            var stored = (double)BinaryPrimitives.ReadHalfLittleEndian(data);
            Assert.IsLessThanOrEqualTo((0.5 + tolerance) * GetDistance(expected) + error, Math.Abs(expected - stored), $"{message}: {stored} instead of {expected} at {x}, {y}");
        }

        // The distance of two numbers depends on how large they are.
        static double GetDistance(double number) => Math.Max(Math.ScaleB(1, Math.ILogB(Math.Max(Math.Abs(number), 1e-10)) - 10), Math.ScaleB(1, -24));
    }
}
