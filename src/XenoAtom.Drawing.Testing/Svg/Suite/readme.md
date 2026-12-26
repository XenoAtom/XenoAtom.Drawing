# Files of the test suite of resvg

`resvg.zip` has 1,311 SVG files of [resvg](https://github.com/linebender/resvg) v0.51.0, from `crates/resvg/tests/tests`, and the picture that resvg draws of each one. They are unchanged, and under the [MIT license](LICENSE-MIT), one of the two that resvg offers. No package has them.

`eng/svg/pack.py` has chosen them from the 1,820 files of the suite. 22 files that show the logo of SVG are missing because the W3C has a license of its own for it, and so are 3 that would need them for a filter.

[`differences.txt`](differences.txt) has a line for each file whose picture is not the one of resvg: how much differs, what, and which side the specification supports. The test fails if a file differs more or less than its line says. resvg has made its pictures itself, to notice its own changes, so they are a hint and not the truth.

The other files that are missing test a reader of SVG more than a library that draws. For text, the reader takes what the library lays out, and has no layout of its own:

| What they need | Files |
| :--- | ---: |
| Text on a path, in columns, with decorations, with other baselines or with places for its letters | 239 |
| Markers | 99 |
| Text in another font than Noto Sans | 74 |
| `icc-color`, `enable-background` | 25 |
| SVG as an image | 23 |
| `context-fill`, `context-stroke` | 11 |
| GIF, WebP, svgz | 5 |
| DTD or entities | 4 |
| An address on the internet | 2 |
| A link to another SVG or CSS file | 2 |
