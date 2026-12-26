using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

// Filters. Each step gives a picture in the space of the node, so that the next one can move it, blur it or change its colors.
internal sealed partial class SvgPainter
{
    [GeneratedRegex(@"\G\s*([a-zA-Z-]+)\(((?:[^()]|\([^()]*\))*)\)")]
    private static partial Regex FilterFunction { get; }

    [GeneratedRegex(@"[^\s()]+(?:\([^()]*\))?")]
    private static partial Regex FilterValue { get; }

    /// <summary>Draws a node with the property <c>filter</c>.</summary>
    private void DrawFiltered(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        var steps = style.Get<List<Func<Picture, Picture>>>("filter", [], (string text, SvgStyle own, out List<Func<Picture, Picture>> value) => TryParseFilter(text, own, node, out value));
        if (steps.Count == 0)
        {
            DrawContent(node, style, matrix);
            return;
        }

        var source = Record(own => new SvgPainter(reader, own) { _open = _open }.DrawContent(node, style, Matrix3x2F64.Identity));
        recorder.Draw(steps.Aggregate(source, (picture, step) => step(picture)), matrix);
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var target = new PictureRecorder();
        draw(target);
        return target.Finish();
    }

    private static Picture Record(Picture picture, LayerOptions options) => Record(own =>
    {
        using var layer = own.Layer(options);
        own.Draw(picture);
    });

    private static Picture DrawShadow(Picture picture, SizeF64 offset, double deviation, Color color) => Record(own =>
    {
        using (own.Layer(new LayerOptions { Blur = 2 * deviation, TintColor = color }))
        {
            own.Draw(picture, Matrix3x2F64.CreateTranslation(offset));
        }
        own.Draw(picture);
    });

    /// <summary>Reads links to filters and functions of CSS. If one of them is wrong, there is no filter at all.</summary>
    private bool TryParseFilter(string text, SvgStyle style, SvgNode node, out List<Func<Picture, Picture>> steps)
    {
        steps = [];
        var end = 0;
        for (var match = FilterFunction.Match(text); match.Success; match = match.NextMatch())
        {
            var (name, value) = (match.Groups[1].Value, match.Groups[2].Value.Trim());
            if (name == "url")
            {
                if (!SvgText.TryParseLink(match.Value, out var id, out _) || reader.Find(id) is not { } filter || filter.Name != SvgReader.Namespace + "filter")
                {
                    return false;
                }
                steps.Add(picture => ApplyFilter(filter, node, picture));
            }
            else if (CreateFunction(name, value, style) is { } step)
            {
                steps.Add(step);
            }
            else
            {
                return false;
            }
            end = match.Index + match.Length;
        }
        return string.IsNullOrWhiteSpace(text[end..]);
    }

    private static Func<Picture, Picture>? CreateFunction(string name, string value, SvgStyle style)
    {
        bool IsLength(string text, out double length) => SvgText.TryParseLength(text, style.FontSize, double.NaN, out length);
        double number;
        switch (name)
        {
            case "blur":
                return value == "" ? picture => picture : IsLength(value, out number) && number >= 0 ? picture => Record(picture, new LayerOptions { Blur = 2 * number }) : null;
            case "opacity" or "brightness" or "contrast" or "grayscale" or "invert" or "saturate" or "sepia":
                if (!SvgText.TryParseNumber(value == "" ? "1" : value.TrimEnd('%'), style, out number) || number < 0)
                {
                    return null;
                }
                var amount = (float)(value.EndsWith('%') ? number / 100 : number);
                var share = Math.Min(amount, 1);
                return picture => Record(picture, name == "opacity" ? new LayerOptions { Opacity = share } : new LayerOptions
                {
                    ColorMatrix = name switch
                    {
                        "brightness" => ColorMatrix.CreateBrightness(amount),
                        "contrast" => CreateLine(amount, 0.5f - 0.5f * amount),
                        "invert" => CreateLine(1 - 2 * share, share),
                        "sepia" => new(Vector4.Lerp(Vector4.UnitX, new(0.393f, 0.769f, 0.189f, 0), share), Vector4.Lerp(Vector4.UnitY, new(0.349f, 0.686f, 0.168f, 0), share),
                            Vector4.Lerp(Vector4.UnitZ, new(0.272f, 0.534f, 0.131f, 0), share), Vector4.UnitW),
                        var other => ColorMatrix.CreateSaturation(other == "saturate" ? amount : 1 - share),
                    },
                });

                static ColorMatrix CreateLine(float slope, float start) => new(new(slope, 0, 0, start), new(0, slope, 0, start), new(0, 0, slope, start), Vector4.UnitW);
            case "hue-rotate":
                var unit = value.TrimStart("+-.0123456789".ToCharArray());
                var scale = unit switch { "deg" => 1, "grad" => 0.9, "rad" => 180 / Math.PI, "turn" => 360, _ => double.NaN };
                return value is "" or "0" ? picture => picture : SvgText.TryParseNumber(value[..^unit.Length], style, out number) && double.IsFinite(scale)
                    ? picture => Record(picture, new LayerOptions { ColorMatrix = CreateHueRotation(number * scale) }) : null;
            case "drop-shadow":
                var parts = FilterValue.Matches(value).Select(match => match.Value).ToList();
                var color = style.CurrentColor;
                if (parts.Count > 0 && !IsLength(parts[0], out _))
                {
                    if (!SvgText.TryParseColor(parts[0], style, out color))
                    {
                        return null;
                    }
                    parts.RemoveAt(0);
                }
                else if (parts.Count > 0 && !IsLength(parts[^1], out _))
                {
                    if (!SvgText.TryParseColor(parts[^1], style, out color))
                    {
                        return null;
                    }
                    parts.RemoveAt(parts.Count - 1);
                }
                var lengths = new double[3];
                for (var i = 0; i < parts.Count; i++)
                {
                    if (i == 3 || !IsLength(parts[i], out lengths[i]))
                    {
                        return null;
                    }
                }
                return parts.Count < 2 || lengths[2] < 0 ? null : picture => DrawShadow(picture, new(lengths[0], lengths[1]), lengths[2], color);
            default:
                return null;
        }
    }

    /// <summary>Draws a picture with the steps of an element <c>filter</c>.</summary>
    private Picture ApplyFilter(XElement filter, SvgNode node, Picture source)
    {
        var style = reader.GetStyle(filter);
        var isRelative = (string?)filter.Attribute("filterUnits") != "userSpaceOnUse";
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole, double share) => SvgReader.GetLength(filter, style, name, whole) ?? share * whole;
        var (width, height) = (Get("width", viewport.Width, 1.2), Get("height", viewport.Height, 1.2));
        if (width <= 0 || height <= 0)
        {
            return Record(_ => { });
        }
        var region = GetUnits(isRelative, node).TransformBounds(RectF64.FromSize(Get("x", viewport.Width, -0.1), Get("y", viewport.Height, -0.1), width, height));

        // The numbers of the steps
        var isStepRelative = (string?)filter.Attribute("primitiveUnits") == "objectBoundingBox";
        var units = GetUnits(isStepRelative, node);
        var stepViewport = isStepRelative ? new SizeF64(1, 1) : node.Viewport;

        var results = new Dictionary<string, (Picture Picture, RectF64 Region)>();
        var graphic = (Picture: Clip(source, region), Region: region);
        var last = graphic;
        var isEmpty = true;
        foreach (var step in filter.Elements().Where(child => child.Name.Namespace == SvgReader.Namespace && child.Name.LocalName.StartsWith("fe", StringComparison.Ordinal)))
        {
            isEmpty = false;
            var name = step.Name.LocalName;
            var own = reader.GetStyle(step);
            (Picture Picture, RectF64 Region) GetInput(XElement element) => (string?)element.Attribute("in") switch
            {
                "SourceGraphic" => graphic,
                "SourceAlpha" => (Record(graphic.Picture, new LayerOptions { TintColor = Colors.Black }), region),
                "BackgroundImage" or "BackgroundAlpha" or "FillPaint" or "StrokePaint" => throw new SvgNotSupportedException("a filter of the background or a paint"),
                { } id when results.TryGetValue(id, out var result) => result,
                _ => last,
            };

            var inputs = name == "feFlood" ? [] : name == "feMerge" ? step.Elements(SvgReader.Namespace + "feMergeNode").Select(GetInput).ToList() : [GetInput(step)];
            var area = inputs.Count == 0 ? region : inputs.Select(input => input.Region).Aggregate(RectF64.Union);
            var (x, y) = (SvgReader.GetLength(step, own, "x", stepViewport.Width) * units.M11 + units.M31, SvgReader.GetLength(step, own, "y", stepViewport.Height) * units.M22 + units.M32);
            var (areaWidth, areaHeight) = (SvgReader.GetLength(step, own, "width", stepViewport.Width) * units.M11, SvgReader.GetLength(step, own, "height", stepViewport.Height) * units.M22);
            area = RectF64.Intersect(region, RectF64.FromSize(x ?? area.Left, y ?? area.Top, Math.Max(0, areaWidth ?? area.Width), Math.Max(0, areaHeight ?? area.Height)));

            double GetNumber(string attribute, double initial) => SvgText.TryParseNumber((string?)step.Attribute(attribute) ?? "", own, out var value) ? value : initial;
            SizeF64 GetOffset(double initial) => new(GetNumber("dx", initial) * units.M11, GetNumber("dy", initial) * units.M22);
            var color = own.Get("flood-color", Colors.Black, SvgText.TryParseColor);
            color = color.WithAlpha(color.A * (float)own.Get("flood-opacity", 1.0, SvgText.TryParseShare));
            var picture = name switch
            {
                "feFlood" => Record(target => target.FillRect(area, color)),
                "feMerge" => Record(target => inputs.ForEach(input => target.Draw(input.Picture))),
                "feOffset" => Record(target => target.Draw(inputs[0].Picture, Matrix3x2F64.CreateTranslation(GetOffset(0)))),
                "feGaussianBlur" => Record(inputs[0].Picture, new LayerOptions { Blur = 2 * GetDeviation(step, units, 0) }),
                "feDropShadow" => DrawShadow(inputs[0].Picture, GetOffset(2), GetDeviation(step, units, 2), color),
                "feColorMatrix" when ReadMatrix(step) is var matrix => matrix == ColorMatrix.Identity ? inputs[0].Picture
                    // A color matrix takes the numbers that the frame mixes
                    : own.GetWord("color-interpolation-filters", "linearRGB", "sRGB", "auto") == "linearRGB" ? throw new SvgNotSupportedException("a color matrix in linear light")
                    : Record(inputs[0].Picture, new LayerOptions { ColorMatrix = matrix }),
                _ => throw new SvgNotSupportedException($"the filter '{name}'"),
            };
            last = (Clip(picture, area), area);
            if ((string?)step.Attribute("result") is { } key)
            {
                results[key] = last;
            }
        }
        return isEmpty ? Record(_ => { }) : last.Picture;
    }

    private static Picture Clip(Picture picture, RectF64 area) => Record(target =>
    {
        using var clip = target.Clip(area);
        target.Draw(picture);
    });

    private static double GetDeviation(XElement step, in Matrix3x2F64 units, double initial)
    {
        var numbers = (string?)step.Attribute("stdDeviation") is { } text ? SvgText.ParseNumbers(text, out _) : [initial];
        if (numbers.Length is not (1 or 2) || numbers.Any(number => number < 0))
        {
            return 0;
        }
        var (x, y) = (numbers[0] * units.M11, numbers[^1] * units.M22);
        return Math.Abs(x - y) <= 1e-9 * x ? x : throw new SvgNotSupportedException("a blur with two lengths");
    }

    private static ColorMatrix ReadMatrix(XElement step)
    {
        var values = SvgText.ParseNumbers((string?)step.Attribute("values") ?? "", out _);
        switch ((string?)step.Attribute("type"))
        {
            case "saturate":
                return ColorMatrix.CreateSaturation(values is [var amount] ? amount : 1);
            case "hueRotate":
                return CreateHueRotation(values is [var angle] ? angle : 0);
            case "luminanceToAlpha":
                return ColorMatrix.LuminanceToAlpha;
            default:
                Vector4 GetRow(int start) => new((float)values[start], (float)values[start + 1], (float)values[start + 2], (float)values[start + 4]);
                return values.Length != 20 ? ColorMatrix.Identity
                    : values[3] != 0 || values[8] != 0 || values[13] != 0 || values[19] != 0 ? throw new SvgNotSupportedException("a color matrix that reads or adds alpha")
                    // Our last row multiplies the alpha, so its constant is the factor of the old one
                    : new(GetRow(0), GetRow(5), GetRow(10), new((float)values[15], (float)values[16], (float)values[17], (float)values[18]));
        }
    }

    private static ColorMatrix CreateHueRotation(double degrees)
    {
        var (sin, cos) = ((float, float))Math.SinCos(double.DegreesToRadians(degrees));
        Vector4 GetRow(Vector3 unit, Vector3 turn) => new(new Vector3(0.213f, 0.715f, 0.072f) * (1 - cos) + unit * cos + turn * sin, 0);
        return new(GetRow(Vector3.UnitX, new(-0.213f, -0.715f, 0.928f)), GetRow(Vector3.UnitY, new(0.143f, 0.140f, -0.283f)), GetRow(Vector3.UnitZ, new(-0.787f, 0.715f, 0.072f)), Vector4.UnitW);
    }
}
