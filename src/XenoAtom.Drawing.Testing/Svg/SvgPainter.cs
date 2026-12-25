namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>Draws the picture of a reader with the public API.</summary>
internal sealed partial class SvgPainter(SvgReader reader, PictureRecorder recorder)
{
    /// <summary>Draws a node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="matrix">The matrix from the space around it.</param>
    public void Draw(SvgNode node, in Matrix3x2F64 matrix)
    {
        using var view = node.View is { } rect ? recorder.Clip(rect, matrix) : default;
        var space = node.Transform * matrix;
        var opacity = 1.0;
        if (node.Style is { } style)
        {
            foreach (var effect in (ReadOnlySpan<string>)["clip-path", "mask", "mix-blend-mode", "isolation", "filter", "background-color"])
            {
                if (style.GetText(effect) != "none")
                {
                    throw new SvgNotSupportedException(effect, isWaiting: effect == "filter");
                }
            }
            opacity = style.Get("opacity", 1.0, SvgText.TryParseShare);
            using var layer = opacity < 1 ? recorder.Layer((float)opacity) : default;
            if (node.Path is { } path && style.GetWord("visibility", "visible", "hidden", "collapse") == "visible")
            {
                DrawShape(node, style, path, space);
            }
            DrawChildren(node, space);
        }
        else
        {
            DrawChildren(node, space);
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
        if (style.GetWord("shape-rendering", "auto", "geometricPrecision", "optimizeSpeed", "crispEdges") is "optimizeSpeed" or "crispEdges")
        {
            throw new SvgNotSupportedException("shapes without smooth edges");
        }
        if (style.GetText("paint-order") is not ("none" or "normal"))
        {
            throw new SvgNotSupportedException("paint-order");
        }

        if (GetPaint(node, style, "fill", "black") is { } fill)
        {
            recorder.Fill(path, style.GetWord("fill-rule", "nonzero", "evenodd") == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero, fill, matrix);
        }
        if (GetPaint(node, style, "stroke", "none") is { } paint)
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
            var parts = text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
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
            MiterLimit = style.Get("stroke-miterlimit", 4.0, (string text, SvgStyle style, out double value) => SvgText.TryParseNumber(text, style, out value) && value >= 1),
            Dashes = dashes,
            DashOffset = offset,
        };
    }
}
