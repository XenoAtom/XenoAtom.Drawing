// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>Draws the nodes of a reader.</summary>
/// <param name="reader">The reader.</param>
/// <param name="recorder">What gets the picture.</param>
/// <param name="toPixels">About how large the space of the recorder is in pixels. Only the images of patterns need it.</param>
internal sealed partial class SvgPainter(SvgReader reader, PictureRecorder recorder, Matrix3x2F64 toPixels)
{
    private static readonly Dictionary<string, BlendMode> s_blendModes = new()
    {
        ["normal"] = BlendMode.SourceOver, ["multiply"] = BlendMode.Multiply, ["screen"] = BlendMode.Screen, ["overlay"] = BlendMode.Overlay, ["darken"] = BlendMode.Darken,
        ["lighten"] = BlendMode.Lighten, ["color-dodge"] = BlendMode.ColorDodge, ["color-burn"] = BlendMode.ColorBurn, ["hard-light"] = BlendMode.HardLight,
        ["soft-light"] = BlendMode.SoftLight, ["difference"] = BlendMode.Difference, ["exclusion"] = BlendMode.Exclusion, ["hue"] = BlendMode.Hue,
        ["saturation"] = BlendMode.Saturation, ["color"] = BlendMode.Color, ["luminosity"] = BlendMode.Luminosity, ["plus-lighter"] = BlendMode.Plus,
    };

    private static readonly string[] s_paintOrder = ["fill", "stroke", "markers"];

    private readonly SvgContext _context = reader.Context;

    /// <summary>Draws a node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="matrix">The matrix from the space around it.</param>
    public void Draw(SvgNode node, in Matrix3x2F64 matrix)
    {
        using var level = _context.Enter();
        _context.Spend(SvgContext.StepsOfElement);
        var space = node.Transform * matrix;
        if (!space.IsFinite)
        {
            return;
        }
        using var view = node.View is { } rect ? recorder.Clip(rect, matrix) : default;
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
        var (clip, mask) = (SvgClipShape.GetText(style), style.GetText("mask"));

        // The modes in a group with an effect do not see what is below the group
        var isGroup = IsIsolated(style) || ((clip != "none" || mask != "none" || style.GetText("filter") != "none") && HasBlendMode(node));
        using var layer = opacity < 1 || mode != BlendMode.SourceOver || isGroup ? recorder.Layer(new LayerOptions { Opacity = opacity, BlendMode = mode }) : default;
        DrawClipped(node, style, clip, space, () => DrawMasked(node, mask, space, () => DrawFiltered(node, style, space)));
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
        var last = _paintContext;
        _paintContext = style.Element is { IsSvg: true, Name: "use" } ? new(node, style, last) : last;
        DrawChildren(node, matrix);
        _paintContext = last;
    }

    /// <summary>Gets whether an element is a group for the modes in it, whatever else it has.</summary>
    internal static bool IsIsolated(SvgStyle style) => style.GetWord("isolation", "auto", "isolate") == "isolate";

    /// <summary>Gets how an element is mixed with what is below it.</summary>
    internal static BlendMode GetBlendMode(SvgStyle style) => s_blendModes[style.GetWord("mix-blend-mode", ["normal", .. s_blendModes.Keys])];

    private bool HasBlendMode(SvgNode node)
    {
        if (node.HasBlendMode is not { } hasMode)
        {
            hasMode = false;
            foreach (var child in node.Children)
            {
                hasMode |= (child is { IsPiece: false, Style: { } style } && GetBlendMode(style) != BlendMode.SourceOver) || HasBlendMode(child);
            }
            node.HasBlendMode = hasMode;
        }
        return hasMode;
    }

    private void DrawImage(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        if (node.Image is not { } image)
        {
            return;
        }
        using var view = recorder.Clip(node.ImageRect, matrix);
        if (image.Picture is { } picture)
        {
            _context.Spend(image.Steps);
            recorder.Draw(picture, node.ImageTransform * matrix);
            return;
        }

        // resvg enlarges images with a cubic curve too
        var filter = style.GetWord("image-rendering", "auto", "optimizeQuality", "optimizeSpeed", "smooth", "high-quality", "crisp-edges", "pixelated") switch
        {
            "crisp-edges" => ImageFilter.Nearest,
            "optimizeSpeed" or "pixelated" => ImageFilter.Pixelated,
            "smooth" => ImageFilter.Linear,
            _ => ImageFilter.Cubic,
        };
        recorder.DrawImage(image.Source!, image.Bounds, new ImageOptions { Filter = filter }, node.ImageTransform * matrix);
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
        var edges = style.GetWord(node.IsPiece ? "text-rendering" : "shape-rendering", "auto", "geometricPrecision", "optimizeLegibility", "optimizeSpeed", "crispEdges");
        foreach (var part in GetPaintOrder(style))
        {
            if (part == "markers")
            {
                DrawMarkers(node, style, matrix);
                continue;
            }
            using var sharp = edges is "optimizeSpeed" or "crispEdges" ? recorder.SharpEdges() : default;
            if (part == "fill")
            {
                DrawFill(node, style, path, matrix);
            }
            else
            {
                DrawStroke(node, style, path, matrix);
            }
        }
    }

    // What the property does not name comes later, in the usual order.
    private static string[] GetPaintOrder(SvgStyle style) => style.Get("paint-order", s_paintOrder, static (string text, SvgStyle _, out string[] names) =>
    {
        names = s_paintOrder;
        if (text == "normal")
        {
            return true;
        }
        var first = SvgText.Split(text);
        names = [.. first.Union(s_paintOrder)];
        return first.Length > 0 && names.Length == s_paintOrder.Length && first.Distinct().Count() == first.Length;
    });

    private void DrawFill(SvgNode node, SvgStyle style, GeometryPath path, in Matrix3x2F64 matrix)
    {
        var fill = GetPaint(node, style, "fill", out var pattern);
        if (pattern is not null)
        {
            DrawPattern(pattern, path, null, GetRule(node, style, "fill-rule"), GetOpacity(style, "fill"), matrix);
        }
        else if (fill is { } paint)
        {
            if (node.Glyphs is { } glyphs)
            {
                recorder.DrawGlyphs(glyphs, paint, node.GlyphTransform * matrix);
                return;
            }
            recorder.Fill(path, GetRule(node, style, "fill-rule"), paint, matrix);
        }
    }

    private void DrawStroke(SvgNode node, SvgStyle style, GeometryPath path, in Matrix3x2F64 matrix)
    {
        var line = GetPaint(node, style, "stroke", out var pattern);
        if (pattern is null && line is null)
        {
            return;
        }
        var stroke = GetStroke(node, style, path);
        var isFixed = HasFixedStroke(style);
        if (pattern is not null)
        {
            DrawPattern(pattern, path, stroke, FillRule.NonZero, GetOpacity(style, "stroke"), matrix);
        }
        else if (isFixed && line!.Value.Source is null)
        {
            recorder.Stroke(path, matrix, stroke, line.Value, Matrix3x2F64.Identity);
            return;
        }
        else
        {
            recorder.Stroke(path, stroke, line!.Value, matrix);
        }
        if (isFixed)
        {
            style.Omit("'vector-effect' of a line with a gradient or a pattern");
        }
    }

    /// <summary>Gets whether a line has its width in the target, and not in the space of the shape.</summary>
    private static bool HasFixedStroke(SvgStyle style) => style.GetText("vector-effect") == "non-scaling-stroke";

    internal static double GetStrokeWidth(SvgNode node, SvgStyle style)
        => style.Get("stroke-width", 1.0, (string text, SvgStyle style, out double value) => TryParseWidth(text, style, SvgReader.GetDiagonal(node.Viewport), out value) && value >= 0);

    // The lengths of a line can be numbers too, also calculated ones
    private static bool TryParseWidth(string text, SvgStyle style, double whole, out double value) => SvgText.TryParseLength(text, style, whole, out value) || SvgText.TryParseNumber(text, style, out value);

    private Stroke GetStroke(SvgNode node, SvgStyle style, GeometryPath path)
    {
        var whole = SvgReader.GetDiagonal(node.Viewport);
        bool TryParseLength(string text, SvgStyle style, out double value) => TryParseWidth(text, style, whole, out value);
        var dashes = style.Get("stroke-dasharray", [], (string text, SvgStyle style, out double[] values) =>
        {
            var parts = text == "none" ? [] : SvgText.SplitList(text);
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
            _context.Spend(16 * path.Points.Length);
            var scale = pathLength == 0 ? double.PositiveInfinity : new PathMeasure(path).Length / pathLength;
            dashes = Array.ConvertAll(dashes, dash => dash == 0 ? 0 : Math.Min(dash * scale, double.MaxValue));
            offset = offset == 0 ? 0 : offset * scale;
        }

        var join = style.GetWord("stroke-linejoin", "miter", "round", "bevel", "miter-clip", "arcs");
        if (join is "miter-clip" or "arcs")
        {
            style.Omit($"the join '{join}'");
        }
        return new(GetStrokeWidth(node, style))
        {
            Cap = style.GetWord("stroke-linecap", "butt", "round", "square") switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt },
            Join = join switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter },
            MiterLimit = style.Get("stroke-miterlimit", 4.0, (string text, SvgStyle style, out double value) => SvgText.TryParseNumber(text, style, out value) && value >= 0),
            Dashes = dashes,
            DashOffset = offset,
        };
    }

    /// <summary>Records something for a picture that is drawn more than once.</summary>
    /// <param name="pixels">See the parameter of the constructor.</param>
    /// <param name="open">What is open then.</param>
    /// <param name="draw">Draws it.</param>
    /// <returns>The picture, and what it costs to draw it once more.</returns>
    private (Picture Picture, long Steps) Record(in Matrix3x2F64 pixels, OpenElement? open, Action<SvgPainter, PictureRecorder> draw)
    {
        var other = new PictureRecorder();
        var start = _context.SpentSteps;
        draw(new(reader, other, pixels) { _open = open, _paintContext = _paintContext }, other);
        return (other.Finish(), _context.SpentSteps - start);
    }
}
