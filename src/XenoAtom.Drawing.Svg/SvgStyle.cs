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
internal sealed class SvgStyle(SvgContext context, SvgElement? element, SvgStyle? parent, IReadOnlyDictionary<string, string> values)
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
    private static readonly HashSet<string> s_onlyStyle = ["background-color", "isolation", "mix-blend-mode"];

    private static readonly string[] s_sizes = ["xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large"];

    /// <summary>What an element without any property says about them.</summary>
    public static IReadOnlyDictionary<string, string> NoValues { get; } = new Dictionary<string, string>();

    private double? _fontSize;
    private Color? _currentColor;

    public SvgElement? Element => element;

    public SvgStyle? Parent => parent;

    /// <summary>Gets the color that <c>currentColor</c> means. In the property <c>color</c> itself, it means the one of the parent.</summary>
    public Color CurrentColor => _currentColor ??= parent is null && values.Count == 0 ? context.CurrentColor
        : Get("color", context.CurrentColor, static (string text, SvgStyle style, out Color color) => SvgText.TryParseColor(text, style.GetParent(), out color));

    public double FontSize => _fontSize ??= Get("font-size", context.Options.MediumFontSize, static (string text, SvgStyle style, out double size) =>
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
        return size > 0 || SvgText.TryParseLength(text, around, around.FontSize, out size) && size >= 0;
    });

    private double MediumFontSize => context.Options.MediumFontSize;

    // The values around the root are those of a style with nothing in it
    private SvgStyle GetParent() => parent ?? (values.Count == 0 && element is null ? this : new(context, null, null, NoValues));

    /// <summary>Gets whether an attribute is a property too.</summary>
    public static bool IsAttribute(string name) => s_inherited.Contains(name) || s_other.Contains(name);

    /// <summary>Gets whether the reader understands a property of a style sheet.</summary>
    public static bool IsKnown(string name) => IsAttribute(name) || s_onlyStyle.Contains(name);

    /// <summary>Says that something of the element is not in the picture.</summary>
    public void Omit(string feature) => context.Omit(feature, element?.Line ?? 1);

    /// <summary>Gets whether the element says something about a property itself.</summary>
    public bool Has(string name) => values.ContainsKey(name);

    /// <summary>Gets a property: what the element says, if it is valid, or else what it inherits, or the initial value.</summary>
    public T Get<T>(string name, T initial, SvgParser<T> parser)
    {
        var isInherited = s_inherited.Contains(name);
        for (var style = this; TryFind(name, isInherited, ref style, out var text) && text != "initial"; style = style.Parent)
        {
            if (parser(text, style, out var value))
            {
                return value;
            }
            if (!isInherited && text != "inherit")
            {
                break;
            }
        }
        return initial;
    }

    /// <summary>Gets a property that is one of several words. The first one is the initial value.</summary>
    public string GetWord(string name, params ReadOnlySpan<string> words)
    {
        var isInherited = s_inherited.Contains(name);
        for (var style = this; TryFind(name, isInherited, ref style, out var text) && text != "initial"; style = style.Parent)
        {
            if (words.Contains(text))
            {
                return text;
            }
            if (!isInherited && text != "inherit")
            {
                break;
            }
        }
        return words[0];
    }

    /// <summary>Gets a property as it is written, or <c>none</c>.</summary>
    public string GetText(string name)
    {
        var isInherited = s_inherited.Contains(name);
        for (var style = this; TryFind(name, isInherited, ref style, out var text) && text != "initial"; style = style.Parent)
        {
            if (text is not ("" or "inherit"))
            {
                return text;
            }
            if (!isInherited && text == "")
            {
                break;
            }
        }
        return "none";
    }

    // Finds the next style that says something about a property.
    private bool TryFind(string name, bool isInherited, [NotNullWhen(true)] ref SvgStyle? style, out string text)
    {
        var levels = 0;
        for (; style is not null; style = style.Parent)
        {
            if (style.TryGetOwn(name) is { } own)
            {
                context.Spend(own.Length > 64 ? levels + own.Length : levels);
                text = own;
                return true;
            }
            if (!isInherited)
            {
                break;
            }
            levels++;
        }
        context.Spend(levels);
        text = "";
        return false;
    }

    private string? TryGetOwn(string name) => values.GetValueOrDefault(name);
}
