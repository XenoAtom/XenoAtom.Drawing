# The files of the SVG test

`pack.py` writes `src/XenoAtom.Drawing.Testing/Svg/Suite/resvg.zip`: the files of the test suite of [resvg](https://github.com/linebender/resvg) that our reader can understand, now or later. The [readme of the archive](../../src/XenoAtom.Drawing.Testing/Svg/Suite/readme.md) says what is in it and what is missing.

The files come from the internet. So unpack them into a new, empty folder outside of the repository, run nothing of them, and start Python with `-I`:

```sh
curl -sSL -o resvg.tar.gz https://codeload.github.com/linebender/resvg/tar.gz/refs/tags/v0.51.0
echo 'ea1217acbbc07a5260ebf824503cb75d4080493485235cbe67f97e7921b076ba  resvg.tar.gz' | shasum -a 256 -c -
mkdir suite && tar -xzf resvg.tar.gz -C suite
python3 -I eng/svg/pack.py suite/resvg-0.51.0/crates/resvg/tests/tests
```
