using XenoAtom.Drawing;
using XenoAtom.Drawing.Svg;

namespace Gallery.Pages;

/// <summary>SVG files that many people know. Svg/Known/readme.md says who drew them, and where they come from.</summary>
internal sealed class KnownSvgPage : Page
{
    private readonly SvgPicture _tux = Load("tux");
    private readonly SvgPicture[] _files = Array.ConvertAll(["ferris-happy", "rocket", "unicorn", "parrot", "fox", "butterfly", "ferris", "globe", "hamburger", "party-popper", "octopus", "ringed-planet"], Load);

    private readonly Picture _captions = Captions.Create("Drawings that you may know", "Tux by Larry Ewing and Garrett LeSage, Ferris the crab by Karen Rustad Tölva, and the Fluent emoji of Microsoft");

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);
        DrawCard(recorder, new RectF64(32, 84, 298, 470));
        DrawFile(recorder, _tux, new RectF64(46, 98, 284, 456));
        for (var i = 0; i < _files.Length; i++)
        {
            var card = RectF64.FromSize(314 + i % 4 * 116, 84 + i / 4 * 132, 106, 122);
            DrawCard(recorder, card);
            DrawFile(recorder, _files[i], card.Inflate(-8));
        }
    }

    // As large as it can be in the middle of the bounds
    private static void DrawFile(PictureRecorder recorder, SvgPicture file, RectF64 bounds)
    {
        var scale = Math.Min(bounds.Width / file.Size.Width, bounds.Height / file.Size.Height);
        recorder.Draw(file.Picture, Matrix3x2F64.CreateScale(scale, scale)
            * Matrix3x2F64.CreateTranslation(bounds.Left + (bounds.Width - file.Size.Width * scale) / 2, bounds.Top + (bounds.Height - file.Size.Height * scale) / 2));
    }

    private static SvgPicture Load(string name) => SvgPicture.Load(Path.Combine(AppContext.BaseDirectory, "Svg", "Known", name + ".svg"));
}
