using System.Diagnostics;
using System.Globalization;
using System.Text;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// The path data of SVG. Many texts are those of the tests of the W3C (web-platform-tests and the test suite of SVG 1.1, BSD license) and of
/// resvg and svgtypes (MIT license).
/// </summary>
[TestClass]
public sealed class SvgPathTests
{
    [TestMethod]
    // Each command, absolute and relative.
    [DataRow("M10 20L30 40", "M10 20 L30 40")]
    [DataRow("m10 20l30 40", "M10 20 L40 60")]
    [DataRow("M10 20H30h5V50v-5", "M10 20 L30 20 L35 20 L35 50 L35 45")]
    [DataRow("M1 2C3 4 5 6 7 8c1 1 2 2 3 3", "M1 2 C3 4 5 6 7 8 C8 9 9 10 10 11")]
    [DataRow("M1 2Q3 4 5 6q1 2 3 4", "M1 2 Q3 4 5 6 Q6 8 8 10")]
    [DataRow("M1 2L3 4Z", "M1 2 L3 4 Z")]
    [DataRow("M1 2z", "M1 2 Z")]
    [DataRow("M10-20A5.5.3-4 010-.1", "M10 -20 A5.5 0.3 -4 0 1 0 -0.1")]
    // More numbers repeat the command, and after a move they are lines.
    [DataRow("M 10 20 30 40 50 60 M 70 80 90 100", "M10 20 L30 40 L50 60 M70 80 L90 100")]
    [DataRow("m 30 40 110 120 -20 -130", "M30 40 L140 160 L120 30")]
    [DataRow("M 240 56 H 270 300 320 400", "M240 56 L270 56 L300 56 L320 56 L400 56")]
    [DataRow("M 20 140 h 10-20", "M20 140 L30 140 L10 140")]
    [DataRow("M140 20 v20 20", "M140 20 L140 40 L140 60")]
    [DataRow("M50 150 C50 50 200 50 200 150 200 50 350 50 350 150", "M50 150 C50 50 200 50 200 150 C200 50 350 50 350 150")]
    [DataRow("M50 325 q 75 -25 150 0 75 25 150 0", "M50 325 Q125 300 200 325 Q275 350 350 325")]
    [DataRow("M0 0a1 2 3 0 1 4 5 1 2 3 0 0 4 5", "M0 0 A1 2 3 0 1 4 5 A1 2 3 0 0 8 10")]
    // The first move is absolute. One after a closed contour starts at the start of that contour.
    [DataRow("m 100,100 L 150,150", "M100 100 L150 150")]
    [DataRow("M 50,50 L 100,50 m 0,50 L 150,150", "M50 50 L100 50 M100 100 L150 150")]
    [DataRow("M10 10h20v20z m5 5 h1", "M10 10 L30 10 L30 30 Z M15 15 L16 15")]
    [DataRow("M10 10h20v20z l1 2 z m5 5 h1", "M10 10 L30 10 L30 30 Z M10 10 L11 12 Z M15 15 L16 15")]
    [DataRow("M10 10m1 1m1 1h1", "M12 12 L13 12")]
    [DataRow("M 0 0 L 100 100 m 0 100 l 100 0 Z l 160 20 Z", "M0 0 L100 100 M100 200 L200 200 Z M100 200 L260 220 Z")]
    [DataRow("M 0 0 Z H 10", "M0 0 Z M0 0 L10 0")]
    [DataRow("M10 20 L 30 40 Z Z Z", "M10 20 L30 40 Z")]
    [DataRow("M 30 40 L 100 150 M 180 30 Z", "M30 40 L100 150 M180 30 Z")]
    // S and T reflect the last control point of their own kind, also of another S or T, and nothing else.
    [DataRow("M0 50C25 0 50 0 75 50S125 100 150 50", "M0 50 C25 0 50 0 75 50 C100 100 125 100 150 50")]
    [DataRow("M0 0s1 2 3 4 5 6 7 8", "M0 0 C0 0 1 2 3 4 C5 6 8 10 10 12")]
    [DataRow("M0 0Q1 2 3 4S5 6 7 8", "M0 0 Q1 2 3 4 C3 4 5 6 7 8")]
    [DataRow("M0 0C1 2 3 4 5 6L7 7S5 6 7 8", "M0 0 C1 2 3 4 5 6 L7 7 C7 7 5 6 7 8")]
    [DataRow("M0 0C1 2 3 4 5 6ZS5 6 7 8", "M0 0 C1 2 3 4 5 6 Z M0 0 C0 0 5 6 7 8")]
    [DataRow("M0 0C1 2 3 4 5 6M5 6S5 6 7 8", "M0 0 C1 2 3 4 5 6 M5 6 C5 6 5 6 7 8")]
    [DataRow("M 0,100 Q 25,75 50,100 T 100,100 150 100", "M0 100 Q25 75 50 100 Q75 125 100 100 Q125 75 150 100")]
    [DataRow("M172 193q-100 50 0 50t1 2", "M172 193 Q72 243 172 243 Q272 243 173 245")]
    [DataRow("M 20 50 T 50 50 80 50", "M20 50 Q20 50 50 50 Q80 50 80 50")]
    [DataRow("M0 0C1 2 3 4 5 6T7 8", "M0 0 C1 2 3 4 5 6 Q5 6 7 8")]
    [DataRow("M0 0Q1 2 3 4H5T7 8", "M0 0 Q1 2 3 4 L5 4 Q5 4 7 8")]
    [DataRow("M0 0Q1 2 3 4A5 5 0 0 1 3 4T7 8", "M0 0 Q1 2 3 4 Q3 4 7 8")]
    // A flag is one character, also without anything after it.
    [DataRow("M0 0a1,1 0 01.5.5", "M0 0 A1 1 0 0 1 0.5 0.5")]
    [DataRow("M 100 100 h -25 a 25 25 0 1125 25 z", "M100 100 L75 100 A25 25 0 1 1 100 125 Z")]
    [DataRow("M 100 100 h -25 a 25 25 0 10 -25 25 z", "M100 100 L75 100 A25 25 0 1 0 50 125 Z")]
    [DataRow("M 100 100 h -25 a 25 25 0 1 1-25 -25 z", "M100 100 L75 100 A25 25 0 1 1 50 75 Z")]
    [DataRow("M0 0a5 5 0 00-1-1 5 5 0 1,0,2,2", "M0 0 A5 5 0 0 0 -1 -1 A5 5 0 1 0 1 1")]
    // Arcs that are lines or nothing, with radii that are too small, or with a sign that does not matter.
    [DataRow("M 200,250 A 0,0 0 0,1 300,250", "M200 250 L300 250")]
    [DataRow("m 10 20 a 0 20 30 1 0 40 50 l 10 10", "M10 20 L50 70 L60 80")]
    [DataRow("m 10 20 l 10 10 a 10 0 0 0 1 40 50", "M10 20 L20 30 L60 80")]
    [DataRow("M 50 50 A 5 5 0 0 1 50 50", "")]
    [DataRow("M 50 50 A 5 5 0 0 1 50 50 L 60 60", "M50 50 L60 60")]
    [DataRow("M0 0A1 1 0 0 1 10 0", "M0 0 A5 5 0 0 1 10 0")]
    [DataRow("M 200,300 A -50,50 0 0,1 300,300", "M200 300 A50 50 0 0 1 300 300")]
    [DataRow("M 0 0 A 50 25 405 0 1 9 9", "M0 0 A50 25 45 0 1 9 9")]
    [DataRow("M 10 50 L 10 10 L 50 10 z A 5 5 0 0 1 150 150", "M10 50 L10 10 L50 10 Z M10 50 A5 5 0 0 1 150 150")]
    // Numbers.
    [DataRow("M.5.5L.25.75", "M0.5 0.5 L0.25 0.75")]
    [DataRow("M 1.2.3.4.5", "M1.2 0.3 L0.4 0.5")]
    [DataRow("M1e-3-2L1E2+3.5e+1", "M0.001 -2 L100 35")]
    [DataRow("M 1e2-1e2 5e0,10e0", "M100 -100 L5 10")]
    [DataRow("M 10-20+30-40", "M10 -20 L30 -40")]
    [DataRow("M0001 -000.5L1e0000001 1e-00", "M1 -0.5 L10 1")]
    // Spaces and commas.
    [DataRow("M \t\n\r\f 100 \t\n\r\f 100 \t\n\r\f L \t\n\r\f 200 \t\n\r\f 200", "M100 100 L200 200")]
    [DataRow("   \t\n\r  M 100,100 L 200,200   \t\n\r  ", "M100 100 L200 200")]
    [DataRow("M 100 , 100 , 200 ,200, 300 300", "M100 100 L200 200 L300 300")]
    [DataRow("M1 2 z z L3 4", "M1 2 Z M1 2 L3 4")]
    // Nothing to draw is no error.
    [DataRow("", "")]
    [DataRow(" \n ", "")]
    [DataRow("M 10 20", "")]
    [DataRow("M10 20L30 40M50 60", "M10 20 L30 40")]
    public void ValidText_GivesThePath(string text, string expected)
    {
        Assert.IsTrue(GeometryPath.TryParse(text, out var path, out var errorPosition), $"Error at {errorPosition}");
        Assert.AreEqual(-1, errorPosition);
        CheckEqual(Build(expected), path);
        CheckEqual(path, GeometryPath.Parse(text));
        Assert.IsTrue(GeometryPath.TryParse(text, out var same));
        CheckEqual(path, same);
    }

    [TestMethod]
    // A command that is none, or not at the start.
    [DataRow("^none", "")]
    [DataRow("^# invalid", "")]
    [DataRow("^L 20 30", "")]
    [DataRow("  ^z", "")]
    [DataRow("^10 20", "")]
    [DataRow("^BOGUS M10,10 L70,10", "")]
    [DataRow("M10,10 L70,10 L40,50 ^BOGUS L20,40", "M10 10 L70 10 L40 50")]
    [DataRow("M 10,310 L 50,310 ^X 60,310 Y 70,310", "M10 310 L50 310")]
    [DataRow("m 0 0 l 3 -4 z ^# ignored suffix v 123", "M0 0 L3 -4 Z")]
    [DataRow("M 20 100 H 40^#90", "M20 100 L40 100")]
    [DataRow("M0 0L1 1^é", "M0 0 L1 1")]
    // Numbers are missing, and all complete segments before stay.
    [DataRow("^q", "")]
    [DataRow("M^", "")]
    [DataRow("M 10^", "")]
    [DataRow("M10,10 L20,20,30^", "M10 10 L20 20")]
    [DataRow("m 0 0 l -9 11 -123 ^z # ignore last l parameter", "M0 0 L-9 11")]
    [DataRow("M 10,360 L 50,360 L 60 ^L 100,360", "M10 360 L50 360")]
    [DataRow("M 0,0 L 50,50 C 60,40 70,60 80,50 C 90,40 100,60^", "M0 0 L50 50 C60 40 70 60 80 50")]
    [DataRow("M 0,0 L 50,50 C 60,40 70,60 80,50 90,40 100,60^", "M0 0 L50 50 C60 40 70 60 80 50")]
    [DataRow("M0 0Q1 2 3^z", "M0 0")]
    [DataRow("M0 0L1 1A1 1 0 0 1 5^", "M0 0 L1 1")]
    // Commas.
    [DataRow("M^,10 20", "")]
    [DataRow("M10,^,20", "")]
    [DataRow("M10 20,^L30 40", "")]
    [DataRow("M10 20L30 40, ^", "M10 20 L30 40")]
    [DataRow("M10 20L30 40^;50 60", "M10 20 L30 40")]
    // Nothing follows the letter that closes a contour but another letter.
    [DataRow("M 0 0 L1 1 Z ^2", "M0 0 L1 1 Z")]
    [DataRow("M 0 0 L1 1 Z^,L2 2", "M0 0 L1 1 Z")]
    // Flags are 0 or 1.
    [DataRow("M 10,210 L 50,210 A 25,25 0 ^2,1 100,210", "M10 210 L50 210")]
    [DataRow("M120,200 h25 a25,25 0 1 ^-1 -25,-25 z", "M120 200 L145 200")]
    [DataRow("M280,120 h25 a25,25 0 ^6 0 -25,25 z", "M280 120 L305 120")]
    [DataRow("M280,200 h25 a25 25 0 1 ^7 -25 -25 z", "M280 200 L305 200")]
    [DataRow("M200,200 h-25 a25,2501 025,^-25 z", "M200 200 L175 200")]
    [DataRow("M0 0L1 1A5 5 0 1^", "M0 0 L1 1")]
    // Numbers that are none. A point needs a digit after it, as in SVG 2 and in browsers.
    [DataRow("M\t.^", "")]
    [DataRow("M 10,10 L 50,50 L 23.^,100", "M10 10 L50 50")]
    [DataRow("M 0,0 L 15.^ 20", "M0 0")]
    [DataRow("M0 0L1.^e5 2", "M0 0")]
    [DataRow("M0 0L+^-5 2", "M0 0")]
    [DataRow("M0 0L-^", "M0 0")]
    [DataRow("M0 0L1 5^e", "M0 0 L1 5")]
    [DataRow("M0 0L1^e+ 5", "M0 0")]
    [DataRow("M0 0L^NaN 5", "M0 0")]
    [DataRow("M0 0L^∞ 5", "M0 0")]
    [DataRow("M0 0L^٣ 5", "M0 0")]
    // Everything in a path is finite, so numbers can be too large.
    [DataRow("M0 0L1 1L5 ^1e309", "M0 0 L1 1")]
    [DataRow("M0 0L1 1L5 ^-2e99999999999999999999", "M0 0 L1 1")]
    [DataRow("M1e308 0L0 1l5 5M1e308 1l5 5 ^1e308 5", "M1e308 0 L0 1 L5 6 M1e308 1 L1e308 6")]
    [DataRow("M0 0Q-1e308 0 1e308 0T^5 5", "M0 0 Q-1e308 0 1e308 0")]
    [DataRow("M-1e308 0A^1e308 1e308 0 1 1 1e308 0", "")]
    public void AnError_KeepsWhatIsBeforeIt(string markedText, string expected)
    {
        var position = markedText.IndexOf('^');
        var text = markedText.Remove(position, 1);
        Assert.IsFalse(GeometryPath.TryParse(text, out var path, out var errorPosition));
        Assert.AreEqual(position, errorPosition);
        CheckEqual(Build(expected), path);
        Assert.IsFalse(GeometryPath.TryParse(text, out var same));
        CheckEqual(path, same);

        var exception = Assert.ThrowsExactly<FormatException>(() => GeometryPath.Parse(text));
        Assert.Contains($"at index {position}.", exception.Message);
    }

    [TestMethod]
    [DataRow("M0 0L1 x", "The SVG path has an error at index 7. Expected a number, but there is `x`.")]
    [DataRow("M0 0L1", "The SVG path has an error at index 6. Expected a number, but the text ends.")]
    [DataRow("M0 0 hello", "The SVG path has an error at index 6. Expected a number, but there is `ello`.")]
    [DataRow("M0 0 12345678901234567890", "The SVG path has an error at index 25. Expected a number, but the text ends.")]
    [DataRow("none", "The SVG path has an error at index 0. Expected `M` or `m`, because each path starts with a move, but there is `none`.")]
    [DataRow("M0 0A1 1 0 2 0 5 5 and much more", "The SVG path has an error at index 11. Expected a flag, `0` or `1`, but there is `2 0 5 5 and much...`.")]
    [DataRow("M0 0z5", "The SVG path has an error at index 5. Expected a command, one of the letters `MZLHVCSQTA`, but there is `5`.")]
    [DataRow("M0 1e999", "The SVG path has an error at index 3. Expected a number that is not too large, but there is `1e999`.")]
    public void TheMessage_SaysWhatIsWrong(string text, string message)
        => Assert.AreEqual(message, Assert.ThrowsExactly<FormatException>(() => GeometryPath.Parse(text)).Message);

    [TestMethod]
    public void Text_IsShort()
    {
        var path = new PathBuilder().MoveTo(new(0, 50)).QuadraticTo(new(50, 0), new(100, 50)).CubicTo(new(1, 2), new(-3, 0.5), new(1e-7, 1e20)).Close()
            .LineTo(new(-0.0, 1.0 / 3)).Build();
        Assert.AreEqual("M0 50Q50 0 100 50C1 2 -3 0.5 1E-07 1E+20ZM0 50L-0 0.3333333333333333", path.ToSvgString());
        Assert.AreEqual("", GeometryPath.Empty.ToSvgString());
        Assert.AreEqual("", new PathBuilder().MoveTo(default).LineTo(new(double.NaN, 0)).Build().ToSvgString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("de-DE")]
    [DataRow("fa-IR")]
    [DataRow("sv-SE")]
    public void WrittenAndRead_IsTheSamePath(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // Other signs, commas, and digits.
            var changed = (CultureInfo)CultureInfo.GetCultureInfo(culture).Clone();
            changed.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = changed;
            var random = new RandomNumbers(culture.Length);
            for (var round = 0; round < 500; round++)
            {
                var path = CreateRandomPath(random, () => NextCoordinate(random));
                var text = path.ToSvgString();
                Assert.IsTrue(GeometryPath.TryParse(text, out var actual, out var position), $"Error at {position}: {text}");
                CheckEqual(path, actual);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void Numbers_AreTheNearestOnes()
    {
        // The reader has a faster way of its own for short numbers.
        var random = new RandomNumbers(5);
        var digits = new StringBuilder();
        for (var round = 0; round < 100_000; round++)
        {
            digits.Clear();
            digits.Append(random.NextInt(3) switch { 0 => "-", 1 => "+", _ => "" });
            var whole = random.NextInt(12);
            var decimals = random.NextInt(whole == 0 ? 11 : 12);
            AppendDigits(whole);
            if (decimals > 0 || whole == 0)
            {
                digits.Append('.');
                AppendDigits(Math.Max(decimals, 1));
            }
            if (random.NextInt(2) == 0)
            {
                digits.Append(random.NextInt(2) == 0 ? 'e' : 'E').Append(random.NextInt(3) switch { 0 => "-", 1 => "+", _ => "" }).Append(random.NextInt(30).ToString(CultureInfo.InvariantCulture));
            }
            Check(digits.ToString());
        }

        foreach (var text in new[]
        {
            "9007199254740992", "9007199254740993", "9007199254740991e22", "9007199254740993e22", "9007199254740991e-22", "1e22", "1e23", "1e-22", "1e-23", "-0", "-.0e5", "0e999999999999",
            "1.7976931348623157e308", "4.9e-324", "2.4703282292062327e-324", "2.4703282292062328e-324", "1e-999999999999", "0000000000000000000000001", "0.00000000000000000000000001",
            "18446744073709551616", "18446744073709551617.5", "1" + new string('0', 300), "." + new string('0', 5000) + "1e5001", "1" + new string('0', 5000) + "e-5000",
            "0." + new string('3', 1000), "1e00000000000000000005", "1e+0000", "1e-4294967301", "1e-18446744073709551621", "1.00000000000000011102230246251565404236316680908203125", "1.00000000000000011102230246251565404236316680908203126",
        })
        {
            Check(text);
        }

        static void Check(string text)
        {
            var expected = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            var path = GeometryPath.Parse($"M{text},0L0,0");
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(path.Points[0].X), text);
        }

        void AppendDigits(int count)
        {
            for (var i = 0; i < count; i++)
            {
                // Many zeros and nines, where rounding is difficult.
                digits.Append(random.NextInt(3) switch { 0 => '0', 1 => '9', _ => (char)('0' + random.NextInt(10)) });
            }
        }
    }

    [TestMethod]
    public void AnyText_GivesAFinitePath()
    {
        // Pieces of paths in any order: many are valid for a while.
        string[] pieces =
        [
            "M", "m", "L", "l", "H", "h", "V", "v", "C", "c", "S", "s", "Q", "q", "T", "t", "A", "a", "Z", "z", " ", ",", " ", ",", "0", "1", "2", "-3", "+4", ".5", "6.", "-.7e1", "1e",
            "1e308", "-1e308", "1e309", "1e-320", "e", "-", "+", ".", "\n", "\0", "é", "\ud800", "01", "10 20", "1,1 0 01.5.5", "5 5 0 0 1 9 9", "1 2 3 4 5 6 7 8 9 10",
        ];
        var random = new RandomNumbers(6);
        var text = new StringBuilder();
        var validCount = 0;
        for (var round = 0; round < 50_000; round++)
        {
            text.Clear().Append(random.NextInt(20) == 0 ? "" : "M1 2");
            for (var i = random.NextInt(12); i > 0; i--)
            {
                text.Append(pieces[random.NextInt(pieces.Length)]);
                if (random.NextInt(2) == 0)
                {
                    text.Append(' ');
                }
            }

            var value = text.ToString();
            var isValid = GeometryPath.TryParse(value, out var path, out var position);
            Assert.IsTrue(path.IsFinite, value);
            CheckEqual(path, GeometryPath.Parse(path.ToSvgString()));
            Assert.AreEqual(isValid, position == -1, value);
            if (isValid)
            {
                validCount++;
                continue;
            }

            // The text before the error draws the same, except that its last number can be incomplete.
            Assert.IsTrue(position >= 0 && position <= value.Length, value);
            GeometryPath.TryParse(value.AsSpan(0, position), out var before);
            CheckEqual(before, path);
        }
        Assert.IsTrue(validCount > 1000, $"{validCount}");
    }

    [TestMethod]
    public void LongText_TakesATimeOfItsLength()
    {
        // Each of them would take minutes or hours if something started again for each character.
        const int count = 1_000_000;
        var random = new RandomNumbers(7);
        var builder = new PathBuilder().MoveTo(default);
        for (var i = 0; i < count / 10; i++)
        {
            builder.LineTo(new(random.NextFinite(), random.NextFinite()));
        }
        var lines = builder.Build();
        var watch = Stopwatch.StartNew();
        CheckEqual(lines, GeometryPath.Parse(lines.ToSvgString()));
        foreach (var (start, repeated, isValid) in new[]
        {
            ("M0 0", " ", true), ("M0 0", ",", false), ("M0 0L1", "1", false), ("M0 0L1 0.", "1", true), ("M0 0L1 1e", "1", false), ("M0 0L1 1e-", "1", true), ("M0 0", "z", true), ("", "M0 0", true),
            ("M0 0", "a1 1 0 011 1", true), ("M0 0", "-", false), ("M0 0", "1e", false), ("M0 0", " .5", true), ("M0 0", "t1 1", true),
        })
        {
            var text = start + string.Concat(Enumerable.Repeat(repeated, count));
            Assert.AreEqual(isValid, GeometryPath.TryParse(text, out _), $"{start} and many {repeated}");
        }
        Assert.IsLessThan(30, watch.Elapsed.TotalSeconds);
    }

    // The expected paths have one simple form: a letter with its numbers behind it, and nothing relative. The builder makes the arcs.
    private static GeometryPath Build(string text)
    {
        var builder = new PathBuilder();
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length;)
        {
            var verb = parts[i][0];
            parts[i] = parts[i][1..];
            switch (verb)
            {
                case 'M':
                    builder.MoveTo(Point());
                    break;
                case 'L':
                    builder.LineTo(Point());
                    break;
                case 'Q':
                    builder.QuadraticTo(Point(), Point());
                    break;
                case 'C':
                    builder.CubicTo(Point(), Point(), Point());
                    break;
                case 'A':
                    builder.ArcTo(new(Number(), Number()), Number() * (Math.PI / 180), Number() == 1 ? ArcSize.Large : ArcSize.Small, (SweepDirection)Number(), Point());
                    break;
                default:
                    Assert.AreEqual('Z', verb);
                    builder.Close();
                    i++;
                    break;
            }

            PointF64 Point() => new(Number(), Number());

            double Number() => double.Parse(parts[i++], CultureInfo.InvariantCulture);
        }
        return builder.Build();
    }

    private static GeometryPath CreateRandomPath(RandomNumbers random, Func<double> next)
    {
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = random.NextInt(10); i >= 0; i--)
        {
            switch (random.NextInt(5))
            {
                case 0:
                    builder.MoveTo(Next());
                    break;
                case 1:
                    builder.LineTo(Next());
                    break;
                case 2:
                    builder.QuadraticTo(Next(), Next());
                    break;
                case 3:
                    builder.CubicTo(Next(), Next(), Next());
                    break;
                default:
                    builder.Close();
                    break;
            }
        }
        return builder.Build();

        PointF64 Next() => new(next(), next());
    }

    // Any finite number, also with random bits.
    private static double NextCoordinate(RandomNumbers random)
    {
        while (true)
        {
            var value = random.NextInt(2) == 0 ? random.NextAny() : BitConverter.Int64BitsToDouble((long)random.NextInt(int.MaxValue) << 33 ^ (long)random.NextInt(int.MaxValue) << 16 ^ random.NextInt(int.MaxValue));
            if (double.IsFinite(value))
            {
                return value;
            }
        }
    }

    // Each bit counts, also the sign of a zero.
    private static void CheckEqual(GeometryPath expected, GeometryPath actual)
    {
        if (!GeometryPath.ContentComparer.Equals(expected, actual))
        {
            Assert.Fail($"Expected `{expected.ToSvgString()}`, but it is `{actual.ToSvgString()}`");
        }
    }
}
