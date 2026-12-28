# Memory

What the libraries keep for the next frame, how much of it there can be, and when it goes.

- **Everything belongs to an object of yours:** a renderer, a `TextLayoutBuilder`, a `PictureRecorder`, a font or a bitmap. When it goes, its memory goes too. Dispose a `VulkanRenderer`, a `TextLayoutBuilder`, a `TextShaper` and any surfaces, snapshots and reads. For all others, the garbage collector does it. Only five things have no such object: the [fonts of the system](fonts.md#fonts-by-their-name), the lists for the strokes of a thread, its outline for `GlyphRun.GetInk`, the last [color profiles](image-files.md#colors) with tables, and the [words of languages without spaces](text.md#words-without-spaces).
- **Every cache has a limit.** You can [choose budgets](#choosing-budgets) for a renderer and for shaped text.
- **A renderer only looks for old things when it draws.** A window that is hidden keeps what its last frame had, until you call [`Trim`](#a-hidden-window).
- **Later frames allocate nothing** if their data fits in the caches, they need no more space than earlier frames and [your code creates nothing](performance.md) in them. To see this, compare `GC.GetAllocatedBytesForCurrentThread()` before and after a frame. .NET itself ends the threads of its thread pool after 20 seconds without work, and starting one again allocates up to 200 bytes in the thread that draws. To keep the threads, set `System.Threading.ThreadPool.ThreadsToKeepAlive` to -1 in the runtime configuration of the application.
- **With a GPU, the process has much more than what is listed here.** On an Apple M4 Pro, a program that draws one card with text at 1280 × 720 pixels grows from 43 to 290 MB with its first frame. The managed heap has 1 MB of it, and the buffers and textures have 24 MB. When the device is disposed, 45 to 60 MB are left.

## Choosing budgets

On a phone, keep fewer images or give up spare targets. With many windows on one renderer, size the image cache for what they show together. Each number in `CacheBudgets` is a total in bytes for that renderer. Omit a property or set it to `null` for the defaults in the table. Zero keeps nothing. Negative values throw `ArgumentOutOfRangeException`.

```csharp
var budgets = new CacheBudgets { Images = 32L << 20, Layers = 0 };
var bitmapRenderer = new BitmapRenderer(budgets);
using var gpuRenderer = new VulkanRenderer(device, budgets);
using var layout = new TextLayoutBuilder(cacheBudget: 1L << 20);
```

A frame may use more while it draws. A larger budget does not raise any limit on the work or space of a single frame. It can keep more picture pixels on the CPU and more image textures on the GPU. The bitmap renderer still has its limit on small glyphs, and the GPU atlas still has its maximum size. After the last draw, even a cache entry used in this frame can go. If Vulkan rendering throws, the next successful draw applies the budgets, or you can call `Trim`.

The budgets never change the pixels of a frame that is complete and has full quality (`RenderResult` is `default`). A small budget can mean more allocations and slower frames. The amounts count the data kept for reuse, including image levels owned by the renderer. They exclude frame lists, worker buffers, object and dictionary overhead, the renderer's minimum GPU buffers, pipelines, resources you own and anything still needed by GPU commands.

If the GPU [leaves out clips](vulkan.md#limits) with `RenderLimitKinds.Shapes`, keeping the grids it made can let the next frame get further. If `Shapes` is too small, each frame can leave out the same clips and report the same limit. Raise the budget or draw fewer clips instead of looping until a frame is complete.

## A hidden window

`Trim` of a renderer frees all that its next frame can make again, such as images, layers and lists. A `VulkanRenderer` only keeps its pipelines and about 3 MB on the GPU, and a `BitmapRenderer` keeps nothing. Each [surface](surfaces.md) keeps up to three spare versions and three read buffers of its own until you call `surface.Trim()` or dispose it.

```csharp
// The window is minimized or hidden, or the system asks for memory
renderer.Trim();
commands.Reset(); // Only with a GPU: each command buffer that has drawn a frame
```

- **Complete frames at full quality have the same pixels after a trim.** The next frame takes as long as the first one of a new renderer, but a `VulkanRenderer` still has its pipelines. So do not call `Trim` between the frames of a window that somebody sees.
- **Without a GPU, this call is all.** The memory is free when the garbage collector runs next.
- **The GPU can still draw the frames before.** What they need goes when they are done.
- **A command buffer keeps what its recording needs** until its next `Begin`, because it can be submitted again. So reset the ones of the last frames too, or their images and layers stay.

## What is kept

The table gives the usual limits. An explicit budget is shared by the rows with its name. When the shapes fit together, each cache can use more than its share. When they exceed the total, the bitmap renderer gives up to half to color glyphs and the rest to small glyphs. The GPU renderer divides the budget in proportion to the default sizes of the tiles and edges, atlas, color glyphs, runs and seamless lists. If the tiles or atlas then exceed their share, the renderer rebuilds the shapes that refer to them together.

A renderer finds a path, an image or a run of glyphs again by the object, and not by its content. Two equal ones are prepared twice, so keep the objects that you draw again. Only gradients are found by their stops.

As a view moves or zooms, the memory for its lists and targets grows to the largest size it has needed and stays while that size keeps coming back. The usual delay before giving memory back is 600 frames, or ten seconds at 60 frames per second.

| Object | What it keeps | Limit | When it goes |
| :--- | :--- | :--- | :--- |
| `TextLayoutBuilder`, `TextShaper` | Texts that were shaped, with what their fonts need for each size | 4 MB by default. Both types accept `cacheBudget` in bytes. Zero disables the shaper cache. A builder can still hold its last analysis | The ones that were not used for the longest time, when there are more. With `Clear` of a `TextShaper` also all |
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
| Each renderer | Glyphs with colors of their own, as pictures | `Shapes` · 64 MB by default, or twice what the last frame drew | The oldest ones, when there are more |
| | Prepared gradients | 1,024 | After 120 frames without use |
| | Lists of a frame | One with a million ellipses needs 140 MB in a `VulkanRenderer` and 230 MB in a `BitmapRenderer` | Lists of at least 1 MB shrink if every frame during the usual delay needed less than a quarter of the space. For the lists of cached tiles the threshold is one eighth. A `BitmapRenderer` then frees everything it keeps, as with `Trim` |
| `BitmapRenderer` | Images of small glyphs | `Shapes` · 64 MB by default, plus smaller caches in nested frames. An explicit share covers all of them | All, when there are more |
| | The finished pixels of text over one color, for each pair of colors | 64 tables of 1 KB, for each thread | The oldest ones, when there are more |
| | What a thread needs to draw its cells, for each one that has helped | 200 KB, and for each level of layers in each other 4 KB, or 64 KB if it is seamless | With the lists of a frame, or with the renderer |
| | Copies of each `WritableBitmap`, and its [smaller copies](images.md#smaller-copies) if it is drawn below 0.71 of its size | `Images` · by default, the size of the bitmap and the levels made so far | After 16 frames without use or with `Trim()` |
| | Work space for halving [very large bitmaps](images.md#very-large-images) | Rows of sums for each thread that helped | With `Trim()` |
| | Pixels of each [`PictureImage`](images.md#a-picture-as-an-image), and its [smaller copies](images.md#smaller-copies) if it is drawn below 0.71 of its size | `Images` · 256 MB by default, or what one frame needs. Only the default excludes smaller copies | After 120 frames without use, and the oldest ones when there are more |
| | Levels made for a gain map or reduced display headroom | `Images` · by default, the levels made so far | After 16 frames without use |
| | Spare targets of blurs, filters and planes | `Layers` · up to 512 MB by default, shared across all sizes | Shrinks to the largest use during the usual delay if each frame needed less than a quarter. Goes entirely after 120 frames without use |
| `VulkanRenderer` | Tiles of paths, strokes and large glyphs, as edges on the GPU | `Shapes` · 64 MB by default, or what one frame needs, with at most three spare buffers | Tiles can go after 120 frames without use, when their buffer is full or more than half of them are so old |
| | Coverage of tiles, and images of small glyphs | `Shapes` · up to 16 MB per atlas, with at most two spares. They can have different sizes | When the atlas fills, another takes its place. The next frames make what they need again |
| | Lists of the images of a `GlyphRun` | `Shapes` · 32 MB by default | When there are more, or with the run |
| | Textures of images, also of each [`PictureImage`](images.md#a-picture-as-an-image). Images up to 256 × 256 pixels share some, which have room for the [smaller copies](images.md#smaller-copies) of all. The ones of a [`VideoImage`](images.md#video) have it too. Any other image gets this room when it is drawn below 0.71 of its size. Of a [very large image](images.md#very-large-images), there are only the parts that are seen, and one small copy | `Images` · 256 MB on the GPU by default, or what one frame needs | The oldest ones, when there are more. Some time after its `Bitmap` or `PictureImage` is gone |
| | Targets of layers, filters, planes and each `PictureImage` before the copy to its place | `Layers` · includes depth and smaller levels. An animation can keep several sizes | A new texture frees those it can replace after eight frames without use. The others go after the usual delay without use. If allocation fails, the pool drops spares unused in this frame and the previous one |
| | Lists for [shapes that share an edge](layers.md#shapes-that-share-an-edge) | `Shapes` · 32 MB of entries by default, plus the cells themselves | After 120 frames without use |
| | A texture for targets that need a [conversion](vulkan.md#formats) | `Layers` · four targets by default | After 120 frames without use |
| | Pipelines, for each format of a target and each blend mode | A few for each | With `Dispose` |

When you scroll through photos, a new `Bitmap` can take over the texture of one that leaves the cache in the same frame. Both need a texture of their own, the same size, pixel format, alpha and number of levels. If a recording can still read the old pixels, the new photo gets a new texture. This also happens with a different size or format. A window of a very large image and its small copy keep their own textures.

With the default budgets, while a window draws small areas ([`RenderOptions.Area`](redraw.md)), such as a caret, the renderer keeps what the last complete frame needed. It also keeps what the last area of at least a quarter of the target needed after that frame. [`ContinuesTarget`](rendering.md#drawing-over-old-pixels) always counts as a small area, even when it fills a canvas. Drawing into the canvas between frames of the window leaves the window's tiles, glyphs and targets ready to use. Its images stay as long as all the images fit in the image budget. When the renderer has only drawn small areas, it can reclaim the slots of old tiles and glyphs once their texture has served 60 frames. `Trim` frees this memory too.

The GPU can still work on earlier frames. A spare edge buffer or atlas texture can be used again when no recording reads it and it fits with at most four times the requested space. Each spare goes after the usual delay without use. When the pool fills, the oldest spare goes first. A `Shapes` budget frees spares before the tiles in use.

The device of [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) also keeps the buffers through which data went to the GPU, up to 64 MB for each of their two kinds, and releases what the last 120 submissions have not used.

