# Architecture

Follow a call to `PictureRecorder.Fill` to see how both renderers turn a path into pixels. The two share a recording, geometry, paint data and the rules for coverage. They organize the work differently once they know what a frame needs.

## Projects

Each package has a project of the same name under [src](../src). The table gives its dependencies within the solution.

| Package | Depends on | What to look for |
| :--- | :--- | :--- |
| [XenoAtom.Drawing.Primitives](../src/XenoAtom.Drawing.Primitives) | | Geometry, colors, paths, strokes and the contracts for glyphs and text |
| [XenoAtom.Drawing](../src/XenoAtom.Drawing) | Primitives | Recording, images, shared rendering code, the CPU renderer and messages for another process |
| [XenoAtom.Drawing.Vulkan](../src/XenoAtom.Drawing.Vulkan) | Drawing | The public renderer for Vulkan, through XenoAtom.Graphics, around the files of [XenoAtom.Drawing.Gpu](../src/XenoAtom.Drawing.Gpu) |
| [XenoAtom.Drawing.Metal](../src/XenoAtom.Drawing.Metal) | Drawing | The public renderer for Metal, through Pomme, around the same files, and the surfaces of macOS |
| [XenoAtom.Drawing.Text](../src/XenoAtom.Drawing.Text) | Primitives | Fonts, Unicode, shaping with HarfBuzz and line layout |
| [XenoAtom.Drawing.Text.Words](../src/XenoAtom.Drawing.Text.Words) | Text | Dictionary word breaks for Thai, Lao, Khmer and Burmese |
| [XenoAtom.Drawing.Svg](../src/XenoAtom.Drawing.Svg) | Drawing, Text | SVG files, with their own XML and CSS readers |

`XenoAtom.Drawing.Gpu` is no package: its source files and shaders are the renderer that each GPU backend compiles for itself, with its own types for the device, the commands and the textures. [Graphics](../src/XenoAtom.Drawing.Metal/Graphics) has these types for Metal, with the names of XenoAtom.Graphics. Both use the same shaders in GLSL, which a [program](../eng/metal/readme.md) translates for Metal.

Primitives and Drawing share the `XenoAtom.Drawing` namespace. A program can lay out text without either renderer. It can also draw glyphs without loading the text package.

## Recording

Start in [Pictures](../src/XenoAtom.Drawing/Pictures). Each call supplies its shape, paint and transform. `PictureRecorder` appends a `PictureCommand` with indices into lists of numbers, matrices, strokes, clips and objects. A clip points to its parent. A layer groups a range of commands. Later draws cover earlier ones.

A `GeometryPath` can go in the object list. For a `PathBuilder`, the recorder copies the verbs and points. This lets the caller start another path immediately. The same choice exists for a `GlyphRun` and a borrowed `GlyphSpan`.

`PictureContent` gives a renderer spans over those lists. It can read them straight from the recorder. `Finish` gives a `Picture` its own immutable recording and clears the recorder for reuse. An image in the recording can still change.

A recorder can also draw another recorder. `PictureRecorder.Append` copies its lists and moves the indices with `PictureOffsets`. The result is as if the calls had been made there, so nothing after the recorder has to know about it. A new kind of index in a command, a clip or the numbers needs its offset there too. Only the outer commands and clips get the matrix of the call, since what is in a layer keeps its own space. So a matrix is copied when something uses it, once for each of the two.

`PictureRecorder.HasSameContent` tells whether a part was recorded again without a change. The same calls fill the lists in the same way, so it compares them as they are, with their indices, and most of them as bytes. A new list belongs there too. `PictureComparer` answers another question: it finds the pixels that differ between two pictures, whatever their lists look like.

`PictureReader` exposes the recording to other libraries. In [Processes](../src/XenoAtom.Drawing/Processes), `PictureWriter` and `PictureLoader` use only public APIs to send commands and resources in order. A resource already sent can be named again on the same connection.

## Before drawing

Most of the shared code is in [Rendering](../src/XenoAtom.Drawing/Rendering).

- `RedrawHistory` uses `PictureComparer` to find changes between recordings. It keeps recent areas so a swapchain image can catch up on several frames at once.
- `FrameSlots` takes each `ImageSlot` once per frame. A renderer can use the slots the history read when it compared the frame.
- For a picture with a work limit, `WorkLimiter` finds the commands that fit. It considers the whole view even when only a small rectangle will be drawn.
- `PictureImagePlan` finds pictures used as images that need fresh pixels. It orders them so a picture can read an image made by an earlier step.

## From paths to coverage

For common shapes such as rectangles and ellipses, the renderer can use a formula at each pixel. A path needs its outline. The path code starts in Primitives and continues in [Tiles](../src/XenoAtom.Drawing/Tiles).

1. `PathTiler` sends fills to `PathFlattener`. It replaces curves with lines to a tolerance set in device pixels. `PathStroker` makes closed outlines for strokes in the space of the path, so the transform also scales their width.
2. `TileBuilder` follows each outline through tiles of 16 by 16 pixels. Coordinates within the grid have 2,048 steps per pixel. Crossings at tile borders carry the winding number into the next tile.
3. Empty tiles need no draw. A solid span needs no edge data. At a boundary, a tile carries edges or, for a dense tile, bytes of coverage.
4. `TileCoverage` and `TileCoverage.glsl` sum the signed areas on one side of the edges. This gives the mean winding number in the pixel. When only two consecutive winding numbers occur, the fill rule turns that mean into the fraction covered.

Where contours can overlap, 16 samples help decide whether the area is usable. If it is ambiguous, the fraction of samples inside gives the coverage. Samples also let the renderer intersect two edges in one pixel. Clipping a half-covered pixel by the same edge must leave half the pixel.

## A frame on the GPU

[GpuRenderer](../src/XenoAtom.Drawing.Gpu/GpuRenderer.cs), behind the public `VulkanRenderer` and `MetalRenderer`, asks `FrameBuilder` to walk the commands. It builds lists of draws, instances, clips, shapes and paints. `TileCache` looks up paths by shape and placement. A translation by whole pixels can change the origin alone. `TileBatch` shares new paths between workers.

`EdgeStore` holds the edges on the GPU. For tiles used again, `Atlas.comp` can write coverage to a texture managed by `AtlasStore`. A later draw can read that coverage instead of walking the edges. The atlas also holds small glyphs.

[Shape.vert](../src/XenoAtom.Drawing.Gpu/Shaders/Shape.vert) turns each instance into a rectangle. `ShapeColor.glsl` combines the shape, clip and paint at a pixel. With depth, fully covered opaque parts can go first, front to back. Depth rejects what they hide. Transparent parts keep their drawing order. With Metal, this depth lives in the tiles of the GPU and has no memory. The GPU then cannot divide a pass with millions of shapes, so `Texture.PrepareDepth` gives the depth memory for a frame with very many of them.

A pass needs few draw calls, because one call draws many instances. Colors, gradients, clips and edges are in buffers, so a change of them starts no new call. These do: a large transparent area, some blend modes, and shapes that need another shader, such as shadows. [InstanceRuns](../src/XenoAtom.Drawing.Gpu/InstanceRuns.cs) has the limits: when many of these shapes take turns with small ones, all go into one call.

The shaders are 3.4 MB of SPIR-V, more than the rest of a small native app. So the build compresses each one with zstd, to 0.9 MB in total, and the renderer decompresses it when it creates the shader.

`Render` records the frame in the caller's command buffer. The renderer can submit its own uploads and atlas work immediately. The caller decides when to submit the frame.

## Layers, filters and planes

A layer starts transparent. Its parent draws the result as an image, applying the layer opacity once. On the GPU, `LayerPlan` packs layers into texture pages. Each piece of a pass must wait for the results it reads. Independent pieces for the same page can share a pass. A blend mode that reads what is below it needs a new pass. When the frame is complete, `LayerPlan` moves each draw into the first of these passes that is not before anything it touches. So cards beside each other share their passes.

A backdrop or blend mode that reads the destination ends a pass. The next step can then read those pixels. A pass never samples the page it is writing. In a seamless layer, `CellLists` tells the shader which shapes can touch each cell. It tracks the light left through each sample so neighboring shapes can share an edge.

`FilterPlan` builds passes for a filter graph. It works back from the requested pixels to find the inputs, including neighbors beyond the visible area. Operations on single pixels can share a program. `BlurPlan` describes the steps of a blur. Both plans use the same sampling bounds: `BlurQuality.Fast` reads two neighbors per axis when enlarging a smaller copy, and `BlurQuality.Exact` reads four. The CPU kernels and the shaders use these plans.

A plane draws a picture onto a page and projects it. [PlaneSpace](../src/XenoAtom.Drawing/Planes/PlaneSpace.cs) clips, splits and sorts crossing planes so both renderers can draw the pieces back to front.

## Colors

`Color` stores linear light with sRGB primaries and a separate alpha. A component outside the unit interval can represent a color outside sRGB. For blending, the renderer works with colors multiplied by alpha. `BlendSpace` chooses linear light or the encoded numbers of sRGB or Display P3.

`PaintTable` prepares the data for each paint. A gradient has its own interpolation space. `GradientPieces` describes the colors along it with short polynomials that both renderers evaluate.

**A layer can have a `BlendSpace` of its own.** Its content and its filter then work with the numbers of this space. The last step of the layer turns them into the ones around it, as a filter that changes each pixel. `ColorMixing` has what decides these numbers, and each page of `LayerPlan` belongs to one of them. So on the GPU, such a layer needs a page of 8 bytes per pixel and one draw, as each layer, and no additional pass. Only a seamless one needs a second page and one pass more, as with a filter. Without a GPU, it needs a picture of its own, where a plain layer can stay in the cell. All other layers keep their shaders and their paths. If the space is the one around the layer, the renderer ignores it.

**Why is the finished layer not mixed in its own space?** A browser also mixes the transparent edge of a page in sRGB with what is below it. For that, the last step would have to read what is below the layer. On the GPU, this ends the pass, copies these pixels and starts a new pass. A tile-based GPU then stores and loads its tiles again. A target that is drawn directly would need a working texture of 8 bytes per pixel too. The blend mode `Overlay` already works this way, so it shows the price. This is the time of the GPU for a frame on an Apple M4 Pro, in milliseconds, with the number of passes:

| Layers | Plain | With a space of their own | With a last step that reads |
| :--- | ---: | ---: | ---: |
| 200 small ones beside each other | 0.21 (2) | 0.27 (2) | 0.67 (3) |
| 40 that lie on each other | 0.17 (2) | 0.18 (2) | 4.22 (81) |
| One as large as the window | 0.25 (2) | 0.50 (2) | 0.91 (3) |

This is too much for soft edges alone. A picture that has its own background needs no such step, and a whole frame can mix as a browser does.

On the GPU, `TargetPlan` chooses between blending directly into the target and using a working texture. For example, an sRGB attachment blends in linear light. A plain 8-bit attachment needs a conversion for that. `OutputPass` handles conversions for the display, including wide gamut and HDR.

## Text

In Text, [Unicode](../src/XenoAtom.Drawing.Text/Unicode) finds boundaries, scripts and bidirectional levels. `FontCollection` and [Matching](../src/XenoAtom.Drawing.Text/Matching) find fonts and fallbacks. `TextShaper` gets glyphs and positions from HarfBuzz. `LineComposer` fits the runs into lines and can reshape text at a line break.

`TextLayoutBase` is the closed abstract base of `TextLayout` and `ReusableTextLayout`. Its `Draw` writes to `ITextTarget`, which `PictureRecorder` implements. A `ReusableTextLayout` has the same content in memory that `TextLayoutBuilder` fills again. It gives a target only a `GlyphSpan`, which the recorder copies, so a recording never sees the next text. `LayoutQueries` answers hits, carets and selections for both.

A builder also uses the memory of shaped text again. What leaves `ShapingCache` can still be a part of the paragraph, so `ShapedGlyphsPool` keeps it aside: glyphs of a line until the next `Build` or `Measure` has its lines, and glyphs of the paragraph until the next analysis. A public `TextShaper` has no pool, because its caller may keep a `ShapedText`.

A `GlyphSource` supplies the shapes. `SmallGlyphs` chooses positions within a pixel for small upright letters. The renderers cache those images, draw larger outlines as paths and use pictures for color glyphs.

## Images

[Codecs](../src/XenoAtom.Drawing/Codecs) decode files into pixels. `ImageLevels` chooses which smaller copies a draw needs. The CPU uses `ImagePyramid`. On the GPU, `ImageCache` chooses texture pages and `ImageStore` fills them. Small static images can share a page. A changed `WritableBitmap` can update only the dirty rectangle in a free texture.

**Why round to 1/256 of an image pixel?** A texture unit can round the position before mixing four pixels. Adding the offset of an image in a shared texture could then change which way it rounds. [Image.glsl](../src/XenoAtom.Drawing.Gpu/Shaders/Image.glsl) rounds the position within the image first. Adding an integer offset and dividing by the power-of-two size of a shared texture then stay exact. The shader's individual reads and [ImageSampler](../src/XenoAtom.Drawing/Rendering/ImageSampler.cs) on the CPU use the same steps. Moving an image to another slot keeps its sampling weights.

**Why does the shader mix the pixels on some GPUs?** The texture unit of an NVIDIA GPU loses the light of a pixel with a small weight beside a bright one. In linear light, this turns dark pixels visibly darker. So on these GPUs the shader reads the four pixels and mixes them itself, which `VulkanRenderer.FiltersInShader` decides. Other GPUs keep their faster texture unit. The benchmark `sampler` shows the errors of a GPU.

## Without a GPU

`BitmapRenderer` gives `CellRenderer` a bitmap or a span. `CellFrame` organizes items by rows of cells, each cell the size of a tile. `CellRows` distributes rows among workers.

Each worker has a `CellPainter`. It walks a row from front to back, building a list for each cell. An opaque draw that fills a cell closes its list. The painter then draws the visible items back to front in floats. A plain layer can stay in the cell. Filters that read neighbors use shared buffers from `LightSurfaces`.

If a frame needs too much space, `CellRenderer` can divide the view and draw it in parts. Only the final store converts each pixel to the target format.

## What a frame did

`RenderStatistics` has the same numbers for both renderers. `CollectsStatistics` creates an object that counts: `CellCounters` or `FrameCounters`. Without it, a frame asks a few times whether this object is null.

**The lists of a finished frame are counted, not the calls that fill them.** So the loops over commands have no counters. What the lists cannot tell comes from numbers that the caches and the frames add up as they go: entries made, found again and removed, and layers and clips that were needed. The counter remembers these numbers from the start of a frame and takes the difference at its end.

`GpuTimer` writes a timestamp before and after the commands of a frame, and reads them in a later one. A query keeps the time of an earlier frame until the GPU writes it again, and commands may never be submitted. So a time only counts if it is another one than before, and its two queries are only used again when the recording is released and its times are there. MoltenVK can show them a moment after the commands have ended. If they do not come within 8 more measured frames, `GpuTimer` gives them up. It sorts a late time among those that nobody has read yet.

## Cache lifetime

A renderer owns its caches. `FrameClock` ages entries while frames are drawn. `ListUse` lets large lists shrink after sustained lighter use. Small redraws preserve the needs of the last complete frame. An immutable bitmap owns its CPU image levels, so they can outlive a renderer.

`ReaderList` tracks recordings that can still read GPU memory. A buffer or texture may have to survive a trim or a new frame. A `DrawingSurface` also keeps pixels between recordings. Its view follows the latest version and a snapshot holds one version. See [Speed and memory](../site/docs/performance.md) for budgets and trimming.
