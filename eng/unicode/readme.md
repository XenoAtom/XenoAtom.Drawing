# Tables of Unicode

This program writes `UnicodeData.g.cs` and `UnicodeScript.g.cs` of `src/XenoAtom.Drawing.Text/Unicode/`, from the files of the Unicode Character Database in `data/`.

```sh
dotnet run -c Release              # writes the tables
dotnet run -c Release -- --download # downloads the files again first
```

- The files are those of <https://www.unicode.org/Public/18.0.0/ucd/>, unchanged, each one compressed with Brotli. The tests of `XenoAtom.Drawing.Text` use them too: they compare the tables with the files, and run all test lines of Unicode.
- They are under the [Unicode License V3](license.txt). The package has this license in `third-party-notices.txt`, because the tables come from the files.

**A new version of Unicode:** change `Version` in `Program.cs`, run with `--download`, and look for changed rules at the end of UAX [#9](https://www.unicode.org/reports/tr9/#Modifications), [#14](https://www.unicode.org/reports/tr14/#Modifications), [#24](https://www.unicode.org/reports/tr24/#Modifications) and [#29](https://www.unicode.org/reports/tr29/#Modifications). Then run the tests, and change the version here and in `third-party-notices.txt`.
