// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The named colors of CSS.</summary>
/// <remarks>
/// They are written here in linear light, so that each one is a constant for the JIT. <see cref="Color.Parse(string)"/> finds them by name.
/// </remarks>
public static class Colors
{
    /// <summary>Gets the color <c>#f0f8ff</c>.</summary>
    public static Color AliceBlue => Color.FromLinearF32(0.8713671f, 0.9386857f, 1f);

    /// <summary>Gets the color <c>#faebd7</c>.</summary>
    public static Color AntiqueWhite => Color.FromLinearF32(0.9559733f, 0.8307699f, 0.6795425f);

    /// <summary>Gets the color <c>#00ffff</c>.</summary>
    public static Color Aqua => Color.FromLinearF32(0f, 1f, 1f);

    /// <summary>Gets the color <c>#7fffd4</c>.</summary>
    public static Color Aquamarine => Color.FromLinearF32(0.21223076f, 1f, 0.65837485f);

    /// <summary>Gets the color <c>#f0ffff</c>.</summary>
    public static Color Azure => Color.FromLinearF32(0.8713671f, 1f, 1f);

    /// <summary>Gets the color <c>#f5f5dc</c>.</summary>
    public static Color Beige => Color.FromLinearF32(0.91309863f, 0.91309863f, 0.7156935f);

    /// <summary>Gets the color <c>#ffe4c4</c>.</summary>
    public static Color Bisque => Color.FromLinearF32(1f, 0.7758222f, 0.55201143f);

    /// <summary>Gets the color <c>#000000</c>.</summary>
    public static Color Black => Color.FromLinearF32(0f, 0f, 0f);

    /// <summary>Gets the color <c>#ffebcd</c>.</summary>
    public static Color BlanchedAlmond => Color.FromLinearF32(1f, 0.8307699f, 0.61049557f);

    /// <summary>Gets the color <c>#0000ff</c>.</summary>
    public static Color Blue => Color.FromLinearF32(0f, 0f, 1f);

    /// <summary>Gets the color <c>#8a2be2</c>.</summary>
    public static Color BlueViolet => Color.FromLinearF32(0.2541521f, 0.024157632f, 0.7605245f);

    /// <summary>Gets the color <c>#a52a2a</c>.</summary>
    public static Color Brown => Color.FromLinearF32(0.37626213f, 0.023153367f, 0.023153367f);

    /// <summary>Gets the color <c>#deb887</c>.</summary>
    public static Color BurlyWood => Color.FromLinearF32(0.73046076f, 0.47932017f, 0.24228112f);

    /// <summary>Gets the color <c>#5f9ea0</c>.</summary>
    public static Color CadetBlue => Color.FromLinearF32(0.114435375f, 0.34191442f, 0.3515326f);

    /// <summary>Gets the color <c>#7fff00</c>.</summary>
    public static Color Chartreuse => Color.FromLinearF32(0.21223076f, 1f, 0f);

    /// <summary>Gets the color <c>#d2691e</c>.</summary>
    public static Color Chocolate => Color.FromLinearF32(0.6444797f, 0.14126329f, 0.0129830325f);

    /// <summary>Gets the color <c>#ff7f50</c>.</summary>
    public static Color Coral => Color.FromLinearF32(1f, 0.21223076f, 0.08021982f);

    /// <summary>Gets the color <c>#6495ed</c>.</summary>
    public static Color CornflowerBlue => Color.FromLinearF32(0.12743768f, 0.30054379f, 0.8468732f);

    /// <summary>Gets the color <c>#fff8dc</c>.</summary>
    public static Color Cornsilk => Color.FromLinearF32(1f, 0.9386857f, 0.7156935f);

    /// <summary>Gets the color <c>#dc143c</c>.</summary>
    public static Color Crimson => Color.FromLinearF32(0.7156935f, 0.00699541f, 0.045186203f);

    /// <summary>Gets the color <c>#00ffff</c>.</summary>
    public static Color Cyan => Color.FromLinearF32(0f, 1f, 1f);

    /// <summary>Gets the color <c>#00008b</c>.</summary>
    public static Color DarkBlue => Color.FromLinearF32(0f, 0f, 0.25818285f);

    /// <summary>Gets the color <c>#008b8b</c>.</summary>
    public static Color DarkCyan => Color.FromLinearF32(0f, 0.25818285f, 0.25818285f);

    /// <summary>Gets the color <c>#b8860b</c>.</summary>
    public static Color DarkGoldenrod => Color.FromLinearF32(0.47932017f, 0.23839757f, 0.0033465358f);

    /// <summary>Gets the color <c>#a9a9a9</c>.</summary>
    public static Color DarkGray => Color.FromLinearF32(0.39675522f, 0.39675522f, 0.39675522f);

    /// <summary>Gets the color <c>#006400</c>.</summary>
    public static Color DarkGreen => Color.FromLinearF32(0f, 0.12743768f, 0f);

    /// <summary>Gets the color <c>#bdb76b</c>.</summary>
    public static Color DarkKhaki => Color.FromLinearF32(0.50888133f, 0.47353148f, 0.14702727f);

    /// <summary>Gets the color <c>#8b008b</c>.</summary>
    public static Color DarkMagenta => Color.FromLinearF32(0.25818285f, 0f, 0.25818285f);

    /// <summary>Gets the color <c>#556b2f</c>.</summary>
    public static Color DarkOliveGreen => Color.FromLinearF32(0.09084171f, 0.14702727f, 0.02842604f);

    /// <summary>Gets the color <c>#ff8c00</c>.</summary>
    public static Color DarkOrange => Color.FromLinearF32(1f, 0.26225066f, 0f);

    /// <summary>Gets the color <c>#9932cc</c>.</summary>
    public static Color DarkOrchid => Color.FromLinearF32(0.31854677f, 0.031896032f, 0.60382736f);

    /// <summary>Gets the color <c>#8b0000</c>.</summary>
    public static Color DarkRed => Color.FromLinearF32(0.25818285f, 0f, 0f);

    /// <summary>Gets the color <c>#e9967a</c>.</summary>
    public static Color DarkSalmon => Color.FromLinearF32(0.8148466f, 0.3049873f, 0.19461784f);

    /// <summary>Gets the color <c>#8fbc8f</c>.</summary>
    public static Color DarkSeaGreen => Color.FromLinearF32(0.2746773f, 0.5028865f, 0.2746773f);

    /// <summary>Gets the color <c>#483d8b</c>.</summary>
    public static Color DarkSlateBlue => Color.FromLinearF32(0.064803265f, 0.046665087f, 0.25818285f);

    /// <summary>Gets the color <c>#2f4f4f</c>.</summary>
    public static Color DarkSlateGray => Color.FromLinearF32(0.02842604f, 0.07818742f, 0.07818742f);

    /// <summary>Gets the color <c>#00ced1</c>.</summary>
    public static Color DarkTurquoise => Color.FromLinearF32(0f, 0.6172066f, 0.63759685f);

    /// <summary>Gets the color <c>#9400d3</c>.</summary>
    public static Color DarkViolet => Color.FromLinearF32(0.29613826f, 0f, 0.65140563f);

    /// <summary>Gets the color <c>#ff1493</c>.</summary>
    public static Color DeepPink => Color.FromLinearF32(1f, 0.00699541f, 0.29177064f);

    /// <summary>Gets the color <c>#00bfff</c>.</summary>
    public static Color DeepSkyBlue => Color.FromLinearF32(0f, 0.52099556f, 1f);

    /// <summary>Gets the color <c>#696969</c>.</summary>
    public static Color DimGray => Color.FromLinearF32(0.14126329f, 0.14126329f, 0.14126329f);

    /// <summary>Gets the color <c>#1e90ff</c>.</summary>
    public static Color DodgerBlue => Color.FromLinearF32(0.0129830325f, 0.27889428f, 1f);

    /// <summary>Gets the color <c>#b22222</c>.</summary>
    public static Color Firebrick => Color.FromLinearF32(0.4452012f, 0.015996294f, 0.015996294f);

    /// <summary>Gets the color <c>#fffaf0</c>.</summary>
    public static Color FloralWhite => Color.FromLinearF32(1f, 0.9559733f, 0.8713671f);

    /// <summary>Gets the color <c>#228b22</c>.</summary>
    public static Color ForestGreen => Color.FromLinearF32(0.015996294f, 0.25818285f, 0.015996294f);

    /// <summary>Gets the color <c>#ff00ff</c>.</summary>
    public static Color Fuchsia => Color.FromLinearF32(1f, 0f, 1f);

    /// <summary>Gets the color <c>#dcdcdc</c>.</summary>
    public static Color Gainsboro => Color.FromLinearF32(0.7156935f, 0.7156935f, 0.7156935f);

    /// <summary>Gets the color <c>#f8f8ff</c>.</summary>
    public static Color GhostWhite => Color.FromLinearF32(0.9386857f, 0.9386857f, 1f);

    /// <summary>Gets the color <c>#ffd700</c>.</summary>
    public static Color Gold => Color.FromLinearF32(1f, 0.6795425f, 0f);

    /// <summary>Gets the color <c>#daa520</c>.</summary>
    public static Color Goldenrod => Color.FromLinearF32(0.7011019f, 0.37626213f, 0.014443844f);

    /// <summary>Gets the color <c>#808080</c>.</summary>
    public static Color Gray => Color.FromLinearF32(0.2158605f, 0.2158605f, 0.2158605f);

    /// <summary>Gets the color <c>#008000</c>.</summary>
    public static Color Green => Color.FromLinearF32(0f, 0.2158605f, 0f);

    /// <summary>Gets the color <c>#adff2f</c>.</summary>
    public static Color GreenYellow => Color.FromLinearF32(0.41788507f, 1f, 0.02842604f);

    /// <summary>Gets the color <c>#f0fff0</c>.</summary>
    public static Color Honeydew => Color.FromLinearF32(0.8713671f, 1f, 0.8713671f);

    /// <summary>Gets the color <c>#ff69b4</c>.</summary>
    public static Color HotPink => Color.FromLinearF32(1f, 0.14126329f, 0.45641103f);

    /// <summary>Gets the color <c>#cd5c5c</c>.</summary>
    public static Color IndianRed => Color.FromLinearF32(0.61049557f, 0.107023105f, 0.107023105f);

    /// <summary>Gets the color <c>#4b0082</c>.</summary>
    public static Color Indigo => Color.FromLinearF32(0.070360094f, 0f, 0.22322796f);

    /// <summary>Gets the color <c>#fffff0</c>.</summary>
    public static Color Ivory => Color.FromLinearF32(1f, 1f, 0.8713671f);

    /// <summary>Gets the color <c>#f0e68c</c>.</summary>
    public static Color Khaki => Color.FromLinearF32(0.8713671f, 0.7912979f, 0.26225066f);

    /// <summary>Gets the color <c>#e6e6fa</c>.</summary>
    public static Color Lavender => Color.FromLinearF32(0.7912979f, 0.7912979f, 0.9559733f);

    /// <summary>Gets the color <c>#fff0f5</c>.</summary>
    public static Color LavenderBlush => Color.FromLinearF32(1f, 0.8713671f, 0.91309863f);

    /// <summary>Gets the color <c>#7cfc00</c>.</summary>
    public static Color LawnGreen => Color.FromLinearF32(0.20155625f, 0.9734453f, 0f);

    /// <summary>Gets the color <c>#fffacd</c>.</summary>
    public static Color LemonChiffon => Color.FromLinearF32(1f, 0.9559733f, 0.61049557f);

    /// <summary>Gets the color <c>#add8e6</c>.</summary>
    public static Color LightBlue => Color.FromLinearF32(0.41788507f, 0.6866853f, 0.7912979f);

    /// <summary>Gets the color <c>#f08080</c>.</summary>
    public static Color LightCoral => Color.FromLinearF32(0.8713671f, 0.2158605f, 0.2158605f);

    /// <summary>Gets the color <c>#e0ffff</c>.</summary>
    public static Color LightCyan => Color.FromLinearF32(0.7454042f, 1f, 1f);

    /// <summary>Gets the color <c>#fafad2</c>.</summary>
    public static Color LightGoldenrodYellow => Color.FromLinearF32(0.9559733f, 0.9559733f, 0.6444797f);

    /// <summary>Gets the color <c>#d3d3d3</c>.</summary>
    public static Color LightGray => Color.FromLinearF32(0.65140563f, 0.65140563f, 0.65140563f);

    /// <summary>Gets the color <c>#90ee90</c>.</summary>
    public static Color LightGreen => Color.FromLinearF32(0.27889428f, 0.8549926f, 0.27889428f);

    /// <summary>Gets the color <c>#ffb6c1</c>.</summary>
    public static Color LightPink => Color.FromLinearF32(1f, 0.4677838f, 0.5332764f);

    /// <summary>Gets the color <c>#ffa07a</c>.</summary>
    public static Color LightSalmon => Color.FromLinearF32(1f, 0.3515326f, 0.19461784f);

    /// <summary>Gets the color <c>#20b2aa</c>.</summary>
    public static Color LightSeaGreen => Color.FromLinearF32(0.014443844f, 0.4452012f, 0.40197778f);

    /// <summary>Gets the color <c>#87cefa</c>.</summary>
    public static Color LightSkyBlue => Color.FromLinearF32(0.24228112f, 0.6172066f, 0.9559733f);

    /// <summary>Gets the color <c>#778899</c>.</summary>
    public static Color LightSlateGray => Color.FromLinearF32(0.18447499f, 0.24620132f, 0.31854677f);

    /// <summary>Gets the color <c>#b0c4de</c>.</summary>
    public static Color LightSteelBlue => Color.FromLinearF32(0.43415365f, 0.55201143f, 0.73046076f);

    /// <summary>Gets the color <c>#ffffe0</c>.</summary>
    public static Color LightYellow => Color.FromLinearF32(1f, 1f, 0.7454042f);

    /// <summary>Gets the color <c>#00ff00</c>.</summary>
    public static Color Lime => Color.FromLinearF32(0f, 1f, 0f);

    /// <summary>Gets the color <c>#32cd32</c>.</summary>
    public static Color LimeGreen => Color.FromLinearF32(0.031896032f, 0.61049557f, 0.031896032f);

    /// <summary>Gets the color <c>#faf0e6</c>.</summary>
    public static Color Linen => Color.FromLinearF32(0.9559733f, 0.8713671f, 0.7912979f);

    /// <summary>Gets the color <c>#ff00ff</c>.</summary>
    public static Color Magenta => Color.FromLinearF32(1f, 0f, 1f);

    /// <summary>Gets the color <c>#800000</c>.</summary>
    public static Color Maroon => Color.FromLinearF32(0.2158605f, 0f, 0f);

    /// <summary>Gets the color <c>#66cdaa</c>.</summary>
    public static Color MediumAquamarine => Color.FromLinearF32(0.13286832f, 0.61049557f, 0.40197778f);

    /// <summary>Gets the color <c>#0000cd</c>.</summary>
    public static Color MediumBlue => Color.FromLinearF32(0f, 0f, 0.61049557f);

    /// <summary>Gets the color <c>#ba55d3</c>.</summary>
    public static Color MediumOrchid => Color.FromLinearF32(0.49102086f, 0.09084171f, 0.65140563f);

    /// <summary>Gets the color <c>#9370db</c>.</summary>
    public static Color MediumPurple => Color.FromLinearF32(0.29177064f, 0.16202937f, 0.70837575f);

    /// <summary>Gets the color <c>#3cb371</c>.</summary>
    public static Color MediumSeaGreen => Color.FromLinearF32(0.045186203f, 0.4507858f, 0.1651322f);

    /// <summary>Gets the color <c>#7b68ee</c>.</summary>
    public static Color MediumSlateBlue => Color.FromLinearF32(0.19806932f, 0.13843161f, 0.8549926f);

    /// <summary>Gets the color <c>#00fa9a</c>.</summary>
    public static Color MediumSpringGreen => Color.FromLinearF32(0f, 0.9559733f, 0.3231432f);

    /// <summary>Gets the color <c>#48d1cc</c>.</summary>
    public static Color MediumTurquoise => Color.FromLinearF32(0.064803265f, 0.63759685f, 0.60382736f);

    /// <summary>Gets the color <c>#c71585</c>.</summary>
    public static Color MediumVioletRed => Color.FromLinearF32(0.57112485f, 0.007499032f, 0.23455058f);

    /// <summary>Gets the color <c>#191970</c>.</summary>
    public static Color MidnightBlue => Color.FromLinearF32(0.009721218f, 0.009721218f, 0.16202937f);

    /// <summary>Gets the color <c>#f5fffa</c>.</summary>
    public static Color MintCream => Color.FromLinearF32(0.91309863f, 1f, 0.9559733f);

    /// <summary>Gets the color <c>#ffe4e1</c>.</summary>
    public static Color MistyRose => Color.FromLinearF32(1f, 0.7758222f, 0.7529422f);

    /// <summary>Gets the color <c>#ffe4b5</c>.</summary>
    public static Color Moccasin => Color.FromLinearF32(1f, 0.7758222f, 0.462077f);

    /// <summary>Gets the color <c>#ffdead</c>.</summary>
    public static Color NavajoWhite => Color.FromLinearF32(1f, 0.73046076f, 0.41788507f);

    /// <summary>Gets the color <c>#000080</c>.</summary>
    public static Color Navy => Color.FromLinearF32(0f, 0f, 0.2158605f);

    /// <summary>Gets the color <c>#fdf5e6</c>.</summary>
    public static Color OldLace => Color.FromLinearF32(0.9822506f, 0.91309863f, 0.7912979f);

    /// <summary>Gets the color <c>#808000</c>.</summary>
    public static Color Olive => Color.FromLinearF32(0.2158605f, 0.2158605f, 0f);

    /// <summary>Gets the color <c>#6b8e23</c>.</summary>
    public static Color OliveDrab => Color.FromLinearF32(0.14702727f, 0.2704978f, 0.016807375f);

    /// <summary>Gets the color <c>#ffa500</c>.</summary>
    public static Color Orange => Color.FromLinearF32(1f, 0.37626213f, 0f);

    /// <summary>Gets the color <c>#ff4500</c>.</summary>
    public static Color OrangeRed => Color.FromLinearF32(1f, 0.059511237f, 0f);

    /// <summary>Gets the color <c>#da70d6</c>.</summary>
    public static Color Orchid => Color.FromLinearF32(0.7011019f, 0.16202937f, 0.67244315f);

    /// <summary>Gets the color <c>#eee8aa</c>.</summary>
    public static Color PaleGoldenrod => Color.FromLinearF32(0.8549926f, 0.80695224f, 0.40197778f);

    /// <summary>Gets the color <c>#98fb98</c>.</summary>
    public static Color PaleGreen => Color.FromLinearF32(0.31398872f, 0.9646863f, 0.31398872f);

    /// <summary>Gets the color <c>#afeeee</c>.</summary>
    public static Color PaleTurquoise => Color.FromLinearF32(0.4286905f, 0.8549926f, 0.8549926f);

    /// <summary>Gets the color <c>#db7093</c>.</summary>
    public static Color PaleVioletRed => Color.FromLinearF32(0.70837575f, 0.16202937f, 0.29177064f);

    /// <summary>Gets the color <c>#ffefd5</c>.</summary>
    public static Color PapayaWhip => Color.FromLinearF32(1f, 0.8631572f, 0.6653873f);

    /// <summary>Gets the color <c>#ffdab9</c>.</summary>
    public static Color PeachPuff => Color.FromLinearF32(1f, 0.7011019f, 0.48514995f);

    /// <summary>Gets the color <c>#cd853f</c>.</summary>
    public static Color Peru => Color.FromLinearF32(0.61049557f, 0.23455058f, 0.049706567f);

    /// <summary>Gets the color <c>#ffc0cb</c>.</summary>
    public static Color Pink => Color.FromLinearF32(1f, 0.5271151f, 0.59720176f);

    /// <summary>Gets the color <c>#dda0dd</c>.</summary>
    public static Color Plum => Color.FromLinearF32(0.7230551f, 0.3515326f, 0.7230551f);

    /// <summary>Gets the color <c>#b0e0e6</c>.</summary>
    public static Color PowderBlue => Color.FromLinearF32(0.43415365f, 0.7454042f, 0.7912979f);

    /// <summary>Gets the color <c>#800080</c>.</summary>
    public static Color Purple => Color.FromLinearF32(0.2158605f, 0f, 0.2158605f);

    /// <summary>Gets the color <c>#663399</c>.</summary>
    public static Color RebeccaPurple => Color.FromLinearF32(0.13286832f, 0.033104766f, 0.31854677f);

    /// <summary>Gets the color <c>#ff0000</c>.</summary>
    public static Color Red => Color.FromLinearF32(1f, 0f, 0f);

    /// <summary>Gets the color <c>#bc8f8f</c>.</summary>
    public static Color RosyBrown => Color.FromLinearF32(0.5028865f, 0.2746773f, 0.2746773f);

    /// <summary>Gets the color <c>#4169e1</c>.</summary>
    public static Color RoyalBlue => Color.FromLinearF32(0.052860647f, 0.14126329f, 0.7529422f);

    /// <summary>Gets the color <c>#8b4513</c>.</summary>
    public static Color SaddleBrown => Color.FromLinearF32(0.25818285f, 0.059511237f, 0.0065120906f);

    /// <summary>Gets the color <c>#fa8072</c>.</summary>
    public static Color Salmon => Color.FromLinearF32(0.9559733f, 0.2158605f, 0.1682694f);

    /// <summary>Gets the color <c>#f4a460</c>.</summary>
    public static Color SandyBrown => Color.FromLinearF32(0.9046612f, 0.3712377f, 0.116970666f);

    /// <summary>Gets the color <c>#2e8b57</c>.</summary>
    public static Color SeaGreen => Color.FromLinearF32(0.027320892f, 0.25818285f, 0.09530747f);

    /// <summary>Gets the color <c>#fff5ee</c>.</summary>
    public static Color SeaShell => Color.FromLinearF32(1f, 0.91309863f, 0.8549926f);

    /// <summary>Gets the color <c>#a0522d</c>.</summary>
    public static Color Sienna => Color.FromLinearF32(0.3515326f, 0.08437621f, 0.026241222f);

    /// <summary>Gets the color <c>#c0c0c0</c>.</summary>
    public static Color Silver => Color.FromLinearF32(0.5271151f, 0.5271151f, 0.5271151f);

    /// <summary>Gets the color <c>#87ceeb</c>.</summary>
    public static Color SkyBlue => Color.FromLinearF32(0.24228112f, 0.6172066f, 0.8307699f);

    /// <summary>Gets the color <c>#6a5acd</c>.</summary>
    public static Color SlateBlue => Color.FromLinearF32(0.14412847f, 0.10224173f, 0.61049557f);

    /// <summary>Gets the color <c>#708090</c>.</summary>
    public static Color SlateGray => Color.FromLinearF32(0.16202937f, 0.2158605f, 0.27889428f);

    /// <summary>Gets the color <c>#fffafa</c>.</summary>
    public static Color Snow => Color.FromLinearF32(1f, 0.9559733f, 0.9559733f);

    /// <summary>Gets the color <c>#00ff7f</c>.</summary>
    public static Color SpringGreen => Color.FromLinearF32(0f, 1f, 0.21223076f);

    /// <summary>Gets the color <c>#4682b4</c>.</summary>
    public static Color SteelBlue => Color.FromLinearF32(0.061246052f, 0.22322796f, 0.45641103f);

    /// <summary>Gets the color <c>#d2b48c</c>.</summary>
    public static Color Tan => Color.FromLinearF32(0.6444797f, 0.45641103f, 0.26225066f);

    /// <summary>Gets the color <c>#008080</c>.</summary>
    public static Color Teal => Color.FromLinearF32(0f, 0.2158605f, 0.2158605f);

    /// <summary>Gets the color <c>#d8bfd8</c>.</summary>
    public static Color Thistle => Color.FromLinearF32(0.6866853f, 0.52099556f, 0.6866853f);

    /// <summary>Gets the color <c>#ff6347</c>.</summary>
    public static Color Tomato => Color.FromLinearF32(1f, 0.12477182f, 0.063010015f);

    /// <summary>Gets black with an alpha of 0: nothing is seen of it.</summary>
    public static Color Transparent => default;

    /// <summary>Gets the color <c>#40e0d0</c>.</summary>
    public static Color Turquoise => Color.FromLinearF32(0.051269457f, 0.7454042f, 0.63075715f);

    /// <summary>Gets the color <c>#ee82ee</c>.</summary>
    public static Color Violet => Color.FromLinearF32(0.8549926f, 0.22322796f, 0.8549926f);

    /// <summary>Gets the color <c>#f5deb3</c>.</summary>
    public static Color Wheat => Color.FromLinearF32(0.91309863f, 0.73046076f, 0.4507858f);

    /// <summary>Gets the color <c>#ffffff</c>.</summary>
    public static Color White => Color.FromLinearF32(1f, 1f, 1f);

    /// <summary>Gets the color <c>#f5f5f5</c>.</summary>
    public static Color WhiteSmoke => Color.FromLinearF32(0.91309863f, 0.91309863f, 0.91309863f);

    /// <summary>Gets the color <c>#ffff00</c>.</summary>
    public static Color Yellow => Color.FromLinearF32(1f, 1f, 0f);

    /// <summary>Gets the color <c>#9acd32</c>.</summary>
    public static Color YellowGreen => Color.FromLinearF32(0.3231432f, 0.61049557f, 0.031896032f);
}
