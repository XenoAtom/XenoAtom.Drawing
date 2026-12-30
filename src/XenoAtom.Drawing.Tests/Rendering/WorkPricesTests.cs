using System.Reflection;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Checks that nothing in a picture is without a price. A new kind of command, paint, filter or option fails here until <see cref="WorkPrices"/> has one.</summary>
[TestClass]
public sealed class WorkPricesTests
{
    private static readonly RectF64 s_rect = new(0, 0, 100, 100);
    private static readonly GradientStop[] s_stops = [new(0, Colors.Red), new(1, Colors.Blue)];

    [TestMethod]
    public void EachKindOfCommand_HasAPrice()
    {
        foreach (var kind in Enum.GetValues<PictureCommandKind>())
        {
            var price = WorkPrices.GetShapePixel(kind);
            Assert.AreEqual(kind is PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space, price == 0, $"{kind}: {price}");
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WorkPrices.GetShapePixel((PictureCommandKind)100));
    }

    [TestMethod]
    public void EachFilterOfAnImage_HasAPrice()
    {
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            Assert.IsGreaterThan(0, WorkPrices.GetImagePixel(filter), $"{filter}");
        }
        Assert.IsGreaterThan(WorkPrices.GetImagePixel(ImageFilter.LinearMipmap), WorkPrices.GetImagePixel(ImageFilter.Cubic));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WorkPrices.GetImagePixel((ImageFilter)100));
    }

    [TestMethod]
    public void EachKindOfImage_HasAPrice()
    {
        // The pixels of an image are read once. With a gain map, there are two images, and the pixels are changed. The ones of an HDR photo can be changed too.
        var (bitmap, channel) = (CreateImage(), new GainMapChannel { MinStops = 0, MaxStops = 1, Gamma = 1, BaseOffset = 0.01, AlternateOffset = 0.01 });
        var metadata = new GainMapMetadata { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 1, AlternateHeadroom = 4 };
        ImageSource[] images = [bitmap, new GainMapImage(bitmap, CreateImage(), metadata), new PictureImage(new PictureRecorder().Finish(), s_rect, bitmap.Size),
            Bitmap.FromArray(new byte[16 * 16 * 8], bitmap.Size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: 1000)];
        var pixels = WorkPrices.GetPixelCount(bitmap.Size);
        foreach (var image in images)
        {
            Assert.IsGreaterThanOrEqualTo(WorkPrices.ImagePixel * pixels, WorkPrices.GetImage(image), $"{image}");
            Assert.IsGreaterThan(WorkPrices.GetImage(image), GetPrice(recorder => recorder.DrawImage(image, s_rect)), $"{image}");
        }
        Assert.AreEqual(2 * WorkPrices.Texture + (2 * WorkPrices.ImagePixel + WorkPrices.GainMapPixel) * pixels, WorkPrices.GetImage(images[1]));
        Assert.AreEqual(2 * WorkPrices.Texture + (WorkPrices.ImagePixel + WorkPrices.GainMapPixel) * pixels, WorkPrices.GetImage(images[3]));

        // Another limit for the headroom gives other colors, so a renderer finds them again. This is only so for images that depend on it.
        foreach (var image in images)
        {
            var (same, other) = (GetPriceOfTwo(image, 2, 2), GetPriceOfTwo(image, 2, 3));
            Assert.AreEqual(image is GainMapImage or Bitmap { PeakLuminance: not null } ? WorkPrices.GetImage(image) : 0, other - same, 1e-6, $"{image}");
        }

        static double GetPriceOfTwo(ImageSource image, double first, double second) => GetPrice(recorder =>
        {
            recorder.DrawImage(image, s_rect, new ImageOptions { MaxHeadroom = first });
            recorder.DrawImage(image, s_rect, new ImageOptions { MaxHeadroom = second });
            recorder.FillRect(s_rect, new ImagePattern(image) { MaxHeadroom = second });
        });
    }

    [TestMethod]
    public void AnImage_PaysForItsTexture()
    {
        // With a GPU, the texture of an image takes longer than a few pixels. Small images share one if their pixels never change.
        var writable = new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.AreEqual(WorkPrices.SmallImage, WorkPrices.GetPlace(Create(256, 256)));
        Assert.AreEqual(WorkPrices.Texture, WorkPrices.GetPlace(Create(257, 1)));
        Assert.AreEqual(WorkPrices.Texture, WorkPrices.GetPlace(writable));
        Assert.AreEqual(3 * WorkPrices.Group + WorkPrices.SmallImage, WorkPrices.GetPlace(Draw(Create(2, 2), 256)));
        Assert.AreEqual(3 * WorkPrices.Group + WorkPrices.Texture, WorkPrices.GetPlace(Draw(Create(2, 2), 257)));
        Assert.AreEqual(3 * WorkPrices.Group + WorkPrices.Texture, WorkPrices.GetPlace(Draw(writable, 256)));

        // So does the copy of a pattern that repeats a part of an image
        var image = Create(1000, 1000);
        Assert.AreEqual(0, WorkPrices.GetPart(new ImagePattern(image)));
        Assert.IsLessThan(WorkPrices.Texture, WorkPrices.GetPart(new ImagePattern(image) { Source = new RectF64(1, 1, 101, 101) }));
        Assert.IsGreaterThan(WorkPrices.Texture, WorkPrices.GetPart(new ImagePattern(image) { Source = new RectF64(1, 1, 301, 2) }));

        static Bitmap Create(int width, int height) => Bitmap.Create(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (_, _) => { });

        static PictureImage Draw(ImageSource image, int size)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, s_rect);
            return new(recorder.Finish(), s_rect, new(size, size));
        }
    }

    [TestMethod]
    public void EachPaint_HasAPrice()
    {
        PaintSource[] sources =
        [
            new LinearGradient(new(0, 0), new(100, 0), s_stops), new RadialGradient(new(50, 50), 40, s_stops), new SweepGradient(new(50, 50), 0, s_stops),
            new ImagePattern(CreateImage()),
        ];
        var types = typeof(PaintSource).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(PaintSource)) && !type.IsAbstract);
        CollectionAssert.AreEquivalent(types.ToArray(), sources.Select(static source => source.GetType()).ToArray());
        var plain = GetPrice(static recorder => recorder.FillRect(s_rect, Colors.Red));
        foreach (var source in sources)
        {
            Assert.IsGreaterThan(0, WorkPrices.GetPaint(source), $"{source}");
            Assert.IsGreaterThan(0, WorkPrices.GetPaintPixel(source), $"{source}");
            Assert.IsGreaterThan(plain + 10 * s_rect.Width * s_rect.Height, GetPrice(recorder => recorder.FillRect(s_rect, source)), $"{source}");
        }
        Assert.IsGreaterThan(WorkPrices.GetPaint(sources[0]), WorkPrices.GetPaint(new LinearGradient(new(0, 0), new(1, 0), [.. s_stops, .. Enumerable.Repeat(new GradientStop(1, Colors.Red), 1000)])));
    }

    [TestMethod]
    public void EachStepOfAFilter_HasAPrice()
    {
        foreach (var kind in Enum.GetValues<FilterNodeKind>())
        {
            Assert.IsGreaterThan(0, WorkPrices.GetStepPixel(new FilterNode(LayerFilter.Source, kind, null, 0, 1, 0, -1, ImageTile.None, false)), $"{kind}");
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WorkPrices.GetStepPixel(new FilterNode(LayerFilter.Source, (FilterNodeKind)200, null, 0, 1, 0, -1, ImageTile.None, false)));

        // What a step does for each pixel can also depend on its numbers.
        var small = GetPriceOfLayer(new() { Filter = new ConvolutionFilter(3, 3, new double[9]) });
        Assert.IsGreaterThan(20 * small, GetPriceOfLayer(new() { Filter = new ConvolutionFilter(32, 32, new double[32 * 32]) }));
        var plain = GetPriceOfLayer(new() { Filter = new NoiseFilter(new(0.1, 0.1)) { OctaveCount = 1 } });
        Assert.IsGreaterThan(5 * plain, GetPriceOfLayer(new() { Filter = new NoiseFilter(new(0.1, 0.1)) { OctaveCount = 12 } }));
        var few = GetPriceOfLayer(new() { Filter = new MergeFilter(LayerFilter.Source, LayerFilter.Source) });
        Assert.IsGreaterThan(2 * few, GetPriceOfLayer(new() { Filter = new MergeFilter([.. Enumerable.Repeat(LayerFilter.Source, 50)]) }));
    }

    [TestMethod]
    public void EachOptionOfALayer_HasAPriceOrNeedsNone()
    {
        var options = new Dictionary<string, LayerOptions>
        {
            [nameof(LayerOptions.BlendMode)] = new() { BlendMode = BlendMode.Multiply },
            [nameof(LayerOptions.Blur)] = new() { Blur = 4 },
            [nameof(LayerOptions.ColorMatrix)] = new() { ColorMatrix = ColorMatrix.CreateSaturation(0.5) },
            [nameof(LayerOptions.IsLuminanceMask)] = new() { IsLuminanceMask = true },
            [nameof(LayerOptions.TintColor)] = new() { TintColor = Colors.Red },
            [nameof(LayerOptions.BlendSpace)] = new() { BlendSpace = BlendSpace.EncodedSrgb },
            [nameof(LayerOptions.Filter)] = new() { Filter = new OffsetFilter(new(3, 3)) },
            [nameof(LayerOptions.BackdropFilter)] = new() { BackdropFilter = new BlurFilter(4), BackdropArea = s_rect },
        };

        // These only change how the layer is put together, not how much there is to do for a pixel.
        string[] free = [nameof(LayerOptions.Opacity), nameof(LayerOptions.IsSeamless), nameof(LayerOptions.IsCutOnce), nameof(LayerOptions.IsOpenToBackdrops), nameof(LayerOptions.BackdropArea), nameof(LayerOptions.BlurQuality)];
        CheckProperties<LayerOptions>([.. options.Keys, .. free]);
        var plain = GetPriceOfLayer(new() { IsCutOnce = true, Opacity = 0.5 });
        Assert.IsGreaterThan(GetPrice(DrawTwo) + WorkPrices.Group, plain);
        foreach (var (name, option) in options)
        {
            Assert.IsGreaterThan(plain + s_rect.Width * s_rect.Height, GetPriceOfLayer(option), name);
        }
    }

    [TestMethod]
    public void InheritedBackdropQuality_CoversBothFootprints()
    {
        // With a deviation of two, Fast halves once and reaches farther than Exact.
        var backdrop = new Backdrop { Blur = 4 };
        var exact = GetPriceOfBackdrop(backdrop with { BlurQuality = BlurQuality.Exact });
        var fast = GetPriceOfBackdrop(backdrop with { BlurQuality = BlurQuality.Fast });
        Assert.IsGreaterThan(exact, fast);
        Assert.AreEqual(fast, GetPriceOfBackdrop(backdrop));
    }

    [TestMethod]
    public void EachOptionOfABackdropAndOfAPlane_HasAPriceOrNeedsNone()
    {
        CheckProperties<Backdrop>([nameof(Backdrop.Blur), nameof(Backdrop.BlurQuality), nameof(Backdrop.ColorMatrix)]);
        var blur = GetPriceOfBackdrop(new() { Blur = 4 });
        var colors = GetPriceOfBackdrop(new() { ColorMatrix = ColorMatrix.CreateSaturation(0.5) });
        Assert.IsGreaterThan(colors, blur);
        Assert.IsGreaterThan(WorkPrices.Group + 2 * s_rect.Width * s_rect.Height, colors);
        Assert.IsGreaterThan(blur, GetPriceOfBackdrop(new() { Blur = 4, ColorMatrix = ColorMatrix.CreateSaturation(0.5) }));

        // Only a frame knows what is below a backdrop, and how large the page of a plane is. In a space, each plane can have one.
        CheckProperties<PlaneOptions>([nameof(PlaneOptions.Scale), nameof(PlaneOptions.IsBackHidden)]);
        Assert.AreEqual(double.PositiveInfinity, GetPrice(static recorder => recorder.DrawBackdrop(s_rect, new Backdrop { Blur = 4 })));
        Assert.AreEqual(double.PositiveInfinity, GetPrice(static recorder =>
        {
            using var plane = recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 });
            DrawTwo(recorder);
        }));
        Assert.AreEqual(double.PositiveInfinity, GetPrice(static recorder =>
        {
            using var space = recorder.Space();
            DrawTwo(recorder);
        }));
    }

    [TestMethod]
    public void ThePrice_GrowsAsThePictureDoes()
    {
        // The three sums hold for each matrix, and the largest scale counts.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 20), Colors.Red);
        var work = PictureWork.Get(recorder.Finish()).Total;
        const double side = 1 + WorkPrices.SidePixel;
        Assert.AreEqual(new Work(WorkPrices.Command + 1, 30 * side, 200), work);
        Assert.AreEqual(work, work.Transform(Matrix3x2F64.CreateTranslation(1000, -5)));
        Assert.AreEqual(new Work(WorkPrices.Command + 1, 90 * side, 1800), work.Transform(Matrix3x2F64.CreateScale(3)));
        var turned = work.Transform(Matrix3x2F64.CreateRotation(1) * Matrix3x2F64.CreateScale(2, 5));
        Assert.AreEqual(150 * side, turned.Lengths, 1e-9);
        Assert.AreEqual(2000, turned.Areas, 1e-9);
        Assert.IsFalse(work.Transform(new Matrix3x2F64(1e200, 0, 0, 1e200, 0, 0)).Total <= long.MaxValue); // Infinite or NaN, which never fits
    }

    private static void CheckProperties<T>(string[] known)
    {
        var names = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).ToArray();
        CollectionAssert.AreEquivalent(names, known, $"{typeof(T).Name} has a new option. Does it need a price in {nameof(WorkPrices)}?");
    }

    private static Bitmap CreateImage() => Bitmap.Create(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(200));

    // One shape alone needs no layer for its opacity
    private static void DrawTwo(PictureRecorder recorder)
    {
        recorder.FillRect(s_rect, Colors.Red);
        recorder.FillRect(s_rect, Colors.Blue);
    }

    private static double GetPriceOfLayer(LayerOptions options) => GetPrice(recorder =>
    {
        using var layer = recorder.Layer(options);
        DrawTwo(recorder);
    });

    // What it costs with nothing below it
    private static double GetPriceOfBackdrop(Backdrop backdrop)
    {
        var recorder = new PictureRecorder();
        recorder.DrawBackdrop(s_rect, backdrop);
        var content = recorder.Finish().Content;
        return CommandWork.Get(content, content.Commands[0], 0, out _).Total;
    }

    private static double GetPrice(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return PictureWork.Get(recorder.Finish()).Total.Total;
    }
}
