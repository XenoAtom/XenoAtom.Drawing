namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>The properties of an element, with the ones that it inherits.</summary>
/// <param name="parent">The style of the element around it, or of the one that uses it.</param>
/// <param name="values">What the element says itself.</param>
internal sealed class SvgStyle(SvgStyle? parent, IReadOnlyDictionary<string, string> values)
{
    private static readonly HashSet<string> s_inherited =
    [
        "clip-rule", "color", "color-interpolation", "color-interpolation-filters", "fill", "fill-opacity", "fill-rule", "font-size", "image-rendering", "paint-order", "shape-rendering", "stroke",
        "stroke-dasharray", "stroke-dashoffset", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "stroke-width", "visibility",
    ];

    /// <summary>Properties that are not inherited, and can be attributes.</summary>
    private static readonly HashSet<string> s_other =
    [
        "clip-path", "display", "filter", "flood-color", "flood-opacity", "mask", "mask-type", "opacity", "overflow", "stop-color", "stop-opacity", "transform", "transform-origin", "vector-effect",
    ];

    /// <summary>Properties that only a style sheet can set.</summary>
    private static readonly HashSet<string> s_onlyStyle = ["background-color", "isolation", "mix-blend-mode"];

    private double? _fontSize;

    /// <summary>Gets the color that <c>currentColor</c> means. In the property <c>color</c> itself, it means the one of the parent.</summary>
    public Color CurrentColor => Get("color", Colors.Black, (string text, SvgStyle style, out Color color) => SvgText.TryParseColor(text, style.Parent ?? s_initial, out color));

    public double FontSize => _fontSize ??= Get("font-size", 16.0, (string text, SvgStyle style, out double size) =>
    {
        var parentSize = style.Parent?.FontSize ?? 16;
        return SvgText.TryParseLength(text, parentSize, parentSize, out size) && size >= 0;
    });

    private static readonly SvgStyle s_initial = new(null, new Dictionary<string, string>());

    private SvgStyle? Parent { get; } = parent;

    /// <summary>Gets whether an attribute is a property too.</summary>
    public static bool IsAttribute(string name) => s_inherited.Contains(name) || s_other.Contains(name);

    /// <summary>Gets whether the reader understands a property of a style sheet.</summary>
    public static bool IsKnown(string name) => IsAttribute(name) || s_onlyStyle.Contains(name);

    /// <summary>Gets a property: what the element says, if it is valid, or else what it inherits, or the initial value.</summary>
    public T Get<T>(string name, T initial, SvgParser<T> parser)
    {
        for (var style = this; style is not null; style = style.Parent)
        {
            if (style.TryGetOwn(name, out var text) && parser(text, style, out var value))
            {
                return value;
            }
            if (!s_inherited.Contains(name) && !(style.TryGetOwn(name, out text) && text == "inherit"))
            {
                break;
            }
        }
        return initial;
    }

    /// <summary>Gets a property that is one of several words. The first one is the initial value.</summary>
    public string GetWord(string name, params ReadOnlySpan<string> words)
    {
        var known = words.ToArray();
        return Get(name, known[0], (string text, SvgStyle _, out string word) =>
        {
            word = text;
            return known.Contains(text);
        });
    }

    /// <summary>Gets a property as it is written, or <c>none</c>.</summary>
    public string GetText(string name) => Get(name, "none", (string text, SvgStyle _, out string value) => (value = text) != "");

    private bool TryGetOwn(string name, out string text)
    {
        var hasValue = values.TryGetValue(name, out var value);
        text = value?.Trim() ?? "";
        return hasValue;
    }
}
