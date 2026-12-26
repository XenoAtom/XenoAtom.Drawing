using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>Records the parts of a page that stay as they are: boxes, texts and images at the places that the layout of an engine gives them, in CSS pixels.</summary>
/// <param name="canvas">Where all of it goes.</param>
internal sealed class WebPainter(SceneCanvas canvas) : IDisposable
{
    private readonly TextLayoutBuilder _builder = new(WebFonts.Fallback);

    public SceneCanvas Canvas => canvas;

    public void Dispose() => _builder.Dispose();

    /// <summary>Records a part that has its own picture.</summary>
    public object Record(Action draw) => canvas.CreatePicture(_ => draw());

    /// <summary>Makes the lines of a text. A <c>*</c> starts and ends a strong part and <c>`</c> one with code, and a link is in <c>[ ]</c>.</summary>
    public TextLayout CreateText(string text, WebStyle style, double width = double.PositiveInfinity, int maxLines = int.MaxValue, TextAlignment alignment = TextAlignment.Start)
    {
        _builder.Clear();
        var rest = text.AsSpan();
        var current = style.Normal;
        while (rest.IndexOfAny("*`[]") is var end and >= 0)
        {
            _builder.Append(rest[..end], current);
            current = rest[end] switch
            {
                '*' when current != style.Strong => style.Strong,
                '`' when current != style.Code => style.Code,
                '[' => style.Link,
                _ => style.Normal,
            };
            rest = rest[(end + 1)..];
        }
        return _builder.Append(rest, current).Build(new() { MaxWidth = width, LineHeight = Math.Round(style.Size * style.LineHeight), MaxLines = maxLines, Alignment = alignment, Ellipsis = maxLines == int.MaxValue ? null : "…" });
    }

    /// <summary>Draws a text and returns its height.</summary>
    public double DrawText(double x, double y, string text, WebStyle style, double width = double.PositiveInfinity, int maxLines = int.MaxValue, TextAlignment alignment = TextAlignment.Start)
    {
        var layout = CreateText(text, style, width, maxLines, alignment);
        canvas.DrawText(layout, Matrix3x2F64.CreateTranslation(x, y));
        return layout.Height;
    }

    /// <summary>Draws a line of text as it is, also with the characters that have a meaning in the others.</summary>
    public void DrawPlainText(double x, double y, string text, TextStyle style) => canvas.DrawText(_builder.Clear().Append(text, style).Build(), Matrix3x2F64.CreateTranslation(x, y));

    /// <summary>Draws a box with round corners and a border of one CSS pixel inside of it.</summary>
    public void DrawBox(RectF64 rect, double radius, SceneColor fill, SceneColor border)
    {
        FillBox(rect, radius, fill);
        canvas.StrokeRoundedRect(new(rect.Left + 0.5, rect.Top + 0.5, rect.Right - 0.5, rect.Bottom - 0.5), Math.Max(radius - 0.5, 0), 1, border, Matrix3x2F64.Identity);
    }

    /// <summary>Draws a box with round corners.</summary>
    public void FillBox(RectF64 rect, double radius, SceneColor fill)
    {
        if (radius > 0)
        {
            canvas.FillRoundedRect(rect, radius, fill, Matrix3x2F64.Identity);
        }
        else
        {
            canvas.FillRect(rect, fill, Matrix3x2F64.Identity);
        }
    }

    /// <summary>Draws a box with a text in its middle, such as a button, a badge or a tag.</summary>
    public void DrawButton(RectF64 rect, double radius, SceneColor fill, string text, WebStyle style)
    {
        FillBox(rect, radius, fill);
        var layout = CreateText(text, style);
        canvas.DrawText(layout, Matrix3x2F64.CreateTranslation(rect.Left + (rect.Width - layout.Width) / 2, rect.Top + (rect.Height - layout.Height) / 2));
    }

    /// <summary>Draws an image that covers a box and is cut at its border, as <c>object-fit: cover</c> and <c>border-radius</c> do it.</summary>
    public void DrawImage(Bitmap image, RectF64 rect, double radius)
    {
        canvas.BeginClip(rect, radius, Matrix3x2F64.Identity);
        canvas.DrawImage(image, Cover(image, rect), Matrix3x2F64.Identity);
        canvas.EndClip();
    }

    /// <summary>Draws an icon with a size of 24 in another size.</summary>
    public void DrawIcon(GeometryPath icon, double x, double y, double size, SceneColor color) => canvas.Fill(icon, color, new Matrix3x2F64(size / 24, 0, 0, size / 24, x, y));

    /// <summary>Gets the smallest place that covers a box and has the shape of an image.</summary>
    public static RectF64 Cover(Bitmap image, RectF64 rect)
    {
        var scale = Math.Max(rect.Width / image.Width, rect.Height / image.Height);
        var (width, height) = (image.Width * scale, image.Height * scale);
        return RectF64.FromSize(rect.Left + (rect.Width - width) / 2, rect.Top + (rect.Height - height) / 2, width, height);
    }
}
