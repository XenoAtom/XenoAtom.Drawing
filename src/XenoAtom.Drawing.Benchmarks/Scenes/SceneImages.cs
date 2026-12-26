using System.Collections.Concurrent;
using System.Numerics;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>The images of the pages. They are computed, so that no file and no right of somebody else is needed, and are the same in each run.</summary>
/// <remarks>The pixels are made once. Each call gives a new <see cref="Bitmap"/> of them, which no renderer has seen, like an image that just came from the network.</remarks>
internal static class SceneImages
{
    private static readonly ConcurrentDictionary<(string Kind, int Seed, int Width, int Height), byte[]> s_pixels = [];

    private delegate Vector4 PixelFunction(float x, float y);

    /// <summary>Creates an image like the photo of a landscape: a sky, hills behind each other, a sun and some noise.</summary>
    public static Bitmap CreatePhoto(int seed, int width, int height) => Create("photo", seed, width, height, isOpaque: true, () =>
    {
        var (sky, light, ground) = (GetTint(seed, 1), GetTint(seed, 2), GetTint(seed, 3));
        var sun = new Vector2(0.2f + 0.6f * GetRandom(seed, 0, 5), 0.1f + 0.25f * GetRandom(seed, 0, 6));
        var ratio = (float)width / height;
        return (x, y) =>
        {
            var glow = 0.05f / (0.05f + Vector2.DistanceSquared(new(x * ratio, y), new(sun.X * ratio, sun.Y)));
            var color = Vector4.Lerp(sky * 0.75f, new(0.93f, 0.9f, 0.85f, 1), y * 1.2f) + light * glow * 0.6f;
            for (var hill = 0; hill < 4; hill++)
            {
                var top = 0.38f + hill * 0.15f + 0.22f * (GetNoise(x * ratio * (1.5f + hill), hill * 7.3f, seed) - 0.5f);
                var depth = Math.Clamp((y - top) * 90, 0, 1);
                if (depth == 0)
                {
                    continue;
                }
                var bumps = 0.65f + 0.5f * GetNoise(x * ratio * 14, y * (18 + 6 * hill), seed + hill) - 0.2f * GetNoise(x * ratio * 60, y * 70, seed + 9);
                color = Vector4.Lerp(color, Vector4.Lerp(sky * 0.6f, ground, 0.25f + hill * 0.25f) * bumps, depth);
            }
            return color + new Vector4(0.05f * (GetNoise(x * width * 0.7f, y * height * 0.7f, seed + 20) - 0.5f));
        };
    });

    /// <summary>Creates an image like the photo of a product: a thing with a shine on a light ground, and its shadow.</summary>
    public static Bitmap CreateProduct(int seed, int width, int height) => Create("product", seed, width, height, isOpaque: true, () =>
    {
        var (tint, other) = (GetTint(seed, 1), GetTint(seed, 2));
        var (power, size) = (1.6f + 5 * GetRandom(seed, 0, 3), new Vector2(0.22f + 0.14f * GetRandom(seed, 0, 4), 0.24f + 0.12f * GetRandom(seed, 0, 5)));
        var stripes = 4 + 14 * GetRandom(seed, 0, 6);
        return (x, y) =>
        {
            var place = new Vector2(x - 0.5f, y - 0.48f) / size;
            var distance = MathF.Pow(MathF.Pow(Math.Abs(place.X), power) + MathF.Pow(Math.Abs(place.Y), power), 1 / power);
            var shadow = Math.Clamp(1.4f - Vector2.Distance(new(x, y * 4), new(0.52f, 3.05f)) * 3, 0, 1);
            var ground = new Vector4(0.96f - 0.05f * y) * (1 - 0.35f * shadow);
            var shine = 0.55f + 0.5f * Math.Clamp(1 - Vector2.Distance(place, new(-0.35f, -0.4f)), 0, 1);
            var pattern = GetNoise(place.X * 3, place.Y * stripes, seed) > 0.5f ? tint : other;
            return Vector4.Lerp(ground, pattern * shine * (0.9f + 0.2f * GetNoise(x * 90, y * 90, seed + 1)), Math.Clamp((1 - distance) * 0.3f * width * size.X, 0, 1));
        };
    });

    /// <summary>Creates an image like the photo of a person in a list of comments: a head and shoulders.</summary>
    public static Bitmap CreateAvatar(int seed, int size) => Create("avatar", seed, size, size, isOpaque: true, () =>
    {
        var (back, hair, shirt) = (GetTint(seed, 1), GetTint(seed, 2) * 0.45f, GetTint(seed, 3));
        var skin = Vector4.Lerp(new(0.98f, 0.82f, 0.7f, 1), new(0.42f, 0.27f, 0.19f, 1), GetRandom(seed, 0, 4));
        return (x, y) =>
        {
            var color = back * (0.75f + 0.35f * y);
            color = Cover(color, shirt, Vector2.Distance(new(x, y * 0.8f), new(0.5f, 0.98f)), 0.36f);
            color = Cover(color, hair, Vector2.Distance(new(x, y), new(0.5f, 0.38f)), 0.25f);
            return Cover(color, skin * (1.05f - 0.3f * Math.Abs(x - 0.45f)), Vector2.Distance(new(x * 1.12f, y), new(0.56f, 0.46f)), 0.21f);
        };

        Vector4 Cover(Vector4 below, Vector4 above, float distance, float radius) => Vector4.Lerp(below, above, Math.Clamp((radius - distance) * size, 0, 1));
    });

    /// <summary>Creates an image of a film: a ball that jumps over a landscape.</summary>
    public static Bitmap CreateFilm(int seed, int frame, int frameCount, int width, int height) => Create("film" + frameCount + "-" + frame, seed, width, height, isOpaque: true, () =>
    {
        var time = (float)frame / frameCount;
        var (ball, ratio, tint) = (new Vector2(0.15f + 0.7f * time, 0.75f - 0.55f * MathF.Sin(MathF.PI * time)), (float)width / height, GetTint(seed, 1));
        return (x, y) =>
        {
            var ground = y > 0.85f ? new Vector4(0.2f, 0.45f, 0.25f, 1) * (0.8f + 0.4f * GetNoise(x * 40, y * 30, seed)) : Vector4.Lerp(new(0.35f, 0.6f, 0.95f, 1), new(0.95f, 0.9f, 0.8f, 1), y);
            var distance = Vector2.Distance(new(x * ratio, y), new(ball.X * ratio, ball.Y));
            return Vector4.Lerp(ground, tint * (1.3f - 4 * distance), Math.Clamp((0.1f - distance) * height, 0, 1));
        };
    });

    /// <summary>Creates a tile for a background: a few soft dots and lines, partly transparent.</summary>
    public static Bitmap CreateTile(int seed, int size, double opacity) => Create("tile" + (int)(opacity * 255), seed, size, size, isOpaque: false, () =>
    {
        var tint = GetTint(seed, 1);
        return (x, y) =>
        {
            var distance = Math.Min(Vector2.Distance(new(x, y), new(0.25f, 0.25f)), Vector2.Distance(new(x, y), new(0.75f, 0.75f)));
            return tint with { W = (float)opacity * Math.Clamp((0.12f - distance) * size, 0, 1) };
        };
    });

    /// <summary>Creates a sheet of 16 × 16 pictures with 16 × 16 pixels each, as a game has it. The first two rows are the ground without a hole, all others have one.</summary>
    public static Bitmap CreateSprites(int seed) => Create("sprites", seed, 256, 256, isOpaque: false, () => (x, y) =>
    {
        var (left, top) = ((int)(x * 256), (int)(y * 256));
        var (kind, column, row) = (top / 16 * 16 + left / 16, left % 16, top % 16);
        var (tint, other) = (GetTint(seed + kind, 1), GetTint(seed + kind, 2));
        if (kind < 32)
        {
            var isJoint = row % 8 == 0 || (column + (row / 8 % 2 * 8)) % 16 == 0;
            return (Vector4.Lerp(new(0.36f, 0.3f, 0.32f, 1), tint, 0.25f) * (isJoint && kind % 2 == 0 ? 0.55f : 0.8f + 0.3f * GetRandom(kind, column + row * 16, 1))) with { W = 1 };
        }

        // Both halves of a figure are the same, as somebody would draw them
        var half = Math.Min(column, 15 - column);
        var isInside = Vector2.Distance(new(column, row), new(7.5f, 8)) < 4 + 3.5f * GetRandom(kind, half / 2 + row / 2 * 8, 2);
        var isEye = kind % 3 != 0 && row is 6 or 7 && half == 5;
        return !isInside ? default : isEye ? Vector4.One : (Vector4.Lerp(tint, other, GetRandom(kind, half / 2 + row / 2 * 8, 3) > 0.6f ? 1 : 0) * (1.1f - row * 0.03f)) with { W = 1 };
    });

    /// <summary>Gets a color for the content of a page, the same one for the same number.</summary>
    public static ColorRgba8 GetColor(int seed)
    {
        var tint = GetTint(seed, 1) * 255;
        return new((byte)tint.X, (byte)tint.Y, (byte)tint.Z);
    }

    // The function gets places from 0 to 1 and gives numbers of sRGB with an alpha that is not multiplied.
    private static Bitmap Create(string kind, int seed, int width, int height, bool isOpaque, Func<PixelFunction> createFunction)
    {
        var pixels = s_pixels.GetOrAdd((kind, seed, width, height), _ =>
        {
            var (result, function) = (new byte[width * height * 4], createFunction());
            Parallel.For(0, height, y =>
            {
                var row = result.AsSpan(y * width * 4, width * 4);
                for (var x = 0; x < width; x++)
                {
                    var color = Vector4.Clamp(function((x + 0.5f) / width, (y + 0.5f) / height), Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f);
                    (row[x * 4], row[x * 4 + 1], row[x * 4 + 2], row[x * 4 + 3]) = ((byte)color.X, (byte)color.Y, (byte)color.Z, isOpaque ? (byte)255 : (byte)color.W);
                }
            });
            return result;
        });
        return Bitmap.FromArray(pixels, new(width, height), BitmapFormat.Rgba8Srgb, isOpaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
    }

    // A strong color with an alpha of 1.
    private static Vector4 GetTint(int seed, int index)
    {
        var hue = GetRandom(seed, index, 100) * 6;
        var strength = 0.35f + 0.4f * GetRandom(seed, index, 101);
        var light = 0.7f + 0.25f * GetRandom(seed, index, 102);
        return new(Get(5), Get(3), Get(1), 1);

        float Get(float offset)
        {
            var place = (offset + hue) % 6;
            return light * (1 - strength * Math.Clamp(Math.Min(place, 4 - place), 0, 1));
        }
    }

    // Random numbers from 0 to 1 at whole coordinates, and smooth ways between them.
    private static float GetNoise(float x, float y, int seed)
    {
        var (left, top) = (MathF.Floor(x), MathF.Floor(y));
        var (column, row, right, down) = ((int)left, (int)top, x - left, y - top);
        (right, down) = (right * right * (3 - 2 * right), down * down * (3 - 2 * down));
        var above = float.Lerp(GetRandom(column, row, seed), GetRandom(column + 1, row, seed), right);
        return float.Lerp(above, float.Lerp(GetRandom(column, row + 1, seed), GetRandom(column + 1, row + 1, seed), right), down);
    }

    private static float GetRandom(int x, int y, int seed)
    {
        var hash = (uint)x * 0x9E3779B1 ^ (uint)y * 0x85EBCA77 ^ (uint)seed * 0xC2B2AE3D;
        hash = (hash ^ hash >> 15) * 0x2C1B3C6D;
        hash = (hash ^ hash >> 12) * 0x297A2D39;
        return (hash ^ hash >> 15) / (float)uint.MaxValue;
    }
}
