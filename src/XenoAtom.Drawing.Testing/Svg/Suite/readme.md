# Files of the test suite of resvg

`resvg.zip` has 1,424 SVG files of [resvg](https://github.com/linebender/resvg) v0.51.0, from `crates/resvg/tests/tests`, and the picture that resvg draws of each one. They are unchanged, and under the [MIT license](LICENSE-MIT), one of the two that resvg offers. No package has them.

`eng/svg/pack.py` has chosen them from the 1,820 files of the suite. 22 files that show the logo of SVG are missing because the W3C has a license of its own for it, and so are 3 that would need them for a filter.

[`differences.txt`](differences.txt) has a line for each file whose picture is not the one of resvg: how much differs, what, and which side the specification supports. The test fails if a file differs more or less than its line says. resvg has made its pictures itself, to notice its own changes, so they are a hint and not the truth.

`XenoAtom.Drawing.Svg` reads them. The tests of that package have what the suite cannot show, such as text with places for its letters. These files are missing:

| What they need | Files |
| :--- | ---: |
| Text on a path, in columns, with decorations, with other baselines or with places for its letters | 239 |
| Text in another font than Noto Sans | 74 |
| `icc-color`, `enable-background` | 25 |
| SVG as an image | 24 |
| GIF, WebP, svgz | 5 |
| An address on the internet | 2 |
| A link to another SVG or CSS file | 2 |

# Files of web-platform-tests

`wpt.zip` has 423 tests of [web-platform-tests](https://github.com/web-platform-tests/wpt), the tests that browsers share, at commit `7044bdbb5896c941344bb8807916d4037c2c562e`. They are unchanged, and under the [3-clause BSD license](LICENSE-WPT). The font Ahem is from there too. No package has them.

Each test is a file with a reference: a second file that says the same in a simpler way, and has to look the same (`match`) or not (`mismatch`). `tests.txt` in the archive lists them. We draw both, so no picture of somebody else is needed. But a test finds nothing if both files are wrong in the same way.

`eng/svg/pack_wpt.py` has chosen them from the 492 SVG files with a reference in `svg`, `css/css-masking` and `css/filter-effects`.

[`wpt-differences.txt`](wpt-differences.txt) has a line for each file that fails without a word in `Omissions`. A file that fails and has an omission only counts.

| What the missing files need | Files |
| :--- | ---: |
| Scripts | 54 |
| A reference that is HTML | 7 |
| HTML in the file | 3 |
| Names that the server of the tests fills in | 2 |
| Animations | 2 |
| A reference that does not exist | 1 |
