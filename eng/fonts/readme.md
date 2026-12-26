# Fonts for the tests and the Gallery

`subset.sh` writes the fonts in `src/XenoAtom.Drawing.Testing/Fonts/` and in `samples/Gallery/Fonts/`. Each one is a small part of a free font: the characters that are used, with their OpenType features. No package has them.

```sh
eng/fonts/subset.sh # needs curl, shasum and hb-subset; the fonts here come from HarfBuzz 15.0.0
```

| Font | What it is for |
| :--- | :--- |
| `NotoSans` | Latin with accents, some Greek and Cyrillic. Axes for weight and width, ligatures with carets, other letters for Romanian and Serbian |
| `NotoSansMono` | ASCII with letters of the same width, for the scene of an editor. No axes |
| `Inter` | An axis for the optical size, and arrows that depend on the characters around |
| `NotoNaskhArabic` | Letters that join. An axis for the weight |
| `NotoSansHebrew` | Letters with points |
| `NotoSansDevanagari` | Conjuncts, and vowels that move before their consonant |
| `NotoSansThai` | Marks over marks, and a vowel that splits |
| `NotoSansJP` | Han, kana and their punctuation. No axes |
| `NotoColorEmoji-COLRv1` | Emoji as layers with gradients: skin tones, a family with ZWJ, a flag, keycaps |
| `NotoColorEmoji-CBDT` | The same emoji as bitmaps. No outlines |

The Gallery shows them too, and has some of its own:

| Font | What it is for |
| :--- | :--- |
| `Outfit` | The titles of the pages |
| `Fraunces`, `Fraunces-Italic` | A serif with axes for the optical size, the weight and the softness |
| `Recursive` | An axis for the slant |
| `NotoSansGreekCyrillic` | The Greek and the Russian alphabet |
| `Greeting-…` | One word each, in eight more scripts |
| `Emoji` | Twenty things and animals, with gradients |

- The sources are <https://github.com/google/fonts> and <https://github.com/googlefonts/noto-emoji>, at the commits in the script, which checks their SHA-256.
- All are under the [SIL Open Font License 1.1](../../src/XenoAtom.Drawing.Testing/Fonts/OFL.txt), which allows modified versions under the same license. The ones of the Gallery have their copyrights in [license.txt](../../samples/Gallery/Fonts/license.txt). The reserved name `Source` of the Chinese, Japanese and Korean ones is not used.
- `shape.cs` writes the expected results of the shaping tests with the tool `hb-shape`, for the texts in `shaping-cases.txt`: `dotnet run eng/fonts/shape.cs`. Run it after `subset.sh`, because other characters change the numbers of the glyphs.
