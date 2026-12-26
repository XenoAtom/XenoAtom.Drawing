---
title: "Drawing 19: whole pages of the web"
status: ready
created: 2026-12-26
summary: The proof that the library can carry a web engine - benchmarks with real pages, limits against hostile ones, pictures that can be read, sent to another process and printed as PDF, and a guide.
---

# Drawing 19: whole pages of the web

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). **Step 1 comes first and early**, because its scenes judge all other plans. The rest comes at the end.

## 1. Pages as scenes

Our 17 scenes look like user interfaces, maps and pictures. A page of the web is longer, has more text in more fonts, clips in clips, many images of all sizes, and parts that scroll and move.

- [ ] **Six scenes, made by hand** after typical pages, without content of others: an article, a shop with many images, a dashboard with tables, a social feed with a blurred bar over it, a page with animations, and a canvas with a game.
- [ ] Each one is measured for the first frame, a still frame, a frame that scrolls by whole pixels and by parts of a pixel, and a frame that moves, with a GPU and without, next to Skia. The time, the instructions, the memory and the allocated bytes.
- [ ] **Scrolling in two ways:** all visible pictures drawn again, and pixels that an engine keeps in tiles (first with `ToBitmap` or a texture, later with the surfaces of plan 17). This says when an engine needs such tiles at all, for the guide.
- [ ] **One rare thing among 10,000 common shapes:** a clip by a path, a tiled image, a cubic filter. The common ones do not get slower.
- [ ] What is slow in them becomes work of the plan that it belongs to. Known today: small text without a GPU is drawn again for each cell of 16 × 16 pixels that it touches, and takes 4.5 ms for a page on one thread, and 2.2 ms with SkiaSharp.

A tool takes the painted boxes, texts and images of a page in a browser and writes them as calls of our API. Compared with a picture of the browser, it finds what we draw differently on pages that nobody chose. It runs only on test pages of our own.

- [ ] This tool, if a trial of a day shows that it works. It is not part of a package.

## 2. Pages that want to harm

A program that shows a page of a stranger cannot check the picture first. Today, the number of commands, layers and clips is limited, but not the time.

```csharp
public readonly struct RenderLimits  // in RenderOptions. What is not set is as today
{
    public int MaxCommands { get; init; }
    public long MaxCoveredPixels { get; init; } // of all shapes, layers and blurs together
    public long MaxMemory { get; init; }
}
```

- [ ] The limits, reported in `RenderResult`. The covered pixels come from the bounds of each shape, one addition for each command.
- [ ] A `CancellationToken` for the renderer without a GPU, asked for each row of cells.
- [ ] The budgets of the caches as options of a renderer. A phone needs less, a browser on two large screens more.
- [ ] A lost device: all tabs lose it together. The docs and a test show how to go on with a new one.
- [ ] Pictures made to be expensive: 10,000 layers over the full screen, pictures that double 60 times, a stroke with a million dashes. Each ends within its budget and says which one.

## 3. Pictures that can be read

```csharp
public ref struct PictureReader // from Picture.Read()
{
    public bool MoveNext();
    public PictureItemKind Kind { get; }
    // the shape, paint, matrix, clips and options of what is there
}
```

- **What is drawn comes back, not what was called.** A path that is a rectangle comes back as a rectangle.
- **New kinds can appear.** A program that reads must skip what it does not know, and the docs say so.

- [ ] The reader. A program that reads a picture and records it again gives an equal one.
- [ ] `BeginMark(id)` and `EndMark()` in the recorder, for links, tags and tools. The renderers skip them.
- [ ] **`XenoAtom.Drawing.Processes`**: a writer and a loader for a picture between two processes of the same build. A resource that the other side has is only an id, and the same id gives the same object in the next frame. Otherwise all caches would miss. Everything is checked before it is used. A fuzzer changes the bytes: they are refused, or they draw within the limits.
- [ ] **`XenoAtom.Drawing.Pdf`**: paths, text that can be searched, images, gradients, groups and blend modes as they are. Blurs and other effects become pixels with a chosen density. Subsets of fonts come from HarfBuzz, whose binding gets these functions in XenoAtom.Interop. Files are checked with veraPDF, and compared as pictures with a PDF renderer.

Both packages use only public API. That proves that the reader is complete.

## 4. The guide

- [ ] `doc/web-engine.md`: what an engine does, what the library does, how a page becomes pictures, how to scroll and animate without recording again, threads and processes, limits. Its table names each feature of CSS, SVG and the canvas, and the call for it.
- [ ] The table of `doc/skia.md` is read again after all plans.

**Zero allocations:** each scene of step 1 in its still, scrolling and moving frames.
