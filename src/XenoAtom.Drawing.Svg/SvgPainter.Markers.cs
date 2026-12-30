// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

// Markers: a small picture at each point of a path.
internal sealed partial class SvgPainter
{
    private bool _isInMarker;

    /// <summary>What <c>context-fill</c> means in a marker.</summary>
    private MarkerPaint _markerFill;

    /// <summary>What <c>context-stroke</c> means in a marker.</summary>
    private MarkerPaint _markerStroke;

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
        if (vertices.IsEmpty || !TryOpen(link, "marker", out var element, out var open) || reader.ReadMarker(element, node.Viewport) is not { } content)
        {
            return;
        }
        var scale = element["markerUnits"] == "userSpaceOnUse" ? 1 : GetStrokeWidth(node, style);
        if (scale == 0)
        {
            return;
        }

        var size = Matrix3x2F64.CreateScale(scale);
        var (fill, stroke) = (GetMarkerPaint("fill"), GetMarkerPaint("stroke"));
        var (picture, steps) = Record(size * matrix * toPixels, open, (painter, _) =>
        {
            (painter._isInMarker, painter._markerFill, painter._markerStroke) = (true, fill, stroke);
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

        MarkerPaint GetMarkerPaint(string name)
        {
            var paint = GetPaint(node, style, name, out var pattern, hasOpacity: false); // The opacity is another property, and the marker has its own
            return pattern is null && paint is null or { Source: null } ? new(paint?.Color, true) : new(null, false);
        }
    }

    /// <summary>What a marker can take from its path.</summary>
    /// <param name="Color">The color, or <c>null</c> for nothing.</param>
    /// <param name="IsColor">Whether that is all. A gradient or a pattern would have another matrix at each point.</param>
    private readonly record struct MarkerPaint(Color? Color, bool IsColor);
}
