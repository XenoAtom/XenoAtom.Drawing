// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

// Filters: each step becomes a LayerFilter in the space of the node, which reads the ones before it.
internal sealed partial class SvgPainter
{
    /// <summary>How many steps a layer can have. The library allows 256.</summary>
    private const int MaxFilterSteps = 250;

    /// <summary>How many inputs all steps of a layer can have.</summary>
    private const int MaxFilterInputs = 500;

    /// <summary>Draws a node with the property <c>filter</c>.</summary>
    private void DrawFiltered(SvgNode node, SvgStyle style, in Matrix3x2F64 matrix)
    {
        var inner = new SvgPainter(reader, recorder, matrix * toPixels) { _open = _open, _paintContext = _paintContext };
        var steps = style.Get<List<Func<LayerFilter, LayerFilter>>>("filter", [], (string text, SvgStyle own, out List<Func<LayerFilter, LayerFilter>> value) => inner.TryParseFilter(text, own, node, out value));
        if (steps.Count == 0)
        {
            DrawContent(node, style, matrix);
            return;
        }
        var filter = LayerFilter.Source;
        foreach (var step in steps)
        {
            filter = step(filter);
        }
        using var layer = recorder.Layer(new LayerOptions { Filter = filter }, matrix);
        inner.DrawContent(node, style, Matrix3x2F64.Identity);
    }

    /// <summary>Reads links to filters and functions of CSS. If one of them is wrong, there is no filter at all.</summary>
    private bool TryParseFilter(string text, SvgStyle style, SvgNode node, out List<Func<LayerFilter, LayerFilter>> steps)
    {
        steps = [];
        var (stepCount, inputCount) = (0, 0);
        var rest = text.AsSpan().Trim(SvgText.Spaces);
        if (rest is "none")
        {
            return true;
        }
        for (; !rest.IsEmpty; rest = rest.TrimStart(SvgText.Spaces))
        {
            var start = rest;
            if (!SvgText.TryReadFunction(ref rest, out var name, out var values))
            {
                return false;
            }
            if (name.Equals("url", StringComparison.OrdinalIgnoreCase))
            {
                var isHere = SvgText.TryParseLink(start[..^rest.Length].ToString(), out var id, out _);
                if (!isHere)
                {
                    style.Omit("a filter in another file");
                }
                if (!isHere || reader.Find(id) is not { IsSvg: true, Name: "filter" } filter)
                {
                    return false;
                }
                // It cuts what it gets, and can take the alpha of it, or nothing for an input that is left out
                (stepCount, inputCount) = (stepCount + 3, inputCount + 2);
                foreach (var element in filter.Elements)
                {
                    _context.Spend(SvgContext.StepsOfElement + 4 * element.Nodes.Count);
                    stepCount++;
                    inputCount += Math.Max(2, element.Nodes.Count);
                }
                steps.Add(input => CreateFilter(filter, node, input));
            }
            else if (CreateFunction(name.ToString().ToLowerInvariant(), values.Trim(SvgText.Spaces).ToString(), style) is { } step)
            {
                steps.Add(step);
                stepCount++;
                inputCount++;
            }
            else
            {
                return false;
            }
        }
        if (stepCount > MaxFilterSteps || inputCount > MaxFilterInputs)
        {
            style.Omit("a filter with too many steps");
            return false;
        }
        return true;
    }

    private static Func<LayerFilter, LayerFilter>? CreateFunction(string name, string value, SvgStyle style)
    {
        bool IsLength(string text, out double length) => SvgText.TryParseLength(text, style, double.NaN, out length);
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
                amount = name is "brightness" or "contrast" or "saturate" ? amount : Math.Min(amount, 1);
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
                return value == "" ? input => input : SvgText.TryParseAngle(value, allowsNumber: false, out number) ? Change(ColorMatrix.CreateHueRotationDegrees(number)) : null;
            case "drop-shadow":
                return CreateDropShadow(value, style);
            default:
                return null;
        }

        static Func<LayerFilter, LayerFilter> Change(ColorMatrix matrix) => input => new ColorMatrixFilter(matrix) { Input = input, BlendSpace = BlendSpace.EncodedSrgb };
    }

    // Two or three lengths, and a color before or after them.
    private static Func<LayerFilter, LayerFilter>? CreateDropShadow(string value, SvgStyle style)
    {
        var (lengths, count) = (new double[3], 0);
        var color = style.CurrentColor;
        var (hasColor, isAfterLengths) = (false, false);
        for (var rest = value.AsSpan(); !rest.IsEmpty; rest = rest.TrimStart(SvgText.Spaces))
        {
            var length = GetWordLength(rest);
            var word = rest[..length].ToString();
            rest = rest[length..];
            if (SvgText.TryParseLength(word, style, double.NaN, out var number))
            {
                if (count == lengths.Length || isAfterLengths)
                {
                    return null;
                }
                lengths[count++] = number;
            }
            else
            {
                if (hasColor || !SvgText.TryParseColor(word, style, out color))
                {
                    return null;
                }
                (hasColor, isAfterLengths) = (true, count > 0);
            }
        }
        return count < 2 || lengths[2] < 0 ? null : input => new DropShadowFilter(new(lengths[0], lengths[1]), 2 * lengths[2], color) { Input = input, BlendSpace = BlendSpace.EncodedSrgb };

        // A color can have spaces in its parentheses
        static int GetWordLength(ReadOnlySpan<char> text)
        {
            var depth = 0;
            for (var i = 0; i < text.Length; i++)
            {
                depth += text[i] switch { '(' => 1, ')' => -1, _ => 0 };
                if (depth <= 0 && SvgText.Spaces.Contains(text[i]))
                {
                    return i;
                }
            }
            return text.Length;
        }
    }

    /// <summary>Creates the steps of an element <c>filter</c>. The result is the last one.</summary>
    private LayerFilter CreateFilter(SvgElement filter, SvgNode node, LayerFilter source)
    {
        var style = reader.GetStyle(filter);
        var isRelative = filter["filterUnits"] != "userSpaceOnUse";
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole, double share) => SvgReader.GetLength(filter, style, name, whole) ?? share * whole;
        var (width, height) = (Get("width", viewport.Width, 1.2), Get("height", viewport.Height, 1.2));
        var elements = filter.Elements.Where(static child => child.Name.StartsWith("fe", StringComparison.Ordinal)).ToList();
        if (width <= 0 || height <= 0 || elements.Count == 0)
        {
            return new FloodFilter(Colors.Transparent);
        }
        var region = GetUnits(isRelative, node).TransformBounds(RectF64.FromSize(Get("x", viewport.Width, -0.1), Get("y", viewport.Height, -0.1), width, height));

        // The numbers of the steps
        var isStepRelative = filter["primitiveUnits"] == "objectBoundingBox";
        var units = GetUnits(isStepRelative, node);
        var stepViewport = isStepRelative ? new SizeF64(1, 1) : node.Viewport;

        var results = new Dictionary<string, LayerFilter>();
        LayerFilter graphic = new CropFilter(region) { Input = source }, last = graphic;
        LayerFilter? alpha = null, nothing = null;
        foreach (var step in elements)
        {
            var name = step.Name;
            var own = reader.GetStyle(step);
            LayerFilter GetInput(SvgElement element, string attribute = "in") => element[attribute] switch
            {
                "SourceGraphic" => graphic,
                "SourceAlpha" => alpha ??= new ColorMatrixFilter(ColorMatrix.AlphaOnly) { Input = graphic, Region = region },
                "BackgroundImage" or "BackgroundAlpha" or "FillPaint" or "StrokePaint" => OmitInput(element, attribute),
                { } id when results.TryGetValue(id, out var result) => result,
                _ => last,
            };

            LayerFilter[] inputs = name switch
            {
                "feFlood" or "feTurbulence" or "feImage" => [],
                "feMerge" => [.. step.Elements.Where(static node => node.Name == "feMergeNode").Select(node => GetInput(node))],
                "feBlend" or "feComposite" or "feDisplacementMap" => [GetInput(step), GetInput(step, "in2")],
                _ => [GetInput(step)],
            };

            // Without numbers of its own, a step has the region of its inputs, and a tile fills the one of the filter
            var area = inputs.Length == 0 || name == "feTile" ? region : inputs.Select(input => input.Region!.Value).Aggregate(RectF64.Union);
            var (x, y) = (SvgReader.GetLength(step, own, "x", stepViewport.Width) * units.M11 + units.M31, SvgReader.GetLength(step, own, "y", stepViewport.Height) * units.M22 + units.M32);
            var (areaWidth, areaHeight) = (SvgReader.GetLength(step, own, "width", stepViewport.Width) * units.M11, SvgReader.GetLength(step, own, "height", stepViewport.Height) * units.M22);
            var whole = RectF64.FromSize(x ?? area.Left, y ?? area.Top, Math.Max(0, areaWidth ?? area.Width), Math.Max(0, areaHeight ?? area.Height));
            area = RectF64.Intersect(region, whole);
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
                "feGaussianBlur" => new BlurFilter(GetBlur(step, units, 0)) { Input = inputs[0], Region = area, BlendSpace = space, Edges = ReadEdges(step, ImageTile.None) },
                "feDropShadow" => new DropShadowFilter(GetOffset(2), GetBlur(step, units, 2), GetFloodColor()) { Input = inputs[0], Region = area, BlendSpace = space },
                "feColorMatrix" => new ColorMatrixFilter(ReadMatrix(step)) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComponentTransfer" => new ColorCurveFilter { Input = inputs[0], Region = area, BlendSpace = space, Red = ReadCurve("feFuncR"), Green = ReadCurve("feFuncG"), Blue = ReadCurve("feFuncB"), Alpha = ReadCurve("feFuncA") },
                "feBlend" => new BlendFilter(s_blendModes.GetValueOrDefault(step["mode"] ?? "") is var mode && mode == BlendMode.Plus ? BlendMode.SourceOver : mode, inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComposite" when step["operator"] == "arithmetic" => new ArithmeticFilter(GetNumber("k1", 0), GetNumber("k2", 0), GetNumber("k3", 0), GetNumber("k4", 0), inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feComposite" => new BlendFilter(ReadOperator(step["operator"]), inputs[1]) { Input = inputs[0], Region = area, BlendSpace = space },
                "feMorphology" => ReadMorphology(step, units, inputs[0], area, space),
                "feConvolveMatrix" => ReadConvolution(step, own, inputs[0], area, space),
                "feTile" => new TileFilter { Input = inputs[0], Region = area },
                "feDisplacementMap" => new DisplacementFilter(inputs[1], GetNumber("scale", 0) * (units.M11 + units.M22) / 2)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, ChannelX = ReadChannel(step["xChannelSelector"]), ChannelY = ReadChannel(step["yChannelSelector"]),
                },
                "feTurbulence" => ReadNoise(step, own, area, space),
                "feImage" => new PictureFilter(ReadStepImage(step, node, whole)) { Region = area },
                "feDiffuseLighting" => ReadLight(step, units) is { } light ? new DiffuseLightFilter(light)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, Color = GetColor("lighting-color", Colors.White), SurfaceScale = GetNumber("surfaceScale", 1), Strength = Math.Max(GetNumber("diffuseConstant", 1), 0),
                } : new FloodFilter(Colors.Transparent) { Region = area },
                "feSpecularLighting" => ReadLight(step, units) is { } light ? new SpecularLightFilter(light)
                {
                    Input = inputs[0], Region = area, BlendSpace = space, Color = GetColor("lighting-color", Colors.White), SurfaceScale = GetNumber("surfaceScale", 1), Strength = Math.Max(GetNumber("specularConstant", 1), 0),
                    Exponent = GetNumber("specularExponent", 1),
                } : new FloodFilter(Colors.Transparent) { Region = area },
                _ => OmitStep(step, inputs[0], area),
            };
            if (step["result"] is { } key)
            {
                results[key] = last;
            }

            LayerFilter OmitInput(SvgElement element, string attribute)
            {
                _context.Omit($"the input '{element[attribute]}' of a filter", element.Line);
                return nothing ??= new FloodFilter(Colors.Transparent) { Region = region };
            }

            // The last function of a channel counts
            ColorCurve ReadCurve(string function) => step.Elements.LastOrDefault(child => child.Name == function) is { } curve ? SvgPainter.ReadCurve(curve, reader.GetStyle(curve)) : default;
        }
        return last;
    }

    private LayerFilter OmitStep(SvgElement step, LayerFilter input, RectF64 area)
    {
        _context.Omit($"the filter '{step.Name}'", step.Line);
        return new CropFilter(area) { Input = input };
    }

    // An element that has the same filter shows nothing in it
    private Picture ReadStepImage(SvgElement step, SvgNode node, RectF64 rect)
    {
        if (Contains(_open, step) || reader.ReadStepImage(step, node.Viewport, rect) is not { } content)
        {
            return Picture.Empty;
        }
        return Record(toPixels, new(step, _open), (painter, _) => painter.Draw(content, Matrix3x2F64.Identity)).Picture;
    }

    private static double GetNumberOf(SvgElement element, SvgStyle style, string attribute, double initial) => SvgText.TryParseNumber(element[attribute], out var value) ? value : initial;

    // One number or two, for a length to the right and one down
    private static SizeF64? GetTwoNumbers(SvgElement step, string attribute)
        => SvgText.ParseNumbers(step[attribute], out _) is { Length: 1 or 2 } numbers ? new(numbers[0], numbers[^1]) : null;

    private static SizeF64 GetBlur(SvgElement step, in Matrix3x2F64 units, double initial)
    {
        var deviation = step["stdDeviation"] is null ? new(initial, initial) : GetTwoNumbers(step, "stdDeviation") ?? default;
        return new(2 * Math.Max(0, deviation.Width) * units.M11, 2 * Math.Max(0, deviation.Height) * units.M22);
    }

    private static ImageTile ReadEdges(SvgElement step, ImageTile initial) => step["edgeMode"] switch { "none" => ImageTile.None, "duplicate" => ImageTile.Clamp, "wrap" => ImageTile.Repeat, _ => initial };

    private static ColorCurve ReadCurve(SvgElement function, SvgStyle style)
    {
        var values = SvgText.ParseNumbers(function["tableValues"], out var isWhole);
        if (values.Length > ColorCurve.MaxValueCount)
        {
            style.Omit("a curve of a filter with too many values");
            return default;
        }
        return function["type"] switch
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
    private static LayerFilter ReadMorphology(SvgElement step, in Matrix3x2F64 units, LayerFilter input, RectF64 area, BlendSpace? space)
    {
        var radius = GetTwoNumbers(step, "radius") ?? default;
        return radius.Width < 0 || radius.Height < 0 ? new CropFilter(area) { Input = input }
            : new MorphologyFilter(new(radius.Width * units.M11, radius.Height * units.M22)) { Input = input, Region = area, BlendSpace = space, IsDilation = step["operator"] == "dilate" };
    }

    // One with a wrong number changes nothing
    private LayerFilter ReadConvolution(SvgElement step, SvgStyle style, LayerFilter input, RectF64 area, BlendSpace? space)
    {
        var order = step["order"] is null ? new(3, 3) : GetTwoNumbers(step, "order") ?? default;
        var kernel = SvgText.ParseNumbers(step["kernelMatrix"], out _);
        var (columns, rows) = ((int)order.Width, (int)order.Height);
        if (columns != order.Width || rows != order.Height || columns <= 0 || rows <= 0 || kernel.Length != (long)columns * rows)
        {
            return new CropFilter(area) { Input = input };
        }
        if (columns > ConvolutionFilter.MaxSide || rows > ConvolutionFilter.MaxSide)
        {
            return OmitStep(step, input, area);
        }
        return new ConvolutionFilter(columns, rows, kernel)
        {
            Input = input, Region = area, BlendSpace = space, Target = new(GetTarget("targetX", columns), GetTarget("targetY", rows)), Divisor = GetNumberOf(step, style, "divisor", 0), Bias = GetNumberOf(step, style, "bias", 0),
            Edges = ReadEdges(step, ImageTile.Clamp), PreservesAlpha = step["preserveAlpha"] == "true",
        };

        // A target beside the table is no target
        int GetTarget(string name, int length) => (int)GetNumberOf(step, style, name, length / 2) is var target && (uint)target < (uint)length ? target : length / 2;
    }

    private static LayerFilter ReadNoise(SvgElement step, SvgStyle style, RectF64 area, BlendSpace? space)
    {
        var frequency = GetTwoNumbers(step, "baseFrequency") ?? default;
        return new NoiseFilter(frequency.Width < 0 || frequency.Height < 0 ? default : frequency)
        {
            Region = area, BlendSpace = space, OctaveCount = (int)GetNumberOf(step, style, "numOctaves", 1) is >= 0 and var octaves ? octaves : 1, Seed = (int)GetNumberOf(step, style, "seed", 0),
            IsFractal = step["type"] == "fractalNoise", IsStitched = step["stitchTiles"] == "stitch",
        };
    }

    // The first light counts
    private LightSource? ReadLight(SvgElement step, Matrix3x2F64 units)
    {
        var element = step.Elements.FirstOrDefault(static child => child.Name is "feDistantLight" or "fePointLight" or "feSpotLight");
        if (element is null)
        {
            return null;
        }
        var style = reader.GetStyle(element);
        var (place, height) = GetPlace("x", "y", "z");
        if (element.Name == "feDistantLight")
        {
            return LightSource.CreateDistant(Get("azimuth", 0), Get("elevation", 0));
        }
        if (element.Name == "fePointLight")
        {
            return LightSource.CreatePoint(place, height);
        }
        var (target, targetHeight) = GetPlace("pointsAtX", "pointsAtY", "pointsAtZ");
        var exponent = Get("specularExponent", 1);
        return element["limitingConeAngle"] is null ? LightSource.CreateSpot(place, height, target, targetHeight, exponent)
            : LightSource.CreateSpot(place, height, target, targetHeight, exponent, Math.Abs(Get("limitingConeAngle", 90)));

        double Get(string name, double initial) => GetNumberOf(element, style, name, initial);

        (PointF64, double) GetPlace(string x, string y, string z) => (new(Get(x, 0) * units.M11 + units.M31, Get(y, 0) * units.M22 + units.M32), Get(z, 0) * (units.M11 + units.M22) / 2);
    }

    private static ColorMatrix ReadMatrix(SvgElement step)
    {
        var values = SvgText.ParseNumbers(step["values"], out _);
        switch (step["type"])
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
