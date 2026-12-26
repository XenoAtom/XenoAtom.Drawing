using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>
/// The fonts of the pages. They are files beside the program, so that all pages look the same on each computer. They are small parts of free
/// fonts, whose licenses are in Fonts/OFL.txt and Fonts/license.txt.
/// </summary>
internal static class Fonts
{
    /// <summary>The font for titles.</summary>
    public static FontFace Display { get; } = Load("Outfit.ttf");

    /// <summary>The font for all other text.</summary>
    public static FontFace Sans { get; } = Load("NotoSans.ttf");

    public static FontFace Mono { get; } = Load("NotoSansMono.ttf");

    /// <summary>A serif with axes for its weight (wght), its softness (SOFT) and the size it is made for (opsz).</summary>
    public static FontFace Serif { get; } = Load("Fraunces.ttf");

    public static FontFace SerifItalic { get; } = Load("Fraunces-Italic.ttf");

    /// <summary>A font with an axis for the size it is made for (opsz), and with features for digits, arrows and capitals.</summary>
    public static FontFace Inter { get; } = Load("Inter.ttf");

    /// <summary>A font with an axis for how much its letters lean (slnt).</summary>
    public static FontFace Casual { get; } = Load("Recursive.ttf");

    public static FontFace Emoji { get; } = Load("NotoColorEmoji-COLRv1.ttf");

    public static FontFace EmojiBitmaps { get; } = Load("NotoColorEmoji-CBDT.ttf");

    /// <summary>Gets what a text takes for the characters that its own font does not have.</summary>
    public static FontCollection Fallback { get; } = FontCollection.FromFaces(
        Sans, Emoji, Load("Emoji.ttf"), Load("NotoSansGreekCyrillic.ttf"), Load("NotoNaskhArabic.ttf"), Load("NotoSansHebrew.ttf"),
        Load("NotoSansDevanagari.ttf"), Load("NotoSansThai.ttf"), Load("NotoSansJP.ttf"), Load("Greeting-Armenian.ttf"), Load("Greeting-Bengali.ttf"),
        Load("Greeting-Chinese.ttf"), Load("Greeting-Ethiopic.ttf"), Load("Greeting-Georgian.ttf"), Load("Greeting-Japanese.ttf"), Load("Greeting-Korean.ttf"),
        Load("Greeting-Tamil.ttf"));

    /// <summary>Gets the font of the titles with a size and a weight from 100 to 900.</summary>
    public static Font GetDisplay(double size, double weight = 600) => new(Display, size, new FontOptions { Variations = [new FontVariation("wght", weight)] });

    /// <summary>Gets the font of the text with a size and a weight from 100 to 900.</summary>
    public static Font GetSans(double size, double weight = 400) => new(Sans, size, new FontOptions { Variations = [new FontVariation("wght", weight)] });

    /// <summary>Gets the font of code.</summary>
    public static Font GetMono(double size) => new(Mono, size);

    private static FontFace Load(string name) => FontFace.Load(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
}
