# XenoAtom.Drawing documentation

This project is in development.

## Read first

1. **[Drawing](drawing.md)**: the first program, shapes, clips and pictures.
2. **[Values](primitives.md)**: rectangles, matrices and colors. Four things there are different from many other libraries: the four numbers of a rectangle are its edges, angles are in radians, `first * second` does `first` first, and the numbers of a `Color` are linear light.
3. **[Text](text.md)**: a string on the screen, its size, several lines, and what an editor needs.
4. **[Drawing with the GPU](vulkan.md)**: a window, a file, and what makes it fast.

## What you draw

- **[Paths and strokes](paths.md)**: lines and curves, joins, caps and dashes, and what is below the mouse.
- **[Paints](paints.md)**: gradients and patterns.
- **[Images](images.md)**: bitmaps, how they are scaled, borders in nine parts, and pixels that change.
- **[Layers](layers.md)**: an opacity for several shapes, blend modes and masks.
- **[Effects](effects.md)**: shadows, blur, frosted glass and other colors.

## Look up

- **[Fonts](fonts.md)**: fonts of the system and of files, styles, variable fonts, emoji, and the native library.
- **[Image files](image-files.md)**: PNG and JPEG, files that you do not trust, color profiles, and codecs for other formats.
- **[What has changed](drawing.md#what-has-changed)**: frames that draw nothing or only a part.
- **[Memory](memory.md)**: what is kept for the next frame, how much it can be, and when it goes.
- **[Glyphs](glyphs.md)**: an icon font of your own, and what a renderer has to know.
- **[Measuring a computer](benchmarks/readme.md)**: one command that runs all benchmarks and compares our renderer with Skia.

## Coming from another library

- **[Skia](skia.md)**: where its features are here, what is different, and what is left out.
- **[System.Drawing](system-drawing.md)**: the same for `Graphics`, `Pen` and `Brush`.
