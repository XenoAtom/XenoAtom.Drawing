using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>
/// The fonts of the pages. They are files beside the program, so that all pages look the same on each computer. They are small parts of free
/// fonts, whose license is in Fonts/OFL.txt.
/// </summary>
internal static class Fonts
{
    public static FontFace Sans { get; } = Load("NotoSans.ttf");

    public static FontFace Mono { get; } = Load("NotoSansMono.ttf");

    public static FontFace Emoji { get; } = Load("NotoColorEmoji-COLRv1.ttf");

    public static FontFace EmojiBitmaps { get; } = Load("NotoColorEmoji-CBDT.ttf");

    /// <summary>Gets what a text takes for the characters that its own font does not have.</summary>
    public static FontCollection Fallback { get; } = FontCollection.FromFaces(
        Sans, Emoji, Load("NotoNaskhArabic.ttf"), Load("NotoSansHebrew.ttf"), Load("NotoSansDevanagari.ttf"), Load("NotoSansJP.ttf"));

    /// <summary>Gets the font of the pages with a size and a weight from 100 to 900.</summary>
    public static Font GetSans(double size, double weight = 400) => new(Sans, size, new FontOptions { Variations = [new("wght", weight)] });

    private static FontFace Load(string name) => FontFace.Load(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
}
