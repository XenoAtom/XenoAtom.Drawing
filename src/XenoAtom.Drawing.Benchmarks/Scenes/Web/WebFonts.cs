using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>The fonts of the pages: four families, as many pages have them, and the ones that the system has for other scripts and for emoji.</summary>
internal static class WebFonts
{
    private static readonly SceneFont s_numbers = new("Inter.ttf");

    /// <summary>Gets the fonts for characters that the family of a text does not have.</summary>
    public static FontCollection Fallback { get; } = FontCollection.FromFaces(new SceneFont("NotoColorEmoji-COLRv1.ttf").Face, new SceneFont("NotoNaskhArabic.ttf").Face, new SceneFont("NotoSansHebrew.ttf").Face,
        new SceneFont("NotoSansDevanagari.ttf").Face, new SceneFont("NotoSansThai.ttf").Face, new SceneFont("NotoSansJP.ttf").Face);

    /// <summary>Creates a font. An engine keeps the ones that it has made, and so do the styles of a page.</summary>
    public static Font Create(WebFamily family, double size, double weight) => family switch
    {
        WebFamily.Mono => new(SceneText.Mono.Face, size),
        WebFamily.Numbers => new(s_numbers.Face, size, new() { Variations = [new("wght", weight)], Features = [new("tnum")] }),
        WebFamily.Condensed => new(SceneText.Regular.Face, size, new() { Variations = [new("wght", weight), new("wdth", 75)] }),
        _ => new(SceneText.Regular.Face, size, new() { Variations = [new("wght", weight)] }),
    };
}

/// <summary>A family of fonts on the pages.</summary>
internal enum WebFamily
{
    /// <summary>For nearly all text.</summary>
    Text,

    /// <summary>The same family, but narrow, for titles.</summary>
    Condensed,

    /// <summary>For numbers in tables. It has no other characters than digits, signs and small letters.</summary>
    Numbers,

    /// <summary>For code.</summary>
    Mono,
}

/// <summary>How a text looks, and the same for its strong parts, links and code. It is made once for each kind of text.</summary>
/// <param name="size">The size in CSS pixels.</param>
/// <param name="color">The color.</param>
internal sealed class WebStyle(double size, ColorRgba8 color)
{
    private TextStyle? _normal;
    private TextStyle? _strong;
    private TextStyle? _link;
    private TextStyle? _code;

    public double Size => size;
    public ColorRgba8 Color => color;
    public WebFamily Family { get; init; }
    public double Weight { get; init; } = 400;
    public ColorRgba8 LinkColor { get; init; } = new(9, 88, 190);

    /// <summary>Gets the distance between two lines, in sizes of the font.</summary>
    public double LineHeight { get; init; } = 1.4;

    public TextDecorations Decorations { get; init; }

    /// <summary>Gets the space that is added after each character, in CSS pixels.</summary>
    public double LetterSpacing { get; init; }

    public TextStyle Normal => _normal ??= new(WebFonts.Create(Family, size, Weight), color) { Decorations = Decorations, LetterSpacing = LetterSpacing };
    public TextStyle Strong => _strong ??= new(WebFonts.Create(Family, size, 700), color);
    public TextStyle Link => _link ??= new(WebFonts.Create(Family, size, Weight), LinkColor) { Decorations = TextDecorations.Underline };
    public TextStyle Code => _code ??= new(WebFonts.Create(WebFamily.Mono, size * 0.88, 400), new ColorRgba8(150, 40, 90));
}
