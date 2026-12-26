using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Bitmaps: as they are, in other shapes, turned, enlarged, repeated, and in nine parts.</summary>
internal sealed class ImagesPage : Page
{
    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly Bitmap _cat = SampleImages.Cat;
    private readonly Bitmap _button = CreateButton();

    // A pattern fills any shape. Its matrix says where the image is: here, 720 × 480 pixels become 195 × 130 units
    private readonly ImagePattern _circle;
    private readonly ImagePattern _repeated;
    private readonly ImagePattern _mirrored;

    private readonly Picture _captions = Captions.Create("Images",
        ("DrawImage", 130, 218), ("ImagePattern in a circle", 338, 218), ("with a matrix", 530, 218), ("Source: a part of it", 703, 218),
        ("ImageFilter.Nearest", 98, 366), ("ImageFilter.LinearMipmap", 262, 366), ("ImageTile.Repeat", 453, 366), ("ImageTile.Mirror", 673, 366),
        ("One image of 64 × 64 pixels in nine parts: the corners keep their size", 400, 462));

    public ImagesPage()
    {
        _circle = new ImagePattern(_photo) { Transform = Matrix3x2F64.CreateScale(130 / 480.0) * Matrix3x2F64.CreateTranslation(218, 80) };
        var tile = Matrix3x2F64.CreateScale(48 / 480.0) * Matrix3x2F64.CreateTranslation(358, 258);
        _repeated = new ImagePattern(_photo) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = tile };
        _mirrored = new ImagePattern(_photo) { TileX = ImageTile.Mirror, TileY = ImageTile.Mirror, Transform = tile * Matrix3x2F64.CreateTranslation(220, 0) };
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        recorder.DrawImage(_photo, RectF64.FromSize(32, 80, 195, 130));
        recorder.FillEllipse(RectF64.FromSize(273, 80, 130, 130), _circle);

        // A print on paper, turned with its shadow
        var turn = Matrix3x2F64.CreateRotation(-0.09, new PointF64(530, 145));
        var paper = RectF64.FromSize(449, 86, 162, 118);
        recorder.DrawShadow(paper, new Shadow { Color = Colors.Black.WithAlpha(0.45f), Offset = new SizeF64(0, 5), Blur = 16 }, turn);
        recorder.FillRect(paper, Colors.White, turn);
        recorder.DrawImage(_photo, paper.Deflate(6), new ImageOptions(), turn);

        recorder.DrawImage(_photo, RectF64.FromSize(638, 80, 130, 130), new ImageOptions { Source = RectF64.FromSize(420, 130, 150, 150) });

        // The same 11 × 8 pixels
        recorder.DrawImage(_cat, RectF64.FromSize(32, 262, 132, 96), new ImageOptions { Filter = ImageFilter.Nearest });
        recorder.DrawImage(_cat, RectF64.FromSize(196, 262, 132, 96));

        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(358, 258, 190, 100), 14), _repeated);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(578, 258, 190, 100), 14), _mirrored);

        // The image has two pixels for a unit, so the matrix makes it half as large. It is sharp on a screen with a scale of 2
        var parts = new ImageOptions { Center = new RectF64(28, 28, 36, 36) };
        var half = Matrix3x2F64.CreateScale(0.5);
        recorder.DrawImage(_button, RectF64.FromSize(64, 812, 120, 88), parts, half);
        recorder.DrawImage(_button, RectF64.FromSize(224, 812, 360, 88), parts, half);
        recorder.DrawImage(_button, RectF64.FromSize(624, 812, 912, 88), parts, half);
    }

    private static Bitmap CreateButton()
    {
        // A picture can be drawn without a GPU too
        var recorder = new PictureRecorder();
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 64, 64), 24), Colors.MediumSlateBlue);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(6, 6, 58, 58), 18), Color.Parse("#ecebff"));
        return recorder.Finish().ToBitmap(64, 64);
    }
}
