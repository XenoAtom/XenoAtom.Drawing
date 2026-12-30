using XenoAtom.Drawing;
using XenoAtom.Drawing.Svg;

namespace Gallery.Pages;

/// <summary>SVG files, read with XenoAtom.Drawing.Svg. They are in the folder Svg, except the logo.</summary>
internal sealed class SvgPage : Page
{
    // The fonts of the page, so that the texts of a file look the same on each computer
    private static readonly SvgOptions s_options = new() { Fonts = Fonts.Fallback };

    private readonly SvgPicture _lighthouse = Load("lighthouse.svg", s_options);
    private readonly SvgPicture _visitors = Load("visitors.svg", s_options);
    private readonly SvgPicture _medal = Load("medal.svg", s_options);
    private readonly SvgPicture _clock = Load("clock.svg", s_options);
    private readonly SvgPicture _flowers = Load("flowers.svg", s_options);
    private readonly SvgPicture _logo = Load("XenoAtom.Drawing.svg", s_options);

    // One file. Its shapes have the color currentColor, which the program chooses
    private readonly SvgPicture[] _bells = Array.ConvertAll([Colors.White, Palette.Indigo, Palette.Coral, Palette.Amber], color => Load("bell.svg", new SvgOptions { CurrentColor = color }));

    private readonly Picture _captions = Captions.Create("SVG files", "`SvgPicture.Load` reads a file into a picture, which stays sharp at any size",
        ("gradients, masks, a blur and moving water", 165, 246), ("a style sheet, markers and text", 447, 246), ("light on metal, with filters", 682, 246),
        ("`use` repeats a shape", 118, 446), ("patterns in a clip", 306, 446), ("one file in four sizes", 494, 446), ("`CurrentColor` for an icon", 682, 446));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 298, 270));
        DrawCard(recorder, new RectF64(314, 84, 580, 270));
        DrawCard(recorder, new RectF64(596, 84, 768, 270));
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 188, 284, 172, 186));
        }
        recorder.Draw(_captions);

        DrawFile(recorder, _lighthouse, new RectF64(44, 96, 286, 234), 8);
        DrawFile(recorder, _visitors, new RectF64(326, 96, 568, 234), 0);
        DrawFile(recorder, _medal, new RectF64(608, 96, 756, 234), 0);
        DrawFile(recorder, _clock, new RectF64(44, 296, 192, 434), 0);
        DrawFile(recorder, _flowers, new RectF64(232, 296, 380, 434), 8);

        DrawFile(recorder, _logo, RectF64.FromSize(418, 300, 92, 92), 0);
        DrawFile(recorder, _logo, RectF64.FromSize(516, 344, 48, 48), 0);
        DrawFile(recorder, _logo, RectF64.FromSize(452, 404, 24, 24), 0);
        DrawFile(recorder, _logo, RectF64.FromSize(500, 410, 12, 12), 0);

        ReadOnlySpan<Color> grounds = [Palette.Indigo, Color.Parse("#e6e7fd"), Color.Parse("#ffe9e7"), Palette.Ink];
        for (var i = 0; i < _bells.Length; i++)
        {
            var tile = RectF64.FromSize(616 + i % 2 * 70, 299 + i / 2 * 70, 62, 62);
            recorder.FillRoundedRect(new RoundedRectF64(tile, 14), grounds[i]);
            DrawFile(recorder, _bells[i], RectF64.FromSize(tile.Left + 14, tile.Top + 14, 34, 34), 0);
        }
    }

    private static void DrawFile(PictureRecorder recorder, SvgPicture file, RectF64 bounds, double radius)
    {
        using (recorder.Clip(new RoundedRectF64(bounds, radius)))
        {
            recorder.Draw(file.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, file.Size), bounds));
        }
    }

    private static SvgPicture Load(string name, SvgOptions options) => SvgPicture.Load(Path.Combine(AppContext.BaseDirectory, "Svg", name), options);
}
