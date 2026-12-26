using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>How lines are aligned, where they end, and what else can be in them.</summary>
internal sealed class TextLayoutPage : Page
{
    private const double TextWidth = 108;

    private readonly Picture _picture;

    public TextLayoutPage()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 10; i++)
        {
            DrawCard(recorder, GetCard(i));
        }
        recorder.Draw(Captions.Create("Lines and paragraphs", "Options of a layout: where lines begin and end, how many there are, and what stands in them",
            ("`Left`", 100, 246), ("`Center`", 250, 246), ("`Right`", 400, 246), ("`Justify`", 550, 246), ("`LineHeight`", 700, 246),
            ("`Wrap`", 100, 446), ("`WrapWholeWords`", 250, 446), ("`MaxLines`, `Ellipsis`", 400, 446), ("`AppendInlineBox`", 550, 446), ("`TabWidth`", 700, 446)));

        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var style = new TextStyle(Fonts.GetSans(10.5), Palette.Ink);
        const string Poem = "The wind has gone to sleep at last, and all the boats are home. The moon is walking on the sea, on roads of silver foam.";
        TextAlignment[] alignments = [TextAlignment.Left, TextAlignment.Center, TextAlignment.Right, TextAlignment.Justify];
        for (var i = 0; i < alignments.Length; i++)
        {
            DrawText(i, Poem, new TextLayoutOptions { MaxWidth = TextWidth, Alignment = alignments[i], LineHeight = 17 });
        }
        DrawText(4, "The wind has gone to sleep at last, and all the boats are home.", new TextLayoutOptions { MaxWidth = TextWidth, LineHeight = 26 });

        // A word that is wider than its box is broken, or leaves the box
        const string Word = "A word such as Schifffahrtsgesellschaft can be too long.";
        for (var i = 0; i < 2; i++)
        {
            var box = RectF64.FromSize(GetCard(5 + i).Left + 14, 300, 84, i == 0 ? 70 : 53);
            recorder.FillRect(box, Palette.Indigo.WithAlpha(0.08));
            recorder.FillRect(new RectF64(box.Right, box.Top, box.Right + 1, box.Bottom), Palette.Indigo.WithAlpha(0.5));
            DrawText(5 + i, Word, new TextLayoutOptions { MaxWidth = 84, Wrapping = i == 0 ? TextWrapping.Wrap : TextWrapping.WrapWholeWords, LineHeight = 17 });
        }

        DrawText(7, Poem, new TextLayoutOptions { MaxWidth = TextWidth, MaxLines = 4, Ellipsis = "…", LineHeight = 17 });
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(346, 384, 416, 406), 6), Palette.Indigo);
        builder.Clear().Append("Read more", style with { Color = Colors.White, Font = Fonts.GetSans(10, 600) }).Build().Draw(recorder, new PointF64(354.5, 388));

        DrawBoxes(recorder, builder, style);
        DrawPrices(recorder, builder, style);
        _picture = recorder.Finish();

        void DrawText(int card, string text, TextLayoutOptions options)
            => builder.Clear().Append(text, style).Build(options).Draw(recorder, new PointF64(GetCard(card).Left + 14, GetCard(card).Top + 16));
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static RectF64 GetCard(int index) => RectF64.FromSize(32 + index % 5 * 150, 84 + index / 5 * 200, 136, 186);

    // The layout leaves room for things that somebody else draws, and says where it is
    private static void DrawBoxes(PictureRecorder recorder, TextLayoutBuilder builder, TextStyle style)
    {
        var layout = builder.Clear()
            .Append("Press ", style).AppendInlineBox(new SizeF64(19, 16), 12, style)
            .Append(" to go up. Mix ", style).AppendInlineBox(new SizeF64(30, 14), 11, style)
            .Append(" with ", style).AppendInlineBox(new SizeF64(30, 14), 11, style)
            .Append(" and rate it: ", style).AppendInlineBox(new SizeF64(70, 14), 11, style)
            .Build(new TextLayoutOptions { MaxWidth = TextWidth, LineHeight = 22 });
        var place = Matrix3x2F64.CreateTranslation(GetCard(8).Left + 14, GetCard(8).Top + 16);
        layout.Draw(recorder, place);

        var boxes = layout.InlineBoxes;
        recorder.FillRoundedRect(new RoundedRectF64(boxes[0].Bounds, 4), Palette.Line, place);
        recorder.Fill(GeometryPath.Parse("M9.5 3.5 14 9h-3v4H8V9H5z"), Palette.Ink, Matrix3x2F64.CreateTranslation(boxes[0].Bounds.Left, boxes[0].Bounds.Top) * place);
        recorder.FillRoundedRect(new RoundedRectF64(boxes[1].Bounds, 7), Palette.Sky, place);
        recorder.FillRoundedRect(new RoundedRectF64(boxes[2].Bounds, 7), Palette.Amber, place);
        var star = GeometryPath.Parse("M12 2l3 6.6 7.2.8-5.4 4.8 1.6 7.1L12 17.6l-6.4 3.7 1.6-7.1L1.8 9.4 9 8.6z");
        for (var i = 0; i < 5; i++)
        {
            recorder.Fill(star, i < 4 ? Palette.Coral : Palette.Line, Matrix3x2F64.CreateScale(0.58) * Matrix3x2F64.CreateTranslation(boxes[3].Bounds.Left + i * 14, boxes[3].Bounds.Top) * place);
        }
    }

    private static void DrawPrices(PictureRecorder recorder, TextLayoutBuilder builder, TextStyle style)
    {
        var strong = style with { Font = Fonts.GetSans(10.5, 700) };
        builder.Clear().Append("Item\tCups\tPrice\n", strong)
            .Append("Tea\t2\t5.20\nCocoa\t1\t3.40\nLatte\t3\t9.90\nWater\t4\t0.00\n", style)
            .Append("Sum\t10\t18.50", strong)
            .Build(new TextLayoutOptions { TabWidth = 40, LineHeight = 20 })
            .Draw(recorder, new PointF64(GetCard(9).Left + 14, GetCard(9).Top + 16));
        recorder.FillRect(RectF64.FromSize(GetCard(9).Left + 14, GetCard(9).Top + 37, TextWidth, 1), Palette.Line);
        recorder.FillRect(RectF64.FromSize(GetCard(9).Left + 14, GetCard(9).Top + 116, TextWidth, 1), Palette.Ink);
    }
}
