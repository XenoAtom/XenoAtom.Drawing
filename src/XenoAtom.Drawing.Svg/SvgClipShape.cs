// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>Reads the shapes that the property <c>clip-path</c> can have instead of a link: <c>circle</c>, <c>ellipse</c>, <c>inset</c>, <c>rect</c>, <c>xywh</c>, <c>polygon</c> and <c>path</c>.</summary>
internal static class SvgClipShape
{
    /// <summary>Gets the property as it is written: a link, a shape or <c>none</c>. What is not valid does not count.</summary>
    public static string GetText(SvgStyle style) => style.Get("clip-path", "none", static (string text, SvgStyle style, out string value) =>
    {
        value = text;
        return text == "none" || IsLink(text) || TryRead(text, style, static _ => new(0, 0, 1, 1), out _, out _);
    });

    public static bool IsLink(string text) => text.StartsWith("url(", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a shape, a box, or both.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style with the size of the font.</param>
    /// <param name="getBox">Gets a box of the element by its name: <c>fill-box</c>, <c>stroke-box</c> or <c>view-box</c>.</param>
    /// <param name="path">What stays.</param>
    /// <param name="rule">What is inside of the path.</param>
    public static bool TryRead(string text, SvgStyle style, Func<string, RectF64> getBox, out GeometryPath path, out FillRule rule)
    {
        (path, rule) = (GeometryPath.Empty, FillRule.NonZero);
        var words = SvgText.Split(text);
        var (shape, box) = ("", "");
        foreach (var word in words)
        {
            var name = word.ToLowerInvariant() switch
            {
                "fill-box" or "content-box" or "padding-box" => "fill-box",
                "stroke-box" or "border-box" or "margin-box" => "stroke-box",
                "view-box" => "view-box",
                _ => "",
            };
            if (name == "" ? shape != "" || !word.Contains('(') : box != "")
            {
                return false;
            }
            (shape, box) = name == "" ? (word, box) : (shape, name);
        }
        if (words.Length == 0)
        {
            return false;
        }
        var rect = getBox(box == "" ? "stroke-box" : box);
        if (shape == "")
        {
            path = new PathBuilder().AddRect(rect).Build();
            return true;
        }

        var rest = shape.AsSpan();
        if (!SvgText.TryReadFunction(ref rest, out var function, out var content) || !rest.IsEmpty)
        {
            return false;
        }
        var kind = function.ToString().ToLowerInvariant();
        var values = content.Trim(SvgText.Spaces).ToString();
        var builder = new PathBuilder();
        switch (kind)
        {
            case "circle" or "ellipse":
                if (!TryReadEllipse(SvgText.Split(values), isCircle: kind == "circle", style, rect, out var ellipse))
                {
                    return false;
                }
                path = ellipse.IsEmpty ? path : builder.AddEllipse(ellipse).Build();
                return true;
            case "inset" or "rect" or "xywh":
                if (!TryReadRect(kind, SvgText.Split(values), style, rect, out var rounded))
                {
                    return false;
                }
                path = rounded.Rect.IsEmpty ? path : builder.AddRoundedRect(rounded).Build();
                return true;
            case "polygon" or "path":
                var parts = Split(values);
                var name = parts[0].ToLowerInvariant();
                if (name is "nonzero" or "evenodd")
                {
                    rule = name == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
                    parts.RemoveAt(0);
                }
                return kind == "path" ? TryReadPath(parts, rect, out path) : TryReadPolygon(parts, style, rect, out path);
            case "shape":
                style.Omit("a clip as 'shape'");
                return false;
            default:
                return false;
        }
    }

    private static List<string> Split(ReadOnlySpan<char> text)
    {
        var parts = new List<string>();
        for (var next = 0; next >= 0; text = text[(next + 1)..])
        {
            next = SvgText.IndexOfOutside(text, ',');
            parts.Add((next < 0 ? text : text[..next]).Trim(SvgText.Spaces).ToString());
        }
        return parts;
    }

    // The radius, or two of them, and then `at` with a position. Without them, it goes from the center to the closest side
    private static bool TryReadEllipse(string[] words, bool isCircle, SvgStyle style, RectF64 box, out RectF64 ellipse)
    {
        ellipse = default;
        var at = Array.FindIndex(words, static word => word.Equals("at", StringComparison.OrdinalIgnoreCase));
        var radii = at < 0 ? words : words[..at];
        var center = (SizeF64)box.Size / 2;
        if ((at >= 0 && !SvgText.TryParsePosition(words[(at + 1)..], style, box.Size, canHaveSides: true, out center)) || (radii.Length != 0 && radii.Length != (isCircle ? 1 : 2)))
        {
            return false;
        }
        var (left, right, top, bottom) = (Math.Abs(center.Width), Math.Abs(box.Width - center.Width), Math.Abs(center.Height), Math.Abs(box.Height - center.Height));
        var closest = new SizeF64(Math.Min(left, right), Math.Min(top, bottom));
        var farthest = new SizeF64(Math.Max(left, right), Math.Max(top, bottom));
        if (isCircle)
        {
            (closest, farthest) = (new(Math.Min(closest.Width, closest.Height), 0), new(Math.Max(farthest.Width, farthest.Height), 0));
        }
        if (!TryGetRadius(0, closest.Width, farthest.Width, isCircle ? SvgReader.GetDiagonal(box.Size) : box.Width, out var x))
        {
            return false;
        }
        var y = x;
        if (!isCircle && !TryGetRadius(1, closest.Height, farthest.Height, box.Height, out y))
        {
            return false;
        }
        var middle = box.TopLeft + center;
        ellipse = new(middle - new SizeF64(x, y), middle + new SizeF64(x, y));
        return true;

        bool TryGetRadius(int index, double closest, double farthest, double whole, out double radius)
        {
            var word = index < radii.Length ? radii[index].ToLowerInvariant() : "closest-side";
            radius = word == "closest-side" ? closest : farthest;
            return word is "closest-side" or "farthest-side" || (TryParseLength(word, style, whole, out radius) && radius >= 0);
        }
    }

    // `inset` has the way from each side, `rect` the places of the sides, and `xywh` a corner and a size. After them comes `round` with the corners
    private static bool TryReadRect(string kind, string[] words, SvgStyle style, RectF64 box, out RoundedRectF64 result)
    {
        result = default;
        var round = Array.FindIndex(words, static word => word.Equals("round", StringComparison.OrdinalIgnoreCase));
        var sides = round < 0 ? words : words[..round];
        if (kind == "inset" ? sides.Length is < 1 or > 4 : sides.Length != 4)
        {
            return false;
        }
        var values = new double[4]; // From the top to the right, as in CSS, but `xywh` starts with the left
        for (var i = 0; i < 4; i++)
        {
            var word = GetOfFour(sides, i);
            var whole = i % 2 == (kind == "xywh" ? 0 : 1) ? box.Width : box.Height;
            if (kind == "rect" && word.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                values[i] = i is 0 or 3 ? 0 : whole;
            }
            else if (!TryParseLength(word, style, whole, out values[i]) || (kind == "xywh" && i >= 2 && values[i] < 0))
            {
                return false;
            }
        }
        var (left, top, right, bottom) = kind switch
        {
            "inset" => (values[3], values[0], box.Width - values[1], box.Height - values[2]),
            "rect" => (values[3], values[0], Math.Max(values[1], values[3]), Math.Max(values[2], values[0])),
            _ => (values[0], values[1], values[0] + values[2], values[1] + values[3]),
        };
        var rect = right <= left || bottom <= top ? default : new RectF64(box.TopLeft + new SizeF64(left, top), box.TopLeft + new SizeF64(right, bottom));

        var corners = new SizeF64[4];
        if (round >= 0)
        {
            var radii = string.Join(' ', words[(round + 1)..]);
            var slash = SvgText.IndexOfOutside(radii, '/');
            var horizontal = SvgText.Split(slash < 0 ? radii : radii[..slash]);
            var vertical = slash < 0 ? horizontal : SvgText.Split(radii[(slash + 1)..]);
            if (horizontal.Length is < 1 or > 4 || vertical.Length is < 1 or > 4)
            {
                return false;
            }
            for (var i = 0; i < 4; i++)
            {
                if (!TryParseLength(GetOfFour(horizontal, i), style, box.Width, out var x) || !TryParseLength(GetOfFour(vertical, i), style, box.Height, out var y) || x < 0 || y < 0)
                {
                    return false;
                }
                corners[i] = new(x, y);
            }
        }
        result = new(rect, corners[0], corners[1], corners[2], corners[3]);
        return true;

        // The second one is for the fourth too, and the first one for all
        static string GetOfFour(string[] words, int index) => words[index < words.Length ? index : index == 3 && words.Length > 1 ? 1 : 0];
    }

    private static bool TryReadPolygon(List<string> parts, SvgStyle style, RectF64 box, out GeometryPath path)
    {
        path = GeometryPath.Empty;
        var points = new PointF64[parts.Count];
        for (var i = 0; i < points.Length; i++)
        {
            if (SvgText.Split(parts[i]) is not [var left, var top] || !TryParseLength(left, style, box.Width, out var x) || !TryParseLength(top, style, box.Height, out var y))
            {
                return false;
            }
            points[i] = box.TopLeft + new SizeF64(x, y);
        }
        path = points.Length < 3 ? path : new PathBuilder().AddPolygon(points).Build();
        return points.Length > 0;
    }

    private static bool TryReadPath(List<string> parts, RectF64 box, out GeometryPath path)
    {
        path = GeometryPath.Empty;
        if (parts is not [['"' or '\'', .., _] text] || text[^1] != text[0])
        {
            return false;
        }
        var isPath = GeometryPath.TryParse(text.AsSpan(1..^1), out var own);
        path = isPath ? own.Transform(Matrix3x2F64.CreateTranslation((SizeF64)box.TopLeft)) : path;
        return isPath;
    }

    // Only 0 needs no unit
    private static bool TryParseLength(string text, SvgStyle style, double whole, out double value)
        => SvgText.TryParseLength(text, style, whole, out value) && (value == 0 || !SvgText.TryParseNumber(text, out _));
}
