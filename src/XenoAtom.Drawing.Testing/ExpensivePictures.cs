// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Testing;

/// <summary>A picture that is small to describe, and takes as much time or memory as possible.</summary>
/// <param name="Name">Its name in the command line and in the tables.</param>
/// <param name="Count">How many things it has when it is as large as a stranger would make it.</param>
/// <param name="FirstCount">With how many a study begins.</param>
/// <param name="Create">Records it with a number of things, for a target.</param>
/// <param name="PixelsOfOne">How many pixels one thing covers, as a part of the target, or 0 if this says nothing.</param>
/// <param name="Step">What is added to the number to double the work, or 0 if the work grows with the number.</param>
public sealed record ExpensivePicture(string Name, int Count, int FirstCount, Func<int, Size32, Picture> Create, double PixelsOfOne = 0, int Step = 0)
{
    /// <summary>Gets the next larger number of things for a study.</summary>
    /// <param name="count">The last one.</param>
    public int GetNextCount(int count) => (int)Math.Min(Count, Step > 0 ? count + 2L * Step : 4L * count);

    /// <summary>Gets how many times the work of one number is in another one.</summary>
    /// <param name="count">A number of things.</param>
    /// <param name="other">A larger one.</param>
    public double GetRatio(int count, int other) => Step > 0 ? Math.Pow(2, (other - count) / (double)Step) : other / (double)count;
}

/// <summary>Pictures as a page can have them that wants to harm the program that shows it.</summary>
public static class ExpensivePictures
{
    private static readonly Color s_glass = Color.FromSrgb(40, 120, 200).WithAlpha(0.02);

    // Small things that are all in one place.
    private static readonly Size32 s_pile = new(160, 80);

    /// <summary>Gets all of them.</summary>
    public static IReadOnlyList<ExpensivePicture> All { get; } =
    [
        // Commands
        new("doubling", 60, 12, (count, size) => CreateDoubling(count, new RectF64(10, 10, 14, 14)), Step: 1),
        new("doubling, full screen", 60, 6, (count, size) => CreateDoubling(count, GetAll(size)), PixelsOfOne: 1, Step: 1),
        new("doubling, layers", 60, 4, CreateDoublingLayers, PixelsOfOne: 1, Step: 1),
        new("small rectangles", 4_000_000, 1000, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillRect(GetSmall(i, size, 4), s_glass))),
        new("small ellipses", 4_000_000, 1000, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillEllipse(GetSmall(i, size, 4), s_glass))),

        // Pixels of shapes
        new("rectangles", 1_000_000, 16, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillRect(GetAll(size), s_glass)), PixelsOfOne: 1),
        new("rectangles over a gradient", 1_000_000, 16, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.FillRect(GetAll(size), s_glass)), PixelsOfOne: 1),
        new("ellipses", 1_000_000, 16, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillEllipse(GetAll(size), s_glass)), PixelsOfOne: Math.PI / 4),
        new("linear gradients", 1_000_000, 16, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillRect(GetAll(size), CreateLinear(i, size))), PixelsOfOne: 1),
        new("radial gradients", 1_000_000, 16, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillRect(GetAll(size), CreateRadial(i, size))), PixelsOfOne: 1),
        new("small gradients", 1_000_000, 1000, (count, size) => Record(count, size, static (recorder, i, size) => recorder.FillRect(GetSmall(i, size, 8), CreateLinear(i, size)))),
        new("shadows", 500_000, 16, (count, size) => Record(count, size, static (recorder, i, size) => recorder.DrawShadow(new RoundedRectF64(GetAll(size), 40), new Shadow { Color = s_glass, Blur = 100 })), PixelsOfOne: 1),

        // Lines that touch many cells of pixels, and only have a few in each
        new("thin rectangles", 1_000_000, 1000, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.FillRect(GetThin(i, size), s_glass))),
        new("thin rounded rectangles", 1_000_000, 1000, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.FillRoundedRect(new RoundedRectF64(GetThin(i, size), 0.4), s_glass))),
        new("thin gradients", 1_000_000, 1000, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.FillRect(GetThin(i, size), CreateLinear(i, size)))),
        new("thin images", 1_000_000, 1000, CreateThinImages),
        new("thin columns", 1_000_000, 1000, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.FillRect(GetThinColumn(i, size), s_glass))),
        new("thin shadows", 1_000_000, 100, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => recorder.DrawShadow(new RoundedRectF64(GetThin(i, size), 0), new Shadow { Color = s_glass, Blur = 0.1 }))),
        new("thin layers", 1_000_000, 100, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) =>
        {
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
            recorder.FillRect(GetThinColumn(i, size), s_glass);
        })),
        new("thin columns in clips", 1_000_000, 100, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => DrawInClips(recorder, i, size, 1, isOut: false))),
        new("thin columns in 32 clips", 100_000, 10, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => DrawInClips(recorder, i, size, 32, isOut: false))),
        new("thin columns around 32 clips", 100_000, 10, (count, size) => CreateOverGradient(count, size, static (recorder, i, size) => DrawInClips(recorder, i, size, 32, isOut: true))),

        // Edges
        new("dashes", 1_000_000, 4000, (count, size) => CreateDashes(count, size, 200_000)),
        new("dashes of one contour", 1_000_000, 250_000, (count, size) => CreateDashes(count, size, int.MaxValue)),
        new("long edges", 10_000_000, 1000, (count, size) => CreatePath(count, size, 1)),
        new("short edges", 10_000_000, 10_000, (count, size) => CreatePath(count, size, 0.002)),
        new("hidden edges", 10_000_000, 10_000, (count, size) => CreatePath(count, size, 1, isHidden: true)),
        new("new paths", 1_000_000, 1000, CreateNewPaths),
        new("clips by paths", 1_000_000, 1000, CreateClips),
        new("clips by 64 shapes", 100_000, 16, CreateClipsOfShapes, PixelsOfOne: 1),

        // Glyphs
        new("glyphs", 1_000_000, 1000, (count, size) => CreateGlyphs(count, size, isNew: false, 16)),
        new("new glyphs", 1_000_000, 1000, (count, size) => CreateGlyphs(count, size, isNew: true, 16)),
        new("large glyphs", 1_000_000, 100, (count, size) => CreateGlyphs(count, size, isNew: false, 200)),

        // Images
        new("images", 1_000_000, 16, (count, size) => CreateImages(count, size, ImageFilter.LinearMipmap), PixelsOfOne: 1),
        new("cubic images", 1_000_000, 16, (count, size) => CreateImages(count, size, ImageFilter.Cubic), PixelsOfOne: 1),
        new("new images", 512, 4, CreateNewImages),
        new("new gain maps", 512, 4, (count, size) => CreateNewGainMaps(count, size, 1024)),
        new("headrooms of a photo", 1000, 4, (count, size) => CreateHeadrooms(count, size, 1024)),
        new("windows of a photo", 1000, 4, CreateWindows),
        new("parts of large images", 32, 1, CreatePartsOfLargeImages),
        new("picture images", 1000, 1, CreatePictureImages),
        new("images of one picture", 100_000, 16, CreateImagesOfOnePicture),

        // Images with hardly any pixels
        new("tiny images", 1_000_000, 1000, (count, size) => Record(count, size, static (recorder, i, size) => recorder.DrawImage(CreateBitmap(new(2, 2), (uint)i), GetSmall(i, size, 4)))),
        new("tiny writable images", 1_000_000, 100, CreateWritableImages),
        new("tiny gain maps", 100_000, 100, (count, size) => CreateNewGainMaps(count, size, 2)),
        new("headrooms of a tiny photo", 1_000_000, 100, (count, size) => CreateHeadrooms(count, size, 2)),
        new("tiny picture images", 1_000_000, 100, CreateTinyPictureImages),

        // Layers
        new("layers", 10_000, 4, (count, size) => CreateLayers(count, size, new() { Opacity = 0.5 }), PixelsOfOne: 1),
        new("small layers", 1_000_000, 1000, (count, size) => CreateSmallLayers(count, size, new() { Opacity = 0.5 })),
        new("blend modes", 10_000, 4, (count, size) => CreateLayers(count, size, new() { BlendMode = BlendMode.Luminosity }), PixelsOfOne: 1),
        new("seamless layer", 100_000, 16, CreateSeamless, PixelsOfOne: 1),
        new("planes", 10_000, 4, (count, size) => CreatePlanes(count, size, default), PixelsOfOne: 1),
        new("coarse planes", 1_000_000, 16, (count, size) => CreatePlanes(count, size, new() { Scale = 0.01 }), PixelsOfOne: 1),
        new("pile of planes", 100_000, 16, (count, size) => CreatePlanes(count, s_pile, default)),
        new("spaces", 1000, 1, (count, size) => CreateSpaces(count, size, planes: 8, size.Height), PixelsOfOne: 8),
        new("small spaces", 10_000, 1, (count, size) => CreateSpaces(count, size, planes: 50, 50)),

        // Filters
        new("blurs", 10_000, 4, (count, size) => CreateLayers(count, size, new() { Blur = 500 }), PixelsOfOne: 1),
        new("small blurs", 10_000, 4, (count, size) => CreateLayers(count, size, new() { Blur = 8 }), PixelsOfOne: 1),
        new("backdrops", 10_000, 4, CreateBackdrops, PixelsOfOne: 1),
        new("pile of backdrops", 100_000, 16, (count, size) => CreatePileOfBackdrops(count)),
        new("backdrops beside a pile", 100_000, 16, CreateBackdropsBesidePile),
        new("backdrops over glyphs", 100_000, 16, CreateBackdropsOverGlyphs),
        new("pile of backdrops in layers", 100_000, 16, (count, size) => CreatePileOfBackdropsInLayers(count)),
        new("backdrops over another picture", 100_000, 16, CreateBackdropsOverAnother),
        new("convolutions", 10_000, 1, (count, size) => CreateLayers(count, size, new() { Filter = CreateConvolution(32) }), PixelsOfOne: 1),
        new("small convolutions", 10_000, 4, (count, size) => CreateLayers(count, size, new() { Filter = CreateConvolution(8) }), PixelsOfOne: 1),
        new("noise", 10_000, 1, (count, size) => CreateLayers(count, size, new() { Filter = new NoiseFilter(new(0.1, 0.1)) { OctaveCount = 12 } }), PixelsOfOne: 1),
        new("morphology", 10_000, 1, (count, size) => CreateLayers(count, size, new() { Filter = new MorphologyFilter(new(500, 500)) { IsDilation = true } }), PixelsOfOne: 1),
        new("light", 10_000, 4, (count, size) => CreateLayers(count, size, new() { Filter = new DiffuseLightFilter(LightSource.CreateDistant(45, 45)) }), PixelsOfOne: 1),
        new("tiny blurs", 1_000_000, 1000, (count, size) => CreateSmallLayers(count, size, new() { Blur = 4 })),
        new("tiny steps", 10_000, 16, (count, size) => CreateSmallLayers(count, size, new() { Filter = CreateSteps() })),
        new("many steps", 1000, 1, (count, size) => CreateLayers(count, size, new() { Filter = CreateSteps() }), PixelsOfOne: 1),
    ];

    /// <summary>Gets one of them.</summary>
    /// <param name="name">Its name.</param>
    public static ExpensivePicture? Find(string name) => All.FirstOrDefault(picture => picture.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static RectF64 GetAll(Size32 size) => new(0, 0, size.Width, size.Height);

    // A place that looks random, and is the same in each run.
    private static PointF64 GetPlace(int index, Size32 size, double room)
    {
        var (x, y) = ((index * 0.7548776662466927) % 1, (index * 0.5698402909980532) % 1);
        return new(x * (size.Width - room), y * (size.Height - room));
    }

    private static RectF64 GetSmall(int index, Size32 size, double length)
    {
        var place = GetPlace(index, size, length);
        return new(place.X, place.Y, place.X + length, place.Y + length);
    }

    private static RectF64 GetThin(int index, Size32 size)
    {
        var top = GetPlace(index, size, 1).Y;
        return new(0, top, size.Width, top + 1);
    }

    private static RectF64 GetThinColumn(int index, Size32 size)
    {
        var left = GetPlace(index, size, 1).X;
        return new(left, 0, left + 1, size.Height);
    }

    // Over it, no cell has one color, so each thing changes all its pixels
    private static Picture CreateOverGradient(int count, Size32 size, Action<PictureRecorder, int, Size32> draw)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(GetAll(size), CreateLinear(0, size));
        for (var i = 1; i < count; i++)
        {
            draw(recorder, i, size);
        }
        return recorder.Finish();
    }

    private static void DrawInClips(PictureRecorder recorder, int index, Size32 size, int count, bool isOut)
    {
        if (count == 0)
        {
            recorder.FillRect(GetThinColumn(index, size), s_glass);
            return;
        }
        var radius = 1 + count * 0.5 + index % 7;
        using var clip = isOut ? recorder.ClipOut(new RoundedRectF64(GetSmall(index + count, size, 10), radius)) : recorder.Clip(new RoundedRectF64(GetAll(size), radius));
        DrawInClips(recorder, index, size, count - 1, isOut);
    }

    private static Picture CreateThinImages(int count, Size32 size)
    {
        var image = CreateBitmap(new(256, 256), 1);
        return CreateOverGradient(count, size, (recorder, i, size) => recorder.DrawImage(image, GetThin(i, size), new ImageOptions { Opacity = 0.1 }));
    }

    private static Picture Record(int count, Size32 size, Action<PictureRecorder, int, Size32> draw)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < count; i++)
        {
            draw(recorder, i, size);
        }
        return recorder.Finish();
    }

    private static LinearGradient CreateLinear(int index, Size32 size)
        => new(new(0, index % 97), new(size.Width, size.Height), s_glass, Color.FromSrgb((byte)index, (byte)(index >> 8), (byte)(index >> 16)).WithAlpha(0.02));

    private static RadialGradient CreateRadial(int index, Size32 size)
        => new(new(size.Width * 0.4, size.Height * 0.4), 10, new(size.Width * 0.5, size.Height * 0.5), size.Width * 0.6, s_glass, Color.FromSrgb((byte)index, (byte)(index >> 8), (byte)(index >> 16)).WithAlpha(0.02));

    private static Picture CreateDoubling(int count, RectF64 rect)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(rect, s_glass);
        var picture = recorder.Finish();
        for (var i = 0; i < count; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture, Matrix3x2F64.CreateTranslation(1, 0));
            picture = recorder.Finish();
        }
        return picture;
    }

    private static Picture CreateDoublingLayers(int count, Size32 size)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(GetAll(size), s_glass);
        var picture = recorder.Finish();
        for (var i = 0; i < count; i++)
        {
            using (recorder.Layer(0.9))
            {
                recorder.Draw(picture);
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(1, 0));
            }
            picture = recorder.Finish();
        }
        return picture;
    }

    // Lines from the left to the right with dashes of one pixel, in as many contours as are needed.
    private static Picture CreateDashes(int count, Size32 size, int maxPerContour)
    {
        var builder = new PathBuilder();
        var rows = (int)Math.Ceiling(2.0 * count / size.Width);
        var rowsPerContour = Math.Max(1, (int)Math.Min(maxPerContour * 2L / size.Width, int.MaxValue));
        for (var i = 0; i < rows; i++)
        {
            var y = 0.5 + (i * 1.0 * size.Height / rows);
            var (from, to) = (i & 1) == 0 ? (0, size.Width) : (size.Width, 0);
            if (i % rowsPerContour == 0)
            {
                builder.MoveTo(new(from, y));
            }
            else
            {
                builder.LineTo(new(from, y));
            }
            builder.LineTo(new(to, y));
        }
        var recorder = new PictureRecorder();
        recorder.Stroke(builder.Build(), new Stroke(1) { Dashes = [1, 1] }, s_glass);
        return recorder.Finish();
    }

    // A line between places all over the target, or between ones that are near each other.
    private static Picture CreatePath(int count, Size32 size, double length, bool isHidden = false)
    {
        var builder = new PathBuilder();
        var middle = new PointF64(size.Width / 2.0, size.Height / 2.0);
        builder.MoveTo(middle);
        for (var i = 1; i < count; i++)
        {
            var place = GetPlace(i, size, 0);
            if (length < 1)
            {
                var angle = i * 2 * Math.PI / count;
                middle = new(size.Width / 2.0 + Math.Cos(angle) * size.Height * 0.4, size.Height / 2.0 + Math.Sin(angle) * size.Height * 0.4);
                place = new(middle.X + (place.X - size.Width / 2.0) * length, middle.Y + (place.Y - size.Height / 2.0) * length);
            }
            builder.LineTo(place);
        }
        var recorder = new PictureRecorder();
        var path = builder.Build();
        if (isHidden)
        {
            using (recorder.Clip(new RectF64(100, 100, 101, 101)))
            {
                recorder.Fill(path, FillRule.EvenOdd, s_glass);
            }
        }
        else
        {
            recorder.Fill(path, FillRule.EvenOdd, s_glass);
        }
        return recorder.Finish();
    }

    private static GeometryPath CreateStar(PointF64 middle, double radius, int index)
    {
        var builder = new PathBuilder();
        for (var i = 0; i < 10; i++)
        {
            var (angle, length) = (index + i * Math.PI / 5, (i & 1) == 0 ? radius : radius / 2);
            var place = new PointF64(middle.X + Math.Cos(angle) * length, middle.Y + Math.Sin(angle) * length);
            if (i == 0)
            {
                builder.MoveTo(place);
            }
            else
            {
                builder.LineTo(place);
            }
        }
        return builder.Close().Build();
    }

    private static Picture CreateNewPaths(int count, Size32 size) => Record(count, size, static (recorder, i, size) => recorder.Fill(CreateStar(GetPlace(i, size, 0), 10, i), s_glass));

    private static Picture CreateClips(int count, Size32 size) => Record(count, size, static (recorder, i, size) =>
    {
        var place = GetPlace(i, size, 0);
        using (recorder.Clip(CreateStar(place, 10, i)))
        {
            recorder.FillRect(new(place.X - 8, place.Y - 8, place.X + 8, place.Y + 8), s_glass);
        }
    });

    private static Picture CreateClipsOfShapes(int count, Size32 size) => Record(count, size, static (recorder, i, size) =>
    {
        var shapes = new ClipShape[64];
        for (var j = 0; j < shapes.Length; j++)
        {
            shapes[j] = new(new PathBuilder().AddEllipse(GetSmall(i * shapes.Length + j, size, 300)).Build());
        }
        using (recorder.Clip(shapes))
        {
            recorder.FillRect(GetAll(size), s_glass);
        }
    });

    // Runs of 1,000 glyphs. New ones have sizes that no other run has.
    private static Picture CreateGlyphs(int count, Size32 size, bool isNew, double glyphSize)
    {
        const int length = 1000;
        var font = new InventedFont();
        for (var i = 0u; i < 100; i++)
        {
            font.Add(i, CreateStar(new(300, 300), 300, (int)i));
        }
        var recorder = new PictureRecorder();
        var (glyphs, places) = (new uint[length], new PointF64[length]);
        for (var i = 0; i < count; i += length)
        {
            var countOfRun = Math.Min(length, count - i);
            for (var j = 0; j < countOfRun; j++)
            {
                (glyphs[j], places[j]) = ((uint)((i + j) % 100), GetPlace(i + j, size, glyphSize) + new SizeF64(0, glyphSize));
            }
            recorder.DrawGlyphs(new GlyphRun(font, isNew ? glyphSize + 0.01 * (i / length) : glyphSize, glyphs.AsSpan(0, countOfRun), places.AsSpan(0, countOfRun)), s_glass);
        }
        return recorder.Finish();
    }

    private static Bitmap CreateBitmap(Size32 size, uint seed, BitmapAlpha alpha = BitmapAlpha.Straight) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, alpha, seed, static (span, seed) =>
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(span);
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = ((uint)i * 2654435761 + seed) & 0x05FFFFFF; // Nearly transparent
        }
    });

    private static Picture CreateImages(int count, Size32 size, ImageFilter filter)
    {
        var bitmap = CreateBitmap(new(1000, 1000), 1);
        return Record(count, size, (recorder, i, size) => recorder.DrawImage(bitmap, GetAll(size), new ImageOptions { Filter = filter }));
    }

    private static Picture CreateNewImages(int count, Size32 size) => Record(count, size, static (recorder, i, size) => recorder.DrawImage(CreateBitmap(new(1024, 1024), (uint)i), GetSmall(i, size, 100)));

    // The photos are for a bright screen, and each draw wants the colors of a normal one, which need the map.
    private static Picture CreateNewGainMaps(int count, Size32 size, int length)
    {
        var channel = new GainMapChannel { MinStops = -1, MaxStops = 2, Gamma = 1.5, BaseOffset = 0.01, AlternateOffset = 0.01 };
        var metadata = new GainMapMetadata { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 4, AlternateHeadroom = 1 };
        return Record(count, size, (recorder, i, size) =>
        {
            var photo = new GainMapImage(CreateBitmap(new(length, length), (uint)i), CreateBitmap(new(length, length), ~(uint)i, BitmapAlpha.Opaque), metadata);
            recorder.DrawImage(photo, GetSmall(i, size, 100), new ImageOptions { MaxHeadroom = 1 });
        });
    }

    // Each limit for the headroom has other colors.
    private static Picture CreateHeadrooms(int count, Size32 size, int length)
    {
        var channel = new GainMapChannel { MinStops = -1, MaxStops = 2, Gamma = 1.5, BaseOffset = 0.01, AlternateOffset = 0.01 };
        var metadata = new GainMapMetadata { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 4, AlternateHeadroom = 1 };
        var photo = new GainMapImage(CreateBitmap(new(length, length), 1), CreateBitmap(new(length, length), 2, BitmapAlpha.Opaque), metadata);
        return Record(count, size, (recorder, i, size) => recorder.DrawImage(photo, GetSmall(i, size, 100), new ImageOptions { MaxHeadroom = 1 + 2.0 * i / count }));
    }

    private static Picture CreateWindows(int count, Size32 size)
    {
        var photo = CreateBitmap(new(20_000, 12_000), 1, BitmapAlpha.Opaque);
        return Record(count, size, (recorder, i, size) =>
        {
            var source = GetSmall(i, photo.Size, 1000);
            recorder.DrawImage(photo, GetSmall(i, size, 1000), new ImageOptions { Source = source });
        });
    }

    // Hardly any pixel of them is drawn, but with fewer pixels than it has.
    private static Picture CreatePartsOfLargeImages(int count, Size32 size) => Record(count, size, static (recorder, i, size) =>
    {
        var image = Bitmap.Create(new(8200, 8200), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, (byte)i, static (pixels, value) => pixels.Fill(value));
        recorder.DrawImage(image, GetSmall(i, size, 16), new ImageOptions { Source = new RectF64(0, 0, 32, 32) });
    });

    // Its limit leaves out what is in the picture. Something in it can still be an image whose pixels change.
    private static Picture CreateImagesOfOnePicture(int count, Size32 size)
    {
        var (image, all) = (new PictureImage(Record(1, size, static (recorder, _, _) => recorder.FillRect(new(0, 0, 4, 4), s_glass)), new(0, 0, 4, 4), new(4, 4)), new RectF64(0, 0, 4, 4));
        var inner = Record(10_000, size, (recorder, _, _) => recorder.DrawImage(image, all));
        var recorder = new PictureRecorder();
        recorder.Draw(inner, Matrix3x2F64.Identity, 1);
        var picture = recorder.Finish();
        return Record(count, size, (recorder, i, size) => recorder.DrawImage(new PictureImage(picture, all, new(1, 1)), GetSmall(i, size, 4)));
    }

    private static Picture CreatePictureImages(int count, Size32 size) => Record(count, size, static (recorder, i, size) =>
    {
        var inner = new PictureRecorder();
        for (var j = 0; j < 100; j++)
        {
            inner.FillRect(new(0, 0, 100, 100), s_glass);
        }
        recorder.DrawImage(new PictureImage(inner.Finish(), new(0, 0, 100, 100), new(4096, 4096)), GetSmall(i, size, 100));
    });

    private static Picture CreateTinyPictureImages(int count, Size32 size) => Record(count, size, static (recorder, i, size) =>
    {
        var inner = new PictureRecorder();
        inner.FillRect(new(0, 0, 2, 2), s_glass);
        recorder.DrawImage(new PictureImage(inner.Finish(), new(0, 0, 2, 2), new(2, 2)), GetSmall(i, size, 4));
    });

    // Each has other pixels in each frame, as far as a renderer knows.
    private static Picture CreateWritableImages(int count, Size32 size)
        => Record(count, size, static (recorder, i, size) => recorder.DrawImage(new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), GetSmall(i, size, 4)));

    private static Picture CreateLayers(int count, Size32 size, LayerOptions options) => Record(count, size, (recorder, i, size) =>
    {
        using (recorder.Clip(GetAll(size)))
        using (recorder.Layer(options))
        {
            recorder.FillRect(new(0, 0, size.Width, size.Height * 0.6), s_glass);
            recorder.FillRect(new(0, size.Height * 0.4, size.Width, size.Height), s_glass);
        }
    });

    private static Picture CreateSmallLayers(int count, Size32 size, LayerOptions options) => Record(count, size, (recorder, i, size) =>
    {
        var rect = GetSmall(i, size, 16);
        using (recorder.Layer(options))
        {
            recorder.FillRect(rect, s_glass);
            recorder.FillEllipse(rect, s_glass);
        }
    });

    private static Picture CreateSeamless(int count, Size32 size)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            for (var i = 0; i < count; i++)
            {
                recorder.FillEllipse(GetAll(size), s_glass);
            }
        }
        return recorder.Finish();
    }

    private static Picture CreatePlanes(int count, Size32 size, PlaneOptions options) => Record(count, size, (recorder, i, size) =>
    {
        var matrix = Matrix4x4F64.CreateTranslation(-size.Width / 2.0, -size.Height / 2.0, 0) * Matrix4x4F64.CreateRotationY(0.2 + i * 1e-5)
            * Matrix4x4F64.CreatePerspective(2000) * Matrix4x4F64.CreateTranslation(size.Width / 2.0, size.Height / 2.0, 0);
        using (recorder.Plane(matrix, options))
        {
            recorder.FillRect(GetAll(size), s_glass);
        }
    });

    // The planes of a space all cross each other, and no three of them in one line. So this has as many pieces as possible.
    private static Picture CreateSpaces(int count, Size32 size, int planes, double length) => Record(count, size, (recorder, i, size) =>
    {
        var place = GetPlace(i, size, length);
        using var space = recorder.Space(Matrix3x2F64.CreateTranslation(place.X + length / 2, place.Y + length / 2));
        for (var j = 0; j < planes; j++)
        {
            var matrix = Matrix4x4F64.CreateTranslation(0, 0, (j * 0.618 % 1 - 0.5) * length * 0.3) * Matrix4x4F64.CreateRotationX(j * 0.7548776662466927 % 1 * 2 - 1)
                * Matrix4x4F64.CreateRotationY(j * 0.5698402909980532 % 1 * 2 - 1) * Matrix4x4F64.CreatePerspective(length * 4);
            using var plane = recorder.Plane(matrix);
            recorder.FillRect(new(-length / 2, -length / 2, length / 2, length / 2), s_glass);
        }
    });

    private static Picture CreateBackdrops(int count, Size32 size)
    {
        var recorder = new PictureRecorder();
        recorder.FillEllipse(GetAll(size), Colors.Coral);
        for (var i = 0; i < count; i++)
        {
            recorder.DrawBackdrop(new RoundedRectF64(GetAll(size), 0), new Backdrop { Blur = 100 });
            recorder.FillRect(GetSmall(i, size, 100), s_glass);
        }
        return recorder.Finish();
    }

    // Each backdrop reads more pixels than it hides. So all glass below it is there again for the next one.
    private static Picture CreatePileOfBackdrops(int count) => Record(count, s_pile, static (recorder, i, size) =>
    {
        recorder.FillRect(GetAll(size), s_glass);
        recorder.DrawBackdrop(new RoundedRectF64(GetAll(size).Inflate(-20), 20), new Backdrop { Blur = 3 });
    });

    // Nothing is below the backdrops, but much is in the same rows of pixels.
    private static Picture CreateBackdropsBesidePile(int count, Size32 size)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 100_000; i++)
        {
            recorder.FillRect(new(size.Width - 20, 4, size.Width - 12, 12), s_glass);
        }
        AddSmallBackdrops(recorder, count);
        return recorder.Finish();
    }

    // All glyphs are at one place.
    private static Picture CreateBackdropsOverGlyphs(int count, Size32 size)
    {
        var (glyphs, places) = (new uint[1000], new PointF64[1000]);
        Array.Fill(glyphs, 1u);
        Array.Fill(places, new PointF64(2, 14));
        var run = new GlyphRun(new InventedFont().Add(1, CreateStar(new(300, 300), 300, 1)), 16, glyphs, places);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 100; i++)
        {
            recorder.DrawGlyphs(run, s_glass);
        }
        AddSmallBackdrops(recorder, count);
        return recorder.Finish();
    }

    private static void AddSmallBackdrops(PictureRecorder recorder, int count)
    {
        for (var i = 0; i < count; i++)
        {
            recorder.DrawBackdrop(new RectF64(4, 4, 12, 12), new Backdrop { Blur = 1 });
        }
    }

    // Each backdrop only sees its own layer.
    private static Picture CreatePileOfBackdropsInLayers(int count) => Record(count, s_pile, static (recorder, i, size) =>
    {
        recorder.FillRect(GetAll(size), s_glass);
        using var layer = recorder.Layer(new LayerOptions());
        recorder.FillRect(GetAll(size), s_glass);
        recorder.DrawBackdrop(new RoundedRectF64(GetAll(size).Inflate(-20), 20), new Backdrop { Blur = 3 });
    });

    // A page with the frames of two others. Each has a limit, and both limits together fit in the one of the page.
    private static Picture CreateBackdropsOverAnother(int count, Size32 size)
    {
        var maxWork = 1500L * size.Width * size.Height;
        var recorder = new PictureRecorder();
        recorder.Draw(Record(100_000, s_pile, static (recorder, i, size) => recorder.FillRect(GetAll(size).Inflate(-20), s_glass)), Matrix3x2F64.Identity, maxWork);
        recorder.Draw(Record(count, s_pile, static (recorder, i, size) => recorder.DrawBackdrop(GetAll(size).Inflate(-30), new Backdrop { Blur = 3 })), Matrix3x2F64.Identity, maxWork);
        return recorder.Finish();
    }

    private static ConvolutionFilter CreateConvolution(int length)
    {
        var kernel = new double[length * length];
        for (var i = 0; i < kernel.Length; i++)
        {
            kernel[i] = 1 + i % 3;
        }
        return new(length, length, kernel);
    }

    // 120 steps. No two that follow each other can be drawn together.
    private static LayerFilter CreateSteps()
    {
        var last = LayerFilter.Source;
        for (var i = 0; i < 60; i++)
        {
            last = new OffsetFilter(new SizeF64(1, 0)) { Input = new BlurFilter(4) { Input = last } };
        }
        return last;
    }
}
