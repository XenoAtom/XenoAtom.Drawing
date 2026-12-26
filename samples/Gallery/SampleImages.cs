using System.Runtime.InteropServices;
using XenoAtom.Drawing;

namespace Gallery;

/// <summary>Images for the pages. They are computed, so there is no file, and no license of a photo.</summary>
internal static class SampleImages
{
    /// <summary>Gets a landscape of 720 × 480 pixels.</summary>
    public static Bitmap Landscape { get; } = CreateLandscape(new Size32(720, 480));

    /// <summary>Gets the face of a cat with 11 × 8 pixels, on a transparent ground.</summary>
    public static Bitmap Cat { get; } = CreatePixelArt(
        "#.........#",
        "##.......##",
        "###########",
        "##o#####o##",
        "##o#####o##",
        "####-n-####",
        ".##-----##.",
        "...#####...");

    /// <summary>Gets the same cat with closed eyes.</summary>
    public static Bitmap SleepyCat { get; } = CreatePixelArt(
        "#.........#",
        "##.......##",
        "###########",
        "###########",
        "##o#####o##",
        "####-n-####",
        ".##-----##.",
        "...#####...");

    private static Bitmap CreateLandscape(Size32 size) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, size, static (bytes, size) =>
    {
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bytes);
        Color top = Color.Parse("#2a3f7a"), middle = Color.Parse("#e0708a"), bottom = Color.Parse("#ffd08a"), night = Color.Parse("#1a2145");
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                // The sky, with a sun and its glow
                double u = (double)x / size.Height, v = (double)y / size.Height;
                var color = v < 0.35 ? Mix(top, middle, v / 0.35) : Mix(middle, bottom, (v - 0.35) / 0.3);
                var distance = PointF64.Distance(new(u, v), new(1.02, 0.44));
                color = Mix(color, Colors.LightYellow, 0.75 * Math.Exp(-distance * 7));
                color = Mix(color, Colors.White, (0.075 - distance) * size.Height);

                // Five ranges of mountains. The near ones are darker
                for (var i = 0; i < 5; i++)
                {
                    var ridge = 0.5 + i * 0.1
                        + 0.055 * Math.Sin(u * (3.1 + i * 1.3) + i * 2.4)
                        + 0.028 * Math.Sin(u * (8.7 + i * 2.1) + i * 5.1)
                        + 0.008 * Math.Sin(u * (31 + i * 9) + i);
                    var mountain = Mix(Mix(middle, night, 0.25 + i * 0.17), bottom, Math.Max(0, 0.35 - i * 0.07 - (v - ridge)));
                    color = Mix(color, mountain, (v - ridge) * size.Height);
                }
                pixels[y * size.Width + x] = (ColorRgba8)color;
            }
        }
    });

    private static Color Mix(Color from, Color to, double amount) => Color.Lerp(from, to, Math.Clamp(amount, 0, 1));

    private static Bitmap CreatePixelArt(params string[] rows)
        => Bitmap.Create(new Size32(rows[0].Length, rows.Length), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, rows, static (bytes, rows) =>
        {
            var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bytes);
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = rows[i / rows[0].Length][i % rows[0].Length] switch
                {
                    '#' => (ColorRgba8)Colors.MediumSlateBlue,
                    'o' => (ColorRgba8)Colors.MidnightBlue,
                    'n' => (ColorRgba8)Colors.DeepPink,
                    '-' => (ColorRgba8)Colors.Lavender,
                    _ => default,
                };
            }
        });
}
