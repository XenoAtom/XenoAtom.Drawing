# Memory

What the libraries keep for the next frame, how much of it there can be, and when it goes.

- **Everything belongs to an object of yours:** a renderer, a `TextLayoutBuilder`, a `PictureRecorder`, a font or a bitmap. When it goes, its memory goes too. Dispose a `VulkanRenderer`, a `TextLayoutBuilder`, a `TextShaper` and any surfaces, snapshots and reads. For all others, the garbage collector does it. Only five things have no such object: the [fonts of the system](fonts.md#fonts-by-their-name), the lists for the strokes of a thread, its outline for `GlyphRun.GetInk`, the last [color profiles](image-files.md#colors) with tables, and the [words of languages without spaces](text.md#words-without-spaces).
- **Every cache has a limit.** Only the one of a `TextShaper` can be changed.
- **A renderer only looks for old things when it draws.** A window that is hidden keeps what its last frame had, until you call [`Trim`](#a-hidden-window).
- **Later frames allocate nothing** if they need no more than the frames before, and if [your code creates nothing](performance.md) in them. To see this, compare `GC.GetAllocatedBytesForCurrentThread()` before and after a frame. .NET itself ends the threads of its thread pool after 20 seconds without work, and starting one again allocates up to 200 bytes in the thread that draws. To keep the threads, set `System.Threading.ThreadPool.ThreadsToKeepAlive` to -1 in the runtime configuration of the application.
- **With a GPU, the process has much more than what is listed here.** On an Apple M4 Pro, a program that draws one card with text at 1280 × 720 pixels grows from 43 to 290 MB with its first frame. The managed heap has 1 MB of it, and the buffers and textures have 24 MB. When the device is disposed, 45 to 60 MB are left.

## A hidden window

`Trim` of a renderer frees all that its next frame can make again, such as images, layers and lists. A `VulkanRenderer` only keeps its pipelines and about 3 MB on the GPU, and a `BitmapRenderer` keeps nothing. Each [surface](surfaces.md) keeps up to three spare versions and three read buffers of its own until you call `surface.Trim()` or dispose it.

```csharp
// The window is minimized or hidden, or the system asks for memory
renderer.Trim();
commands.Reset(); // Only with a GPU: each command buffer that has drawn a frame
```

- **The next frame has the same pixels.** It takes as long as the first one of a new renderer, but a `VulkanRenderer` still has its pipelines. So do not call `Trim` between the frames of a window that somebody sees.
- **Without a GPU, this call is all.** The memory is free when the garbage collector runs next.
- **The GPU can still draw the frames before.** What they need goes when they are done.
- **A command buffer keeps what its recording needs** until its next `Begin`, because it can be submitted again. So reset the ones of the last frames too, or their images and layers stay.

## What is kept

"Frames" are frames of the same renderer.

A renderer finds a path, an image or a run of glyphs again by the object, and not by its content. Two equal ones are prepared twice, so keep the objects that you draw again. Only gradients are found by their stops.

| Object | What it keeps | Limit | When it goes |
| :--- | :--- | :--- | :--- |
| `TextLayoutBuilder`, `TextShaper` | Texts that were shaped, with what their fonts need for each size | 4 MB. A constructor of `TextShaper` takes another number | The ones that were not used for the longest time, when there are more. With `Clear` of a `TextShaper` also all |
| `TextLayoutBuilder` | Buffers for the text | The size for 65,536 characters | With `Clear` after a longer text |
| `FontCollection` | In which order its fonts are tried for a character that the chosen font does not have, for each script and style | 272 lists | All, when there are more |
| | The `Font` that was found, for each size and style | 256 | All, when there are more |
| | The texts for which `TryGetFallback` looked into the fonts | 256 KB | The ones that were not used for the longest time, when there are more |
| `FontFace` | What HarfBuzz prepares for each script, language and set of features | Some KB for each | With the face |
| | The kinds and bounds of glyphs, for each place on the axes. For a font whose forms or spaces depend on the size, also for each size | 2 KB, and 5 KB for each 128 glyphs that are near each other in the font | When no `Font`, no `GlyphRun` and no text in a builder needs them |
| `Bitmap` | [Smaller copies](images.md#smaller-copies) shared by all renderers without a GPU | About a third more for most formats with all levels. A [preview of a very large image](images.md#very-large-images) can skip the largest ones | With the bitmap, even across `Trim()` |
| `PictureRecorder`, `PathBuilder` | Lists | The size of the largest picture or path | With the object |
| `RedrawHistory` | The last picture, or a copy of the last recorder, and what each `ImageSlot` in it showed | The size of the largest copy | With the object |
| A thread | Points of its strokes | The size of the largest stroke | After 10 seconds in which its strokes needed much less. With more than a million points also with a garbage collection, if the thread does not stroke meanwhile |
| | The outline of a glyph, for `GlyphRun.GetInk` | Some KB, and 70 KB at most | Never |
| The process | The [words](text.md#words-without-spaces) of Thai, Lao, Khmer and Burmese, once a text needs them | 1.2 MB for all four | Never |
| | The colors of ICC profiles with tables, as images had them | 4 profiles, with 1 to 2 MB for most of them and 8 MB at most | The one that was not used for the longest time, when there is another |
| Each renderer | Glyphs with colors of their own, as pictures | 64 MB, or twice what the last frame drew | The oldest ones, when there are more |
| | Prepared gradients | 1,024 | After 120 frames without use |
| | Lists of a frame | The size of the largest frame. One with a million ellipses needs 140 MB in a `VulkanRenderer`, and 230 MB in a `BitmapRenderer` | Lists with more than 1 MB get smaller after 120 frames that needed less than a quarter of it. A `BitmapRenderer` then frees everything that it keeps, as with `Trim` |
| `BitmapRenderer` | Images of small glyphs | 64 MB | All, when there are more |
| | The finished pixels of text over one color, for each pair of colors | 64 tables of 1 KB, for each thread | The oldest ones, when there are more |
| | What a thread needs to draw its cells, for each one that has helped | 200 KB, and for each level of layers in each other 4 KB, or 64 KB if it is seamless | With the lists of a frame, or with the renderer |
| | Copies of each `WritableBitmap`, and its [smaller copies](images.md#smaller-copies) if it is drawn below 0.71 of its size | The size of the bitmap and the levels made so far | After 16 frames without use or with `Trim()` |
| | Work space for halving [very large bitmaps](images.md#very-large-images) | Rows of sums for each thread that helped | With `Trim()` |
| | Pixels of each [`PictureImage`](images.md#a-picture-as-an-image), and its [smaller copies](images.md#smaller-copies) if it is drawn below 0.71 of its size | 256 MB, or what one frame needs. The smaller copies come on top | After 120 frames without use, and the oldest ones when there are more |
| | Pictures of blurs | What the largest frame needs, up to 640 MB | After 60 frames without use |
| `VulkanRenderer` | Tiles of paths, strokes and large glyphs, as edges on the GPU | 64 MB, or what one frame needs | After 120 frames without use, but only when their buffer is full or more than half of them are so old |
| | Coverage of tiles, and images of small glyphs | 16 MB on the GPU | All, when there is no more place. The next frames make what they need again |
| | Lists of the images of a `GlyphRun` | 32 MB | When there are more, or with the run |
| | Textures of images, also of each [`PictureImage`](images.md#a-picture-as-an-image). Images up to 256 × 256 pixels share some, which have room for the [smaller copies](images.md#smaller-copies) of all. The ones of a [`VideoImage`](images.md#video) have it too. Any other image gets this room when it is drawn below 0.71 of its size. Of a [very large image](images.md#very-large-images), there are only the parts that are seen, and one small copy | 256 MB on the GPU, or what one frame needs | The oldest ones, when there are more. Some time after its `Bitmap` or `PictureImage` is gone |
| | Textures into which a `PictureImage` is drawn, before it is copied to its place | One for each size that differs much, and two if a picture has a blend mode or mixes sRGB numbers | After 120 frames without use |
| | Textures of layers | What the layers of a frame need | After 120 frames without use |
| | Lists for [shapes that share an edge](layers.md#shapes-that-share-an-edge) | 32 MB on the GPU | After 120 frames without use |
| | A texture for targets that need a [conversion](vulkan.md#formats) | 4 | After 120 frames without use |
| | Pipelines, for each format of a target and each blend mode | A few for each | With `Dispose` |

When you scroll through photos, a new `Bitmap` can take over the texture of one that leaves the cache in the same frame. Both need a texture of their own, the same size, pixel format, alpha and number of levels. If a recording can still read the old pixels, the new photo gets a new texture. This also happens with a different size or format. A window of a very large image and its small copy keep their own textures.

While a window draws small areas ([`RenderOptions.Area`](redraw.md)), such as a caret, the renderer keeps what the last complete frame needed. It also keeps what the last area of at least a quarter of the target needed after that frame. [`ContinuesTarget`](rendering.md#drawing-over-old-pixels) always counts as a small area, even when it fills a canvas. This way, drawing into the canvas between frames of the window leaves the window's tiles, glyphs, images and targets ready to use. When the renderer has only drawn small areas, it can reclaim the slots of old tiles and glyphs once their texture has served 60 frames. `Trim` frees this memory too.

The GPU can still work on the frames before, so a buffer or a texture that changes can exist up to three times. Of the ones for tiles, those with more than four times the current size go after 120 frames. The device of [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) has memory of its own beside this: it keeps the buffers through which data went to the GPU, up to 64 MB for each of their two kinds, and releases what the last 120 submissions have not used.

