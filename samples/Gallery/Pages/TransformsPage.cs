using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>A matrix moves, turns, scales, mirrors and skews what is drawn, with its outlines and its paints.</summary>
internal sealed class TransformsPage : Page
{
    private static readonly RoundedRectF64 s_petal = new(new RectF64(20, -11, 106, 11), 11);
    private static readonly RectF64 s_vanBounds = new(-40, -22, 40, 24);
    private static readonly RectF64 s_frame = new(662, 306, 722, 420);

    private readonly Picture _van = Scenery.CreateVan();
    private readonly Stroke _ghost = new(1.2) { Dashes = [4, 3] };

    // Each one moves the origin, the middle of the van, into its card
    private readonly (Matrix3x2F64 Ghost, Matrix3x2F64 Van)[] _places =
    [
        (Matrix3x2F64.CreateTranslation(344, 132), Matrix3x2F64.CreateTranslation(384, 196)),
        (Matrix3x2F64.CreateTranslation(364, 364), Matrix3x2F64.CreateRotation(-Math.PI / 7) * Matrix3x2F64.CreateTranslation(364, 364)),
        (Matrix3x2F64.CreateTranslation(528, 163), Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(528, 163)),
        (Matrix3x2F64.CreateTranslation(528, 364), Matrix3x2F64.CreateSkew(-0.6, 0) * Matrix3x2F64.CreateTranslation(528, 364)),
        (Matrix3x2F64.CreateTranslation(692, 130), Matrix3x2F64.CreateScale(-1, 1) * Matrix3x2F64.CreateTranslation(692, 194)),
        (Matrix3x2F64.CreateFromRects(s_vanBounds, s_frame), Matrix3x2F64.CreateFromRects(s_vanBounds, s_frame)),
    ];

    private readonly Picture _captions = Captions.Create("Transforms", "A matrix changes a shape together with its outline and its paint",
        ("`CreateRotation`, 24 times", 152, 446), ("`CreateTranslation`", 364, 246), ("`CreateScale(1.5)`", 528, 246), ("`CreateScale(-1, 1)`", 692, 246),
        ("`CreateRotation`", 364, 446), ("`CreateSkew`", 528, 446), ("`CreateFromRects`", 692, 446));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 272, 470));
        for (var i = 0; i < 6; i++)
        {
            DrawCard(recorder, RectF64.FromSize(288 + i % 3 * 164, 84 + i / 3 * 200, 152, 186));
        }
        recorder.Draw(_captions);

        for (var i = 0; i < 24; i++)
        {
            // First the rotation around the origin, then the move
            var place = Matrix3x2F64.CreateRotation(i * Math.Tau / 24) * Matrix3x2F64.CreateTranslation(152, 262);
            recorder.FillRoundedRect(s_petal, Color.FromOklch(0.72, 0.16, i * 15).WithAlpha(0.7), place);
        }

        // Where the van was, and where it is now
        recorder.StrokeRect(s_frame, _ghost, Palette.Indigo);
        foreach (ref readonly var place in _places.AsSpan())
        {
            recorder.Stroke(Scenery.VanBody, _ghost, Palette.Muted, place.Ghost);
            recorder.Draw(_van, place.Van);
        }
    }
}
