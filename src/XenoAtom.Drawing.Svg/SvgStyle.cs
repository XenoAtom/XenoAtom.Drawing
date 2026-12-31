// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Svg;

/// <summary>The properties of an element, with the ones that it inherits.</summary>
/// <param name="context">The options, and where to say what is left out.</param>
/// <param name="element">The element, or <c>null</c> for the values around the root.</param>
/// <param name="parent">The style of the element around it, or of the one that uses it.</param>
/// <param name="values">What the element says itself.</param>
internal sealed class SvgStyle(SvgContext context, SvgElement? element, SvgStyle? parent, IReadOnlyDictionary<string, SvgStyle.Declared> values)
{
    private static readonly HashSet<string> s_inherited =
    [
        "clip-rule", "color", "color-interpolation", "color-interpolation-filters", "direction", "dominant-baseline", "fill", "fill-opacity", "fill-rule", "font-family", "font-kerning", "font-size",
        "font-stretch", "font-style", "font-variant", "font-weight", "image-rendering", "kerning", "letter-spacing", "marker-end", "marker-mid", "marker-start", "paint-order", "shape-rendering",
        "stroke", "stroke-dasharray", "stroke-dashoffset", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "stroke-width", "text-anchor", "text-rendering", "visibility",
        "word-spacing", "writing-mode",
    ];

    /// <summary>Properties that are not inherited, and can be attributes.</summary>
    private static readonly HashSet<string> s_other =
    [
        "alignment-baseline", "baseline-shift", "clip-path", "display", "filter", "flood-color", "flood-opacity", "lighting-color", "mask", "mask-type", "opacity", "overflow", "stop-color",
        "stop-opacity", "text-decoration", "transform", "transform-origin", "unicode-bidi", "vector-effect",
    ];

    /// <summary>Properties that only a style sheet can set.</summary>
    private static readonly HashSet<string> s_onlyStyle = ["background-color", "isolation", "mix-blend-mode", "transform-box"];

    /// <summary>Properties with the place, the size or the path of some elements.</summary>
    private static readonly HashSet<string> s_geometry = ["cx", "cy", "d", "height", "r", "rx", "ry", "width", "x", "y"];

    private static readonly string[] s_sizes = ["xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large"];

    /// <summary>What an element without any property says about them.</summary>
    public static IReadOnlyDictionary<string, Declared> NoValues { get; } = new Dictionary<string, Declared>();

    private readonly SvgContext _context = context;
    private readonly IReadOnlyDictionary<string, Declared> _values = values;
    private double? _fontSize;
    private Color? _currentColor;

    public SvgElement? Element => element;

    public SvgStyle? Parent => parent;

    /// <summary>Gets the color that <c>currentColor</c> means. In the property <c>color</c> itself, it means the one of the parent.</summary>
    public Color CurrentColor => _currentColor ??= parent is null && _values.Count == 0 ? _context.CurrentColor
        : Get("color", _context.CurrentColor, static (string text, SvgStyle style, out Color color) => SvgText.TryParseColor(text, style.GetParent(), out color));

    public double FontSize => _fontSize ??= Get("font-size", _context.Options.MediumFontSize, static (string text, SvgStyle style, out double size) =>
    {
        // The steps between the names are the ones of resvg. CSS leaves them to the program
        var around = style.GetParent();
        size = text switch
        {
            "smaller" => around.FontSize / 1.2,
            "larger" => around.FontSize * 1.2,
            _ when Array.IndexOf(s_sizes, text) is >= 0 and var index => style.MediumFontSize * Math.Pow(1.2, index - 3),
            _ => 0,
        };
        return (size > 0 && double.IsFinite(size)) || SvgText.TryParseLength(text, around, around.FontSize, out size) && size >= 0;
    });

    /// <summary>Gets the size of the font at the root of the file. In the root itself, a <c>font-size</c> has the usual size.</summary>
    public double RootFontSize
    {
        get
        {
            var style = this;
            for (; style.Element?.Parent is not null && style.Parent is { } around; style = around)
            {
                _context.Spend(1);
            }
            return style.FontSize;
        }
    }

    private double MediumFontSize => _context.Options.MediumFontSize;

    // The values around the root are those of a style with nothing in it
    private SvgStyle GetParent() => parent ?? (_values.Count == 0 && element is null ? this : new(_context, null, null, NoValues));

    /// <summary>Gets whether an attribute is a property too.</summary>
    public static bool IsAttribute(string name) => s_inherited.Contains(name) || s_other.Contains(name);

    /// <summary>Gets whether the reader understands a property of a style sheet.</summary>
    public static bool IsKnown(string name) => IsAttribute(name) || s_onlyStyle.Contains(name) || s_geometry.Contains(name) || IsVariable(name);

    /// <summary>Gets whether an element has a property. Only those with a place or a size are not for all.</summary>
    public static bool IsFor(SvgElement element, string name) => !s_geometry.Contains(name) || (name == "d" ? element.Name == "path" : IsSize(element, name));

    /// <summary>Gets whether a property is a length that needs a unit in a style sheet. The lengths of a line can be numbers.</summary>
    public static bool NeedsUnit(string name) => name is "font-size" or "letter-spacing" or "word-spacing" or "baseline-shift" or "transform-origin" || (name != "d" && s_geometry.Contains(name));

    /// <summary>Gets whether a property is one that the file invents, for <c>var</c>.</summary>
    public static bool IsVariable(string name) => name.StartsWith("--", StringComparison.Ordinal);

    /// <summary>Gets whether an attribute with the place or the size of an element is a property of CSS too. For other elements than these, it is only an attribute.</summary>
    public static bool IsSize(SvgElement element, string name) => element.Name switch
    {
        "rect" => name is "x" or "y" or "width" or "height" or "rx" or "ry",
        "circle" => name is "cx" or "cy" or "r",
        "ellipse" => name is "cx" or "cy" or "rx" or "ry",
        "image" => name is "x" or "y" or "width" or "height",
        "svg" => name is "width" or "height" && element.Parent is null,
        "use" => name is "x" or "y",
        _ => false,
    };

    /// <summary>Says that something of the element is not in the picture.</summary>
    public void Omit(string feature) => _context.Omit(feature, element?.Line ?? 1);

    /// <summary>Gets whether the element says something about a property itself.</summary>
    public bool Has(string name) => _values.ContainsKey(name);

    /// <summary>Gets a property: what the element says, if it is valid, or else what it inherits, or the initial value.</summary>
    public T Get<T>(string name, T initial, SvgParser<T> parser)
    {
        for (var search = new Search(this, name); search.TryGetNext(out var style, out var text);)
        {
            if (parser(text, style, out var value))
            {
                return value;
            }
        }
        return initial;
    }

    /// <summary>Gets a property that is one of several words. The first one is the initial value.</summary>
    public string GetWord(string name, params ReadOnlySpan<string> words)
    {
        for (var search = new Search(this, name); search.TryGetNext(out _, out var text);)
        {
            foreach (var word in words)
            {
                if (word.Equals(text, StringComparison.OrdinalIgnoreCase))
                {
                    return word;
                }
            }
        }
        return words[0];
    }

    /// <summary>Gets the property <c>transform</c>, without its origin.</summary>
    /// <param name="box">What 100 % is.</param>
    public Matrix3x2F64 GetTransform(SizeF64 box)
    {
        for (var search = new Search(this, "transform"); search.TryGetNext(out var style, out var text);)
        {
            if (search.IsAttribute ? SvgText.TryParseTransform(text, out var matrix) : SvgText.TryParseTransform(text, style, box, out matrix))
            {
                return matrix;
            }
        }
        return Matrix3x2F64.Identity;
    }

    /// <summary>Gets the path that the property <c>d</c> has, or <c>null</c> if it says nothing that is valid.</summary>
    public string? GetPath() => Get<string?>("d", null, static (string text, SvgStyle _, out string? path) =>
    {
        var rest = text.AsSpan();
        path = "";
        if (text == "none")
        {
            return true;
        }
        if (!SvgText.TryReadFunction(ref rest, out var name, out var value) || !name.Equals("path", StringComparison.OrdinalIgnoreCase) || !rest.IsEmpty)
        {
            return false;
        }
        value = value.Trim(SvgText.Spaces);
        path = value is ['"' or '\'', _, ..] && value[^1] == value[0] ? value[1..^1].ToString() : null;
        return path is not null;
    });

    /// <summary>Gets a property as it is written, or <c>none</c>.</summary>
    public string GetText(string name)
    {
        for (var search = new Search(this, name); search.TryGetNext(out _, out var text);)
        {
            if (text != "")
            {
                return text;
            }
        }
        return "none";
    }

    /// <summary>Puts the values of the variables into an attribute that is no property, or gives <c>null</c> if one of them has none.</summary>
    public string? ReplaceVariables(string text) => SvgVariables.IsIn(text) ? SvgVariables.Replace(text, this, null) : text;

    /// <summary>Gets a variable as it is written, or <c>null</c> if it has no value.</summary>
    /// <param name="name">The name, with its <c>--</c>.</param>
    /// <param name="open">The variables whose values are being read.</param>
    public string? FindVariable(string name, SvgVariables.Open? open) => new Search(this, name, open).TryGetNext(out _, out var text) ? text : null;

    /// <summary>Counts work, as the context does.</summary>
    public void Spend(long steps) => _context.Spend(steps);

    /// <summary>What an element says about a property.</summary>
    /// <param name="Text">The value.</param>
    /// <param name="Weaker">What counts if the value is not valid, as for a browser that does not know it: what the element says elsewhere.</param>
    public sealed record Declared(string Text, Declared? Weaker)
    {
        /// <summary>Gets whether it is an attribute, and not a style.</summary>
        public bool IsAttribute { get; init; }
    }

    /// <summary>Goes through the values that a property can have, until one of them is valid: those of the element, and then those that it inherits.</summary>
    private struct Search(SvgStyle start, string name, SvgVariables.Open? open = null)
    {
        private readonly bool _isVariable = IsVariable(name);
        private readonly bool _isInherited = IsVariable(name) || s_inherited.Contains(name);
        private SvgStyle? _style;
        private Declared? _value;
        private bool _isReplaced;

        /// <summary>Gets whether the last value is the one of an attribute.</summary>
        public readonly bool IsAttribute => _value is { IsAttribute: true };

        public bool TryGetNext([NotNullWhen(true)] out SvgStyle? style, out string text)
        {
            var context = start._context;
            if (_value is not null)
            {
                context.Spend(16); // It was not valid, and there can be very many
                _value = _value.Weaker;
            }
            var goesUp = _isInherited;
            var levels = 0;
            while (true)
            {
                if (_value is null)
                {
                    if (_style is not null && !goesUp)
                    {
                        break;
                    }
                    _style = _style is null ? start : _style.Parent;
                    if (_style is null)
                    {
                        break;
                    }
                    levels++;
                    goesUp = _isInherited;
                    _isReplaced = false;
                    _value = _style._values.GetValueOrDefault(name);
                    continue;
                }
                if (_value.Text == "initial" || (_value.Text is "unset" or "revert" or "revert-layer" && !_isInherited))
                {
                    break;
                }
                if (_value.Text is "inherit" or "unset" or "revert" or "revert-layer")
                {
                    (_value, goesUp) = (null, true);
                    continue;
                }
                context.Spend(1 + levels + (_value.Text.Length > 64 ? _value.Text.Length : 0));
                if (!_isReplaced && SvgVariables.IsIn(_value.Text))
                {
                    // A browser only knows now whether the value is valid. If it is not, nothing that is weaker counts, and the property is as `unset`
                    var replaced = SvgVariables.Replace(_value.Text, _style!, _isVariable ? new(_style!, name, open) : null);
                    if (replaced is null && _isVariable)
                    {
                        break;
                    }
                    _value = replaced is null ? null : new(_isVariable ? replaced : SvgText.GetValue(replaced), null);
                    _isReplaced = true;
                    continue;
                }
                (style, text) = (_style!, _value.Text);
                return true;
            }
            context.Spend(levels);
            (_value, style, text) = (null, null, "");
            return false;
        }
    }
}
