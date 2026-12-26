// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Unicode;
using XenoAtom.Drawing.UnicodeGenerator;

const string Version = "18.0.0";
const int CodePointCount = UnicodeFile.CodePointCount;
const int SoftHyphen = 0xAD;

var folder = GetFolder();
UnicodeFile.DataFolder = Path.Combine(folder, "data");
var outputFolder = Path.Combine(folder, "..", "..", "src", "XenoAtom.Drawing.Text", "Unicode");

if (args is ["--download"])
{
    await DownloadAsync();
}

// ---------------------------------------------------------------- the properties of each code point

var bidiNames = UnicodeFile.ReadAliases("bc").ToDictionary(alias => alias.Long, alias => alias.Short);
var bidiClasses = UnicodeFile.ReadValues("DerivedBidiClass.txt");
var lineBreaks = UnicodeFile.ReadValues("LineBreak.txt");
var widths = UnicodeFile.ReadValues("EastAsianWidth.txt");
var categories = UnicodeFile.ReadValues("DerivedGeneralCategory.txt");
var graphemeBreaks = UnicodeFile.ReadValues("GraphemeBreakProperty.txt");
var wordBreaks = UnicodeFile.ReadValues("WordBreakProperty.txt");
var sentenceBreaks = UnicodeFile.ReadValues("SentenceBreakProperty.txt");
var orientations = UnicodeFile.ReadValues("VerticalOrientation.txt");
var joiningTypes = UnicodeFile.ReadValues("DerivedJoiningType.txt");
var conjunctBreaks = UnicodeFile.ReadProperty("DerivedCoreProperties.txt", "InCB");
var pictographics = UnicodeFile.ReadProperty("emoji-data.txt", "Extended_Pictographic");
var emoji = UnicodeFile.ReadProperty("emoji-data.txt", "Emoji");
var emojiPresentations = UnicodeFile.ReadProperty("emoji-data.txt", "Emoji_Presentation");
var emojiModifierBases = UnicodeFile.ReadProperty("emoji-data.txt", "Emoji_Modifier_Base");
var ignorables = UnicodeFile.ReadProperty("DerivedCoreProperties.txt", "Default_Ignorable_Code_Point");
var prevowels = UnicodeFile.ReadProperty("PropList.txt", "Logical_Order_Exception");
var scriptNames = UnicodeFile.ReadValues("Scripts.txt");

var bracketOffsets = new int[CodePointCount];
var openingBrackets = new bool[CodePointCount];
foreach (var (bracket, _, fields) in UnicodeFile.ReadRanges("BidiBrackets.txt"))
{
    bracketOffsets[bracket] = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture) - bracket;
    openingBrackets[bracket] = fields[1] == "o";
}

// The enum is public, so a script keeps its number: a new one comes after all others. The three values that are no script are the first ones, so that
// code can test them with one comparison.
var scriptFile = Path.Combine(outputFolder, "UnicodeScript.g.cs");
var scriptNumbers = Regex.Matches(File.ReadAllText(scriptFile), @"^    (\w+) = (\d+),", RegexOptions.Multiline)
    .ToDictionary(match => match.Groups[1].Value, match => int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
var scripts = UnicodeFile.ReadAliases("sc")
    .Where(script => scriptNames.Contains(script.Long))
    .OrderBy(script => scriptNumbers.GetValueOrDefault(GetName(script.Long), int.MaxValue))
    .ThenBy(script => script.Long, StringComparer.Ordinal)
    .ToList();
if (scripts.Index().Any(script => scriptNumbers.TryGetValue(GetName(script.Item.Long), out var number) && number != script.Index))
{
    throw new InvalidOperationException("A script would get another number.");
}
var scriptValues = scripts.Index().ToDictionary(script => script.Item.Long, script => (UnicodeScript)script.Index);
var scriptCodes = scripts.Index().ToDictionary(script => script.Item.Short, script => (byte)script.Index);

// Set 0 stands for the script alone.
var extensionSets = new List<string> { "" };
var extensions = new int[CodePointCount];
foreach (var (first, last, fields) in UnicodeFile.ReadRanges("ScriptExtensions.txt"))
{
    if (fields[0] == "<script>")
    {
        continue;
    }
    var set = extensionSets.IndexOf(fields[0]);
    if (set < 0)
    {
        set = extensionSets.Count;
        extensionSets.Add(fields[0]);
    }
    extensions.AsSpan(first, last - first + 1).Fill(set);
}

var properties = new ulong[CodePointCount];
for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
{
    var bidiClass = ParseEnum<BidiClass>(bidiNames.GetValueOrDefault(bidiClasses[codePoint], bidiClasses[codePoint]));
    properties[codePoint] = new CharacterProperties(
        bidiClass,
        bracketOffsets[codePoint],
        openingBrackets[codePoint],
        ResolveLineBreak(codePoint),
        widths[codePoint] is "F" or "W" or "H",
        ParseEnum<GraphemeBreakClass>(graphemeBreaks[codePoint]),
        ParseEnum<IndicConjunctBreak>(conjunctBreaks[codePoint]!),
        pictographics[codePoint] is not null,
        ParseEnum<WordBreakClass>(wordBreaks[codePoint]),
        emojiPresentations[codePoint] is not null,
        scriptValues[scriptNames[codePoint]],
        extensions[codePoint],
        ParseEnum<SentenceBreakClass>(sentenceBreaks[codePoint]),
        GetLineBreakGroup(codePoint),
        categories[codePoint][0] == 'L',
        ParseEnum<VerticalOrientation>(orientations[codePoint]),
        joiningTypes[codePoint] switch
        {
            "U" or "Non_Joining" => JoiningKind.None,
            "T" => JoiningKind.Transparent,
            "C" or "D" or "L" or "R" => JoiningKind.Joins,
            var type => throw new InvalidOperationException($"U+{codePoint:X4} has the unknown joining type {type}."),
        },
        emoji[codePoint] is not null,
        emojiModifierBases[codePoint] is not null,
        bidiClass is BidiClass.WS or BidiClass.S or BidiClass.B && lineBreaks[codePoint] != "GL"
            || ignorables[codePoint] is not null && codePoint is not (SoftHyphen or 0x115F or 0x1160 or 0x3164 or 0xFFA0)).Bits; // The last ones fill a Korean syllable.
}

// ---------------------------------------------------------------- the tables

// Equal characters share a record, equal blocks of 16 characters share a block, and equal groups of 32 blocks share a group.
var (recordIndices, records) = Deduplicate(properties, 1);
var (blockIndices, blocks) = Deduplicate(recordIndices, 1 << 4);
var (groupIndices, groups) = Deduplicate(blockIndices, 1 << 5);

var setOffsets = new List<int>();
var setScripts = new List<int>();
foreach (var set in extensionSets)
{
    setOffsets.Add(setScripts.Count);
    setScripts.AddRange(set.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(code => (int)scriptCodes[code]).Order());
}
setOffsets.Add(setScripts.Count);

const string Header = $"""
    // <auto-generated>
    // Written by eng/unicode from the Unicode Character Database {Version}. Do not edit it: see eng/unicode/readme.md.
    // The data are under the Unicode License V3, see third-party-notices.txt.
    // </auto-generated>

    namespace XenoAtom.Drawing.Text.Unicode;


    """;

var data = new StringBuilder(Header);
data.Append("internal static partial class UnicodeData\n{\n");
data.Append($"    /// <summary>The version of Unicode.</summary>\n    public const string Version = \"{Version}\";\n\n");
data.Append("    // A code point has the record Records[Blocks[Groups[GroupIndices[cp >> 9] * 32 + (cp >> 4 & 31)] * 16 + (cp & 15)]].\n");
AppendTable("byte", "GroupIndices", groupIndices.Select(index => Format(checked((byte)index))));
AppendTable("ushort", "Groups", groups.Select(Format));
AppendTable("ushort", "Blocks", blocks.Select(Format));
AppendTable("ulong", "Records", records.Select(record => $"0x{record:X}"));
data.Append("    // The set n of Script_Extensions has the scripts from ScriptSetOffsets[n] up to ScriptSetOffsets[n + 1].\n");
AppendTable("ushort", "ScriptSetOffsets", setOffsets.Select(Format));
AppendTable("byte", "ScriptSets", setScripts.Select(Format));
data.Append("    // The four letters of ISO 15924 for each script, the first one in the highest byte, as in OpenType.\n");
AppendTable("uint", "ScriptTags", scripts.Select(script => $"0x{(uint)(script.Short[0] << 24 | script.Short[1] << 16 | script.Short[2] << 8 | script.Short[3]):X8}"));
data.Length--;
data.Append("}\n");
File.WriteAllText(Path.Combine(outputFolder, "UnicodeData.g.cs"), data.ToString());

var scriptEnum = new StringBuilder(Header.Replace(".Unicode;", ";", StringComparison.Ordinal));
scriptEnum.Append("""
    /// <summary>A script, such as the Latin or the Arabic one: the property <c>Script</c> of UAX #24.</summary>
    /// <remarks>The numbers never change. A new version of Unicode adds its scripts at the end.</remarks>
    public enum UnicodeScript : byte
    {

    """);
foreach (var (index, script) in scripts.Index())
{
    var summary = script.Long switch
    {
        "Common" => "Characters that many scripts use, such as spaces, digits and most punctuation",
        "Inherited" => "Marks that have the script of the character before them",
        "Unknown" => "Characters that are not assigned, and those for private use",
        _ => script.Long.Replace('_', ' '),
    };
    scriptEnum.Append(CultureInfo.InvariantCulture, $"    /// <summary>{summary} (<c>{script.Short}</c>).</summary>\n    {GetName(script.Long)} = {index},\n\n");
}
scriptEnum.Length--;
scriptEnum.Append("}\n");
File.WriteAllText(scriptFile, scriptEnum.ToString());

var size = groupIndices.Length + (groups.Length + blocks.Length) * sizeof(ushort) + records.Length * sizeof(ulong)
    + setOffsets.Count * sizeof(ushort) + setScripts.Count + scripts.Count * sizeof(uint);
Console.WriteLine($"Unicode {Version}: {records.Length} records, {blocks.Length / 16} blocks, {groups.Length / 32} groups, {scripts.Count} scripts, {extensionSets.Count} sets. {size} bytes of tables.");

// LB1, and the classes that the rules split by another property.
LineBreakClass ResolveLineBreak(int codePoint)
{
    const int DottedCircle = 0x25CC;
    var category = categories[codePoint];
    var isFutureEmoji = category == "Cn" && pictographics[codePoint] is not null;
    var result = lineBreaks[codePoint] switch
    {
        "XX" when isFutureEmoji => LineBreakClass.ALPictographic,
        "AI" or "SG" or "XX" => LineBreakClass.AL,
        "CJ" => LineBreakClass.NS,
        "SA" when category is "Mn" or "Mc" => LineBreakClass.CM,
        "SA" when prevowels[codePoint] is not null => LineBreakClass.SAPrevowel,
        "QU" when category == "Pi" => LineBreakClass.QUInitial,
        "QU" when category == "Pf" => LineBreakClass.QUFinal,
        "ID" when isFutureEmoji => LineBreakClass.EB,
        var name => ParseEnum<LineBreakClass>(name),
    };
    // Rules that name a property beside a class rely on these.
    if (isFutureEmoji && result is not (LineBreakClass.EB or LineBreakClass.ALPictographic) || codePoint == DottedCircle && result != LineBreakClass.AL)
    {
        throw new InvalidOperationException($"U+{codePoint:X4} has the class {result}, which the split of the classes does not expect.");
    }
    return codePoint == DottedCircle ? LineBreakClass.DottedCircle : result;
}

// What the rules of CSS Text name beside the classes, see LineBreakGroup.
LineBreakGroup GetLineBreakGroup(int codePoint) => codePoint switch
{
    '!' or '/' or '|' => LineBreakGroup.KeepsLetter,
    0x2010 or 0x2013 => LineBreakGroup.Hyphen,
    0x301C or 0x30A0 => LineBreakGroup.EastAsianHyphen,
    0x3005 or 0x303B or 0x309D or 0x309E or 0x30FD or 0x30FE => LineBreakGroup.IterationMark,
    0x30FB or 0xFF1A or 0xFF1B or 0xFF65 or 0x203C or 0x2047 or 0x2048 or 0x2049 or 0xFF01 or 0xFF1F => LineBreakGroup.CenteredPunctuation,
    _ when lineBreaks[codePoint] == "CJ" => LineBreakGroup.SmallKana,
    _ when lineBreaks[codePoint] is "PO" or "PR" && widths[codePoint] is "A" or "F" or "W" => LineBreakGroup.WideAffix,
    _ => LineBreakGroup.None,
};

static string GetName(string name) => name.Replace("_", "");

static TEnum ParseEnum<TEnum>(string name) where TEnum : struct, Enum => Enum.Parse<TEnum>(GetName(name));

static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

void AppendTable(string type, string name, IEnumerable<string> values)
{
    data.Append($"    private static ReadOnlySpan<{type}> {name} =>\n    [\n");
    var line = new StringBuilder();
    foreach (var value in values)
    {
        if (line.Length + value.Length > 140)
        {
            data.Append("        ").Append(line).Append('\n');
            line.Clear();
        }
        line.Append(line.Length == 0 ? "" : " ").Append(value).Append(',');
    }
    data.Append("        ").Append(line).Append("\n    ];\n\n");
}

// Cuts values into blocks and keeps each different block once.
static (int[] Indices, T[] Blocks) Deduplicate<T>(T[] values, int blockLength) where T : unmanaged
{
    var known = new Dictionary<string, int>();
    var indices = new int[values.Length / blockLength];
    var blocks = new List<T>();
    for (var i = 0; i < indices.Length; i++)
    {
        var block = values.AsSpan(i * blockLength, blockLength);
        var key = Convert.ToHexString(System.Runtime.InteropServices.MemoryMarshal.AsBytes(block));
        if (!known.TryGetValue(key, out var index))
        {
            index = known.Count;
            known.Add(key, index);
            blocks.AddRange(block);
        }
        indices[i] = index;
    }
    return (indices, blocks.ToArray());
}

async Task DownloadAsync()
{
    string[] files =
    [
        // For the tables
        "BidiBrackets.txt", "DerivedCoreProperties.txt", "EastAsianWidth.txt", "LineBreak.txt", "PropertyValueAliases.txt", "PropList.txt",
        "ScriptExtensions.txt", "Scripts.txt", "VerticalOrientation.txt", "auxiliary/GraphemeBreakProperty.txt", "auxiliary/SentenceBreakProperty.txt",
        "auxiliary/WordBreakProperty.txt", "emoji/emoji-data.txt", "extracted/DerivedBidiClass.txt", "extracted/DerivedGeneralCategory.txt",
        "extracted/DerivedJoiningType.txt",
        // For the tests
        "BidiCharacterTest.txt", "BidiTest.txt", "auxiliary/GraphemeBreakTest.txt", "auxiliary/LineBreakTest.txt",
        "auxiliary/SentenceBreakTest.txt", "auxiliary/WordBreakTest.txt", "extracted/DerivedEastAsianWidth.txt", "extracted/DerivedLineBreak.txt",
    ];
    using var client = new HttpClient();
    await Parallel.ForEachAsync(files, async (file, cancellationToken) =>
    {
        var content = await client.GetByteArrayAsync($"https://www.unicode.org/Public/{Version}/ucd/{file}", cancellationToken);
        var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(content.Length)];
        if (!BrotliEncoder.TryCompress(content, compressed, out var length, quality: 11, window: 24))
        {
            throw new InvalidOperationException($"{file} cannot be compressed.");
        }
        await File.WriteAllBytesAsync(Path.Combine(UnicodeFile.DataFolder, Path.GetFileName(file) + ".br"), compressed.AsMemory(0, length), cancellationToken);
    });
}

static string GetFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
