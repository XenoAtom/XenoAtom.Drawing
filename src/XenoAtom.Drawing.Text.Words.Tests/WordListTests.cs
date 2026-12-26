using System.Security.Cryptography;

namespace XenoAtom.Drawing.Text.Words.Tests;

[TestClass]
public sealed class WordListTests
{
    [TestMethod]
    public void EachList_HasTheWordsOfItsFile_AndNoOthers()
    {
        foreach (var (script, name, firstLetter, _) in WordData.Lists)
        {
            var words = WordData.Get(script).Words;
            var list = new WordList(name, firstLetter);
            var found = new HashSet<string>();
            AddWords(list, 0, "", firstLetter, found);
            Assert.IsGreaterThan(20_000, words.Count);
            Assert.AreEqual("", string.Join(' ', words.Except(found).Take(10)), $"{name}, missing");
            Assert.AreEqual("", string.Join(' ', found.Except(words).Take(10)), $"{name}, not in the file");
        }

        static void AddWords(WordList list, int place, string start, char firstLetter, HashSet<string> found)
        {
            for (var i = 0; i < 0xA2; i++)
            {
                var letter = i switch { 0xA0 => '\u200C', 0xA1 => '\u200D', _ => (char)(firstLetter + i) };
                var next = place;
                if (list.TryMove(ref next, [letter], 0, out var isWord))
                {
                    var word = start + letter;
                    if (isWord)
                    {
                        found.Add(word);
                    }
                    if (next >= 0)
                    {
                        AddWords(list, next, word, firstLetter, found);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void TheFiles_AreThoseOfIcu()
    {
        var sources = File.ReadLines(WordData.GetPath("sources.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split("  ")).ToArray();
        Assert.HasCount(WordData.Lists.Length + 1, sources);
        foreach (var source in sources)
        {
            Assert.AreEqual(source[0], Convert.ToHexStringLower(SHA256.HashData(WordData.Read(Path.GetFileName(source[1])))), source[1]);
        }
    }

    [TestMethod]
    public void TheNotices_HaveTheLicenseOfEachList()
    {
        var notices = File.ReadAllText(WordData.GetPath("third-party-notices.txt")).ReplaceLineEndings("\n");
        foreach (var (script, name, _, _) in WordData.Lists)
        {
            var header = WordData.Get(script).Header;
            Assert.Contains("Copyright", header, name);
            Assert.Contains(header, notices, name);
        }
        Assert.Contains("Redistribution and use in source and binary forms", WordData.Get(UnicodeScript.Lao).Header);
        Assert.Contains("Redistribution and use in source and binary forms", WordData.Get(UnicodeScript.Myanmar).Header);
        Assert.Contains("https://code.google.com/p/my-l10n/", notices);
        Assert.Contains("http://sourceforge.net/projects/ncsoft/", notices);
        Assert.Contains("UNICODE LICENSE V3", notices);
        Assert.Contains("authorization of the copyright holder.", notices); // Its last line
    }
}
