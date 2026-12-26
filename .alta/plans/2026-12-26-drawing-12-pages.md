---
title: "Drawing 12: pictures that become pixels of their own"
status: in-progress
created: 2026-12-26
summary: The part of the renderer that patterns, animated content, exact filters and perspective all need - content drawn into pixels with a size, a scale and a matrix of its own, read by one or several others, and kept while it does not change.
---

# Drawing 12: pictures that become pixels of their own

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web).

## The problem

Today, a finished layer has the pixels of the target: its page is as large as the target, is read at the same place, and has exactly one reader. This is the fast way, and it stays the way of plain layers. But these features all need content with a size and a scale of its own:

| Feature | What it needs |
| :--- | :--- |
| Tiles of gradients, SVG patterns, `border-image` of a gradient, an SVG file as a background | A picture that is drawn once and read many times. Today, tiles of 4 × 4 pixels on a full screen are 129,600 draws |
| Content that grows or turns in an animation | Pixels that stay while the matrix changes. Today, all its paths and glyphs are prepared again in each frame |
| Filters of rotated content (plan 13) | A layer in the axes of its element |
| Filters with several inputs (plan 13) | A result with several readers |
| Perspective (plan 18) | A flat picture that is read with another matrix |

They are built once, below all of them, in both renderers.

## The types

```csharp
/// <summary>A picture as an image. A renderer draws it once into pixels, and keeps them.</summary>
public sealed class PictureImage : ImageSource
{
    public PictureImage(Picture picture, RectF64 area, Size32 size);
}

public RecordingScope Layer(in LayerOptions options, in Matrix3x2F64 transform);
```

- **`PictureImage` works where a `Bitmap` works**: `DrawImage`, patterns, nine parts, masks. The caller chooses the size, because only the caller knows the scale of the screen and whether an animation runs.
- **A layer with a matrix** has its content, the clips in it, its blur and its filter in its own units. The clip around it keeps the units outside. It is always drawn in the pixels of the target, and never as an image, so it stays sharp. A blur under a matrix that stretches and turns has a slanted pass for this. Plan 13 decides which of its filters need a page in the axes of the element.

## Decisions

- **Kept pixels never come from the commands of the caller.** A recording can be submitted late, twice or never, as [our docs promise](../../doc/vulkan.md). So the renderer draws them with commands of its own, which go to the GPU at once, like its tiles and images.
- **What shows a `TextureImage` cannot be kept**, however deep it is inside. Its pixels are the ones of the moment when the GPU runs, and the caller may have drawn them earlier in the same commands. So it is drawn in each frame, in the commands of the caller. A target that is also a source is found through all pictures. An `ImageSlot` can have a texture in one frame and a bitmap in the next, so the answer comes from the slots of the frame (`FrameSlots`), and not from the picture.
- **`PictureImage` and the `ImageSlot` of [plan 16](2026-12-26-drawing-16-web-images.md) follow one contract:**
  - Each has a generation, which also changes when something inside it changes, such as a `WritableBitmap`. It is read once for a frame, so a frame never shows two contents.
  - A slot knows which part of its pixels is valid. A picture image is always drawn completely, also if only a part of it can be seen: its smaller copies need all pixels, and an image that moves would need another part in each frame. One that nobody can see is not drawn.
  - Pictures and slots can contain each other. A cycle is found, draws nothing, and is in `RenderResult`. A slot has only one content, so a chain finds its cycles. A picture has several, so it needs the strongly connected components: a mark of "being read" also hits what only leads to a cycle, and the result would depend on where the frame begins.
  - Kept pixels stay until the last recording that reads them is gone, and not only until the GPU is done.
- **A `PictureImage` is not the same as `Draw(picture)`.** It is the picture alone on a transparent ground, with gray text, and then an image. A blend mode in it sees nothing of what lies below. The docs say when both give the same.
- **Memory:** the pixels count in the budget of the images. A page takes its size from its content, and has a limit: above it, the scale gets smaller, and the content is not left out.
- **The shaders of shapes, text and images do not change.** The result is read like an image. Text in it is gray, and its small letters are fitted to the pixels of the image.

### How a `PictureImage` is drawn

With a GPU, the picture is a small frame of its own, with the size of the image as its target, a transparent ground and gray text. A walk before the frame finds the visible images whose pixels are missing or old, and the renderer draws them completely before it builds the frame that shows them. They cannot wait until after that: a new frame can move the edges and replace the atlas, and a frame that is built already has places in both. The counters of the caches see one frame in all, so tiles and images do not get old sooner. A picture without live images skips the walk, by the flag that it has already (`HasLiveImages`).

- **One that shows another one.** The walk goes through the table of the frame (`FrameSlots`), which gets the picture images too, and finds the strongly connected components there. An image that contains itself, also through others or through a slot, draws nothing, and `RenderResult` has `Nesting`. One that only leads to it is drawn without it. The others have a rank, which is higher than that of everything in them, and the lowest rank is drawn first. What is inside of an image with valid pixels is not drawn at all.
- **Whether its pixels are old.** An image with something live in it has a `PictureComparer` of its own, which finds changes at any depth. It reads the table of the frame, and not one of its own, so that a frame never shows two contents. Another thread can write a bitmap between two comparisons of one frame. So the table also has the first revision that the frame has met of each image, and no comparison remembers a later one: what shows an old image is then drawn again in the next frame. The options of the frame count too, and its `BlendSpace` only if the image, or a picture image in it, has none of its own. What was too deep for the stack of a thread is drawn again as soon as another thread had its turn, because that one can have completed an image in it. Such an image has textures that take turns, as a `WritableBitmap` has, so a recording on its way keeps its pixels.
- **Many in one frame.** All small ones of a rank are drawn together into one target, each at a place of its own with a clip on whole pixels. From there, they are copied into the textures that small images share. So there is one pass for each rank, and not one for each image, and one submission for all ranks. New tiles and bitmaps in them need theirs before it, as in each frame. A large image has a target alone, and is copied into its own texture. A texture of an image has no depth and is no target, so it needs nothing that other images do not have.
- **One that is too large.** Its largest level has at most 16 million pixels (128 MB), or fewer if the device allows less. Above this, it is drawn with a smaller scale and the same proportions, and `RenderResult` has `ImageSize`. All together count in the budget of the images: what this frame does not need leaves first. What one frame needs stays, also above the budget, as for bitmaps. If the device has no memory for a texture, the image is left out, `RenderResult` has `Memory`, and the next frame tries again.

## Steps

**The base.** Its tests come first, because plans 13 and 18 stand on it.

- [x] **Several readers.** `LayerPlan` gives each layer one reader, and this stays the fast way. With several, three things are different: when a layer must be finished (its longest way to the target), when it is read for the last time (which can be much later), and when its page is free (after the last reader of all that lies on it). Tests: a result that is read by a long chain and by the target, a layer that is interrupted by a backdrop, room for one page only, and a texture that could not be made. All pictures of today stay equal, and no frame needs more passes, pages or instructions.
  - A **result** (`TryBeginResult`, `Read`, `EndResult`) names the results that it reads when it begins. Its number is one more than the highest of them, without the numbers of the results that it begins in. Results with one number share pages, so a pass never reads the page that it draws into. Usual layers have pages of their own by their depth, as before.
  - `Read` throws if the caller did not name a source. This is only a mistake in our code: nothing in a frame may lead to it. The tests set `LayerPlan.ChecksSources`, which finds it in each frame and not only in the one where both are on one page.
  - 3,000 random frames without results have the same passes and pages as before (a hash of the old code). The five scenes need between 0.06 % less and 0.014 % more instructions, which is the noise of the measurement.
- [x] **All images of one draw are bound together.** `ImageBatches` gives a place to each use, and can begin a new batch between two inputs of the same draw. Test: two inputs when exactly one place is free, and one source with two places in two passes.
- [x] **Late, repeated and lost commands:** a texture drawn by the caller, in a kept picture, in a filter, in one command buffer. The same when it is submitted later, twice or never.

**The features**

- [x] **Pages with a size and a scale of their own**, filled by commands of the renderer. One search finds the images that can be visible, through clips, layers and patterns (`VisibleImageFinder`). Plan 16 uses it too.
- [x] **`PictureImage`** with the GPU: one pass at the first use, then an image. Its smaller copies are made like those of images. A test compares it with the same picture drawn alone into a transparent target of floats, and then as an image. Both agree up to 0.004, because the same shape at another place of a texture can differ in the last bits of a half.
  - The five scenes, which have no such image, need between 0.049 % less and 0.003 % more instructions.
  - `KeptPictureImageTests` compares the pixels that both renderers keep with those of a new renderer: after a write in the middle of a frame, a cycle that opens, another `BlendSpace`, and where two clips end in the same pixel, also in an image that is larger than a texture. All of these were wrong before the review.
  - Three submissions in a frame can need a second chunk of memory from the device, but only when the GPU is late. XenoAtom.Graphics 1.2.1 freed and created it again and again, which allocated 184 bytes each time. Version 1.2.2 keeps it.
- [x] **The same without a GPU.** The image is equal to a bitmap of its picture, bit for bit. The pixels of all images can take 256 MB, and more only if one frame needs them.
- [x] **A layer with a matrix:** `Layer(options, transform)`. It gives the same as a picture with this layer that is drawn with the matrix. A layer that has only a matrix needs no page, and its text keeps the colors for LCDs. The case of resvg that is up to 11 of 255 off, a blur on a rotated shape, agrees. A layer that moves while its content stays costs only its own pixels in `RedrawHistory`.
  - [x] A blur under a matrix that stretches and turns. It is made directly in the pixels of the target, as one pass along the pixels and one along a slanted line, and the finished layer is not drawn again as an image: so it stays sharp where the blur is small, needs no page more, and all other blurs keep their pixels, bit for bit. In the case of resvg, it is up to 2 of 255 away from an exact blur, where resvg is up to 3. While it turns by 180 degrees in steps of 0.25, nothing jumps.
  - The most taps that it can have, 40 in one pass, take 4.3 ms of the GPU for 3072 × 2048 pixels on an Apple M4 Pro, where the blur of a window takes 1.0 ms. The scene is "Slanted blur" of the benchmarks, so it can be measured on Windows too.
- [x] **A group that is cut once.** Several shapes under a round clip are each cut at its edge, so the ground shines through where two of them cover it. Browsers cut the finished group. `LayerOptions.IsCutOnce` does this, without another effect.
- [x] **Content that moves.** The benchmark `-- motion` draws scenes that move, grow and turn in each frame, prepared again as today, and as a `PictureImage`. `doc/performance.md` says when which one is better: an image for something large that turns or grows, because a page of text that turns takes 7.1 ms of the processor and 2.8 ms of the GPU as a picture, and 0.03 ms and 0.7 ms as an image. For what moves by whole pixels, the picture is as fast in most scenes.
- [x] **`LayerOptions.Mask`** is not built: one paint whose alpha multiplies the finished layer, for a list that fades out at its end. The most that it can save is the second layer, which a mask takes today. On an Apple M4 Pro, this is 0.11 ms of the GPU for a list of 1200 × 1600 pixels, 0.03 ms for a band of 2560 × 200, and 0.14 ms for 20 lists of 300 × 400 together. It would need a paint in the shader of all layers for this.
- [x] **Several windows with one renderer.** The caches count the calls of `Render`, so a window that plays a video takes the tiles of a quiet one away after two seconds. **They stay as they are:** the benchmark `-- windows` compares one renderer with two, for the first frame of the quiet window after 250 frames of a video.
  - If the window with the video draws only what has changed, as with a `RedrawHistory`, nothing is lost for any document.
  - If it draws all of its pixels, a map takes 3.6 ms and not 1.1 ms until the GPU is done, and a dashboard 2.7 ms and not 0.4 ms, once. Icons, an editor and a page of text lose less than 0.6 ms.
  - A clock for each window would need a name for it from the caller, because the images of a swapchain change. That is too much for this gain.
- [x] **A `PictureImage` with a `BlendSpace` of its own**, for a page that mixes sRGB numbers inside of a GUI that mixes light. It is one more option of the small frame that draws it.
- [x] The SVG test draws patterns in this way. Only a pattern whose content reaches out of its tile is still drawn tile by tile, with the limit of 10,000.
- [x] `Area`, `RedrawHistory`, `Trim`, a lost device, the long run and the limits know the new objects.

**Zero allocations:** a frame with tiles, a kept picture whose matrix changes, and a layer with a matrix, after the first frames.
