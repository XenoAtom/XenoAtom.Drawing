---
title: "Drawing 20: what a frame did"
status: in-progress
created: 2026-12-30
summary: Both renderers say what they did for a frame - draw calls, layers, clips, pixels, new and reused glyphs and shapes, caches, and the time of the GPU.
---

# Drawing 20: what a frame did

XenoAtom.UI shows statistics over a window and tests how much work a change of the UI causes. Its plans call this G9. The user was away and had asked for all of it to be decided without questions, so the decisions below come from the session that built it.

## Steps

- [x] `RenderStatistics` and `CacheStatistics`, with `CollectsStatistics` and `LastStatistics` on both renderers.
- [x] The time of the GPU: `CanMeasureGpuTime`, `MeasuresGpuTime` and `ReadGpuTimes` of `VulkanRenderer`.
- [x] Tests on both renderers, the [page of the guide](../../site/docs/statistics.md), and a study of the cost.
- [ ] Benchmarks before and after, and with it on.
- [ ] Two reviews by other models.

## Decisions

| Question | Decision | Why |
| :--- | :--- | :--- |
| Where the numbers are | A property of the renderer, not a part of `RenderResult` | `RenderResult` comes from every call and says what is missing in the picture. The numbers are a large value that most programs never read |
| How to ask | `CollectsStatistics`, off at first | The setter creates the object that counts. NativeAOT then leaves the code out of a program that never sets it |
| After an exception | `LastStatistics` is null | Half of a frame would look like a cheap one |
| What a frame is | Each call that draws, also into a `DrawingSurface` | The renderer cannot know which calls belong to one image of a window. Who draws several adds them up |
| Which pixels were drawn | The area of the frame, as a `PixelArea` and as a count | It is exact on both renderers and costs nothing. How often a pixel was written depends on the way to draw. XenoAtom.UI can color this area |
| Pixels with `ContinuesTarget` and in a surface | The ones that the recording can change | The whole canvas would say nothing about a brush that draws a small line |
| Reused glyphs | The small glyphs that were drawn, without the new images | To count each lookup would cost time in the loop over text. The number is too low by new glyphs that another shape hides |
| Layers | Finished layers and backdrops with pixels of their own | A layer that only moves its content is free, so it would hide the ones that cost something |
| Clips | The ones that can hide something | A UI has a clip around nearly everything, and most of them hide nothing |
| Draw calls without a GPU | Shapes, images, glyphs, backdrops and blurred pictures | It is the closest thing that this renderer has, and the same on each computer |
| Shapes | What needs edges: paths, strokes, large glyphs, and shapes and clips without a formula | A rectangle costs nothing to make again |
| `ReusedShapes` without a GPU | Always 0 | That renderer keeps no edges |
| `Evicted` | Since the statistics before, with `Trim` | The sum over all frames is then exact |
| Entries of the layers without a GPU | One, or none | All surfaces share one array |

### The time of the GPU

- **It is apart from the statistics.** They are complete when the commands are recorded. The time comes some frames later, if it comes, so `GpuFrameTime` has the number of its frame.
- **Nothing waits.** `ReadGpuTimes` gives what is there. 16 frames can be on their way, and 64 times are kept for a caller who reads rarely.
- **A frame can have no time.** A query still has the time of an earlier frame until the GPU writes it again, and the renderer does not see the submission. So a time only counts if it differs from the one before, and the queries are used again when the recording is released. A caller who keeps more than 16 recorded frames gets no time for the next ones.
- **Both timestamps are at the bottom of the pipe.** The first one waits for the earlier commands, so their work is not in the time.
- **Work that the renderer submits itself is not in it:** uploads, the atlas and picture images. It is in another command buffer, which has its own order.

Nothing had to change in XenoAtom.Graphics.

## What the reviews found

gpt-6.3-astra and gemini-4-neon read all commits, each one alone.

- **Repaired:** `Area` was the whole target for a surface without a GPU and for some with one. A surface without a GPU had its statistics before its pixels were drawn, so an exception left them there. Several sentences promised too much: about the caches with several threads, clips by a path that hides nothing, new shapes in a still window, and what is in the time of the GPU. Glyphs that a frame drops before they are made, because its cache is full, counted twice as new. `GpuTimer` also refuses an old start now, and not only an old end. No test can show this, because it needs a driver that makes the two visible in another order.
- **Not taken: a Vulkan surface that draws in several frames** because of many blend modes gives the statistics of the last one. Each frame has its own submission, so the sum would belong to none of them. The docs say it.
- **Not taken: numbers that go up while nobody asks.** The caches and the frames add ones to a few fields. To ask first would cost as much as to add. The benchmarks do not show it.
- **Not taken: work that the picture does not show in the end.** A blurred layer that an opaque rectangle hides, a part that is built again because the first try had no place, and clips outside of the area cost time, so they count. The docs say it.
- **Not taken: another count of the reused glyphs.** Both reviews found that a new glyph that is hidden makes it too low by one. An exact number needs a counter in the loop over text.
- **Not taken: spaces and color glyphs as entries of the shapes.** They are entries, and the docs say how they count.
- **Not taken: a question to the device about released recordings** when all 16 slots are in use. Each submission already asks.
- **Not taken: a layer without memory still counts.** The `RenderResult` reports it, and the docs say that it can count.
- **Not taken: the same commands submitted again from another thread** between the two reads of a time. The start is then later than the end, and the time is not used. Only a counter of the GPU that starts again from zero in this moment could hide it.
