using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Text of 12 pixels, drawn with the options of a renderer that change it, and its pixels enlarged.</summary>
internal sealed class SmallTextPage : Page
{
    private const string Paragraph = "On a screen with few pixels, an x is six or seven pixels high. So its top edge would be gray, if the renderer did not move it to a whole pixel. The widths stay as they are: no line gets longer, and no word moves to the next one.";

    private static readonly (string Name, RenderOptions Options)[] s_options =
    [
        ("IsSmallTextFitted = true", new RenderOptions()),
        ("IsSmallTextFitted = false", new RenderOptions { IsSmallTextFitted = false }),
        ("SubpixelOrder.Rgb", new RenderOptions { SubpixelOrder = SubpixelOrder.Rgb }),
        ("SubpixelOrder.Bgr", new RenderOptions { SubpixelOrder = SubpixelOrder.Bgr }),
        ("TextWeightCorrection = 1", new RenderOptions()),
        ("TextWeightCorrection = 0", new RenderOptions { TextWeightCorrection = 0 }),
    ];

    // The options are for a whole target. So each text has a bitmap of its own, and the page shows its pixels
    private readonly (Bitmap Image, RectF64 Place, ImageFilter Filter)[] _images;
    private readonly Picture _captions = Captions.Create("Small text", "Text of 12 pixels for a screen without a scale, and each pixel eight times as large",
        [.. s_options.Select((option, i) => ($"`{option.Name}`", GetCard(i).Center.X, GetCard(i).Bottom - 21))]);

    public SmallTextPage()
    {
        var images = new List<(Bitmap, RectF64, ImageFilter)>();
        for (var i = 0; i < s_options.Length; i++)
        {
            var (card, options) = (GetCard(i), s_options[i].Options);
            Add("Sharp", Palette.Ink, Colors.White, new Size32(41, 21), card.Left + 10, card.Top + 10, 4);
            if (i < 4)
            {
                // One pixel of the bitmap is one pixel of the picture in the docs
                Add(Paragraph, Palette.Ink, Colors.White, new Size32(324, 96), card.Left + 184, card.Top + 31, 0.5);
            }
            else
            {
                Add("Sharp", Colors.White, Palette.Night, new Size32(41, 21), card.Left + 186, card.Top + 10, 4);
            }

            void Add(string text, Color color, Color ground, Size32 size, double left, double top, double scale)
                => images.Add((CreateText(text, color, ground, size, options), RectF64.FromSize(left, top, size.Width * scale, size.Height * scale), scale > 1 ? ImageFilter.Nearest : ImageFilter.LinearMipmap));
        }
        _images = [.. images];
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < s_options.Length; i++)
        {
            DrawCard(recorder, GetCard(i));
        }
        recorder.Draw(_captions);
        foreach (var (image, place, filter) in _images)
        {
            recorder.DrawImage(image, place, new ImageOptions { Filter = filter });
        }
    }

    private static RectF64 GetCard(int index) => RectF64.FromSize(32 + index % 2 * 376, 84 + index / 2 * 131, 360, 124);

    private static Bitmap CreateText(string text, Color color, Color ground, Size32 size, RenderOptions options)
    {
        var recorder = new PictureRecorder();
        TextLayout.Create(text, new TextStyle(Fonts.GetSans(12), color), new TextLayoutOptions { MaxWidth = size.Width - 4 }).Draw(recorder, new PointF64(4, 2));
        return recorder.ToBitmap(size.Width, size.Height, options with { Background = ground });
    }
}
