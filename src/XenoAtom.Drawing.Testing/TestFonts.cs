namespace XenoAtom.Drawing.Testing;

/// <summary>
/// The fonts of the tests, small parts of free fonts. <c>eng/fonts/readme.md</c> says what is in each one.
/// </summary>
public static class TestFonts
{
    public const string NotoSans = "NotoSans.ttf";
    public const string Mono = "NotoSansMono.ttf";
    public const string Inter = "Inter.ttf";
    public const string Arabic = "NotoNaskhArabic.ttf";
    public const string Hebrew = "NotoSansHebrew.ttf";
    public const string Devanagari = "NotoSansDevanagari.ttf";
    public const string Thai = "NotoSansThai.ttf";
    public const string Japanese = "NotoSansJP.ttf";
    public const string EmojiLayers = "NotoColorEmoji-COLRv1.ttf";
    public const string EmojiBitmaps = "NotoColorEmoji-CBDT.ttf";

    public static IReadOnlyList<string> All { get; } =
        [NotoSans, Mono, Inter, Arabic, Hebrew, Devanagari, Thai, Japanese, EmojiLayers, EmojiBitmaps];

    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "Fonts");

    public static string GetPath(string name) => Path.Combine(Folder, name);
}
