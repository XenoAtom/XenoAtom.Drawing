using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Filters with several steps, which read each other, as those of CSS and SVG do.</summary>
internal sealed class FiltersPage : Page
{
    private const double CellWidth = 172;
    private const double CellHeight = 152;

    // All cells have the same place in their own space, so a filter with a region works in each of them
    private static readonly RectF64 s_cell = new(0, 0, CellWidth, CellHeight);

    // Gray, and then from a dark blue to a warm yellow
    private static readonly LayerFilter s_twoColors = new ColorCurveFilter
    {
        Input = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { BlendSpace = BlendSpace.EncodedSrgb },
        BlendSpace = BlendSpace.EncodedSrgb,
        Red = ColorCurve.CreateTable(0.12, 0.93, 1),
        Green = ColorCurve.CreateTable(0.07, 0.35, 0.93),
        Blue = ColorCurve.CreateTable(0.35, 0.45, 0.66),
    };

    // Water moves a picture more to the side than up and down
    private static readonly LayerFilter s_waves = new DisplacementFilter(new NoiseFilter(new SizeF64(0.012, 0.11)) { OctaveCount = 2, Seed = 3, IsFractal = true }, 26)
    {
        Input = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.8)) { BlendSpace = BlendSpace.EncodedSrgb },
        ChannelX = ColorChannel.Red,
    };

    // What differs from its neighbors becomes dark
    private static readonly LayerFilter s_drawing = new ColorMatrixFilter(new([
        -2.2, -2.2, -2.2, 0, 1,
        -2.0, -2.0, -2.0, 0, 1,
        -1.4, -1.4, -1.4, 0, 1,
        0, 0, 0, 1, 0]))
    {
        Input = new ConvolutionFilter(3, 3, -1, -1, -1, -1, 8, -1, -1, -1, -1) { PreservesAlpha = true, BlendSpace = BlendSpace.EncodedSrgb },
        BlendSpace = BlendSpace.EncodedSrgb,
    };

    // The picture becomes thicker and white, with a soft edge that a steep curve makes hard again. Below it is a shadow
    private static readonly LayerFilter s_sticker = new MergeFilter(
        new DropShadowFilter(new SizeF64(0, 3), 7, Palette.Ink.WithAlpha(0.45))
        {
            Input = new ColorMatrixFilter(new([
                0, 0, 0, 0, 1,
                0, 0, 0, 0, 1,
                0, 0, 0, 0, 1,
                0, 0, 0, 9, -4]))
            {
                Input = new BlurFilter(5) { Input = new MorphologyFilter(new SizeF64(4, 4)) { IsDilation = true } },
            },
        },
        LayerFilter.Source);

    // A lamp shines on letters with round edges
    private static readonly LayerFilter s_metal = new BlendFilter(BlendMode.SourceAtop, below: LayerFilter.Source)
    {
        Input = new SpecularLightFilter(LightSource.CreatePoint(new PointF64(40, -30), height: 90))
        {
            Input = new BlurFilter(5), Region = s_cell, SurfaceScale = 6, Strength = 1.3, Exponent = 22, Color = Color.Parse("#fff1c9"),
        },
    };

    // A noise is the height of the paper, and the ink takes its light
    private static readonly LayerFilter s_paper = new BlendFilter(BlendMode.Multiply, below: LayerFilter.Source)
    {
        Input = new DiffuseLightFilter(LightSource.CreateDistant(azimuthDegrees: 225, elevationDegrees: 58))
        {
            Input = new NoiseFilter(new SizeF64(0.045, 0.045)) { OctaveCount = 5, IsFractal = true }, Region = s_cell, SurfaceScale = 2.2, Strength = 1.15, Color = Color.Parse("#fff6e4"),
        },
    };

    // A small picture of a meadow is repeated, and only the letters of the layer show it
    private static readonly LayerFilter s_meadow = new BlendFilter(BlendMode.SourceIn, below: LayerFilter.Source)
    {
        Input = new TileFilter { Input = new PictureFilter(CreateFlowers()) { Region = RectF64.FromSize(0, 0, 26, 24) }, Region = s_cell },
    };

    private static readonly LayerFilter s_glass = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.6))
    {
        Input = new BlurFilter(18) { BlendSpace = BlendSpace.EncodedSrgb, Edges = ImageTile.Mirror },
        BlendSpace = BlendSpace.EncodedSrgb,
    };

    private readonly Picture[] _cells;
    private readonly Picture _captions = Captions.Create("Filters", "Each step reads the picture of another one, as in the filters of CSS and SVG",
        ("gray, then `ColorCurveFilter`", 118, 240), ("waves: `DisplacementFilter`", 306, 240), ("edges: `ConvolutionFilter`", 494, 240), ("an outline: `MorphologyFilter`", 682, 240),
        ("a lamp: `SpecularLightFilter`", 118, 434), ("paper: noise and light", 306, 434), ("a small `PictureFilter` in tiles", 494, 434), ("`BackdropFilter`, with a mask", 682, 434));

    public FiltersPage() => _cells =
    [
        CreateCell(static (recorder, _) =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = s_twoColors });
            DrawPhoto(recorder, SampleImages.City);
        }),

        // The shore, and below it the same picture upside down in the water
        CreateCell(static (recorder, _) =>
        {
            const double water = 95;
            var shore = new ImageOptions { Source = RectF64.FromSize(60, 2, 600, 331) };
            recorder.DrawImage(SampleImages.Landscape, new RectF64(0, 0, CellWidth, water), shore);
            using var clip = recorder.Clip(new RectF64(0, water, CellWidth, CellHeight));
            using var layer = recorder.Layer(new LayerOptions { Filter = s_waves }, new Matrix3x2F64(1, 0, 0, -1, 0, 2 * water));
            recorder.DrawImage(SampleImages.Landscape, new RectF64(-16, 0, CellWidth + 16, water), shore);
        }),

        CreateCell(static (recorder, _) =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = s_drawing });
            recorder.DrawImage(SampleImages.Balloons, s_cell.Inflate(4), new ImageOptions { Source = RectF64.FromSize(90, 0, 540, 477) }); // Its edges are outside of the cell
        }),

        CreateCell(static (recorder, pen) =>
        {
            recorder.FillRect(s_cell, new LinearGradient(new(0, 0), new(CellWidth, CellHeight), Palette.Teal, Palette.Sky));
            using var layer = recorder.Layer(new LayerOptions { Filter = s_sticker });
            pen.Write("🦊", new TextStyle(new Font(Fonts.Emoji, 78)), CellWidth / 2, 26, 0.5);
        }),

        CreateCell(static (recorder, pen) =>
        {
            recorder.FillRect(s_cell, new LinearGradient(new(0, 0), new(0, CellHeight), Color.Parse("#232a5c"), Palette.Night));
            using var layer = recorder.Layer(new LayerOptions { Filter = s_metal });
            pen.Write("Au", Fonts.GetDisplay(96, 700), Color.Parse("#c98a1b"), CellWidth / 2, 14, 0.5);
        }),

        CreateCell(static (recorder, pen) =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = s_paper });
            recorder.FillRect(s_cell, Colors.White);
            recorder.StrokeEllipse(GetCircle(s_cell.Center, 56), new Stroke(3), Palette.Coral);
            recorder.StrokeEllipse(GetCircle(s_cell.Center, 50), new Stroke(1), Palette.Coral);
            pen.Write("HAND MADE", Fonts.GetDisplay(13, 700), Palette.Coral, CellWidth / 2, 47, 0.5);
            pen.Write("No. 13", Fonts.GetDisplay(26, 700), Palette.Coral, CellWidth / 2, 63, 0.5);
            pen.Write("paper", Fonts.GetDisplay(13, 500), Palette.Coral, CellWidth / 2, 94, 0.5);
        }),

        CreateCell(static (recorder, pen) =>
        {
            recorder.FillRect(s_cell, Color.Parse("#fff3dc"));
            using var layer = recorder.Layer(new LayerOptions { Filter = s_meadow });
            pen.Write("SUN", Fonts.GetDisplay(68, 800), Colors.Black, CellWidth / 2, 33, 0.5);
        }),

        // The mask cuts the glass too, so the photo becomes more and more blurred
        CreateCell(static (recorder, _) =>
        {
            DrawPhoto(recorder, SampleImages.Beach);
            using var layer = recorder.Layer(new LayerOptions { BackdropFilter = s_glass, BackdropArea = s_cell });
            recorder.FillRect(s_cell, Palette.Night.WithAlpha(0.25));
            using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn });
            recorder.FillRect(s_cell, new LinearGradient(new(0, 30), new(0, 110), Colors.Transparent, Colors.Black));
        }),
    ];

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);
        for (var i = 0; i < _cells.Length; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(32 + i % 4 * 188, 84 + i / 4 * 194);
            using (recorder.Clip(new RoundedRectF64(s_cell, 12), place))
            {
                recorder.Draw(_cells[i], place);
            }
        }
    }

    // One flower, and a quarter of it at each corner
    private static Picture CreateFlowers() => CreateCell(static (recorder, pen) =>
    {
        recorder.FillRect(new RectF64(0, 0, 26, 24), Color.Parse("#2c8a57"));
        foreach (var (x, y) in ((double, double)[])[(0, 0), (26, 0), (0, 24), (26, 24), (13, 12)])
        {
            pen.Write("🌻", new TextStyle(new Font(Fonts.Emoji, 14)), x, y - 8.5, 0.5);
        }
    });

    private static Picture CreateCell(Action<PictureRecorder, TextPen> draw)
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        draw(recorder, pen);
        return recorder.Finish();
    }

    private static void DrawPhoto(PictureRecorder recorder, Bitmap photo) => recorder.DrawImage(photo, s_cell, new ImageOptions { Source = RectF64.FromSize(90, 0, 540, 477) });
}
