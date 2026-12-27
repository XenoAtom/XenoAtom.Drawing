# Fast frames with the GPU

These rules matter most. Most of them cost nothing to follow. Without a GPU, [others](cpu.md#what-makes-it-fast) count.

1. **Keep what you draw again.** A renderer finds what it has prepared by the object: a `GeometryPath`, a `Bitmap`, and the `GlyphRun` objects of a `TextLayout`. A new object with the same content is prepared again. Only a new gradient costs almost nothing if a renderer has seen its stops before. Whether the frame is recorded again does not matter.
2. **Move by whole pixels of the screen.** A list that scrolls by 7 pixels needs nothing new. If it scrolls by 7.3 pixels, all its paths are prepared again, and its [text is not steady](text.md#text-that-scrolls).
3. **Keep the recorder, the renderer and the `TextLayoutBuilder`,** and clear the recorder for the next frame. Then recording and rendering allocate nothing. What you create in each frame still does, so keep it in fields too: gradients, and each `Stroke` with `Dashes`, because these are an array. A path that is new in each frame can stay in a [`PathBuilder`](drawing.md#shapes) that you keep.
4. **Draw no frame if [nothing has changed](redraw.md),** or only the part that has.
5. **Use layers only where shapes overlap,** and put a clip around a large one.
6. **Set a `Background` in the options** or start with an opaque rectangle of one color that fills the target: the GPU usually clears it either way.
7. **Give the framebuffer a depth.** The swapchain of the [example](vulkan.md#into-a-window) has one with `PixelFormat.R32_Float`. With it, the GPU skips everything that lies below an opaque shape, which can halve its time. The renderer clears it, and nobody else needs its content.
8. **Take a format with sRGB** for the target, or `BlendSpace.EncodedSrgb` for one without. [Otherwise](vulkan.md#formats), the picture is drawn into another target first.

## What stays on the GPU

- **A path and its stroke** stay while the color, the clip or the order changes, or the place by whole pixels. One that can reach the [limit of its dashes](paths.md#limits) also needs new data for another clip. Another scale, another rotation, another stroke, or another object needs new data. A path that comes from a `PathBuilder`, or a stroke with a matrix for its path, needs it in each frame.
- **Rectangles, rounded rectangles, ellipses, lines and shadows** need no data. They cost the same if they change in each frame. If a matrix slants them, all but the shadows become paths when a sharp corner gets less than 60°, or a round one less than 30°.
- **Small glyphs**, up to 64 pixels in a text that is not turned, are images that all texts share. Larger ones are paths.
- **Images** are copied to the GPU in their first frame. This takes about 10 ms for a photo of 4096 × 4096 pixels, on an Apple M4 Pro. Of a `WritableBitmap`, only the area that has changed is copied. Images with up to 256 pixels in each direction share textures, so a frame with many icons is fast.
- **A clip by a path** stays like a path. What is outside of it costs nothing.

What no frame has drawn for some time goes. [Memory](memory.md) has the limits.

**One renderer can draw several windows,** and they share all of this. But it counts the frames of all of them. If one window plays a video, what a quiet one needs is gone after two seconds, and its next frame has to prepare it again. On an Apple M4 Pro, this took up to 2.5 ms more, once, for a map or a dashboard of 3072 × 2048 pixels. It takes nothing more if the window with the video only draws [what has changed](redraw.md).

## Content that moves

A picture that moves by whole pixels keeps what is prepared for it. If it moves by parts of a pixel, grows or turns, its paths, and often its text, are prepared again in each frame. The pixels of a [`PictureImage`](images.md#a-picture-as-an-image) stay, and only the image moves. These are the times in ms of the processor and of the GPU, for 3072 × 2048 pixels on an Apple M4 Pro:

| In each frame, it | Page of text, picture | Page of text, image | Map, picture | Map, image |
|:--|--:|--:|--:|--:|
| moves by whole pixels | 0.05 + 0.31 | 0.03 + 0.35 | 0.21 + 0.64 | 0.03 + 0.35 |
| moves by parts of a pixel | 0.87 + 0.33 | 0.05 + 0.38 | 0.29 + 1.12 | 0.02 + 0.35 |
| grows | 0.54 + 0.35 | 0.02 + 0.34 | 2.10 + 0.82 | 0.03 + 0.33 |
| turns | 7.06 + 2.75 | 0.03 + 0.73 | 2.53 + 2.30 | 0.02 + 0.73 |

- **Take an image for something large that turns or grows,** with much text or many paths in it. Its first frame takes longer: 1.2 ms of the GPU for the page and 1.6 ms for the map, and not 0.3 and 0.7 ms.
- **Draw the picture if it moves by whole pixels,** as a list that scrolls. An image saves less than half a millisecond then, needs memory, and has no LCD text.
- **Draw the picture if it is small.** A part of 800 × 600 pixels took less than 1 ms in each of these cases, except for text that turns, with 2.4 ms. The picture stays sharp, and an image that grows does not.

## Pipelines

The first frame for a new format of the target creates the pipelines that it needs. The [pipelines of an earlier run](vulkan.md#a-faster-start) save nearly all of the time for this. After that, a thread of the thread pool creates more of them, so the first gradient or image does not stop an animation. Only the first layer and the first use of a blend mode create their pipelines in their own frame.

**A `Clip` with a rounded rectangle, an ellipse or a turned rectangle** gives the shapes inside it draw calls of their own. Their shader is larger than the one for shapes without a clip or with a plain rectangle as a clip.

**Rare shapes need a still larger shader:**

- a `Clip` with a path or several shapes, and every `ClipOut`,
- gradients that repeat, reflect or lie between two different circles,
- images with tiles, in nine parts, with a tint, with the filter `Cubic` or `Pixelated`, with floats, or with `BitmapAlpha.PremultipliedEncoded` in a texture of yours.

These too have draw calls of their own. Draw shapes of the same kind together where you can:

- **Up to 16 groups in a frame** can have draw calls of their own, counting both kinds together. With more groups, if any need the shader for clips, all common shapes use it.
- **With more than 16 groups of rare shapes alone,** what lies between two of them uses the shader for rare shapes too, unless it covers about 512 × 512 pixels or more. On an Apple M4 Pro, this shader takes about 10 % longer for colors and gradients, and about 40 % longer for images.
- **A [seamless layer](layers.md#shapes-that-share-an-edge)** uses one shader for all its shapes. A rare shape or a clip with curves gives the whole layer the shader for rare shapes.

## What layers cost

A [layer](layers.md) is drawn into a texture, and this one is then drawn like an image. A frame with a thousand small layers changes its target only once more than one without.

- **A layer needs memory** for the pixels that a clip around it shows: 8 bytes for each, and 4 bytes for a depth.
- **Blend modes up to `Screen`, and `Exclusion`,** cost as much as a layer without a mode. **The others** read what is below them, so the GPU has to stop and copy these pixels. Layers beside each other share one stop, and layers on top of each other need one each.
- **A picture with a blend mode outside of any layer** is drawn into a texture of the size of the target first, and has no LCD text. Put a layer with an opacity of 1 around the part that needs the mode.
- **A matrix or a color** costs as much as a layer without them. **A blur** costs a few layers more, and a large one not much more than a small one. One that a matrix stretches and turns can take four times as long.
- **A [mask](layers.md#masks)** costs as much as one more layer. For a list of 1200 × 1600 pixels, this was 0.1 ms of the GPU on an Apple M4 Pro.
- **A [backdrop](effects.md#frosted-glass)** costs a stop and a blur. Backdrops beside each other share them.
