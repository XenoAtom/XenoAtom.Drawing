using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

internal sealed partial class SvgPainter
{
    /// <summary>The number of parts into which the way between two stops with different alphas is cut.</summary>
    private const int StopParts = 32;

    /// <summary>Gets the paint of a shape, or <c>null</c> for none and for a pattern.</summary>
    private Paint? GetPaint(SvgNode node, SvgStyle style, string name, string initial, out XElement? pattern)
    {
        pattern = null;
        TryParse(initial, style, out var first);
        var (link, color) = style.Get(name, first, (string text, SvgStyle _, out (string?, Color?) value) => TryParse(text, style, out value));
        var paint = color is { } own ? own : (Paint?)null;
        if (link is not null && reader.Find(link) is { } element)
        {
            switch (element.Name.LocalName)
            {
                case "linearGradient" or "radialGradient":
                    paint = CreateGradient(element, node, paint);
                    break;
                case "pattern" when node.Path!.Bounds is { Width: > 0, Height: > 0 } || !IsRelative(reader.GetChain(element, "pattern"), "patternUnits", true):
                    pattern = element;
                    return null;
            }
        }
        return paint?.MultiplyOpacity((float)GetOpacity(style, name));

        // The color after a link is for a link that leads to nothing
        static bool TryParse(string text, SvgStyle style, out (string? Link, Color? Color) value)
        {
            value = default;
            if (SvgText.TryParseLink(text, out var id, out var rest))
            {
                value.Link = id;
                text = rest == "" ? "none" : rest;
            }
            else if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                throw new SvgNotSupportedException("a paint in another file");
            }
            if (text == "none")
            {
                return true;
            }
            var isColor = SvgText.TryParseColor(text, style, out var color);
            value.Color = color;
            return isColor;
        }
    }

    /// <summary>Gets the opacity of <c>fill</c> or <c>stroke</c>.</summary>
    private static double GetOpacity(SvgStyle style, string name) => style.Get(name + "-opacity", 1.0, SvgText.TryParseShare);

    /// <summary>Creates the paint for a gradient.</summary>
    /// <param name="element">The gradient.</param>
    /// <param name="node">The shape that has it.</param>
    /// <param name="fallback">What a shape without an area gets, if the gradient is relative to its size.</param>
    private Paint? CreateGradient(XElement element, SvgNode node, Paint? fallback)
    {
        var chain = reader.GetChain(element, "linearGradient", "radialGradient");
        var style = reader.GetStyle(element);
        var isRelative = GetFirst(chain, "gradientUnits", text => text is "objectBoundingBox" or "userSpaceOnUse" ? text : null) != "userSpaceOnUse";
        var bounds = node.Path!.Bounds;
        if (isRelative && (bounds.Width == 0 || bounds.Height == 0))
        {
            return fallback;
        }

        var stops = ReadStops(chain);
        if (stops.Count <= 1)
        {
            return stops.Count == 0 ? null : stops[0].Color;
        }
        var interpolation = style.GetWord("color-interpolation", "sRGB", "linearRGB", "auto") == "linearRGB" ? ColorInterpolation.Linear : ColorInterpolation.Srgb;
        var allStops = SplitStops(stops, interpolation);

        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        var spread = GetFirst(chain, "spreadMethod", text => text is "pad" or "repeat" or "reflect" ? text : null) switch { "repeat" => GradientSpread.Repeat, "reflect" => GradientSpread.Reflect, _ => GradientSpread.Pad };
        var own = GetFirst<Matrix3x2F64?>(chain, "gradientTransform", text => SvgText.TryParseTransform(text, style, out var matrix) ? matrix : null) ?? Matrix3x2F64.Identity;
        var transform = SvgReader.GetTransform(style, "", viewport, own);
        if (isRelative)
        {
            transform *= Matrix3x2F64.CreateScale(bounds.Width, bounds.Height) * Matrix3x2F64.CreateTranslation((SizeF64)bounds.TopLeft);
        }

        var sameKind = chain.Where(other => other.Name == element.Name).ToList();
        double? Get(string name, double whole) => GetFirst<double?>(sameKind, name, text => SvgText.TryParseLength(text, style.FontSize, whole, out var value) && (value >= 0 || name is not ("r" or "fr")) ? value : null);
        var (width, height, diagonal) = (viewport.Width, viewport.Height, Math.Sqrt((viewport.Width * viewport.Width + viewport.Height * viewport.Height) / 2));
        if (element.Name.LocalName == "linearGradient")
        {
            var (start, end) = (new PointF64(Get("x1", width) ?? 0, Get("y1", height) ?? 0), new PointF64(Get("x2", width) ?? width, Get("y2", height) ?? 0));
            return new LinearGradient(start, end, allStops) { Interpolation = interpolation, Spread = spread, Transform = transform };
        }
        var center = new PointF64(Get("cx", width) ?? width / 2, Get("cy", height) ?? height / 2);
        var focus = new PointF64(Get("fx", width) ?? center.X, Get("fy", height) ?? center.Y);
        return new RadialGradient(focus, Get("fr", diagonal) ?? 0, center, Get("r", diagonal) ?? diagonal / 2, allStops) { Interpolation = interpolation, Spread = spread, Transform = transform };
    }

    private List<GradientStop> ReadStops(List<XElement> chain)
    {
        var stops = new List<GradientStop>();
        foreach (var element in chain.Select(element => element.Elements(SvgReader.Namespace + "stop")).FirstOrDefault(stops => stops.Any()) ?? [])
        {
            var style = reader.GetStyle(element);
            var color = style.Get("stop-color", Colors.Black, SvgText.TryParseColor);
            var offset = GetFirst<double?>([element], "offset", text => SvgText.TryParseShare(text, style, out var value) ? value : null) ?? 0;
            stops.Add(new(stops.Count == 0 ? offset : Math.Max(offset, stops[^1].Offset), color.WithAlpha(color.A * (float)style.Get("stop-opacity", 1.0, SvgText.TryParseShare))));
        }
        return stops;
    }

    /// <summary>
    /// Adds stops between two with different colors and alphas. SVG mixes the colors and the alphas each for themselves, but the library mixes colors that are
    /// multiplied by their alpha. With many small steps, the difference is less than a tenth of a step of 8 bits.
    /// </summary>
    private static GradientStop[] SplitStops(List<GradientStop> stops, ColorInterpolation interpolation)
    {
        var result = new List<GradientStop> { stops[0] };
        foreach (var (from, to) in stops.Zip(stops.Skip(1)))
        {
            for (var i = 1; from.Color.A != to.Color.A && from.Color.WithAlpha(1) != to.Color.WithAlpha(1) && i < StopParts; i++)
            {
                var share = i / (float)StopParts;
                var color = Color.Lerp(from.Color.WithAlpha(1), to.Color.WithAlpha(1), share, interpolation);
                result.Add(new(from.Offset + (to.Offset - from.Offset) * share, color.WithAlpha(from.Color.A + (to.Color.A - from.Color.A) * share)));
            }
            result.Add(to);
        }
        return [.. result];
    }

    /// <summary>Gets an attribute from the first element that has it. A wrong value is as none, but the other elements do not count then.</summary>
    private static T? GetFirst<T>(IReadOnlyList<XElement> chain, string name, Func<string, T?> parse)
        => chain.Select(element => element.Attribute(name)).OfType<XAttribute>().FirstOrDefault() is { } attribute ? parse(attribute.Value) : default;
}
