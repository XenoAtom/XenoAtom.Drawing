using XenoAtom.Drawing;

namespace Gallery;

/// <summary>The colors that the pages share, so that all pictures look like one family.</summary>
internal static class Palette
{
    /// <summary>The ground of a page that explains something.</summary>
    public static Color Paper { get; } = Color.Parse("#f4f5fb");

    /// <summary>Text, and its weaker form.</summary>
    public static Color Ink { get; } = Color.Parse("#1a2145");
    public static Color Muted { get; } = Color.Parse("#5f6888");

    /// <summary>Borders and lines that separate.</summary>
    public static Color Line { get; } = Color.Parse("#e1e4f0");

    /// <summary>The ground of a dark page.</summary>
    public static Color Night { get; } = Color.Parse("#0d1230");

    public static Color Indigo { get; } = Color.Parse("#5b5fef");
    public static Color Sky { get; } = Color.Parse("#35a7ff");
    public static Color Teal { get; } = Color.Parse("#12b5b0");
    public static Color Amber { get; } = Color.Parse("#ffb02e");
    public static Color Coral { get; } = Color.Parse("#ff6b5e");
    public static Color Pink { get; } = Color.Parse("#ec4f9a");

    // sRGB has this chroma at every hue. A larger one is cut at some of them, and a gradient gets a kink there
    private static readonly GradientStop[] s_hues = [.. from i in Enumerable.Range(0, 25) select new GradientStop(i / 24.0, Color.FromOklch(0.75, 0.125, i * 15))];

    /// <summary>All hues, equally bright. The last one is the first one again, so that a gradient around a point has no edge.</summary>
    public static ReadOnlySpan<GradientStop> Hues => s_hues;
}
