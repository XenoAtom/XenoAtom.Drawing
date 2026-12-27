using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

// Filters: each step becomes a LayerFilter in the space of the node, which reads the ones before it.
internal sealed partial class SvgPainter
{
    [GeneratedRegex(@"\G\s*([a-zA-Z-]+)\(((?:[^()]|\([^()]*\))*)\)")]
    private static partial Regex FilterFunction { get; }

    [GeneratedRegex(@"[^\s()]+(?:\([^()]*\))?")]
    private static partial Regex FilterValue { get; }

    /// <summary>Draws a node with the property <c>filter</c>.</summary>
    private void DrawFiltered(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        var inner = new SvgPainter(reader, recorder, frameSpace) { _open = _open, _toPixels = matrix * _toPixels };
        var steps = style.Get<List<Func<LayerFilter, LayerFilter>>>("filter", [], (string text, SvgStyle own, out List<Func<LayerFilter, LayerFilter>> value) => inner.TryParseFilter(text, own, node, out value));
        if (steps.Count == 0)
        {
            DrawContent(node, style, matrix);
            return;
        }
        using var layer = recorder.Layer(new LayerOptions { Filter = steps.Aggregate(LayerFilter.Source, (input, step) => step(input)) }, matrix);
        inner.DrawContent(node, style, Matrix3x2F64.Identity);
    }

    /// <summary>Reads links to filters and functions of CSS. If one of them is wrong, there is no filter at all.</summary>
    private bool TryParseFilter(string text, SvgStyle style, SvgNode node, out List<Func<LayerFilter, LayerFilter>> steps)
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
                steps.Add(input => CreateFilter(filter, node, input));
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

    private static Func<LayerFilter, LayerFilter>? CreateFunction(string name, string value, SvgStyle style)
    {
        bool IsLength(string text, out double length) => SvgText.TryParseLength(text, style.FontSize, double.NaN, out length);
        double number;
        switch (name)
        {
            case "blur":
                return value == "" ? input => input : IsLength(value, out number) && number >= 0 ? input => new BlurFilter(2 * number) { Input = input, BlendSpace = BlendSpace.EncodedSrgb } : null;
            case "opacity" or "brightness" or "contrast" or "grayscale" or "invert" or "saturate" or "sepia":
                if (!SvgText.TryParseNumber(value == "" ? "1" : value.TrimEnd('%'), style, out number) || number < 0)
                {
                    return null;
                }
                var amount = value.EndsWith('%') ? number / 100 : number;
                return Change(name switch
                {
                    "opacity" => ColorMatrix.CreateOpacity(amount),
                    "brightness" => ColorMatrix.CreateBrightness(amount),
                    "contrast" => ColorMatrix.CreateContrast(amount),
                    "grayscale" => ColorMatrix.CreateGrayscale(amount),
                    "invert" => ColorMatrix.CreateInversion(amount),
                    "sepia" => ColorMatrix.CreateSepia(amount),
                    _ => ColorMatrix.CreateSaturation(amount),
                });
            case "hue-rotate":
                var unit = value.TrimStart("+-.0123456789".ToCharArray());
                var scale = unit switch { "deg" => 1, "grad" => 0.9, "rad" => 180 / Math.PI, "turn" => 360, _ => double.NaN };
                return value is "" or "0" ? input => input : SvgText.TryParseNumber(value[..^unit.Length], style, out number) && double.IsFinite(scale)
                    ? Change(ColorMatrix.CreateHueRotationDegrees(number * scale)) : null;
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
                return parts.Count < 2 || lengths[2] < 0 ? null : input => new DropShadowFilter(new(lengths[0], lengths[1]), 2 * lengths[2], color) { Input = input, BlendSpace = BlendSpace.EncodedSrgb };
            default:
                return null;
        }

        static Func<LayerFilter, LayerFilter> Change(ColorMatrix matrix) => input => new ColorMatrixFilter(matrix) { Input = input, BlendSpace = BlendSpace.EncodedSrgb };
    }

    /// <summary>Creates the steps of an element <c>filter</c>. The result is the last one.</summary>
    private LayerFilter CreateFilter(XElement filter, SvgNode node, LayerFilter source)
    {
        var style = reader.GetStyle(filter);
        var isRelative = (string?)filter.Attribute("filterUnits") != "userSpaceOnUse";
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole, double share) => SvgReader.GetLength(filter, style, name, whole) ?? share * whole;
        var (width, height) = (Get("width", viewport.Width, 1.2), Get("height", viewport.Height, 1.2));
        var elements = filter.Elements().Where(child => child.Name.Namespace == SvgReader.Namespace && child.Name.LocalName.StartsWith("fe", StringComparison.Ordinal)).ToList();
        if (width <= 0 || height <= 0 || elements.Count == 0)
        {
            return new FloodFilter(Colors.Transparent);
        }
        var region = GetUnits(isRelative, node).TransformBounds(RectF64.FromSize(Get("x", viewport.Width, -0.1), Get("y", viewport.Height, -0.1), width, height));

        // The numbers of the steps
        var isStepRelative = (string?)filter.Attribute("primitiveUnits") == "objectBoundingBox";
        var units = GetUnits(isStepRelative, node);
        var stepViewport = isStepRelative ? new SizeF64(1, 1) : node.Viewport;

        var results = new Dictionary<string, LayerFilter>();
        LayerFilter graphic = new CropFilter(region) { Input = source }, last = graphic;
        foreach (var step in elements)
        {
            var name = step.Name.LocalName;
            var own = reader.GetStyle(step);
            LayerFilter GetInput(XElement element, string attribute = "in") => (string?)element.Attribute(attribute) switch
            {
                "SourceGraphic" => graphic,
                "SourceAlpha" => new ColorMatrixFilter(ColorMatrix.AlphaOnly) { Input = graphic, Region = region },
                "BackgroundImage" or "BackgroundAlpha" or "FillPaint" or "StrokePaint" => throw new SvgNotSupportedException("a filter of the background or a paint"),
                { } id when results.TryGetValue(id, out var result) => result,
                _ => last,
            };

            LayerFilter[] inputs = name switch
            {
                "feFlood" or "feTurbulence" or "feImage" => [],
                "feMerge" => [.. step.Elements(SvgReader.Namespace + "feMergeNode").Select(node => GetInput(node))],
                "feBlend" or "feComposite" or "feDisplacementMap" => [GetInput(step), GetInput(step, "in2")],
                _ => [GetInput(step)],
            };

            // Without numbers of its own, a step has the region of its inputs, and a tile fills the one of the filter
            var area = inputs.Length == 0 || name == "feTile" ? region : inputs.Select(input => input.Region!.Value).Aggregate(RectF64.Union);
            var (x, y) = (SvgReader.GetLength(step, own, "x", stepViewport.Width) * units.M11 + units.M31, SvgReader.GetLength(step, own, "y", stepViewport.Height) * units.M22 + units.M32);
            var (areaWidth, areaHeight) = (SvgReader.GetLength(step, own, "width", stepViewport.Width) * units.M11, SvgReader.GetLength(step, own, "height", stepViewport.Height) * units.M22);
            area = RectF64.Intersect(region, RectF64.FromSize(x ?? area.Left, y ?? area.Top, Math.Max(0, areaWidth ?? area.Width), Math.Max(0, areaHeight ?? area.Height)));
            BlendSpace? space = own.GetWord("color-interpolation-filters", "linearRGB", "sRGB", "auto") == "linearRGB" ? BlendSpace.Linear : BlendSpace.EncodedSrgb;

            double GetNumber(string attribute, double initial) => GetNumberOf(step, own, attribute, initial);
            SizeF64 GetOffset(double initial) => new(GetNumber("dx", initial) * units.M11, GetNumber("dy", initial) * units.M22);
            Color GetColor(string property, Color initial) => own.Get(property, initial, SvgText.TryParseColor);
            Color GetFloodColor() => GetColor("flood-color", Colors.Black) is var color ? color.WithAlpha(color.A * (float)own.Get("flood-opacity", 1.0, SvgText.TryParseShare)) : default;
            last = name switch
            {
                "feFlood" => new FloodFilter(GetFloodColor()) { Region = area },
                "feMerge" => new MergeFilter(inputs) { Region = area, BlendSpace = space },
                "feOffset" => new OffsetFilter(GetOffset(0)) { Input = inputs[0], Region = area },
                "feGaussianBlur" => new BlurFilter(GetBlur(step, units, 0)) { Input = inputs[0], Region = area, BlendSpace = space },
                "feDropShadow" => new DropShadowFilter(GetOffset(2), GetBlur(step, units, 2), GetFloodColor()) { Input = inputs[0], Region = area, BlendSpace = space },
                "feColorMatrix" => new ColorMatrixFilter(ReadMatrix(step)) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComponentTransfer" => new ColorCurveFilter { Input = inputs[0], Region = area, BlendSpace = space, Red = ReadCurve("feFuncR"), Green = ReadCurve("feFuncG"), Blue = ReadCurve("feFuncB"), Alpha = ReadCurve("feFuncA") },
                "feBlend" => new BlendFilter(s_blendModes.GetValueOrDefault((string?)step.Attribute("mode") ?? "") is var mode && mode == BlendMode.Plus ? BlendMode.SourceOver : mode, inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComposite" when (string?)step.Attribute("operator") == "arithmetic" => new ArithmeticFilter(GetNumber("k1", 0), GetNumber("k2", 0), GetNumber("k3", 0), GetNumber("k4", 0), inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComposite" => new BlendFilter(ReadOperator((string?)step.Attribute("operator")), inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feMorphology" => ReadMorphology(step, units, inputs[0], area, space),
                "feConvolveMatrix" => ReadConvolution(step, own, inputs[0], area, space),
                "feTile" => new TileFilter { Input = inputs[0], Region = area },
                "feDisplacementMap" => new DisplacementFilter(inputs[1], GetNumber("scale", 0) * (units.M11 + units.M22) / 2)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, ChannelX = ReadChannel((string?)step.Attribute("xChannelSelector")), ChannelY = ReadChannel((string?)step.Attribute("yChannelSelector")),
                },
                "feTurbulence" => ReadNoise(step, own, area, space),
                "feImage" => new PictureFilter(ReadImage(step, node, area)) { Region = area },
                "feDiffuseLighting" => ReadLight(step, units) is { } light ? new DiffuseLightFilter(light)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, Color = GetColor("lighting-color", Colors.White), SurfaceScale = GetNumber("surfaceScale", 1), Strength = Math.Max(GetNumber("diffuseConstant", 1), 0),
                } : new FloodFilter(Colors.Transparent) { Region = area },
                "feSpecularLighting" => ReadLight(step, units) is { } light ? new SpecularLightFilter(light)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, Color = GetColor("lighting-color", Colors.White), SurfaceScale = GetNumber("surfaceScale", 1), Strength = Math.Max(GetNumber("specularConstant", 1), 0),
                    Exponent = GetNumber("specularExponent", 1),
                } : new FloodFilter(Colors.Transparent) { Region = area },
                _ => throw new SvgNotSupportedException($"the filter '{name}'"),
            };
            if ((string?)step.Attribute("result") is { } key)
            {
                results[key] = last;
            }

            // The last function of a channel counts
            ColorCurve ReadCurve(string function) => step.Elements(SvgReader.Namespace + function).LastOrDefault() is { } curve ? SvgPainter.ReadCurve(curve, reader.GetStyle(curve)) : default;
        }
        return last;
    }

    // An element that has the same filter shows nothing in it
    private Picture ReadImage(XElement step, SvgNode node, RectF64 area)
    {
        var picture = new PictureRecorder();
        if (!_open.Contains(step) && reader.ReadStepImage(step, node.Viewport, area) is { } content)
        {
            new SvgPainter(reader, picture, frameSpace) { _open = _open.Add(step), _toPixels = _toPixels }.Draw(content, Matrix3x2F64.Identity);
        }
        return picture.Finish();
    }

    private static double GetNumberOf(XElement element, SvgStyle style, string attribute, double initial) => SvgText.TryParseNumber((string?)element.Attribute(attribute) ?? "", style, out var value) ? value : initial;

    // One number or two, for a length to the right and one down
    private static SizeF64? GetTwoNumbers(XElement step, string attribute)
        => SvgText.ParseNumbers((string?)step.Attribute(attribute) ?? "", out _) is { Length: 1 or 2 } numbers ? new(numbers[0], numbers[^1]) : null;

    private static SizeF64 GetBlur(XElement step, in Matrix3x2F64 units, double initial)
    {
        var deviation = step.Attribute("stdDeviation") is null ? new(initial, initial) : GetTwoNumbers(step, "stdDeviation") ?? default;
        return deviation.Width < 0 || deviation.Height < 0 ? default : new(2 * deviation.Width * units.M11, 2 * deviation.Height * units.M22);
    }

    private static ColorCurve ReadCurve(XElement function, SvgStyle style)
    {
        var values = SvgText.ParseNumbers((string?)function.Attribute("tableValues") ?? "", out var isWhole);
        return (string?)function.Attribute("type") switch
        {
            "table" when isWhole && values.Length > 0 => ColorCurve.CreateTable(values),
            "discrete" when isWhole && values.Length > 0 => ColorCurve.CreateSteps(values),
            "linear" => ColorCurve.CreateLine(GetNumberOf(function, style, "slope", 1), GetNumberOf(function, style, "intercept", 0)),
            "gamma" => ColorCurve.CreatePower(GetNumberOf(function, style, "amplitude", 1), GetNumberOf(function, style, "exponent", 1), GetNumberOf(function, style, "offset", 0)),
            _ => default,
        };
    }

    private static BlendMode ReadOperator(string? name) => name switch
    {
        "in" => BlendMode.SourceIn, "out" => BlendMode.SourceOut, "atop" => BlendMode.SourceAtop, "xor" => BlendMode.Xor, "lighter" => BlendMode.Plus, _ => BlendMode.SourceOver,
    };

    private static ColorChannel ReadChannel(string? name) => name switch { "R" => ColorChannel.Red, "G" => ColorChannel.Green, "B" => ColorChannel.Blue, _ => ColorChannel.Alpha };

    // One that is 0 or less changes nothing in its direction
    private static LayerFilter ReadMorphology(XElement step, in Matrix3x2F64 units, LayerFilter input, RectF64 area, BlendSpace? space)
    {
        var radius = GetTwoNumbers(step, "radius") ?? default;
        return radius.Width < 0 || radius.Height < 0 ? new CropFilter(area) { Input = input }
            : new MorphologyFilter(new(radius.Width * units.M11, radius.Height * units.M22)) { Input = input, Region = area, BlendSpace = space, IsDilation = (string?)step.Attribute("operator") == "dilate" };
    }

    // One with a wrong number changes nothing
    private static LayerFilter ReadConvolution(XElement step, SvgStyle style, LayerFilter input, RectF64 area, BlendSpace? space)
    {
        var order = step.Attribute("order") is null ? new(3, 3) : GetTwoNumbers(step, "order") ?? default;
        var kernel = SvgText.ParseNumbers((string?)step.Attribute("kernelMatrix") ?? "", out _);
        var (columns, rows) = ((int)order.Width, (int)order.Height);
        if (columns != order.Width || rows != order.Height || columns <= 0 || rows <= 0 || kernel.Length != columns * rows)
        {
            return new CropFilter(area) { Input = input };
        }
        return new ConvolutionFilter(columns, rows, kernel)
        {
            Input = input, Region = area, BlendSpace = space, Target = new(GetTarget("targetX", columns), GetTarget("targetY", rows)), Divisor = GetNumberOf(step, style, "divisor", 0), Bias = GetNumberOf(step, style, "bias", 0),
            Edges = (string?)step.Attribute("edgeMode") switch { "none" => ImageTile.None, "wrap" => ImageTile.Repeat, _ => ImageTile.Clamp }, PreservesAlpha = (string?)step.Attribute("preserveAlpha") == "true",
        };

        // A target beside the table is no target
        int GetTarget(string name, int length) => (int)GetNumberOf(step, style, name, length / 2) is var target && (uint)target < (uint)length ? target : length / 2;
    }

    private static LayerFilter ReadNoise(XElement step, SvgStyle style, RectF64 area, BlendSpace? space)
    {
        var frequency = GetTwoNumbers(step, "baseFrequency") ?? default;
        return new NoiseFilter(frequency.Width < 0 || frequency.Height < 0 ? default : frequency)
        {
            Region = area, BlendSpace = space, OctaveCount = (int)GetNumberOf(step, style, "numOctaves", 1) is >= 0 and var octaves ? octaves : 1, Seed = (int)GetNumberOf(step, style, "seed", 0),
            IsFractal = (string?)step.Attribute("type") == "fractalNoise", IsStitched = (string?)step.Attribute("stitchTiles") == "stitch",
        };
    }

    // The first light counts
    private LightSource? ReadLight(XElement step, Matrix3x2F64 units)
    {
        var element = step.Elements().FirstOrDefault(static child => child.Name.Namespace == SvgReader.Namespace && child.Name.LocalName is "feDistantLight" or "fePointLight" or "feSpotLight");
        if (element is null)
        {
            return null;
        }
        var style = reader.GetStyle(element);
        var (place, height) = GetPlace("x", "y", "z");
        if (element.Name.LocalName == "feDistantLight")
        {
            return LightSource.CreateDistant(Get("azimuth", 0), Get("elevation", 0));
        }
        if (element.Name.LocalName == "fePointLight")
        {
            return LightSource.CreatePoint(place, height);
        }
        var (target, targetHeight) = GetPlace("pointsAtX", "pointsAtY", "pointsAtZ");
        var exponent = Get("specularExponent", 1);
        return element.Attribute("limitingConeAngle") is null ? LightSource.CreateSpot(place, height, target, targetHeight, exponent)
            : LightSource.CreateSpot(place, height, target, targetHeight, exponent, Math.Abs(Get("limitingConeAngle", 90)));

        double Get(string name, double initial) => GetNumberOf(element, style, name, initial);

        (PointF64, double) GetPlace(string x, string y, string z) => (new(Get(x, 0) * units.M11 + units.M31, Get(y, 0) * units.M22 + units.M32), Get(z, 0) * (units.M11 + units.M22) / 2);
    }

    private static ColorMatrix ReadMatrix(XElement step)
    {
        var values = SvgText.ParseNumbers((string?)step.Attribute("values") ?? "", out _);
        switch ((string?)step.Attribute("type"))
        {
            case "saturate":
                return ColorMatrix.CreateSaturation(values is [var amount] ? amount : 1);
            case "hueRotate":
                return ColorMatrix.CreateHueRotationDegrees(values is [var angle] ? angle : 0);
            case "luminanceToAlpha":
                return ColorMatrix.LuminanceToAlpha;
            default:
                return values.Length == 20 ? new(values) : ColorMatrix.Identity;
        }
    }
}
