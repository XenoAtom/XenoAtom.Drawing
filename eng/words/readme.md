# Lists of words

This program writes the lists and the `third-party-notices.txt` of `src/XenoAtom.Drawing.Text.Words/`, from the files of [ICU](https://icu.unicode.org/) in `data/`.

```sh
dotnet run -c Release              # writes the lists and the notices
dotnet run -c Release -- --download # downloads the files again first
```

- [`data/sources.txt`](data/sources.txt) names the version, the address of each file and its SHA-256. The program stops if a file in `data/` is another one.
- **The words are those of ICU, unchanged.** The program sorts them and writes them as a graph, in which words with the same beginning or the same end share it. Brotli packs that.
- The notices have the text at the start of each file, with its license, and the license of ICU. They must be in the package: `dotnet pack` checks it.

**A new version of ICU:** change `Version` in `Program.cs`, and run with `--download`. Read what has changed in `third-party-notices.txt`, because a list can get other terms. Then run the tests.
