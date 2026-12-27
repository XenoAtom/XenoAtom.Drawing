namespace XenoAtom.Drawing.Testing;

/// <summary>
/// Conversions and mixes of colors as the text and the sample code of CSS Color 4 write them (the draft of 22 December 2026): through XYZ, one step after the
/// other, and with <see cref="double"/>.
/// </summary>
public static class ColorSpaceReference
{
    private static readonly double[,] s_srgbToXyz = { { 506752.0 / 1228815, 87881.0 / 245763, 12673.0 / 70218 }, { 87098.0 / 409605, 175762.0 / 245763, 12673.0 / 175545 }, { 7918.0 / 409605, 87881.0 / 737289, 1001167.0 / 1053270 } };
    private static readonly double[,] s_xyzToSrgb = { { 12831.0 / 3959, -329.0 / 214, -1974.0 / 3959 }, { -851781.0 / 878810, 1648619.0 / 878810, 36519.0 / 878810 }, { 705.0 / 12673, -2585.0 / 12673, 705.0 / 667 } };
    private static readonly double[,] s_p3ToXyz = { { 608311.0 / 1250200, 189793.0 / 714400, 198249.0 / 1000160 }, { 35783.0 / 156275, 247089.0 / 357200, 198249.0 / 2500400 }, { 0, 32229.0 / 714400, 5220557.0 / 5000800 } };
    private static readonly double[,] s_xyzToP3 = { { 446124.0 / 178915, -333277.0 / 357830, -72051.0 / 178915 }, { -14852.0 / 17905, 63121.0 / 35810, 423.0 / 17905 }, { 11844.0 / 330415, -50337.0 / 660830, 316169.0 / 330415 } };
    private static readonly double[,] s_proPhotoToXyz50 = { { 0.79776664490064230, 0.13518129740053308, 0.03134773412839220 }, { 0.28807482881940130, 0.71183523424187300, 0.00008993693872564 }, { 0, 0, 0.82510460251046020 } };
    private static readonly double[,] s_xyz50ToProPhoto = { { 1.34578688164715830, -0.25557208737979464, -0.05110186497554526 }, { -0.54463070512490190, 1.50824774284514680, 0.02052744743642139 }, { 0, 0, 1.21196754563894520 } };
    private static readonly double[,] s_a98ToXyz = { { 573536.0 / 994567, 263643.0 / 1420810, 187206.0 / 994567 }, { 591459.0 / 1989134, 6239551.0 / 9945670, 374412.0 / 4972835 }, { 53769.0 / 1989134, 351524.0 / 4972835, 4929758.0 / 4972835 } };
    private static readonly double[,] s_xyzToA98 = { { 1829569.0 / 896150, -506331.0 / 896150, -308931.0 / 896150 }, { -851781.0 / 878810, 1648619.0 / 878810, 36519.0 / 878810 }, { 16779.0 / 1248040, -147721.0 / 1248040, 1266979.0 / 1248040 } };
    private static readonly double[,] s_rec2020ToXyz = { { 63426534.0 / 99577255, 20160776.0 / 139408157, 47086771.0 / 278816314 }, { 26158966.0 / 99577255, 472592308.0 / 697040785, 8267143.0 / 139408157 }, { 0, 19567812.0 / 697040785, 295819943.0 / 278816314 } };
    private static readonly double[,] s_xyzToRec2020 = { { 30757411.0 / 17917100, -6372589.0 / 17917100, -4539589.0 / 17917100 }, { -19765991.0 / 29648200, 47925759.0 / 29648200, 467509.0 / 29648200 }, { 792561.0 / 44930125, -1921689.0 / 44930125, 42328811.0 / 44930125 } };
    private static readonly double[,] s_xyz65To50 = { { 1.0479297925449969, 0.022946870601609652, -0.05019226628920524 }, { 0.02962780877005599, 0.9904344267538799, -0.017073799063418826 }, { -0.009243040646204504, 0.015055191490298152, 0.7518742814281371 } };
    private static readonly double[,] s_xyz50To65 = { { 0.955473421488075, -0.02309845494876471, 0.06325924320057072 }, { -0.0283697093338637, 1.0099953980813041, 0.021041441191917323 }, { 0.012314014864481998, -0.020507649298898964, 1.330365926242124 } };
    private static readonly double[,] s_xyzToLms = { { 0.8190224379967030, 0.3619062600528904, -0.1288737815209879 }, { 0.0329836539323885, 0.9292868615863434, 0.0361446663506424 }, { 0.0481771893596242, 0.2642395317527308, 0.6335478284694309 } };
    private static readonly double[,] s_lmsToOklab = { { 0.2104542683093140, 0.7936177747023054, -0.0040720430116193 }, { 1.9779985324311684, -2.4285922420485799, 0.4505937096174110 }, { 0.0259040424655478, 0.7827717124575296, -0.8086757549230774 } };
    private static readonly double[,] s_lmsToXyz = { { 1.2268798758459243, -0.5578149944602171, 0.2813910456659647 }, { -0.0405757452148008, 1.1122868032803170, -0.0717110580655164 }, { -0.0763729366746601, -0.4214933324022432, 1.5869240198367816 } };
    private static readonly double[,] s_oklabToLms = { { 1, 0.3963377773761749, 0.2158037573099136 }, { 1, -0.1055613458156586, -0.0638541728258133 }, { 1, -0.0894841775298119, -1.2914855480194092 } };
    private static readonly double[] s_white50 = [0.3457 / 0.3585, 1, (1.0 - 0.3457 - 0.3585) / 0.3585];

    /// <summary>Converts the numbers of a space to linear light of sRGB.</summary>
    public static double[] ToLight(ColorSpace space, double first, double second, double third)
    {
        double[] values = [first, second, third];
        return space switch
        {
            ColorSpace.Linear => values,
            ColorSpace.EncodedSrgb => Map(values, DecodeSrgb),
            ColorSpace.Hsl => Map(FromHsl(first, second, third), DecodeSrgb),
            ColorSpace.Hwb => Map(FromHwb(first, second, third), DecodeSrgb),
            ColorSpace.DisplayP3 => FromXyz(Multiply(s_p3ToXyz, Map(values, DecodeSrgb))),
            ColorSpace.A98Rgb => FromXyz(Multiply(s_a98ToXyz, Map(values, value => Mirror(value, size => Math.Pow(size, 563.0 / 256))))),
            ColorSpace.Rec2020 => FromXyz(Multiply(s_rec2020ToXyz, Map(values, value => Mirror(value, size => Math.Pow(size, 2.4))))),
            ColorSpace.ProPhotoRgb => FromXyz50(Multiply(s_proPhotoToXyz50, Map(values, value => Mirror(value, size => size <= 16.0 / 512 ? size / 16 : Math.Pow(size, 1.8))))),
            ColorSpace.Oklab => FromXyz(Multiply(s_lmsToXyz, Map(Multiply(s_oklabToLms, values), value => value * value * value))),
            ColorSpace.Oklch => ToLight(ColorSpace.Oklab, first, second * Math.Cos(third * Math.PI / 180), second * Math.Sin(third * Math.PI / 180)),
            ColorSpace.Lab => FromXyz50(FromLab(first, second, third)),
            ColorSpace.Lch => ToLight(ColorSpace.Lab, first, second * Math.Cos(third * Math.PI / 180), second * Math.Sin(third * Math.PI / 180)),
            _ => throw new NotSupportedException(),
        };

        static double[] FromXyz(double[] xyz) => Multiply(s_xyzToSrgb, xyz);

        static double[] FromXyz50(double[] xyz) => FromXyz(Multiply(s_xyz50To65, xyz));

        static double[] FromHsl(double hue, double saturation, double lightness)
        {
            hue -= Math.Floor(hue / 360) * 360;
            return [Get(0), Get(8), Get(4)];

            double Get(int n)
            {
                var k = (n + hue / 30) % 12;
                return lightness - saturation * Math.Min(lightness, 1 - lightness) * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)));
            }
        }

        static double[] FromHwb(double hue, double white, double black)
            => white + black >= 1 ? Map([white, white, white], value => value / (white + black)) : Map(FromHsl(hue, 1, 0.5), value => value * (1 - white - black) + white);

        static double[] FromLab(double lightness, double a, double b)
        {
            var y = (lightness + 16) / 116;
            double x = y + a / 500, z = y - b / 200;
            return
            [
                (Math.Pow(x, 3) > 216.0 / 24389 ? Math.Pow(x, 3) : (116 * x - 16) * 27 / 24389) * s_white50[0],
                lightness > 8 ? Math.Pow(y, 3) : lightness * 27 / 24389,
                (Math.Pow(z, 3) > 216.0 / 24389 ? Math.Pow(z, 3) : (116 * z - 16) * 27 / 24389) * s_white50[2],
            ];
        }
    }

    /// <summary>Converts linear light of sRGB to the numbers of a space. A hue that does not count is null.</summary>
    public static double?[] FromLight(ColorSpace space, double[] light)
    {
        var xyz = Multiply(s_srgbToXyz, light);
        var xyz50 = Multiply(s_xyz65To50, xyz);
        double[] numbers;
        switch (space)
        {
            case ColorSpace.Linear:
                numbers = light;
                break;
            case ColorSpace.EncodedSrgb:
                numbers = Map(light, EncodeSrgb);
                break;
            case ColorSpace.DisplayP3:
                numbers = Map(Multiply(s_xyzToP3, xyz), EncodeSrgb);
                break;
            case ColorSpace.A98Rgb:
                numbers = Map(Multiply(s_xyzToA98, xyz), value => Mirror(value, size => Math.Pow(size, 256.0 / 563)));
                break;
            case ColorSpace.Rec2020:
                numbers = Map(Multiply(s_xyzToRec2020, xyz), value => Mirror(value, size => Math.Pow(size, 1 / 2.4)));
                break;
            case ColorSpace.ProPhotoRgb:
                numbers = Map(Multiply(s_xyz50ToProPhoto, xyz50), value => Mirror(value, size => size >= 1.0 / 512 ? Math.Pow(size, 1 / 1.8) : size * 16));
                break;
            case ColorSpace.Oklab:
                numbers = Multiply(s_lmsToOklab, Map(Multiply(s_xyzToLms, xyz), Math.Cbrt));
                break;
            case ColorSpace.Lab:
                var f = Map([xyz50[0] / s_white50[0], xyz50[1], xyz50[2] / s_white50[2]], value => value > 216.0 / 24389 ? Math.Cbrt(value) : (24389 * value / 27 + 16) / 116);
                numbers = [116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])];
                break;
            case ColorSpace.Oklch:
                return ToPolar(FromLight(ColorSpace.Oklab, light), 0.000004);
            case ColorSpace.Lch:
                return ToPolar(FromLight(ColorSpace.Lab, light), 0.0015);
            case ColorSpace.Hsl:
                return ToHsl(Map(light, EncodeSrgb));
            case ColorSpace.Hwb:
                var srgb = Map(light, EncodeSrgb);
                var (white, black) = (srgb.Min(), 1 - srgb.Max());
                return white + black >= 0.99999 ? [null, white, 1 - white] : [GetHue(srgb), white, black];
            default:
                throw new NotSupportedException();
        }
        return [numbers[0], numbers[1], numbers[2]];

        static double?[] ToPolar(double?[] color, double epsilon)
        {
            double a = color[1]!.Value, b = color[2]!.Value;
            var chroma = Math.Sqrt(a * a + b * b);
            var hue = Math.Atan2(b, a) * 180 / Math.PI;
            return chroma <= epsilon ? [color[0], 0, null] : [color[0], chroma, hue < 0 ? hue + 360 : hue];
        }

        static double?[] ToHsl(double[] srgb)
        {
            double min = srgb.Min(), max = srgb.Max(), lightness = (min + max) / 2, saturation = 0;
            var hue = GetHue(srgb);
            if (max != min && Math.Abs(lightness) > 0.00001 && Math.Abs(1 - lightness) >= 0.00001)
            {
                saturation = (max - lightness) / Math.Min(lightness, 1 - lightness);
            }
            if (saturation < 0)
            {
                (hue, saturation) = ((hue + 180) % 360, -saturation);
            }
            return saturation <= 0.00001 ? [null, 0, lightness] : [hue, saturation, lightness];
        }

        static double GetHue(double[] srgb)
        {
            var (red, green, blue) = (srgb[0], srgb[1], srgb[2]);
            double max = srgb.Max(), d = max - srgb.Min();
            var hue = max == red ? (green - blue) / d + (green < blue ? 6 : 0) : max == green ? (blue - red) / d + 2 : (red - green) / d + 4;
            return hue * 60 % 360;
        }
    }

    /// <summary>Converts a color to another space, and says what is missing there.</summary>
    /// <returns>The three numbers and the alpha. What is missing is null.</returns>
    public static double?[] Convert(in ColorComponents color, ColorSpace space)
    {
        double?[] from = [color.First, color.Second, color.Third, color.Alpha];
        if (color.Space == space)
        {
            return from;
        }

        // A hue without any power is none, and the color a gray.
        double first = from[0] ?? 0, second = from[1] ?? 0, third = from[2] ?? 0;
        if (color.Space switch { ColorSpace.Hsl => Math.Abs(second) <= 0.00001, ColorSpace.Lch => Math.Abs(second) <= 0.0015, ColorSpace.Oklch => Math.Abs(second) <= 0.000004, _ => false })
        {
            second = 0;
        }
        else if (color.Space == ColorSpace.Hwb && second + third >= 0.99999)
        {
            (second, third) = (second / (second + third), third / (second + third));
        }
        var to = FromLight(space, ToLight(color.Space, first, second, third));
        double?[] result = [to[0], to[1], to[2], color.Alpha];

        string[] fromNames = GetNames(color.Space), toNames = GetNames(space);
        for (var i = 0; i < 3; i++)
        {
            var other = Array.IndexOf(toNames, fromNames[i]);
            if (from[i] is null && other >= 0)
            {
                result[other] = null;
            }
        }
        var alone = Enumerable.Range(0, 3).Where(i => !toNames.Contains(fromNames[i])).ToArray();
        if (alone.Length > 0 && alone.All(i => from[i] is null))
        {
            foreach (var i in Enumerable.Range(0, 3).Where(i => !fromNames.Contains(toNames[i])))
            {
                result[i] = null;
            }
        }
        return result;

        static string[] GetNames(ColorSpace space) => space switch
        {
            ColorSpace.Oklab or ColorSpace.Lab => ["lightness", "a", "b"],
            ColorSpace.Oklch or ColorSpace.Lch => ["lightness", "colorfulness", "hue"],
            ColorSpace.Hsl => ["hue", "colorfulness", "lightness"],
            ColorSpace.Hwb => ["hue", "white", "black"],
            _ => ["red", "green", "blue"],
        };
    }

    /// <summary>Mixes two colors.</summary>
    /// <param name="from">The color for the amount 0.</param>
    /// <param name="to">The color for the amount 1.</param>
    /// <param name="amount">The share of the second color.</param>
    /// <param name="space">Where they are mixed.</param>
    /// <param name="direction">The way of the hue.</param>
    /// <param name="isAlphaSeparate">Whether a color counts the same with any alpha, as in SVG.</param>
    /// <returns>The three numbers of the space and the alpha. What is missing in both colors is null.</returns>
    public static double?[] Mix(in ColorComponents from, in ColorComponents to, double amount, ColorSpace space, HueDirection direction, bool isAlphaSeparate)
    {
        double?[] first = Convert(from, space), last = Convert(to, space);
        for (var i = 0; i < 4; i++)
        {
            (first[i], last[i]) = (first[i] ?? last[i], last[i] ?? first[i]);
        }
        var hue = space switch { ColorSpace.Hsl or ColorSpace.Hwb => 0, ColorSpace.Oklch or ColorSpace.Lch => 2, _ => -1 };
        if (hue >= 0 && first[hue] is { } start && last[hue] is { } end)
        {
            (start, end) = (Normalize(start), Normalize(end));

            // Not in the specification: after a conversion, hues that only differ by an error of rounding are equal.
            var distance = Math.Min(Math.Abs(end - start), 360 - Math.Abs(end - start));
            end = distance < 0.001 && (from.Space != space || to.Space != space) ? start : end;
            switch (direction)
            {
                case HueDirection.Shorter when end - start > 180:
                case HueDirection.Longer when end - start is > 0 and < 180:
                case HueDirection.Decreasing when start < end:
                    start += 360;
                    break;
                case HueDirection.Shorter when end - start < -180:
                case HueDirection.Longer when end - start is > -180 and <= 0:
                case HueDirection.Increasing when end < start:
                    end += 360;
                    break;
            }
            (first[hue], last[hue]) = (start, end);
        }

        var alpha = first[3] * (1 - amount) + last[3] * amount;
        var result = new double?[4];
        for (var i = 0; i < 3; i++)
        {
            result[i] = isAlphaSeparate || i == hue || alpha is null ? first[i] * (1 - amount) + last[i] * amount
                : (first[i] * first[3] * (1 - amount) + last[i] * last[3] * amount) / (alpha == 0 ? 1 : alpha);
        }
        result[3] = alpha;
        return result;

        static double Normalize(double hue) => hue - Math.Floor(hue / 360) * 360;
    }

    /// <summary>Converts a number of sRGB to linear light.</summary>
    public static double DecodeSrgb(double value) => Mirror(value, size => size <= 0.04045 ? size / 12.92 : Math.Pow((size + 0.055) / 1.055, 2.4));

    /// <summary>Converts linear light to a number of sRGB.</summary>
    public static double EncodeSrgb(double value) => Mirror(value, size => size <= 0.0031308 ? size * 12.92 : 1.055 * Math.Pow(size, 1 / 2.4) - 0.055);

    private static double Mirror(double value, Func<double, double> curve) => value < 0 ? -curve(-value) : curve(value);

    private static double[] Map(double[] values, Func<double, double> function) => [.. values.Select(function)];

    private static double[] Multiply(double[,] matrix, double[] vector)
        => [.. Enumerable.Range(0, 3).Select(row => matrix[row, 0] * vector[0] + matrix[row, 1] * vector[1] + matrix[row, 2] * vector[2])];
}
