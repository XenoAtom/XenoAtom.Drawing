// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>
/// The families that macOS, Windows and Linux have for a purpose or a script, the best one first. All systems share the lists: a family that
/// is not installed is skipped.
/// </summary>
internal static class KnownFamilies
{
    private static readonly string[] s_userInterface =
        ["System Font", "Segoe UI", "Adwaita Sans", "Cantarell", "Ubuntu Sans", "Ubuntu", "Noto Sans", "DejaVu Sans", "Liberation Sans"];

    private static readonly string[] s_sansSerif = ["Helvetica", "Arial", "Noto Sans", "DejaVu Sans", "Liberation Sans"];
    private static readonly string[] s_serif = ["Times", "Times New Roman", "Noto Serif", "DejaVu Serif", "Liberation Serif"];

    private static readonly string[] s_monospace =
        ["Menlo", "Consolas", "Adwaita Mono", "Ubuntu Sans Mono", "Ubuntu Mono", "Noto Sans Mono", "DejaVu Sans Mono", "Liberation Mono", "Courier New"];

    private static readonly string[] s_emoji = ["Apple Color Emoji", "Segoe UI Emoji", "Noto Color Emoji", "Twemoji"];

    private static readonly string[] s_symbols =
        ["Apple Symbols", "Segoe UI Symbol", "Noto Sans Symbols", "Noto Sans Symbols 2", "Noto Sans Math", "STIX Two Math", "Cambria Math", "DejaVu Sans"];

    private static readonly string[] s_simplifiedChinese =
        ["PingFang SC", "Hiragino Sans GB", "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Micro Hei"];

    private static readonly string[] s_traditionalChinese =
        ["PingFang TC", "Heiti TC", "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans CJK TC", "Noto Sans TC", "Source Han Sans TC"];

    private static readonly string[] s_hongKongChinese =
        ["PingFang HK", "Heiti TC", "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans CJK HK", "Noto Sans HK", "Noto Sans CJK TC", "Noto Sans TC"];

    private static readonly string[] s_japanese =
        ["Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "Noto Sans JP", "Source Han Sans JP", "IPAGothic"];

    private static readonly string[] s_korean =
        ["Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR", "Source Han Sans KR", "NanumGothic"];

    private static readonly string[] s_arabic = [".SF Arabic", "Geeza Pro", "Segoe UI", "Noto Sans Arabic", "Noto Naskh Arabic", "DejaVu Sans"];
    private static readonly string[] s_hebrew = [".SF Hebrew", "Arial Hebrew", "Segoe UI", "Noto Sans Hebrew", "DejaVu Sans"];
    private static readonly string[] s_armenian = [".SF Armenian", "Mshtakan", "Segoe UI", "Noto Sans Armenian", "DejaVu Sans"];
    private static readonly string[] s_georgian = [".SF Georgian", "Segoe UI", "Noto Sans Georgian", "DejaVu Sans"];
    private static readonly string[] s_devanagari = ["Kohinoor Devanagari", "Nirmala UI", "Nirmala Text", "Noto Sans Devanagari", "Lohit Devanagari"];
    private static readonly string[] s_bengali = ["Kohinoor Bangla", "Nirmala UI", "Nirmala Text", "Noto Sans Bengali", "Lohit Bengali"];
    private static readonly string[] s_gujarati = ["Kohinoor Gujarati", "Nirmala UI", "Nirmala Text", "Noto Sans Gujarati", "Lohit Gujarati"];
    private static readonly string[] s_gurmukhi = ["Mukta Mahee", "Gurmukhi MN", "Nirmala UI", "Nirmala Text", "Noto Sans Gurmukhi", "Lohit Gurmukhi"];
    private static readonly string[] s_kannada = ["Noto Sans Kannada", "Kannada Sangam MN", "Nirmala UI", "Nirmala Text", "Lohit Kannada"];
    private static readonly string[] s_malayalam = ["Malayalam Sangam MN", "Nirmala UI", "Nirmala Text", "Noto Sans Malayalam", "Lohit Malayalam"];
    private static readonly string[] s_oriya = ["Noto Sans Oriya", "Oriya Sangam MN", "Nirmala UI", "Nirmala Text", "Lohit Odia"];
    private static readonly string[] s_sinhala = ["Sinhala Sangam MN", "Nirmala UI", "Nirmala Text", "Noto Sans Sinhala"];
    private static readonly string[] s_tamil = ["Tamil Sangam MN", "Nirmala UI", "Nirmala Text", "Noto Sans Tamil", "Lohit Tamil"];
    private static readonly string[] s_telugu = ["Kohinoor Telugu", "Nirmala UI", "Nirmala Text", "Noto Sans Telugu", "Lohit Telugu"];
    private static readonly string[] s_thai = ["Thonburi", "Leelawadee UI", "Noto Sans Thai", "Noto Sans Thai Looped"];
    private static readonly string[] s_lao = ["Lao Sangam MN", "Leelawadee UI", "Noto Sans Lao", "Noto Sans Lao Looped"];
    private static readonly string[] s_khmer = ["Khmer Sangam MN", "Leelawadee UI", "Noto Sans Khmer"];
    private static readonly string[] s_myanmar = ["Noto Sans Myanmar", "Myanmar Sangam MN", "Myanmar Text"];
    private static readonly string[] s_tibetan = ["Kailasa", "Microsoft Himalaya", "Noto Serif Tibetan"];
    private static readonly string[] s_ethiopic = ["Kefa III", "Kefa", "Ebrima", "Noto Sans Ethiopic"];
    private static readonly string[] s_braille = ["Apple Braille", "Segoe UI Symbol", "Noto Sans Symbols 2", "DejaVu Sans"];
    private static readonly string[] s_nko = ["Noto Sans NKo", "Ebrima"];

    /// <summary>The lists of the scripts that have none above, made when somebody needs them.</summary>
    private static readonly string[]?[] s_others = new string[]?[Enum.GetValues<UnicodeScript>().Length];

    /// <summary>Gets the families for text of the user interface, which are also the first ones for Latin, Greek and Cyrillic.</summary>
    public static ReadOnlySpan<string> UserInterface => s_userInterface;

    public static ReadOnlySpan<string> Emoji => s_emoji;

    /// <summary>Gets the families for a name of CSS that means a kind of font, such as <c>monospace</c>.</summary>
    /// <returns>The families. It is empty for any other name.</returns>
    public static ReadOnlySpan<string> GetGeneric(string name) => name.ToLowerInvariant() switch
    {
        "system-ui" => s_userInterface,
        "sans-serif" => s_sansSerif,
        "serif" => s_serif,
        "monospace" => s_monospace,
        "emoji" => s_emoji,
        _ => [],
    };

    /// <summary>Gets the families for a script. The letters of Chinese, Japanese and Korean have the same numbers and another look in each language.</summary>
    /// <returns>The families. It is always the same array for the same ones, so it can be a key.</returns>
    public static string[] GetScript(UnicodeScript script, string? language) => script switch
    {
        UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown => s_symbols,
        UnicodeScript.Latin or UnicodeScript.Greek or UnicodeScript.Cyrillic => [],
        UnicodeScript.Han => GetHan(language),
        UnicodeScript.Hiragana or UnicodeScript.Katakana => s_japanese,
        UnicodeScript.Bopomofo => s_traditionalChinese,
        UnicodeScript.Hangul => s_korean,
        UnicodeScript.Arabic => s_arabic,
        UnicodeScript.Hebrew => s_hebrew,
        UnicodeScript.Armenian => s_armenian,
        UnicodeScript.Georgian => s_georgian,
        UnicodeScript.Devanagari => s_devanagari,
        UnicodeScript.Bengali => s_bengali,
        UnicodeScript.Gujarati => s_gujarati,
        UnicodeScript.Gurmukhi => s_gurmukhi,
        UnicodeScript.Kannada => s_kannada,
        UnicodeScript.Malayalam => s_malayalam,
        UnicodeScript.Oriya => s_oriya,
        UnicodeScript.Sinhala => s_sinhala,
        UnicodeScript.Tamil => s_tamil,
        UnicodeScript.Telugu => s_telugu,
        UnicodeScript.Thai => s_thai,
        UnicodeScript.Lao => s_lao,
        UnicodeScript.Khmer => s_khmer,
        UnicodeScript.Myanmar => s_myanmar,
        UnicodeScript.Tibetan => s_tibetan,
        UnicodeScript.Ethiopic => s_ethiopic,
        UnicodeScript.Nko => s_nko,
        UnicodeScript.Braille => s_braille,
        _ => Volatile.Read(ref s_others[(int)script]) ?? AddNotoFamilies(script),
    };

    private static string[] AddNotoFamilies(UnicodeScript script)
    {
        var families = GetNotoFamilies(script.ToString());
        return Interlocked.CompareExchange(ref s_others[(int)script], families, null) ?? families;
    }

    /// <summary>Gets the names of the fonts of Google for a script, such as <c>Noto Sans Old Italic</c> and <c>Noto Sans PhagsPa</c>.</summary>
    private static string[] GetNotoFamilies(string script)
    {
        var words = new StringBuilder("Noto Sans");
        foreach (var letter in script)
        {
            words.Append(char.IsAsciiLetterUpper(letter) ? " " : "").Append(letter);
        }
        return [words.ToString(), $"Noto Sans {script}"];
    }

    private static string[] GetHan(string? language)
    {
        if (IsLanguage(language, "ja"))
        {
            return s_japanese;
        }
        if (IsLanguage(language, "ko"))
        {
            return s_korean;
        }
        if (HasPart(language, "Hans"))
        {
            return s_simplifiedChinese; // Also in a region that usually has the traditional letters.
        }
        if (HasPart(language, "HK") || HasPart(language, "MO") || IsLanguage(language, "yue"))
        {
            return s_hongKongChinese;
        }
        return HasPart(language, "Hant") || HasPart(language, "TW") ? s_traditionalChinese : s_simplifiedChinese;
    }

    private static bool IsLanguage(ReadOnlySpan<char> tag, string language) =>
        tag.StartsWith(language, StringComparison.OrdinalIgnoreCase) && (tag.Length == language.Length || tag[language.Length] == '-');

    /// <summary>Tests whether a tag of BCP 47 has a part after its language, such as <c>TW</c> in <c>zh-TW</c>.</summary>
    private static bool HasPart(ReadOnlySpan<char> tag, string part)
    {
        foreach (var range in tag.Split('-'))
        {
            if (tag[range].Length == 1)
            {
                break; // An extension or private use: what follows is not a script or a region.
            }
            if (range.Start.Value > 0 && tag[range].Equals(part, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
