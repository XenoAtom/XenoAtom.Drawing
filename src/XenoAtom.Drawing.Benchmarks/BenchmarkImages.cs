namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Images that are the same in each run, and need no files.</summary>
internal static class BenchmarkImages
{
    /// <summary>Creates an image like a photo: large and small shapes without sharp borders, and some noise.</summary>
    public static Bitmap CreatePhoto(Size32 size) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, size, static (pixels, size) =>
    {
        var random = new Random(1);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var (value, weight, scale) = (0.0, 0.5, 1 / 256.0);
                for (var i = 0; i < 6; i++)
                {
                    value += weight * GetNoise(x * scale, y * scale, i);
                    weight /= 2;
                    scale *= 2;
                }
                var light = 40 + 200 * value + random.Next(-2, 3);
                var tint = GetNoise(x / 300.0, y / 300.0, 9);
                var pixel = pixels.Slice((y * size.Width + x) * 4, 4);
                pixel[0] = (byte)Math.Clamp(light * (0.7 + 0.5 * tint), 0, 255);
                pixel[1] = (byte)Math.Clamp(light, 0, 255);
                pixel[2] = (byte)Math.Clamp(light * (1.2 - 0.5 * tint), 0, 255);
                pixel[3] = 255;
            }
        }
    });

    /// <summary>Creates an image like a window: areas of one color, lines, and small marks like letters.</summary>
    public static Bitmap CreateWindow(Size32 size) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, size, static (pixels, size) =>
    {
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var isBar = x < 240;
                var isLine = y % 40 == 0 || x == 240;
                var hash = Hash(x / 9, y / 40, 3);
                var isLetter = y % 40 is > 12 and < 26 && x % 400 > 30 && hash % 6 != 0 && (Hash(x % 9, y % 40, (int)(hash % 30)) & 3) == 0 && x % 9 < 7;
                var gray = isLetter ? 40 + x % 3 * 40 : isLine ? 210 : isBar ? 240 : 252;
                var pixel = pixels.Slice((y * size.Width + x) * 4, 4);
                pixel[0] = (byte)gray;
                pixel[1] = (byte)gray;
                pixel[2] = (byte)Math.Min(255, gray + (isBar ? 10 : 0));
                pixel[3] = 255;
            }
        }
    });

    // Random numbers from 0 to 1 at whole coordinates, and smooth ways between them.
    private static double GetNoise(double x, double y, int seed)
    {
        var (column, row) = ((int)x, (int)y);
        var (right, down) = (Smooth(x - column), Smooth(y - row));
        var top = double.Lerp(Get(column, row), Get(column + 1, row), right);
        var bottom = double.Lerp(Get(column, row + 1), Get(column + 1, row + 1), right);
        return double.Lerp(top, bottom, down);

        double Get(int x, int y) => Hash(x, y, seed) / (double)uint.MaxValue;

        static double Smooth(double value) => value * value * (3 - 2 * value);
    }

    private static uint Hash(int x, int y, int seed)
    {
        var hash = (uint)x * 0x9E3779B1 ^ (uint)y * 0x85EBCA77 ^ (uint)seed * 0xC2B2AE3D;
        hash = (hash ^ hash >> 15) * 0x2C1B3C6D;
        hash = (hash ^ hash >> 12) * 0x297A2D39;
        return hash ^ hash >> 15;
    }
}
