// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

// Markers: a small picture at each point of a path.
internal sealed partial class SvgPainter
{
    /// <summary>What has the paints that <c>context-fill</c> and <c>context-stroke</c> mean: the path of a marker, or a <c>use</c>.</summary>
    private PaintContext? _paintContext;

    private void DrawMarkers(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        if (node.Shape is not { Path.IsEmpty: false } shape)
        {
            return;
        }
        var (start, middle, end) = (style.GetText("marker-start"), style.GetText("marker-mid"), style.GetText("marker-end"));
        if (start == "none" && middle == "none" && end == "none")
        {
            return;
        }
        _context.Spend(16 * shape.Path.Points.Length);
        var vertices = shape.Vertices;
        if (vertices.Length > 0)
        {
            DrawMarker(node, style, start, vertices.AsSpan(0, 1), isStart: true, matrix);
            DrawMarker(node, style, middle, vertices.Length > 2 ? vertices.AsSpan(1..^1) : [], isStart: false, matrix);
            DrawMarker(node, style, end, vertices.AsSpan(vertices.Length - 1), isStart: false, matrix);
        }
    }

    private void DrawMarker(SvgNode node, SvgStyle style, string link, ReadOnlySpan<SvgShape.Vertex> vertices, bool isStart, in Matrix3x2F64 matrix)
    {
        if (vertices.IsEmpty || !TryOpen(link, "marker", style, out var element, out var open) || reader.ReadMarker(element, node.Viewport) is not { } content)
        {
            return;
        }
        var scale = element["markerUnits"] == "userSpaceOnUse" ? 1 : GetStrokeWidth(node, style);
        if (scale == 0)
        {
            return;
        }

        if (element["markerUnits"] != "userSpaceOnUse" && HasFixedStroke(style))
        {
            // The width is one of the target. If the shape is not scaled evenly, all browsers take this one
            scale /= Math.Sqrt((matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12 + matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22) / 2);
        }

        var size = Matrix3x2F64.CreateScale(scale);
        var context = new PaintContext(node, style, _paintContext);
        var (picture, steps) = Record(size * matrix * toPixels, open, (painter, _) =>
        {
            painter._paintContext = context;
            painter.Draw(content, Matrix3x2F64.Identity);
        });

        var orient = element["orient"]?.Trim() ?? "0";
        var isAuto = orient is "auto" or "auto-start-reverse";
        var turn = isAuto ? isStart && orient != "auto" ? Math.PI : 0 : SvgText.TryParseAngle(orient, allowsNumber: true, out var degrees) ? double.DegreesToRadians(degrees) : 0;
        foreach (var vertex in vertices)
        {
            _context.Spend(steps);
            var place = size * Matrix3x2F64.CreateRotation(isAuto ? turn + vertex.GetAngle() : turn) * Matrix3x2F64.CreateTranslation(vertex.Point.X, vertex.Point.Y) * matrix;
            if (place.IsFinite)
            {
                recorder.Draw(picture, place);
            }
        }
    }

    /// <summary>Gets the color that a marker takes from its path, or that the content of a <c>use</c> takes from it. It can be <c>null</c> for none.</summary>
    /// <param name="context">The path or the <c>use</c>.</param>
    /// <param name="name">The property.</param>
    /// <param name="style">The style of the shape that asks.</param>
    /// <param name="color">The color.</param>
    /// <returns>Whether there is one. A gradient or a pattern would have another matrix at each place.</returns>
    private bool TryGetContextColor(PaintContext context, string name, SvgStyle style, out Color? color)
    {
        using var level = _context.Enter();
        var last = _paintContext;
        _paintContext = context.Outside; // Its paint can be the one of something around it
        try
        {
            if (context.Node.Path is null)
            {
                (var link, color) = GetLinkAndColor(context.Style, name, style); // A `currentColor` is the one of who asks
                return link is null || reader.Find(link) is null;
            }
            var paint = GetPaint(context.Node, context.Style, name, out var pattern, hasOpacity: false); // The opacity is another property, and the marker has its own
            color = paint?.Color;
            return pattern is null && paint is null or { Source: null };
        }
        finally
        {
            _paintContext = last;
        }
    }

    /// <summary>A shape with markers, or a <c>use</c>, while its content is drawn.</summary>
    private sealed record PaintContext(SvgNode Node, SvgStyle Style, PaintContext? Outside);
}
