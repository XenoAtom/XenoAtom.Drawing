// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Svg;

internal sealed partial class SvgPainter
{
    /// <summary>Gets the paint of a shape, or <c>null</c> for none and for a pattern. What cannot be drawn leaves the color after its link, as in browsers.</summary>
    private Paint? GetPaint(SvgNode node, SvgStyle style, string name, out PatternTile? pattern, bool hasOpacity = true)
    {
        pattern = null;
        var (link, color) = GetLinkAndColor(style, name, style);
        var paint = color is { } own ? own : (Paint?)null;
        if (link is not null && reader.Find(link) is { IsSvg: true } element)
        {
            switch (element.Name)
            {
                case "linearGradient" or "radialGradient":
                    paint = CreateGradient(element, node, paint);
                    break;
                case "pattern" when ReadPattern(element, node) is { } tile:
                    pattern = tile;
                    return null;
            }
        }
        return hasOpacity ? paint?.MultiplyOpacity(GetOpacity(style, name)) : paint;
    }

    private (string? Link, Color? Color) GetLinkAndColor(SvgStyle owner, string name, SvgStyle style)
        => owner.Get(name, (null, name == "fill" ? Colors.Black : null), (string text, SvgStyle _, out (string?, Color?) value) => TryParsePaint(text, style, out value));

    // The color after a link is for a link that leads to nothing.
    private bool TryParsePaint(string text, SvgStyle style, out (string? Link, Color? Color) value)
    {
        value = default;
        if (SvgText.TryParseLink(text, out var id, out var rest))
        {
            value.Link = id;
            text = rest == "" ? "none" : rest;
        }
        else if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            style.Omit("a paint in another file");
            text = text.LastIndexOf(')') is > 0 and var end && text[(end + 1)..].Trim() is { Length: > 0 } other ? other : "none";
        }
        switch (text)
        {
            case "none":
                return true;
            case "context-fill" or "context-stroke":
                if (_paintContext is null || !TryGetContextColor(_paintContext, text["context-".Length..], style, out value.Color))
                {
                    value.Color = null;
                    style.Omit(_paintContext is null ? $"'{text}' outside of a marker and a 'use'" : $"'{text}' of a gradient or a pattern");
                }
                return true;
        }
        var isColor = SvgText.TryParseColor(text, style, out var color);
        value.Color = color;
        return isColor;
    }

    /// <summary>Gets the opacity of <c>fill</c> or <c>stroke</c>.</summary>
    private static double GetOpacity(SvgStyle style, string name) => style.Get(name + "-opacity", 1.0, SvgText.TryParseShare);

    /// <summary>Creates the paint for a gradient.</summary>
    /// <param name="element">The gradient.</param>
    /// <param name="node">The shape that has it.</param>
    /// <param name="fallback">What the shape gets if the gradient is relative to its size and it has none, or if the matrix of the gradient has no inverse.</param>
    private Paint? CreateGradient(SvgElement element, SvgNode node, Paint? fallback)
    {
        var chain = reader.GetChain(element, "linearGradient", "radialGradient");
        var style = reader.GetStyle(element);
        var isRelative = GetFirst(chain, "gradientUnits", text => text is "objectBoundingBox" or "userSpaceOnUse" ? text : null) != "userSpaceOnUse";
        var bounds = node.PaintBounds;
        if (isRelative && (bounds.Width == 0 || bounds.Height == 0))
        {
            return fallback;
        }

        var stops = ReadStops(chain);
        if (stops.Count == 0)
        {
            return null;
        }
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        var transform = GetTransform(chain, "gradientTransform", style, viewport);
        if (!transform.TryInvert(out _))
        {
            return fallback;
        }
        if (stops.Count == 1)
        {
            return stops[0].Color;
        }
        var interpolation = style.GetWord("color-interpolation", "sRGB", "linearRGB", "auto") == "linearRGB" ? ColorSpace.Linear : ColorSpace.EncodedSrgb;

        var spread = GetFirst(chain, "spreadMethod", text => text is "pad" or "repeat" or "reflect" ? text : null) switch { "repeat" => GradientSpread.Repeat, "reflect" => GradientSpread.Reflect, _ => GradientSpread.Pad };
        if (isRelative)
        {
            transform *= Matrix3x2F64.CreateScale(bounds.Width, bounds.Height) * Matrix3x2F64.CreateTranslation((SizeF64)bounds.TopLeft);
        }

        var sameKind = chain.FindAll(other => other.Name == element.Name);
        double? Get(string name, double whole) => GetFirst<double?>(sameKind, name, text => SvgText.TryParseLength(text, style, whole, out var value) && (value >= 0 || name is not ("r" or "fr")) ? value : null);
        var (width, height, diagonal) = (viewport.Width, viewport.Height, SvgReader.GetDiagonal(viewport));
        if (element.Name == "linearGradient")
        {
            var (start, end) = (new PointF64(Get("x1", width) ?? 0, Get("y1", height) ?? 0), new PointF64(Get("x2", width) ?? width, Get("y2", height) ?? 0));
            return new LinearGradient(start, end, CollectionsMarshal.AsSpan(stops)) { Interpolation = interpolation, IsAlphaSeparate = true, Spread = spread, Transform = transform };
        }
        var center = new PointF64(Get("cx", width) ?? width / 2, Get("cy", height) ?? height / 2);
        var focus = new PointF64(Get("fx", width) ?? center.X, Get("fy", height) ?? center.Y);
        return new RadialGradient(focus, Get("fr", diagonal) ?? 0, center, Get("r", diagonal) ?? diagonal / 2, CollectionsMarshal.AsSpan(stops))
            { Interpolation = interpolation, IsAlphaSeparate = true, Spread = spread, Transform = transform };
    }

    // The first gradient that has some.
    private List<GradientStop> ReadStops(List<SvgElement> chain)
    {
        var stops = new List<GradientStop>();
        for (var i = 0; i < chain.Count && stops.Count == 0; i++)
        {
            foreach (var element in chain[i].Elements)
            {
                _context.Spend(32);
                if (element.Name != "stop")
                {
                    continue;
                }
                var style = reader.GetStyle(element);
                var color = style.Get("stop-color", Colors.Black, SvgText.TryParseColor);
                var offset = element["offset"] is { } text && SvgText.TryParseShare(text, style, out var share) ? share : 0;
                stops.Add(new(stops.Count == 0 ? offset : Math.Max(offset, stops[^1].Offset), color.WithAlpha(color.A * (float)style.Get("stop-opacity", 1.0, SvgText.TryParseShare))));
            }
        }
        return stops;
    }

    /// <summary>Gets an attribute from the first element that has it. A wrong value is as none, but the other elements do not count then.</summary>
    private static T? GetFirst<T>(List<SvgElement> chain, string name, Func<string, T?> parse)
    {
        foreach (var element in chain)
        {
            if (element[name] is { } text)
            {
                return parse(text);
            }
        }
        return default;
    }

    /// <summary>Gets the matrix of a gradient or of a pattern. An attribute without anything in it is as none.</summary>
    private static Matrix3x2F64 GetTransform(List<SvgElement> chain, string name, SvgStyle style, SizeF64 viewport)
    {
        var text = chain.Select(element => element[name]).FirstOrDefault(static text => !string.IsNullOrWhiteSpace(text));
        return SvgReader.GetTransform(style, viewport, text is not null && SvgText.TryParseTransform(text, out var own) ? own : Matrix3x2F64.Identity);
    }
}
