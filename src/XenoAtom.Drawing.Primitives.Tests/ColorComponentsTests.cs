using System.Globalization;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Colors with the numbers of a space, against the steps and the examples of CSS Color 4.</summary>
[TestClass]
public sealed class ColorComponentsTests
{
    private static readonly ColorSpace[] s_spaces = Enum.GetValues<ColorSpace>();

    [TestMethod]
    public void AllSpaces_FollowTheirDefinition()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 3000; i++)
        {
            foreach (var space in s_spaces)
            {
                // Colors of the space to light
                var (first, second, third) = CreateNumbers(random, space);
                var light = ColorSpaceReference.ToLight(space, first, second, third);
                var color = new ColorComponents(space, first, second, third, 0.5).ToColor();
                AreEqual(light, [color.R, color.G, color.B], 1e-6, $"{space} {first} {second} {third}");
                Assert.AreEqual(0.5f, color.A);

                // Light to the numbers of the space
                color = Color.FromLinear(random.Next(-0.2, 1.2), random.Next(-0.2, 1.2), random.Next(-0.2, 1.2), 0.25);
                var actual = ColorComponents.From(color, space);
                Assert.AreEqual((space, 0.25), (actual.Space, actual.Alpha));
                AreEqual(ColorSpaceReference.FromLight(space, [color.R, color.G, color.B]), [actual.First, actual.Second, actual.Third], GetTolerance(space), $"{space} {color}");
                var back = actual.ToColor();
                AreEqual([color.R, color.G, color.B], [back.R, back.G, back.B], 1e-6, $"{space} {color} and back");
            }
        }
    }

    [TestMethod]
    public void PublishedColors_AreTheSameInAllSpaces()
    {
        // The same color in several spaces, from the examples of CSS Color 4. The tolerance is one step of 8 bits: some examples have three digits.
        Check([new(ColorSpace.Oklch, 0.65, 0.25, 270), new(ColorSpace.Lab, 56.03, 32.3, -88.58), new(ColorSpace.DisplayP3, 0.3731, 0.4673, 1.105), new(ColorSpace.Rec2020, 0.4929, 0.5062, 1.094)]);
        Check([new(ColorSpace.Hwb, 150, 0.2, 0.1), new(ColorSpace.Hsl, 150, 0.7778, 0.55), new(ColorSpace.EncodedSrgb, 0.2, 0.9, 0.55)]);
        Check([new(ColorSpace.Hwb, 45, 0.4, 0.8), new(ColorSpace.EncodedSrgb, 1 / 3.0, 1 / 3.0, 1 / 3.0)]);
        Check([new(ColorSpace.EncodedSrgb, 0.76, 0.62, 0.03), new(ColorSpace.Lab, 66.927, 4.873, 68.622), new(ColorSpace.Lch, 66.93, 68.79, 85.94)]);
        Check([new(ColorSpace.DisplayP3, 0.84, 0.19, 0.72), new(ColorSpace.Lab, 53.503, 82.672, -33.901), new(ColorSpace.Lch, 53.5, 89.35, 337.7)]);
        Check([new(ColorSpace.Lab, 50, 0, 0), new(ColorSpace.Oklab, 0.56897, 0, 0)]);
        Check([new(ColorSpace.DisplayP3, 1, 1, 1), new(ColorSpace.A98Rgb, 1, 1, 1), new(ColorSpace.ProPhotoRgb, 1, 1, 1), new(ColorSpace.Rec2020, 1, 1, 1), new(ColorSpace.Lab, 100, 0, 0), new(ColorSpace.Hsl, 77, 1, 1)]);

        static void Check(ReadOnlySpan<ColorComponents> colors)
        {
            var (red, green, blue) = colors[0].ToColor().ToEncodedSrgb();
            foreach (var color in colors)
            {
                var (r, g, b) = color.ToColor().ToEncodedSrgb();
                Assert.IsLessThan(1 / 255f, Math.Max(Math.Max(Math.Abs(r - red), Math.Abs(g - green)), Math.Abs(b - blue)), $"{colors[0]} and {color}");
            }
        }
    }

    [TestMethod]
    public void Conversions_KeepWhatIsMissing()
    {
        // The examples of CSS Color 4
        var withoutColor = new ColorComponents(ColorSpace.Lab, 50, null, null).ConvertTo(ColorSpace.Lch);
        Assert.AreEqual((50, null, null, 1), (Math.Round(withoutColor.First!.Value, 12), withoutColor.Second, withoutColor.Third, withoutColor.Alpha));
        Check("Oklab(none none none / 0.5)", new ColorComponents(ColorSpace.EncodedSrgb, null, null, null, 0.5).ConvertTo(ColorSpace.Oklab));
        var gray = new ColorComponents(ColorSpace.Lch, 50, 0.02, null).ConvertTo(ColorSpace.Oklch);
        Assert.AreEqual((0.56897, 0.0001), (Math.Round(gray.First!.Value, 5), Math.Round(gray.Second!.Value, 4)));
        Assert.IsNull(gray.Third);
        var withoutChroma = new ColorComponents(ColorSpace.Oklab, 0.6, 0, 0).ConvertTo(ColorSpace.Oklch);
        Assert.AreEqual((0.6, 0, null), (Math.Round(withoutChroma.First!.Value, 12), Math.Round(withoutChroma.Second!.Value, 12), withoutChroma.Third));
        var orange = new ColorComponents(ColorSpace.DisplayP3, 0.7, 0.5, null).ConvertTo(ColorSpace.Oklch);
        Assert.AreEqual((0.63612, 0.1522, 78.748), (Math.Round(orange.First!.Value, 5), Math.Round(orange.Second!.Value, 4), Math.Round(orange.Third!.Value, 3)));

        // In its own space, nothing changes, also if the hue does not count.
        Check("Oklch(0.6 0 120 / 1)", new ColorComponents(ColorSpace.Oklch, 0.6, 0, 120).ConvertTo(ColorSpace.Oklch));
        Check("Hwb(none 0 none / none)", new ColorComponents(ColorSpace.Hwb, null, 0, null, null));

        // All pairs of spaces, with each set of missing numbers
        var random = new RandomNumbers(2);
        foreach (var from in s_spaces)
        {
            foreach (var to in s_spaces)
            {
                for (var missing = 0; missing < 16; missing++)
                {
                    var color = CreateColor(random, from, missing);
                    var expected = ColorSpaceReference.Convert(color, to);
                    var actual = color.ConvertTo(to);
                    AreEqual(expected, [actual.First, actual.Second, actual.Third, actual.Alpha], GetTolerance(to), $"{color} in {to}", to switch { ColorSpace.Hsl or ColorSpace.Hwb => 0, ColorSpace.Lch or ColorSpace.Oklch => 2, _ => -1 });
                }
            }
        }

        static void Check(string expected, ColorComponents actual) => Assert.AreEqual(expected, actual.ToString());
    }

    [TestMethod]
    public void Lerp_GivesTheExamplesOfTheSpecification()
    {
        // With alpha. The specification prints Lab numbers of other matrices than those in its own sample code, which differ by 0.02.
        var yellow = new ColorComponents(ColorSpace.EncodedSrgb, 0.76, 0.62, 0.03, 0.4);
        var pink = new ColorComponents(ColorSpace.DisplayP3, 0.84, 0.19, 0.72, 0.6);
        Check([58.873, 51.552, 7.108, 0.5], ColorComponents.Lerp(yellow, pink, 0.5, ColorSpace.Lab, HueDirection.Shorter), 0.02);
        Check([58.873, 81.126, 31.82, 0.5], ColorComponents.Lerp(yellow, pink, 0.5, ColorSpace.Lch, HueDirection.Shorter), 0.02);
        Check([0.468, 0.204, 0.776, 0.5], ColorComponents.Lerp(new(ColorSpace.EncodedSrgb, 0.24, 0.12, 0.98, 0.4), new(ColorSpace.EncodedSrgb, 0.62, 0.26, 0.64, 0.6), 0.5, ColorSpace.EncodedSrgb, HueDirection.Shorter), 1e-9);

        // Hues
        ColorComponents red = new(ColorSpace.Oklch, 0.6, 0.24, 30), gold = new(ColorSpace.Oklch, 0.8, 0.15, 90);
        Check([0.7, 0.195, 60, 1], ColorComponents.Lerp(red, gold, 0.5, ColorSpace.Oklch, HueDirection.Shorter), 1e-9);
        Check([0.7, 0.195, 240, 1], ColorComponents.Lerp(red, gold, 0.5, ColorSpace.Oklch, HueDirection.Longer), 1e-9);
        Check([0.6, 0.1, 110, 1], ColorComponents.Lerp(new(ColorSpace.Oklch, 0.5, 0.1, 30), new(ColorSpace.Oklch, 0.7, 0.1, 190), 0.5, ColorSpace.Oklch, HueDirection.Increasing), 1e-9);
        Check([0.6, 0.1, 130, 1], ColorComponents.Lerp(new(ColorSpace.Oklch, 0.5, 0.1, 30), new(ColorSpace.Oklch, 0.7, 0.1, 230), 0.5, ColorSpace.Oklch, HueDirection.Increasing), 1e-9);

        // What is missing is the number of the other color, also the alpha.
        ColorComponents magenta = new(ColorSpace.Oklch, 0.783, 0.108, 326.5), half = new(ColorSpace.Oklch, 0.783, 0.108, 326.5, 0.5);
        var (lightness, chroma) = ((0.783 + 0.392) / 2, (0.108 + 0.4) / 2);
        Check([lightness, chroma, 326.5, 1], ColorComponents.Lerp(magenta, new(ColorSpace.Oklch, 0.392, 0.4, null), 0.5, ColorSpace.Oklch, HueDirection.Shorter), 1e-9);
        Check([lightness, chroma, (326.5 + 360) / 2, 0.5], ColorComponents.Lerp(half, new(ColorSpace.Oklch, 0.392, 0.4, 0, null), 0.5, ColorSpace.Oklch, HueDirection.Shorter), 1e-9);
        Check([0.7, null, null, null], ColorComponents.Lerp(new(ColorSpace.Oklch, 0.6, null, null, null), new(ColorSpace.Oklch, 0.8, null, null, null), 0.5, ColorSpace.Oklch, HueDirection.Longer), 1e-9);

        static void Check(double?[] expected, ColorComponents actual, double tolerance)
            => AreEqual(expected, [actual.First, actual.Second, actual.Third, actual.Alpha], tolerance, $"{actual}");
    }

    [TestMethod]
    public void Lerp_FollowsTheStepsOfTheSpecification()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < 20_000; i++)
        {
            var space = s_spaces[random.NextInt(s_spaces.Length)];
            var direction = (HueDirection)random.NextInt(4);
            var from = CreateColor(random, s_spaces[random.NextInt(s_spaces.Length)], random.NextInt(2) == 0 ? 0 : random.NextInt(16));
            var to = CreateColor(random, s_spaces[random.NextInt(s_spaces.Length)], random.NextInt(2) == 0 ? 0 : random.NextInt(16));
            var amount = i % 10 == 0 ? random.NextInt(2) : random.Next(0, 1);
            var expected = ColorSpaceReference.Mix(from, to, amount, space, direction, isAlphaSeparate: false);
            var hue = space is ColorSpace.Hsl or ColorSpace.Hwb ? 0 : space is ColorSpace.Oklch or ColorSpace.Lch ? 2 : -1;
            if (hue >= 0)
            {
                expected[hue] %= 360;
            }
            var actual = ColorComponents.Lerp(from, to, amount, space, direction);
            AreEqual(expected, [actual.First, actual.Second, actual.Third, actual.Alpha], GetTolerance(space) * 10, $"{from} to {to}, {amount} in {space}, {direction}", hue);
        }
    }

    [TestMethod]
    public void HuesThatOnlyDifferByRounding_AreEqual()
    {
        // Red and dark red have the same hue in every space, and these two grays in the ones of sRGB. But an error of rounding can be on both sides of it.
        foreach (var space in new[] { ColorSpace.Hsl, ColorSpace.Hwb, ColorSpace.Oklch, ColorSpace.Lch })
        {
            Check(space, Colors.Red, Color.FromLinear(space == ColorSpace.Lch ? 0.7 : 0.0831889, 0, 0)); // Lab has other curves for dark colors
            Check(space, Colors.Lime, Color.FromLinear(0, 0.3, 0));
            if (space is ColorSpace.Hsl or ColorSpace.Hwb)
            {
                Check(space, Color.FromSrgb(0x33, 0x34, 0x35), Color.FromSrgb(0x99, 0x9C, 0x9F));
            }
        }

        // On both sides of the start of the circle, and with hues that nearly are the same. The second color comes from another space.
        foreach (var difference in new[] { -1e-3, -1e-9, 0, 1e-9, 1e-3 })
        {
            foreach (var start in new[] { 0, 120.0, 359.9999999999 })
            {
                foreach (var direction in Enum.GetValues<HueDirection>())
                {
                    var other = new ColorComponents(ColorSpace.Oklch, 0.5, 0.1, start + difference * 0.99).ConvertTo(ColorSpace.Oklab);
                    var hue = ColorComponents.Lerp(new(ColorSpace.Oklch, 0.5, 0.1, start), other, 0.25, ColorSpace.Oklch, direction).Third!.Value;
                    Assert.AreEqual(direction == HueDirection.Longer ? 90 : 0, Math.IEEERemainder(hue - start, 360), 0.001, $"{start} and {difference}, {direction}");
                }
            }
        }

        static void Check(ColorSpace space, Color first, Color second)
        {
            foreach (var (from, to) in new[] { (first, second), (second, first) })
            {
                foreach (var direction in Enum.GetValues<HueDirection>())
                {
                    var middle = ColorComponents.Lerp(ColorComponents.From(from, ColorSpace.Linear), ColorComponents.From(to, ColorSpace.Linear), 0.5, space, direction);
                    var turn = Math.Abs(Math.IEEERemainder(GetHue(middle) - GetHue(ColorComponents.From(from, space)), 360));
                    Assert.AreEqual(direction == HueDirection.Longer ? 180 : 0, turn, 0.001, $"{from} to {to} in {space}, {direction}");
                }
            }
        }

        static double GetHue(ColorComponents color) => (color.Space is ColorSpace.Hsl or ColorSpace.Hwb ? color.First : color.Third)!.Value;
    }

    [TestMethod]
    public void HuesThatWereWritten_AreNeverEqualByRounding()
    {
        // The rules of CSS, however small the difference is: 0.0005 degrees back are the whole circle.
        Check(270, 0, 0.0005, HueDirection.Decreasing);
        Check(90, 0, 0.0005, HueDirection.Increasing, isSmall: true);
        Check(270, 0, 0.0005, HueDirection.Longer);
        Check(90, 0.0005, 0, HueDirection.Increasing);
        Check(90, 0.0005, 0, HueDirection.Longer);
        Check(90, 120, 120, HueDirection.Longer, 120);

        static void Check(double expected, double from, double to, HueDirection direction, double start = 0, bool isSmall = false)
        {
            foreach (var space in new[] { ColorSpace.Hsl, ColorSpace.Hwb, ColorSpace.Oklch, ColorSpace.Lch })
            {
                var isFirst = space is ColorSpace.Hsl or ColorSpace.Hwb;
                var color = ColorComponents.Lerp(Create(from), Create(to), 0.25, space, direction);
                var hue = (isFirst ? color.First : color.Third)!.Value;
                Assert.AreEqual(isSmall ? 0 : expected, Math.Abs(hue - start), 0.001, $"{from} to {to} in {space}, {direction}");

                ColorComponents Create(double hue) => isFirst ? new(space, hue, 0.3, 0.4) : new(space, 0.5, 0.1, hue);
            }
        }
    }

    [TestMethod]
    public void AHueWithoutPower_IsLostInAnotherSpace()
    {
        // These are grays with an error of rounding. Their hue would turn the red to a yellow.
        foreach (var gray in new ColorComponents[] { new(ColorSpace.Hwb, 120, 0.1, 0.899991), new(ColorSpace.Hsl, 120, 0.000009, 0.1), new(ColorSpace.Oklch, 0.3, 0.0000039, 140), new(ColorSpace.Lch, 30, 0.0014, 140) })
        {
            foreach (var space in s_spaces)
            {
                if (space == gray.Space)
                {
                    Assert.AreEqual(gray, gray.ConvertTo(space));
                    continue;
                }
                var color = gray.ConvertTo(space);
                var (r, g, b, _) = color.ToColor();
                Assert.AreEqual(r, g, 1e-6f, $"{gray} in {space}: {color}");
                Assert.AreEqual(r, b, 1e-6f, $"{gray} in {space}: {color}");
                if (space is ColorSpace.Hsl or ColorSpace.Hwb)
                {
                    Assert.IsNull(color.First, $"{gray} in {space}: {color}");
                    Assert.AreEqual(0.0, ColorComponents.Lerp(gray, ColorComponents.From(Colors.Red, space), 0.5, space, HueDirection.Shorter).First!.Value, 1e-9);
                }
                else if (space is ColorSpace.Oklch or ColorSpace.Lch)
                {
                    Assert.IsNull(color.Third, $"{gray} in {space}: {color}");
                }
            }
        }
    }

    [TestMethod]
    public void Lerp_CountsAnAlphaFrom0To1()
    {
        ColorComponents red = new(ColorSpace.EncodedSrgb, 1, 0, 0, 2), blue = new(ColorSpace.EncodedSrgb, 0, 0, 1), below = new(ColorSpace.EncodedSrgb, 0, 0, 1, -3);
        Assert.AreEqual(new ColorComponents(ColorSpace.EncodedSrgb, 0.5, 0, 0.5), ColorComponents.Lerp(red, blue, 0.5, ColorSpace.EncodedSrgb, HueDirection.Shorter));
        Assert.AreEqual(new ColorComponents(ColorSpace.EncodedSrgb, 1, 0, 0, 0.5), ColorComponents.Lerp(red, below, 0.5, ColorSpace.EncodedSrgb, HueDirection.Shorter));
        Assert.AreEqual(red, red.ConvertTo(ColorSpace.EncodedSrgb));
    }

    [TestMethod]
    public void LerpOfColors_GoesTheChosenWay()
    {
        // From red over yellow, green and blue, or the other way
        foreach (var (direction, middle) in new[] { (HueDirection.Shorter, Colors.Yellow), (HueDirection.Longer, Colors.Blue), (HueDirection.Increasing, Colors.Yellow), (HueDirection.Decreasing, Colors.Blue) })
        {
            AreClose(middle, Color.Lerp(Colors.Red, Colors.Lime, 0.5, ColorSpace.Hsl, direction));
            Assert.AreEqual(Colors.Red, Color.Lerp(Colors.Red, Colors.Lime, 0, ColorSpace.Hsl, direction));
            Assert.AreEqual(Colors.Lime, Color.Lerp(Colors.Red, Colors.Lime, 1, ColorSpace.Hsl, direction));
            foreach (var space in new[] { ColorSpace.Linear, ColorSpace.EncodedSrgb, ColorSpace.Oklab, ColorSpace.Lab, ColorSpace.A98Rgb })
            {
                Assert.AreEqual(Color.Lerp(Colors.Red, Colors.Lime, 0.3, space), Color.Lerp(Colors.Red, Colors.Lime, 0.3, space, direction));
            }
        }

        // Two equal colors have no way between them, or the whole circle.
        Assert.AreEqual(Colors.Red, Color.Lerp(Colors.Red, Colors.Red, 0.5, ColorSpace.Hsl));
        AreClose(Colors.Aqua, Color.Lerp(Colors.Red, Colors.Red, 0.5, ColorSpace.Hsl, HueDirection.Longer));
        Assert.AreEqual(Colors.Red, Color.Lerp(Colors.Red, Colors.Red, 0.5, ColorSpace.EncodedSrgb, HueDirection.Longer));

        // A gray takes the hue of the other color.
        AreClose(Color.FromHsl(0, 0.5, 0.75), Color.Lerp(Colors.White, Colors.Red, 0.5, ColorSpace.Hsl));

        Assert.AreEqual("space", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Color.Lerp(Colors.Red, Colors.Red, 0, (ColorSpace)(-1), HueDirection.Shorter)).ParamName);
        Assert.AreEqual("hueDirection", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Color.Lerp(Colors.Red, Colors.Red, 0, ColorSpace.Hsl, (HueDirection)4)).ParamName);

        static void AreClose(Color expected, Color actual) => AreEqual([expected.R, expected.G, expected.B, expected.A], [actual.R, actual.G, actual.B, actual.A], 1e-6, "");
    }

    [TestMethod]
    public void Values_AreComparedAndChecked()
    {
        Assert.AreEqual(new ColorComponents(ColorSpace.Oklch, 0.5, double.NaN, null), new ColorComponents(ColorSpace.Oklch, 0.5, double.NaN, null, 1));
        Assert.AreNotEqual(new ColorComponents(ColorSpace.Oklch, 0.5, 0, null), new ColorComponents(ColorSpace.Oklch, 0.5, 0, 0));
        Assert.AreNotEqual(new ColorComponents(ColorSpace.Oklch, 0.5, 0, 0), new ColorComponents(ColorSpace.Lch, 0.5, 0, 0));
        Assert.AreEqual(new ColorComponents(ColorSpace.Linear, 0, 0, 0, 0), default);
        Assert.AreEqual(Colors.Transparent, default(ColorComponents).ToColor());

        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Assert.AreEqual("Oklch(0.7 0.2 none / 0.5)", new ColorComponents(ColorSpace.Oklch, 0.7, 0.2, null, 0.5).ToString());
        CultureInfo.CurrentCulture = culture;

        const ColorSpace wrong = (ColorSpace)12;
        CheckSpace(() => new ColorComponents(wrong, 0, 0, 0));
        CheckSpace(() => new ColorComponents(wrong, 0, 0, 0, 0));
        CheckSpace(() => ColorComponents.From(Colors.Red, wrong));
        CheckSpace(() => default(ColorComponents).ConvertTo(wrong));
        CheckSpace(() => ColorComponents.Lerp(default, default, 0, wrong, HueDirection.Shorter));
        CheckSpace(() => Colors.Red.FitTo(wrong));
        Assert.AreEqual("hueDirection", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorComponents.Lerp(default, default, 0, ColorSpace.Hsl, (HueDirection)(-1))).ParamName);

        static void CheckSpace(Func<object> action) => Assert.AreEqual("space", Assert.ThrowsExactly<ArgumentOutOfRangeException>(action).ParamName);
    }

    [TestMethod]
    public void AnyNumber_GivesAColor()
    {
        // Nothing hangs or throws. What comes out can be infinite or no number.
        var random = new RandomNumbers(4);
        for (var i = 0; i < 20_000; i++)
        {
            var from = new ColorComponents(s_spaces[random.NextInt(s_spaces.Length)], random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var to = new ColorComponents(s_spaces[random.NextInt(s_spaces.Length)], random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var space = s_spaces[random.NextInt(s_spaces.Length)];
            var mix = ColorComponents.Lerp(from, to, random.NextAny(), space, (HueDirection)random.NextInt(4));
            Assert.AreEqual(space, mix.Space);
            _ = mix.ToColor().FitTo(s_spaces[random.NextInt(s_spaces.Length)]);
            var color = from.ToColor();
            var fitted = color.FitTo(space);
            if (color.IsFinite)
            {
                Assert.IsTrue(fitted.IsFinite, $"{from} in {space}: {fitted}");
            }
            else
            {
                Assert.AreEqual(color, fitted);
            }
        }
    }

    [TestMethod]
    public void FitTo_FollowsTheStepsOfTheSpecification()
    {
        var random = new RandomNumbers(5);
        ColorSpace[] spaces = [ColorSpace.Linear, ColorSpace.EncodedSrgb, ColorSpace.Hsl, ColorSpace.Hwb, ColorSpace.DisplayP3, ColorSpace.A98Rgb, ColorSpace.ProPhotoRgb, ColorSpace.Rec2020];
        var (count, largest) = (0, 0.0);
        for (var i = 0; i < 4000; i++)
        {
            var color = Color.FromOklch(random.Next(0.01, 0.99), random.Next(0, 0.5), random.Next(0, 360), 0.5);
            foreach (var space in spaces)
            {
                // The limits are those of the red, green and blue in light, and of the encoded numbers, which are the same.
                var rgb = space is ColorSpace.Hsl or ColorSpace.Hwb or ColorSpace.Linear ? ColorSpace.EncodedSrgb : space;
                var fitted = color.FitTo(space);
                var numbers = ColorSpaceReference.FromLight(rgb, [fitted.R, fitted.G, fitted.B]);
                // The curves of these two are steep at zero: the rounding of a float, 5e-9 of light, becomes 3e-4.
                var lowest = space is ColorSpace.A98Rgb or ColorSpace.Rec2020 ? -1e-3 : -1e-6;
                Assert.IsTrue(numbers.All(number => number >= lowest && number <= 1 + 1e-6), $"{color} in {space}: {fitted}");
                Assert.AreEqual(0.5f, fitted.A);

                var expected = Fit(color, rgb);
                var (lightness, a, b) = fitted.ToOklab();
                AreEqual(expected, [lightness, a, b], 3e-4, $"{color} in {space}");
                count += fitted == color ? 0 : 1;

                // What nobody sees: the distance to the same lightness and hue
                var (l, chroma, hue) = color.ToOklch();
                var way = Math.Abs(Math.Sin((Math.Atan2(b, a) * 180 / Math.PI - hue) * Math.PI / 180) * Math.Sqrt(a * a + b * b));
                largest = Math.Max(largest, Math.Max(Math.Abs(lightness - l), chroma < 0.001 ? 0 : way));
            }
        }
        Assert.IsGreaterThan(4000, count);
        Assert.IsLessThan(0.0201, largest);

        // A color that fits, and any color in a space without limits
        foreach (var color in new[] { Colors.Red, Colors.White, Colors.Black, Colors.Teal.WithAlpha(0.3) })
        {
            Assert.AreEqual(color, color.FitTo(ColorSpace.EncodedSrgb));
            Assert.AreEqual(color, color.FitTo(ColorSpace.DisplayP3));
        }
        var strong = Color.FromOklch(0.7, 0.4, 150);
        Assert.AreEqual(strong, strong.FitTo(ColorSpace.Oklab));
        Assert.AreEqual(strong, strong.FitTo(ColorSpace.Lch));

        // More light than white, and less than none
        Assert.AreEqual(Colors.White.WithAlpha(0.5), Color.FromOklch(1.1, 0.1, 30, 0.5).FitTo(ColorSpace.DisplayP3));
        Assert.AreEqual(Colors.Black, Color.FromOklch(-0.1, 0.1, 30).FitTo(ColorSpace.EncodedSrgb));

        // The binary search with a local clip, as the pseudocode has it
        static double?[] Fit(Color color, ColorSpace space)
        {
            var origin = ColorSpaceReference.FromLight(ColorSpace.Oklch, [color.R, color.G, color.B]);
            double lightness = origin[0]!.Value, hue = origin[2] ?? 0, chroma = origin[1]!.Value;
            if (IsInside(chroma))
            {
                return ColorSpaceReference.FromLight(ColorSpace.Oklab, [color.R, color.G, color.B]);
            }
            var clipped = Clip(chroma);
            if (GetDifference(clipped, chroma) < 0.02)
            {
                return clipped;
            }
            var (min, max, isMinInside) = (0.0, chroma, true);
            while (max - min > 0.0001)
            {
                chroma = (min + max) / 2;
                if (isMinInside && IsInside(chroma))
                {
                    min = chroma;
                    continue;
                }
                clipped = Clip(chroma);
                var difference = GetDifference(clipped, chroma);
                if (difference < 0.02)
                {
                    if (0.02 - difference < 0.0001)
                    {
                        return clipped;
                    }
                    isMinInside = false;
                    min = chroma;
                }
                else
                {
                    max = chroma;
                }
            }
            return clipped;

            double?[] GetNumbers(double chroma) => ColorSpaceReference.FromLight(space, ColorSpaceReference.ToLight(ColorSpace.Oklch, lightness, chroma, hue));

            bool IsInside(double chroma) => GetNumbers(chroma).All(number => number is >= 0 and <= 1);

            double?[] Clip(double chroma)
            {
                var numbers = GetNumbers(chroma);
                return ColorSpaceReference.FromLight(ColorSpace.Oklab, ColorSpaceReference.ToLight(space, Math.Clamp(numbers[0]!.Value, 0, 1), Math.Clamp(numbers[1]!.Value, 0, 1), Math.Clamp(numbers[2]!.Value, 0, 1)));
            }

            double GetDifference(double?[] lab, double chroma)
            {
                var (sin, cos) = Math.SinCos(hue * Math.PI / 180);
                double l = lab[0]!.Value - lightness, a = lab[1]!.Value - chroma * cos, b = lab[2]!.Value - chroma * sin;
                return Math.Sqrt(l * l + a * a + b * b);
            }
        }
    }

    private static ColorComponents CreateColor(RandomNumbers random, ColorSpace space, int missing)
    {
        var (first, second, third) = CreateNumbers(random, space);
        return new(space, Get(first, 1), Get(second, 2), Get(third, 4), Get(random.NextInt(3) == 0 ? 1 : random.Next(0, 1), 8));

        double? Get(double value, int bit) => (missing & bit) != 0 ? null : value;
    }

    // Also some outside of sRGB, and grays
    private static (double First, double Second, double Third) CreateNumbers(RandomNumbers random, ColorSpace space)
    {
        var (hue, strength) = (random.Next(-400, 800), random.NextInt(10) == 0 ? 0 : random.Next(0, 1));
        return space switch
        {
            ColorSpace.Oklab => (random.Next(0, 1), random.Next(-0.3, 0.3), random.Next(-0.3, 0.3)),
            ColorSpace.Oklch => (random.Next(0, 1), strength * 0.3, hue),
            ColorSpace.Lab => (random.Next(0, 100), random.Next(-100, 100), random.Next(-100, 100)),
            ColorSpace.Lch => (random.Next(0, 100), strength * 120, hue),
            ColorSpace.Hsl => (hue, strength, random.Next(0, 1)),
            ColorSpace.Hwb => (hue, random.Next(0, 0.7), random.Next(0, 0.7)),
            _ => (random.Next(-0.1, 1.1), random.Next(-0.1, 1.1), random.Next(-0.1, 1.1)),
        };
    }

    // A hue has errors of its own where the color is weak, and the matrices of the specification have about 15 digits.
    private static double GetTolerance(ColorSpace space) => space switch
    {
        ColorSpace.Hsl or ColorSpace.Hwb or ColorSpace.Oklch or ColorSpace.Lch => 1e-6,
        ColorSpace.Lab or ColorSpace.A98Rgb or ColorSpace.Rec2020 => 1e-7, // The curves of the last two are steep at zero.
        _ => 1e-9,
    };

    private static void AreEqual(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], tolerance * Math.Max(1, Math.Abs(expected[i])), message);
        }
    }

    private static void AreEqual(ReadOnlySpan<double?> expected, ReadOnlySpan<double?> actual, double tolerance, string message, int hue = -1)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i] is null, actual[i] is null, $"{message}, number {i}: {expected[i]} and not {actual[i]}");
            var difference = Math.Abs((expected[i] ?? 0) - (actual[i] ?? 0));
            difference = i == hue ? Math.Min(difference, 360 - difference) : difference;
            Assert.IsLessThanOrEqualTo(tolerance, difference, $"{message}, number {i}: {expected[i]} and not {actual[i]}");
        }
    }
}
