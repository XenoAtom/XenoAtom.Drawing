namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>Draws the picture of a reader with the public API.</summary>
/// <param name="reader">The reader.</param>
/// <param name="recorder">What gets the picture.</param>
/// <param name="frameSpace">Which numbers the frame mixes. A mask by luminance takes the same ones.</param>
internal sealed partial class SvgPainter(SvgReader reader, PictureRecorder recorder, BlendSpace frameSpace)
{
    private static readonly Dictionary<string, BlendMode> s_blendModes = new()
    {
        ["normal"] = BlendMode.SourceOver, ["multiply"] = BlendMode.Multiply, ["screen"] = BlendMode.Screen, ["overlay"] = BlendMode.Overlay, ["darken"] = BlendMode.Darken,
        ["lighten"] = BlendMode.Lighten, ["color-dodge"] = BlendMode.ColorDodge, ["color-burn"] = BlendMode.ColorBurn, ["hard-light"] = BlendMode.HardLight,
        ["soft-light"] = BlendMode.SoftLight, ["difference"] = BlendMode.Difference, ["exclusion"] = BlendMode.Exclusion, ["hue"] = BlendMode.Hue,
        ["saturation"] = BlendMode.Saturation, ["color"] = BlendMode.Color, ["luminosity"] = BlendMode.Luminosity, ["plus-lighter"] = BlendMode.Plus,
    };

    // From the space of the recorder to the pixels of the target.
    private Matrix3x2F64 _toPixels = Matrix3x2F64.Identity;

    /// <summary>Draws a node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="matrix">The matrix from the space around it.</param>
    public void Draw(SvgNode node, in Matrix3x2F64 matrix)
    {
        using var view = node.View is { } rect ? recorder.Clip(rect, matrix) : default;
        var space = node.Transform * matrix;
        if (node.Style is not { } style)
        {
            DrawChildren(node, space);
            return;
        }
        if (node.IsPiece)
        {
            DrawContent(node, style, space);
            return;
        }
        var opacity = style.Get("opacity", 1.0, SvgText.TryParseShare);
        var mode = GetBlendMode(style);
        var (clip, mask) = (style.GetText("clip-path"), style.GetText("mask"));

        // The modes in a group with an effect do not see what is below the group
        var isGroup = style.GetWord("isolation", "auto", "isolate") == "isolate" || ((clip != "none" || mask != "none" || style.GetText("filter") != "none") && HasBlendMode(node));
        using var layer = opacity < 1 || mode != BlendMode.SourceOver || isGroup ? recorder.Layer(new LayerOptions { Opacity = opacity, BlendMode = mode }) : default;
        DrawClipped(node, clip, space, () => DrawMasked(node, mask, space, () => DrawFiltered(node, style, space)));
    }

    private void DrawContent(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        if (IsVisible(style))
        {
            DrawImage(node, style, matrix);
            if (node.Path is { } path)
            {
                DrawShape(node, style, path, matrix);
            }
        }
        DrawChildren(node, matrix);
    }

    private static BlendMode GetBlendMode(SvgStyle style) => s_blendModes[style.GetWord("mix-blend-mode", ["normal", .. s_blendModes.Keys])];

    private static bool HasBlendMode(SvgNode node) => node.Children.Any(child => (child.Style is { } style && GetBlendMode(style) != BlendMode.SourceOver) || HasBlendMode(child));

    private void DrawImage(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        if (node.Image is { } image)
        {
            // resvg enlarges images with a cubic curve too
            var filter = style.GetWord("image-rendering", "auto", "optimizeQuality", "optimizeSpeed", "smooth", "high-quality", "crisp-edges", "pixelated") switch
            {
                "crisp-edges" => ImageFilter.Nearest,
                "optimizeSpeed" or "pixelated" => ImageFilter.Pixelated,
                "smooth" => ImageFilter.Linear,
                _ => ImageFilter.Cubic,
            };
            using var view = recorder.Clip(node.ImageRect, matrix);
            recorder.DrawImage(image, new RectF64(0, 0, image.Width, image.Height), new ImageOptions { Filter = filter }, node.ImageTransform * matrix);
        }
    }

    private void DrawChildren(SvgNode node, in Matrix3x2F64 matrix)
    {
        foreach (var child in node.Children)
        {
            Draw(child, matrix);
        }
    }

    private void DrawShape(SvgNode node, SvgStyle style, GeometryPath path, in Matrix3x2F64 matrix)
    {
        if (style.GetText("vector-effect") != "none")
        {
            throw new SvgNotSupportedException("vector-effect");
        }
        var edges = style.GetWord(node.IsPiece ? "text-rendering" : "shape-rendering", "auto", "geometricPrecision", "optimizeLegibility", "optimizeSpeed", "crispEdges");
        using var sharp = edges is "optimizeSpeed" or "crispEdges" ? recorder.SharpEdges() : default;

        if (IsStrokeFirst(style))
        {
            DrawStroke(node, style, path, matrix);
            DrawFill(node, style, path, matrix);
        }
        else
        {
            DrawFill(node, style, path, matrix);
            DrawStroke(node, style, path, matrix);
        }
    }

    // What the property does not name comes later, in the usual order.
    private static bool IsStrokeFirst(SvgStyle style)
    {
        var order = style.Get("paint-order", [], static (string text, SvgStyle _, out string[] names) =>
        {
            names = text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return names is ["normal"] || (names.Length is > 0 and <= 3 && names.Distinct().Count() == names.Length && names.All(static name => name is "fill" or "stroke" or "markers"));
        });
        var (fill, stroke) = (Array.IndexOf(order, "fill"), Array.IndexOf(order, "stroke"));
        return stroke >= 0 && (fill < 0 || stroke < fill);
    }

    private void DrawFill(SvgNode node, SvgStyle style, GeometryPath path, in Matrix3x2F64 matrix)
    {
        var fill = GetPaint(node, style, "fill", "black", out var pattern);
        if (pattern is not null)
        {
            DrawPattern(pattern, node, path, GetRule(node, style, "fill-rule"), GetOpacity(style, "fill"), matrix);
        }
        else if (fill is { } paint)
        {
            recorder.Fill(path, GetRule(node, style, "fill-rule"), paint, matrix);
        }
    }

    private void DrawStroke(SvgNode node, SvgStyle style, GeometryPath path, in Matrix3x2F64 matrix)
    {
        var line = GetPaint(node, style, "stroke", "none", out var pattern);
        if (pattern is not null)
        {
            var outline = PathStroker.Stroke(path, GetStroke(node, style, path), Matrix3x2F64.Identity, tolerance: 0.01);
            DrawPattern(pattern, node, outline, FillRule.NonZero, GetOpacity(style, "stroke"), matrix);
        }
        else if (line is { } paint)
        {
            recorder.Stroke(path, GetStroke(node, style, path), paint, matrix);
        }
    }

    private static Stroke GetStroke(SvgNode node, SvgStyle style, GeometryPath path)
    {
        var whole = Math.Sqrt((node.Viewport.Width * node.Viewport.Width + node.Viewport.Height * node.Viewport.Height) / 2);
        bool TryParseLength(string text, SvgStyle style, out double value) => SvgText.TryParseLength(text, style.FontSize, whole, out value);
        var dashes = style.Get("stroke-dasharray", [], (string text, SvgStyle style, out double[] values) =>
        {
            var parts = text.Trim() == "none" ? [] : text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            values = new double[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (!TryParseLength(parts[i], style, out values[i]) || values[i] < 0)
                {
                    return false;
                }
            }
            return true;
        });
        var offset = style.Get("stroke-dashoffset", 0.0, TryParseLength);
        if (dashes.Length > 0 && node.PathLength is { } pathLength and >= 0)
        {
            // A length of 0 makes all others infinite, except 0
            var scale = pathLength == 0 ? double.PositiveInfinity : new PathMeasure(path).Length / pathLength;
            dashes = Array.ConvertAll(dashes, dash => dash == 0 ? 0 : Math.Min(dash * scale, double.MaxValue));
            offset = offset == 0 ? 0 : offset * scale;
        }

        return new(style.Get("stroke-width", 1.0, (string text, SvgStyle style, out double value) => TryParseLength(text, style, out value) && value >= 0))
        {
            Cap = style.GetWord("stroke-linecap", "butt", "round", "square") switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt },
            Join = style.GetWord("stroke-linejoin", "miter", "round", "bevel", "miter-clip", "arcs") switch
            {
                "round" => LineJoin.Round,
                "bevel" => LineJoin.Bevel,
                "miter" => LineJoin.Miter,
                var other => throw new SvgNotSupportedException($"the join '{other}'"),
            },
            MiterLimit = style.Get("stroke-miterlimit", 4.0, (string text, SvgStyle style, out double value) => SvgText.TryParseNumber(text, style, out value) && value >= 0),
            Dashes = dashes,
            DashOffset = offset,
        };
    }
}
