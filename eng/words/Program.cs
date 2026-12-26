// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using XenoAtom.Drawing.Text.Words;
using XenoAtom.Drawing.WordPacker;

const string Version = "79.1";
const string Address = $"https://raw.githubusercontent.com/unicode-org/icu/release-{Version}/";
const string LicenseFile = "LICENSE";

(string Name, string File, char FirstLetter)[] lists =
[
    ("Thai", "thaidict.txt", WordEdge.FirstThaiLetter),
    ("Lao", "laodict.txt", WordEdge.FirstLaoLetter),
    ("Khmer", "khmerdict.txt", WordEdge.FirstKhmerLetter),
    ("Burmese", "burmesedict.txt", WordEdge.FirstBurmeseLetter),
];

var dataFolder = Path.Combine(GetFolder(), "data");
var libraryFolder = Path.Combine(GetFolder(), "..", "..", "src", "XenoAtom.Drawing.Text.Words");
var sourcesFile = Path.Combine(dataFolder, "sources.txt");
if (args is ["--download"])
{
    await DownloadAsync();
}

var hashes = File.ReadLines(sourcesFile)
    .Where(line => !line.StartsWith('#'))
    .Select(line => line.Split("  "))
    .ToDictionary(fields => Path.GetFileName(fields[1]), fields => fields[0]);

var notices = new StringBuilder($"""
    XenoAtom.Drawing.Text.Words contains data of others: lists of words from ICU {Version}, https://github.com/unicode-org/icu/tree/release-{Version}

    The words are unchanged. The program eng/words of this repository sorts and packs them.


    """);
foreach (var (name, file, firstLetter) in lists)
{
    var (header, words) = WordFile.Parse(Read(file));
    notices.Append(CultureInfo.InvariantCulture, $"{new string('=', 100)}\n{name}: {file} of ICU, which starts with this text\n\n{header}\n");

    var builder = new WordGraphBuilder();
    foreach (var word in words.Select(word => word.Select(letter => GetLabel(letter, firstLetter)).ToArray()).Order(Comparer<byte[]>.Create((x, y) => x.AsSpan().SequenceCompareTo(y))))
    {
        builder.Add(word);
    }
    var edges = builder.Build();
    var bytes = MemoryMarshal.AsBytes<WordEdge>(edges); // The computers that run this count from the lowest byte.
    var packed = Compress([.. BitConverter.GetBytes(edges.Length), .. bytes]);
    File.WriteAllBytes(Path.Combine(libraryFolder, "Lists", name + ".words.br"), packed);
    Console.WriteLine($"{name}: {words.Count} words, the longest has {words.Max(word => word.Length)} units. {edges.Length} edges, {bytes.Length} bytes, {packed.Length} packed.");
}

var license = Encoding.UTF8.GetString(Read(LicenseFile)).ReplaceLineEndings("\n");
notices.Append(CultureInfo.InvariantCulture, $"{new string('=', 100)}\nThe license of ICU, for all of them\n\n{license[..license.IndexOf("\n-----", StringComparison.Ordinal)].TrimEnd()}\n");
File.WriteAllText(Path.Combine(libraryFolder, "third-party-notices.txt"), notices.ToString());

static byte GetLabel(char letter, char firstLetter) => WordEdge.GetLabel(letter, firstLetter) is var label and not WordEdge.NoLabel
    ? label
    : throw new InvalidOperationException($"The library does not know U+{(int)letter:X4} in a word that starts at U+{(int)firstLetter:X4}.");

// Reads a file and checks that it is the one of ICU.
byte[] Read(string name)
{
    using var stream = new BrotliStream(File.OpenRead(Path.Combine(dataFolder, name + ".br")), CompressionMode.Decompress);
    using var content = new MemoryStream();
    stream.CopyTo(content);
    var bytes = content.ToArray();
    return Convert.ToHexStringLower(SHA256.HashData(bytes)) == hashes[name] ? bytes : throw new InvalidOperationException($"{name} is not the file that {sourcesFile} names.");
}

static byte[] Compress(byte[] content)
{
    var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(content.Length)];
    return BrotliEncoder.TryCompress(content, compressed, out var length, quality: 11, window: 24)
        ? compressed[..length]
        : throw new InvalidOperationException("The data cannot be compressed.");
}

async Task DownloadAsync()
{
    var sources = new StringBuilder($"# ICU {Version}. The SHA-256 of each file, and its address. In this folder they are unchanged, each one compressed with Brotli.\n");
    using var client = new HttpClient();
    foreach (var address in lists.Select(list => $"{Address}icu4c/source/data/brkitr/dictionaries/{list.File}").Append(Address + LicenseFile))
    {
        var content = await client.GetByteArrayAsync(address);
        await File.WriteAllBytesAsync(Path.Combine(dataFolder, Path.GetFileName(address) + ".br"), Compress(content));
        sources.Append(CultureInfo.InvariantCulture, $"{Convert.ToHexStringLower(SHA256.HashData(content))}  {address}\n");
    }
    await File.WriteAllTextAsync(sourcesFile, sources.ToString());
}

static string GetFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
