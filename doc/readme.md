# XenoAtom.Drawing documentation

This project is in development.

**[The gallery](gallery.md)** shows what the library can draw: whole designs such as a map and a dashboard, and a picture for each feature.

## Read first

1. **[Drawing](drawing.md)**: the first program, shapes, clips and pictures.
2. **[Values](primitives.md)**: rectangles, matrices and colors. Four things there are different from many other libraries: the four numbers of a rectangle are its edges, angles are in radians, `first * second` does `first` first, and the numbers of a `Color` are linear light.
3. **[Text](text.md)**: a string on the screen, its size, several lines, and what an editor needs.
4. **[From a picture to pixels](rendering.md)**: the scale of the screen, transparent colors, and sharp text.
5. **[Drawing with the GPU](vulkan.md)** or **[without one](cpu.md)**: a window, a texture, or memory.

## What you draw

- **[Paths and strokes](paths.md)**: lines and curves, joins, caps and dashes, and what is below the mouse.
- **[Paints](paints.md)**: gradients and patterns.
- **[Images](images.md)**: bitmaps, how they are scaled, borders in nine parts, and pixels that change.
- **[Surfaces](surfaces.md)** keep pixels between recordings and let you take snapshots.
- **[Layers](layers.md)**: an opacity for several shapes, blend modes and masks.
- **[Effects](effects.md)**: shadows, blur, frosted glass and other colors.
- **[Planes in space](planes.md)**: flat pictures in perspective, sorted by depth and cut where they cross.

## Look up

- **[Drawing a web page](web-engine.md)** shows how to keep parts of a page and which calls paint CSS, SVG and an HTML canvas.
- **[Reading a picture](reading.md)** shows how to inspect each draw and record it again.
- **[Sending a picture to another process](processes.md)** shows how to send frames and share resources across them.
- **[Fonts](fonts.md)**: fonts of the system and of files, styles, variable fonts, emoji, and the native library.
- **[Lines of your own](text-lines.md)**: the parts below a text layout, for an editor or a browser with its own rules for lines.
- **[Image files](image-files.md)**: PNG, JPEG, WebP, GIF, BMP and ICO, animations, files that arrive in parts, files that you do not trust, color profiles, and codecs for other formats.
- **[Drawing only what has changed](redraw.md)**: frames that draw nothing or only a part.
- **[Fast frames](performance.md)**: rules for the GPU, what stays there, and what layers cost.
- **[Memory](memory.md)**: what is kept for the next frame, how much it can be, and when it goes.
- **[Glyphs](glyphs.md)**: an icon font of your own, and what a renderer has to know.
- **[Known issues](known-issues.md)**: what does not work yet, and what to do until then.
- **[Measuring a computer](benchmarks/readme.md)**: one command that runs all benchmarks and compares our renderer with Skia.

## Coming from another library

- **[Skia](skia.md)**: where its features are here, what is different, and what is left out.
- **[System.Drawing](system-drawing.md)**: the same for `Graphics`, `Pen` and `Brush`.
