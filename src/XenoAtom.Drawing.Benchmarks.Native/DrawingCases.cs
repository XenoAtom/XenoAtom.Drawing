namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The work of the processor in XenoAtom.Drawing: tiles, colors and files.</summary>
internal static class DrawingCases
{
    private const int ColorCount = 1000;

    public static IEnumerable<(string Name, Func<double> Run)> Create()
    {
        var tiler = new PathTiler();
        var tiles = new TileList();
        foreach (var name in (string[])["Star48", "Star768", "Circle", "Text32", "Cubics", "Polyline", "PolylineInPart", "DashesInPart"])
        {
            var shape = TileShapes.Create(name);
            yield return ($"Tile {name}", () => Tile(tiler, tiles, shape));
        }

        // One thread, so that the time does not depend on the others.
        var batch = new TileBatch(TileBuilder.MaxEdgesPerTile, 0, TileBatch.DefaultCostPerHelper);
        foreach (var name in (string[])["Star48", "Circle"])
        {
            var shape = TileShapes.Create(name);
            yield return ($"Batch 100 {name}", () => RunBatch(batch, shape));
        }

        var colors8 = new ColorRgba8[ColorCount];
        new Random(1).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(colors8.AsSpan()));
        var colors = new Color[ColorCount];
        Color.FromSrgb(colors8, colors);
        var result = new Color[ColorCount];
        var result8 = new ColorRgba8[ColorCount];
        yield return ("Colors from sRGB", () => { Color.FromSrgb(colors8, result); return result[1].R; });
        yield return ("Colors to sRGB", () => { Color.ToSrgb(colors, result8); return result8[1].R; });
        yield return ("Color from sRGB", () => FromSrgbOneByOne(colors8, result));
        yield return ("Color to sRGB", () => ToSrgbOneByOne(colors, result8));
        yield return ("Color from Oklab", () => FromOklab(colors, result));
        yield return ("Color to Oklab", () => ToOklab(colors));
        yield return ("Color from encoded sRGB", () => FromEncodedSrgb(colors, result));
        foreach (var interpolation in (ColorSpace[])[ColorSpace.Linear, ColorSpace.EncodedSrgb, ColorSpace.Oklab])
        {
            yield return ($"Lerp {interpolation}", () => Lerp(colors, result, interpolation));
        }
        var opaque = Array.ConvertAll(colors, color => color.WithAlpha(1));
        yield return ("Lerp opaque", () => Lerp(opaque, result, ColorSpace.Linear));

        // Small enough for the cache of the processor.
        var size = new Size32(256, 128);
        Bitmap photo = BenchmarkImages.CreatePhoto(size), window = BenchmarkImages.CreateWindow(size);
        var straight = photo.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var linear = straight.ConvertTo(BitmapFormat.RgbaF16Linear);
        yield return ("Bitmap to linear", () => straight.ConvertTo(BitmapFormat.RgbaF16Linear).Size.Width);
        yield return ("Bitmap to sRGB", () => linear.ConvertTo(BitmapFormat.Rgba8Srgb).Size.Width);
        yield return ("Bitmap to BGRA", () => straight.ConvertTo(BitmapFormat.Bgra8Srgb).Size.Width);
        yield return ("Bitmap premultiply", () => straight.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear).Size.Width);

        byte[] jpeg = photo.Encode(JpegEncodeOptions.Default), photoPng = photo.Encode(PngEncodeOptions.Default), windowPng = window.Encode(PngEncodeOptions.Default);
        yield return ("Encode JPEG", () => photo.Encode(JpegEncodeOptions.Default).Length);
        yield return ("Encode PNG photo", () => photo.Encode(PngEncodeOptions.Default).Length);
        yield return ("Encode PNG window", () => window.Encode(PngEncodeOptions.Default).Length);
        yield return ("Decode JPEG", () => Bitmap.Decode(jpeg).Size.Width);
        yield return ("Decode PNG photo", () => Bitmap.Decode(photoPng).Size.Width);
        yield return ("Decode PNG window", () => Bitmap.Decode(windowPng).Size.Width);
    }

    private static double Tile(PathTiler tiler, TileList tiles, in (GeometryPath Path, Stroke? Stroke, Rect32 View) shape)
    {
        tiles.Clear();
        if (shape.Stroke is { } stroke)
        {
            tiler.TryAdd(shape.Path, stroke, Matrix3x2F64.Identity, shape.View, tiles, out _);
        }
        else
        {
            tiler.TryAdd(shape.Path, FillRule.NonZero, Matrix3x2F64.Identity, shape.View, tiles, out _);
        }
        return tiles.Tiles.Count;
    }

    private static double RunBatch(TileBatch batch, in (GeometryPath Path, Stroke? Stroke, Rect32 View) shape)
    {
        for (var i = 0; i < 100; i++)
        {
            batch.Add(shape.Path, FillRule.NonZero, shape.Stroke, Matrix3x2F64.CreateTranslation(i, 0.5), shape.View);
        }
        batch.Run();
        var sum = 0;
        for (var i = 0; i < batch.Count; i++)
        {
            sum += batch.GetResult(i).Tiles.Length;
        }
        batch.Clear();
        return sum;
    }

    private static double FromSrgbOneByOne(ColorRgba8[] colors, Color[] result)
    {
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            result[i] = colors[i];
        }
        return result[1].R;
    }

    private static double ToSrgbOneByOne(Color[] colors, ColorRgba8[] result)
    {
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            result[i] = (ColorRgba8)colors[i];
        }
        return result[1].R;
    }

    private static double FromOklab(Color[] colors, Color[] result)
    {
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            // The numbers do not matter, only that they differ.
            result[i] = Color.FromOklab(colors[i].R, colors[i].G * 0.3f, colors[i].B * 0.3f);
        }
        return result[1].R;
    }

    private static double ToOklab(Color[] colors)
    {
        var sum = 0f;
        foreach (var color in colors)
        {
            sum += color.ToOklab().Lightness;
        }
        return sum;
    }

    private static double FromEncodedSrgb(Color[] colors, Color[] result)
    {
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            result[i] = Color.FromEncodedSrgb(colors[i].R, colors[i].G, colors[i].B);
        }
        return result[1].R;
    }

    private static double Lerp(Color[] colors, Color[] result, ColorSpace interpolation)
    {
        for (var i = 1; i < colors.Length && i < result.Length; i++)
        {
            result[i] = Color.Lerp(colors[i - 1], colors[i], 0.3f, interpolation);
        }
        return result[1].R;
    }
}
