using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>Mixed directions (UAX #9).</summary>
[TestClass]
public sealed class BidiResolverTests
{
    // A character of each class, and where there is one, another one with two UTF-16 units.
    private static readonly Dictionary<string, (string Unit, string Pair)> s_characters = new()
    {
        ["L"] = ("a", "\U00010000"),
        ["R"] = ("\u05D0", "\U00010800"),
        ["AL"] = ("\u0627", "\U0001EE00"),
        ["EN"] = ("0", "\U0001D7CE"),
        ["ES"] = ("+", "+"),
        ["ET"] = ("#", "\U00011FDD"),
        ["AN"] = ("\u0661", "\U00010E60"),
        ["CS"] = (",", ","),
        ["NSM"] = ("\u0300", "\U0001D167"),
        ["BN"] = ("\u00AD", "\U000E0001"),
        ["B"] = ("\u2029", "\u2029"),
        ["S"] = ("\t", "\t"),
        ["WS"] = (" ", " "),
        ["ON"] = ("!", "\U0001F600"),
        ["LRE"] = ("\u202A", "\u202A"),
        ["RLE"] = ("\u202B", "\u202B"),
        ["PDF"] = ("\u202C", "\u202C"),
        ["LRO"] = ("\u202D", "\u202D"),
        ["RLO"] = ("\u202E", "\u202E"),
        ["LRI"] = ("\u2066", "\u2066"),
        ["RLI"] = ("\u2067", "\u2067"),
        ["FSI"] = ("\u2068", "\u2068"),
        ["PDI"] = ("\u2069", "\u2069"),
    };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Levels_AreThoseOfTheTestOfClasses(bool usePairs)
    {
        var resolver = new BidiResolver();
        var levels = Array.Empty<string>();
        var order = "";
        var count = 0;
        var failures = new List<string>();
        foreach (var line in UnicodeTestFile.ReadLines("BidiTest.txt"))
        {
            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                levels = line["@Levels:".Length..].Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
            {
                order = line["@Reorder:".Length..].Trim();
            }
            else
            {
                count++;
                var separator = line.IndexOf(';');
                var characters = line[..separator].Split(' ').Select(name => usePairs ? s_characters[name].Pair : s_characters[name].Unit).ToArray();
                var paragraphs = int.Parse(line.AsSpan(separator + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                for (var paragraph = 0; paragraph < 3; paragraph++)
                {
                    if ((paragraphs & 1 << paragraph) != 0)
                    {
                        Check(resolver, characters, paragraph == 0 ? null : (byte)(paragraph - 1), null, levels, order, line, failures);
                    }
                }
            }
        }
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(20)));
        Assert.AreEqual(490_846, count);
    }

    [TestMethod]
    public void Levels_AreThoseOfTheTestOfCharacters()
    {
        var resolver = new BidiResolver();
        var count = 0;
        var failures = new List<string>();
        foreach (var line in UnicodeTestFile.ReadLines("BidiCharacterTest.txt"))
        {
            count++;
            var fields = line.Split(';');
            var characters = fields[0].Split(' ').Select(UnicodeTestFile.ParseText).ToArray();
            byte? paragraphLevel = fields[1] == "2" ? null : byte.Parse(fields[1], CultureInfo.InvariantCulture);
            Check(resolver, characters, paragraphLevel, byte.Parse(fields[2], CultureInfo.InvariantCulture), fields[3].Split(' '), fields[4], line, failures);
        }
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(20)));
        Assert.AreEqual(91_707, count);
    }

    private static void Check(
        BidiResolver resolver, string[] characters, byte? paragraphLevel, byte? expectedParagraphLevel, string[] expectedLevels, string expectedOrder, string line, List<string> failures)
    {
        var text = string.Concat(characters);
        var properties = UnicodeTestFile.GetProperties(text);
        var levels = new byte[text.Length];
        var actualParagraphLevel = resolver.Resolve(text, properties, paragraphLevel, levels);
        BidiResolver.ApplyLineRules(properties, actualParagraphLevel, levels);

        // The order of the characters that have a level, and whether all units of a character have the same
        var kept = new List<int>();
        var keptLevels = new List<byte>();
        var isRight = expectedParagraphLevel is null || expectedParagraphLevel == actualParagraphLevel;
        for (int i = 0, position = 0; i < characters.Length; position += characters[i].Length, i++)
        {
            isRight &= levels[position] == levels[position + characters[i].Length - 1];
            if (expectedLevels[i] != "x")
            {
                isRight &= expectedLevels[i] == levels[position].ToString(CultureInfo.InvariantCulture);
                kept.Add(i);
                keptLevels.Add(levels[position]);
            }
        }
        var order = new int[kept.Count];
        BidiResolver.GetVisualOrder(keptLevels.ToArray(), order);
        isRight &= expectedOrder == string.Join(' ', order.Select(index => kept[index]));
        if (!isRight)
        {
            failures.Add($"{line} with level {paragraphLevel}: found {actualParagraphLevel}; {string.Join(' ', levels)}; {string.Join(' ', order.Select(index => kept[index]))}");
        }
    }

    [TestMethod]
    [DataRow(63, 1)]
    [DataRow(64, 0)]
    public void Brackets_AreNoPairs_WhenMoreThan63AreOpen(int count, int expected)
    {
        // The pair takes the direction of the letter before it, because the one inside has it too. As a character without a partner, the second
        // bracket is between two directions, and takes that of the paragraph.
        var text = "\u05D0(\u05D1)" + new string('(', count) + 'a';
        Assert.AreEqual(expected, GetLevels(text, 0)[3]);
    }

    [TestMethod]
    [DataRow("\u2067", 125)]
    [DataRow("\u2066", 124)]
    [DataRow("\u2068\u05D0", 125)]
    [DataRow("\u202B", 125)]
    [DataRow("\u202A", 124)]
    [DataRow("\u202E", 125)]
    public void Levels_StopAtTheHighestOne(string part, int expected)
    {
        var levels = GetLevels(string.Concat(Enumerable.Repeat(part, 200)) + "\u05D0a1", null);
        Assert.IsLessThanOrEqualTo(BidiResolver.MaxDepth + 1, levels.Max());
        Assert.IsGreaterThanOrEqualTo(expected, levels.Max());
    }

    [TestMethod]
    // Each one is a way to make a simple implementation read the text again and again.
    [DataRow("\u2068")]
    [DataRow("\u2068\u2069")]
    [DataRow("\u2067")]
    [DataRow("\u2067\u2069")]
    [DataRow("\u2067\u05D0")]
    [DataRow("\u202B")]
    [DataRow("\u202B\u202C")]
    [DataRow("(")]
    [DataRow("()")]
    [DataRow("(\u05D0)")]
    [DataRow("([{\u05D0")]
    [DataRow("#")]
    [DataRow("\u0300")]
    [DataRow("a\u05D0")]
    [DataRow("a\u05D00\u0661")]
    public void Levels_NeedTimeForTheLengthOnly(string part)
    {
        const int Length = 1 << 20;
        var repeated = string.Concat(Enumerable.Repeat(part, Length / part.Length));
        foreach (var text in new[] { repeated, repeated + new string('\u2069', Length), repeated + new string(')', Length) + '\u05D0' })
        {
            var time = LeastTime.Of(5.0, () =>
            {
                GetLevels(text, null);
                GetLevels(text, 1);
            });
            Assert.IsLessThan(5.0, time);
        }
    }

    [TestMethod]
    public void Levels_OfARandomText_DoNotDependOnTheTextBefore()
    {
        // The buffers of a resolver keep what a longer text left in them.
        var random = new Random(1);
        var used = new BidiResolver();
        var characters = s_characters.Values.Select(value => value.Unit).Concat(["(", ")", "[", "]"]).ToArray();
        for (var round = 0; round < 20_000; round++)
        {
            var text = string.Concat(random.GetItems(characters, random.Next(1, 40)));
            var properties = UnicodeTestFile.GetProperties(text);
            var expected = new byte[text.Length];
            var actual = new byte[text.Length];
            Assert.AreEqual(new BidiResolver().Resolve(text, properties, null, expected), used.Resolve(text, properties, null, actual));
            CollectionAssert.AreEqual(expected, actual);
        }
    }

    private static byte[] GetLevels(string text, byte? paragraphLevel)
    {
        var properties = UnicodeTestFile.GetProperties(text);
        var levels = new byte[text.Length];
        var level = new BidiResolver().Resolve(text, properties, paragraphLevel, levels);
        BidiResolver.ApplyLineRules(properties, level, levels);
        BidiResolver.GetVisualOrder(levels, new int[text.Length]);
        return levels;
    }
}
